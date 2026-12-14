using System.IO.Compression;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class ModZipInstallerTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _modsRoot;
    private readonly ModZipInstallerService _installer = new();

    public ModZipInstallerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "SVMM_ZipTest_" + Guid.NewGuid().ToString("N"));
        _modsRoot = Path.Combine(_tempRoot, "Mods");
        Directory.CreateDirectory(_modsRoot);
    }

    [Fact]
    public void InstallFromZip_StandardFolderStructure_InstallsSuccessfully()
    {
        var zipPath = CreateZip("Automate.zip", new Dictionary<string, string>
        {
            ["Automate/manifest.json"] = """{ "Name": "Automate", "Author": "Pathoschild", "Version": "2.0.0", "UniqueID": "Pathoschild.Automate" }""",
            ["Automate/Automate.dll"] = "binary-placeholder"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Installed, result.Status);
        Assert.Equal(1, result.InstalledModCount);
        Assert.True(File.Exists(Path.Combine(_modsRoot, "Automate", "manifest.json")));
    }

    [Fact]
    public void InstallFromZip_RootLevelManifest_CreatesNamedFolder()
    {
        var zipPath = CreateZip("raw-mod.zip", new Dictionary<string, string>
        {
            ["manifest.json"] = """{ "Name": "Cozy Lanterns", "Author": "Maker", "Version": "1.0.0", "UniqueID": "Maker.CozyLanterns" }""",
            ["content.json"] = "{}"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Installed, result.Status);
        Assert.True(File.Exists(Path.Combine(_modsRoot, "Cozy Lanterns", "manifest.json")));
    }

    [Fact]
    public void InstallFromZip_WrappedInModsDirectory_UnwrapsModsFolder()
    {
        var zipPath = CreateZip("wrapped.zip", new Dictionary<string, string>
        {
            ["Mods/UIInfoSuite2/manifest.json"] = """{ "Name": "UI Info Suite 2", "Author": "Annosz", "Version": "2.3.0", "UniqueID": "Annosz.UiInfoSuite2" }"""
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Installed, result.Status);
        Assert.True(File.Exists(Path.Combine(_modsRoot, "UIInfoSuite2", "manifest.json")));
        Assert.False(Directory.Exists(Path.Combine(_modsRoot, "Mods")));
    }

    [Fact]
    public void InstallFromZip_ExistingFolder_RespectsOverwriteConfirmation()
    {
        var zipPath = CreateZip("NPCMapLocations.zip", new Dictionary<string, string>
        {
            ["NPCMapLocations/manifest.json"] = """{ "Name": "NPC Map Locations", "Author": "Bouhm", "Version": "3.0.0", "UniqueID": "Bouhm.NPCMapLocations" }"""
        });

        var first = _installer.InstallFromZip(zipPath, _modsRoot);
        Assert.Equal(ModInstallStatus.Installed, first.Status);

        var skipped = _installer.InstallFromZip(zipPath, _modsRoot, _ => false);
        Assert.Equal(ModInstallStatus.Skipped, skipped.Status);

        var overwritten = _installer.InstallFromZip(zipPath, _modsRoot, _ => true);
        Assert.Equal(ModInstallStatus.Overwritten, overwritten.Status);
    }

    [Fact]
    public void InstallFromZip_NoManifestInside_FailsCleanly()
    {
        var zipPath = CreateZip("not-a-mod.zip", new Dictionary<string, string>
        {
            ["readme.txt"] = "Just some text file"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Failed, result.Status);
        Assert.Empty(Directory.GetDirectories(_modsRoot));
    }

    [Fact]
    public void InstallFromZip_XnbModArchive_WithoutConfirmCallback_ReturnsClearXnbGuidanceMessage()
    {
        var zipPath = CreateZip("Portrait-xnb.zip", new Dictionary<string, string>
        {
            ["Portraits/Abigail.xnb"] = "xnb-data",
            ["Portraits/Haley.xnb"] = "xnb-data"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Failed, result.Status);
        Assert.Contains("XNB", result.Message);
        Assert.Contains("Content Patcher", result.Message);
        Assert.Empty(Directory.GetDirectories(_modsRoot));
    }

    [Fact]
    public void InstallFromZip_XnbModArchive_WhenConfirmed_ConvertsToValidContentPatcherPack()
    {
        var zipPath = CreateZip("Oho Davi Portrait xnb 1.6.7 2026-09-11T07-14Z ABC.zip", new Dictionary<string, string>
        {
            ["Oho Davi/Portraits/Abigail.xnb"] = "abigail-xnb",
            ["Oho Davi/Portraits/Abigail_Winter.xnb"] = "winter-xnb",
            ["Oho Davi/Optional/Portraits/Abigail.xnb"] = "alt-duplicate-xnb"
        });

        var result = _installer.InstallFromZip(
            zipPath,
            _modsRoot,
            confirmOverwrite: _ => true,
            confirmConvertXnb: count =>
            {
                Assert.Equal(3, count);
                return true;
            });

        Assert.Equal(ModInstallStatus.Installed, result.Status);
        Assert.Equal(1, result.InstalledModCount);
        Assert.Single(result.InstalledFolders);

        var installedDir = result.InstalledFolders[0];
        var manifestPath = Path.Combine(installedDir, "manifest.json");
        var contentPath = Path.Combine(installedDir, "content.json");
        Assert.True(File.Exists(manifestPath));
        Assert.True(File.Exists(contentPath));
        Assert.True(File.Exists(Path.Combine(installedDir, "assets", "Portraits", "Abigail.xnb")));
        Assert.True(File.Exists(Path.Combine(installedDir, "assets", "Portraits", "Abigail_Winter.xnb")));

        // Kiểm tra manifest.json sinh ra hợp lệ với SMAPI parser
        var parser = new ManifestParser();
        var (manifest, error) = parser.ParseFile(manifestPath);
        Assert.Null(error);
        Assert.NotNull(manifest);
        Assert.Equal("Pathoschild.ContentPatcher", manifest.ContentPackFor?.UniqueID);
        Assert.Equal("1.6.7", manifest.Version);

        // Kiểm tra content.json chứa đúng Load entries và đã loại bản trùng trong Optional/
        var contentJson = File.ReadAllText(contentPath);
        Assert.Contains("\"Action\": \"Load\"", contentJson);
        Assert.Contains("\"Target\": \"Portraits/Abigail\"", contentJson);
        Assert.Contains("\"Target\": \"Portraits/Abigail_Winter\"", contentJson);
        Assert.Equal("abigail-xnb", File.ReadAllText(Path.Combine(installedDir, "assets", "Portraits", "Abigail.xnb")));
    }

    [Fact]
    public void InstallFromZip_XnbFlatPortraitArchive_InfersPortraitsPrefix()
    {
        var zipPath = CreateZip("Cute Portrait Pack.zip", new Dictionary<string, string>
        {
            ["Haley.xnb"] = "haley-xnb"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot, confirmConvertXnb: _ => true);

        Assert.Equal(ModInstallStatus.Installed, result.Status);
        var installedDir = Assert.Single(result.InstalledFolders);
        Assert.True(File.Exists(Path.Combine(installedDir, "assets", "Portraits", "Haley.xnb")));
        Assert.Contains("\"Target\": \"Portraits/Haley\"", File.ReadAllText(Path.Combine(installedDir, "content.json")));
    }

    [Fact]
    public void InstallFromZip_XnbModArchive_WhenUserDeclines_SkipsCleanly()
    {
        var zipPath = CreateZip("Declined-xnb.zip", new Dictionary<string, string>
        {
            ["Portraits/Sam.xnb"] = "sam-xnb"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot, confirmConvertXnb: _ => false);

        Assert.Equal(ModInstallStatus.Skipped, result.Status);
        Assert.Empty(Directory.GetDirectories(_modsRoot));
    }

    [Fact]
    public void InstallFromZip_SmapiInstallerArchive_DetectsSmapiInstallerInsteadOfFailing()
    {
        var zipPath = CreateZip("SMAPI 4.5.2.zip", new Dictionary<string, string>
        {
            ["SMAPI 4.5.2 installer/install on Windows.bat"] = "@echo off",
            ["SMAPI 4.5.2 installer/README.txt"] = "SMAPI installer"
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.SmapiInstallerDetected, result.Status);
        Assert.False(string.IsNullOrWhiteSpace(result.SmapiInstallerBatPath));
        Assert.True(File.Exists(result.SmapiInstallerBatPath));
        Assert.Empty(Directory.GetDirectories(_modsRoot));
    }

    [Fact]
    public void InstallFromZip_ZipSlipTraversalAttempt_IsBlocked()
    {
        var zipPath = CreateZip("malicious.zip", new Dictionary<string, string>
        {
            ["../../escaped.txt"] = "bad",
            ["SafeMod/manifest.json"] = """{ "Name": "Safe", "UniqueID": "Safe.Mod", "Version": "1.0.0" }"""
        });

        var result = _installer.InstallFromZip(zipPath, _modsRoot);

        Assert.Equal(ModInstallStatus.Failed, result.Status);
        Assert.Contains("không an toàn", result.Message);
        Assert.False(File.Exists(Path.Combine(_tempRoot, "escaped.txt")));
    }

    private string CreateZip(string fileName, Dictionary<string, string> entries)
    {
        var zipPath = Path.Combine(_tempRoot, fileName);
        using var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var (entryName, content) in entries)
        {
            var entry = archive.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        return zipPath;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
