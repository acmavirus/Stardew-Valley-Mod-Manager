using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class ModScannerAndManagementTests : IDisposable
{
    private readonly string _tempModsRoot;
    private readonly ModScannerService _scanner = new();
    private readonly ModManagementService _manager = new();

    public ModScannerAndManagementTests()
    {
        _tempModsRoot = Path.Combine(Path.GetTempPath(), "SVMM_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempModsRoot);
    }

    [Fact]
    public void ScanMods_DetectsEnabledDisabledNestedAndDependencies()
    {
        CreateModFolder("ContentPatcher", """
            { "Name": "Content Patcher", "Author": "Pathoschild", "Version": "2.0.0", "UniqueID": "Pathoschild.ContentPatcher" }
            """);

        CreateModFolder(".DisabledHelper", """
            { "Name": "Disabled Helper", "Author": "Dev", "Version": "1.0.0", "UniqueID": "Dev.DisabledHelper" }
            """);

        CreateModFolder(Path.Combine("MyPack", "[CP] Cozy Interiors"), """
            {
              "Name": "Cozy Interiors",
              "Author": "Artist",
              "Version": "1.2.0",
              "UniqueID": "Artist.CozyInteriors",
              "ContentPackFor": { "UniqueID": "Pathoschild.ContentPatcher" },
              "Dependencies": [
                { "UniqueID": "Dev.DisabledHelper", "IsRequired": true },
                { "UniqueID": "Missing.Core", "IsRequired": true }
              ]
            }
            """);

        CreateModFolder(Path.Combine(".DisabledPack", "SubMod"), """
            { "Name": "Packed Mod", "Author": "Packer", "Version": "1.0.0", "UniqueID": "Packer.SubMod" }
            """);

        var mods = _scanner.ScanMods(_tempModsRoot);

        Assert.Equal(4, mods.Count);

        var cp = mods.Single(m => m.UniqueId == "Pathoschild.ContentPatcher");
        Assert.True(cp.IsEnabled);
        Assert.False(cp.HasRequiredWarnings);

        var disabledHelper = mods.Single(m => m.UniqueId == "Dev.DisabledHelper");
        Assert.False(disabledHelper.IsEnabled);
        Assert.False(disabledHelper.IsDisabledByParent);

        var cozy = mods.Single(m => m.UniqueId == "Artist.CozyInteriors");
        Assert.True(cozy.IsEnabled);
        Assert.True(cozy.HasRequiredWarnings);
        Assert.Equal(2, cozy.DependencyIssues.Count);
        Assert.Contains(cozy.DependencyIssues, d => d.RequiredUniqueId == "Dev.DisabledHelper" && d.Kind == DependencyIssueKind.Disabled);
        Assert.Contains(cozy.DependencyIssues, d => d.RequiredUniqueId == "Missing.Core" && d.Kind == DependencyIssueKind.Missing);

        var packed = mods.Single(m => m.UniqueId == "Packer.SubMod");
        Assert.False(packed.IsEnabled);
        Assert.True(packed.IsDisabledByParent);
    }

    [Fact]
    public void ToggleMod_RenamesFolderWithLeadingDotAndBack()
    {
        CreateModFolder("TractorMod", """
            { "Name": "Tractor Mod", "Author": "Pathoschild", "Version": "4.19.0", "UniqueID": "Pathoschild.TractorMod" }
            """);

        var mod = Assert.Single(_scanner.ScanMods(_tempModsRoot));
        Assert.True(mod.IsEnabled);

        // Tắt mod
        var disableResult = _manager.ToggleMod(mod, _tempModsRoot);
        Assert.True(disableResult.Success);
        Assert.True(Directory.Exists(Path.Combine(_tempModsRoot, ".TractorMod")));
        Assert.False(Directory.Exists(Path.Combine(_tempModsRoot, "TractorMod")));

        // Quét lại và bật mod
        var disabledMod = Assert.Single(_scanner.ScanMods(_tempModsRoot));
        Assert.False(disabledMod.IsEnabled);

        var enableResult = _manager.ToggleMod(disabledMod, _tempModsRoot);
        Assert.True(enableResult.Success);
        Assert.True(Directory.Exists(Path.Combine(_tempModsRoot, "TractorMod")));
        Assert.False(Directory.Exists(Path.Combine(_tempModsRoot, ".TractorMod")));
    }

    [Fact]
    public void ToggleMod_WhenTargetFolderAlreadyExists_ReturnsFailure()
    {
        CreateModFolder("LookupAnything", """
            { "Name": "Lookup Anything", "Author": "Pathoschild", "Version": "1.44.0", "UniqueID": "Pathoschild.LookupAnything" }
            """);
        Directory.CreateDirectory(Path.Combine(_tempModsRoot, ".LookupAnything"));

        var mod = Assert.Single(_scanner.ScanMods(_tempModsRoot));
        var result = _manager.ToggleMod(mod, _tempModsRoot);

        Assert.False(result.Success);
        Assert.Contains("đã tồn tại", result.Message);
    }

    [Fact]
    public void DeleteMod_RejectsPathOutsideModsRoot()
    {
        var outsideDir = Path.Combine(Path.GetTempPath(), "SVMM_Outside_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outsideDir);
        try
        {
            var fakeMod = new ModEntry { FolderPath = outsideDir, FolderName = Path.GetFileName(outsideDir) };
            var result = _manager.DeleteMod(fakeMod, _tempModsRoot);

            Assert.False(result.Success);
            Assert.True(Directory.Exists(outsideDir));
        }
        finally
        {
            if (Directory.Exists(outsideDir))
                Directory.Delete(outsideDir, true);
        }
    }

    [Fact]
    public void ApplyFilterAndSort_FiltersBySearchAndStatus()
    {
        var mods = new List<ModEntry>
        {
            new()
            {
                FolderName = "Automate",
                IsEnabled = true,
                Manifest = new ModManifest { Name = "Automate", Author = "Pathoschild", UniqueID = "Pathoschild.Automate" }
            },
            new()
            {
                FolderName = ".ChestsAnywhere",
                IsEnabled = false,
                Manifest = new ModManifest { Name = "Chests Anywhere", Author = "Pathoschild", UniqueID = "Pathoschild.ChestsAnywhere" }
            },
            new()
            {
                FolderName = "BrokenMod",
                IsEnabled = true,
                HasManifestError = true,
                ManifestErrorMessage = "Lỗi JSON"
            }
        };

        var disabledOnly = _manager.ApplyFilterAndSort(mods, new ModFilterOptions { StatusFilter = ModStatusFilter.Disabled });
        Assert.Single(disabledOnly);
        Assert.Equal("Chests Anywhere", disabledOnly[0].DisplayName);

        var warningsOnly = _manager.ApplyFilterAndSort(mods, new ModFilterOptions { StatusFilter = ModStatusFilter.Warnings });
        Assert.Single(warningsOnly);
        Assert.Equal("BrokenMod", warningsOnly[0].DisplayName);

        var searched = _manager.ApplyFilterAndSort(mods, new ModFilterOptions
        {
            SearchText = "auto",
            SortBy = ModSortOption.NameDesc
        });
        Assert.Single(searched);
        Assert.Equal("Automate", searched[0].DisplayName);
    }

    private void CreateModFolder(string relativeFolder, string manifestJson)
    {
        var fullDir = Path.Combine(_tempModsRoot, relativeFolder);
        Directory.CreateDirectory(fullDir);
        File.WriteAllText(Path.Combine(fullDir, "manifest.json"), manifestJson);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempModsRoot))
            Directory.Delete(_tempModsRoot, recursive: true);
    }
}
