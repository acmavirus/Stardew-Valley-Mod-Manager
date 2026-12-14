using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class GameLauncherServiceTests : IDisposable
{
    private readonly string _tempGameDir;
    private readonly GameLauncherService _launcher = new();

    public GameLauncherServiceTests()
    {
        _tempGameDir = Path.Combine(Path.GetTempPath(), "SVMM_Launch_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_tempGameDir, "Mods"));
    }

    [Fact]
    public void ResolveLaunchTarget_PrefersSmapiOverVanillaExecutable()
    {
        File.WriteAllText(Path.Combine(_tempGameDir, "Stardew Valley.exe"), "vanilla");
        File.WriteAllText(Path.Combine(_tempGameDir, "StardewModdingAPI.exe"), "smapi");

        var target = _launcher.ResolveLaunchTarget(Path.Combine(_tempGameDir, "Mods"));

        Assert.NotNull(target);
        Assert.True(target.IsSmapi);
        Assert.Equal(Path.Combine(_tempGameDir, "StardewModdingAPI.exe"), target.ExecutablePath);
        Assert.Equal(_tempGameDir, target.GameFolderPath);
    }

    [Fact]
    public void ResolveLaunchTarget_FallsBackToVanillaWhenSmapiMissing()
    {
        File.WriteAllText(Path.Combine(_tempGameDir, "Stardew Valley.exe"), "vanilla");

        var target = _launcher.ResolveLaunchTarget(Path.Combine(_tempGameDir, "Mods"));

        Assert.NotNull(target);
        Assert.False(target.IsSmapi);
        Assert.Equal(Path.Combine(_tempGameDir, "Stardew Valley.exe"), target.ExecutablePath);
    }

    [Fact]
    public void ResolveLaunchTarget_ReturnsNullWhenNoExecutableFound()
    {
        var target = _launcher.ResolveLaunchTarget(Path.Combine(_tempGameDir, "Mods"));
        Assert.Null(target);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempGameDir))
            Directory.Delete(_tempGameDir, recursive: true);
    }
}
