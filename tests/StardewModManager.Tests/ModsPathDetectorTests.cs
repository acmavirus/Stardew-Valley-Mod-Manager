using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class ModsPathDetectorTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly ModsPathDetector _detector = new();

    public ModsPathDetectorTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "SVMM_Detect_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void TryReadModsPathFromSmapiLog_ExtractsExactModsFolder()
    {
        var modsDir = Path.Combine(_tempRoot, "CustomStardew", "Mods");
        Directory.CreateDirectory(modsDir);

        var logPath = Path.Combine(_tempRoot, "SMAPI-latest.txt");
        File.WriteAllText(logPath, $"""
            [03:10:00 INFO  SMAPI] SMAPI 4.1.10 with Stardew Valley 1.6.15 on Microsoft Windows 11
            [03:10:00 INFO  SMAPI] Mods go here: {modsDir}
            [03:10:00 TRACE SMAPI] Log started at 2026-12-15
            """);

        var detected = ModsPathDetector.TryReadModsPathFromSmapiLog(logPath);

        Assert.Equal(modsDir, detected);
    }

    [Fact]
    public void DetectQuick_ReadsSteamLibraryAndAppManifest()
    {
        var steamRoot = Path.Combine(_tempRoot, "Steam");
        var lib2Root = Path.Combine(_tempRoot, "D_SteamLibrary");
        var gameDir = Path.Combine(lib2Root, "steamapps", "common", "Stardew Valley");
        var modsDir = Path.Combine(gameDir, "Mods");

        Directory.CreateDirectory(Path.Combine(steamRoot, "steamapps"));
        Directory.CreateDirectory(modsDir);
        File.WriteAllText(Path.Combine(gameDir, "Stardew Valley.exe"), "exe");
        File.WriteAllText(Path.Combine(gameDir, "StardewModdingAPI.exe"), "smapi");

        var escapedLib2 = lib2Root.Replace(@"\", @"\\");
        File.WriteAllText(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf"), $$"""
            "libraryfolders"
            {
                "0"
                {
                    "path"		"{{escapedLib2}}"
                }
            }
            """);

        File.WriteAllText(Path.Combine(lib2Root, "steamapps", "appmanifest_413150.acf"), """
            "AppState"
            {
                "appid"		"413150"
                "installdir"		"Stardew Valley"
            }
            """);

        var results = _detector.DetectQuick(
            extraSteamRoots: new[] { steamRoot },
            customSmapiLogPath: Path.Combine(_tempRoot, "nonexistent.txt"));

        var match = results.FirstOrDefault(r =>
            string.Equals(r.GameFolderPath, gameDir, StringComparison.OrdinalIgnoreCase));

        Assert.NotNull(match);
        Assert.True(match.ModsFolderExists);
        Assert.True(match.HasSmapi);
        Assert.Equal(modsDir, match.ModsFolderPath);
    }

    [Fact]
    public async Task DeepScanDrivesAsync_FindsCustomNestedGameFolder()
    {
        var customGameDir = Path.Combine(_tempRoot, "MyPortableGames", "Farming", "Stardew Valley Portable");
        Directory.CreateDirectory(customGameDir);
        File.WriteAllText(Path.Combine(customGameDir, "Stardew Valley.exe"), "exe");

        var results = await _detector.DeepScanDrivesAsync(
            customRoots: new[] { _tempRoot },
            maxDepth: 4);

        var match = Assert.Single(results);
        Assert.Equal(customGameDir, match.GameFolderPath);
        Assert.False(match.ModsFolderExists);
        Assert.Equal("Quét ổ đĩa", match.Source);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
