using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class ManifestParserTests
{
    private readonly ManifestParser _parser = new();

    [Fact]
    public void ParseJson_StandardManifestWithCommentsAndTrailingCommas_Succeeds()
    {
        const string json = """
            // SMAPI manifest có comment
            {
              "Name": "Content Patcher",
              "Author": "Pathoschild",
              "Version": "2.4.1",
              "Description": "Loads content packs which edit game data.",
              "UniqueID": "Pathoschild.ContentPatcher",
              "EntryDll": "ContentPatcher.dll",
              "MinimumApiVersion": "4.0.0",
              /* danh sách cập nhật */
              "UpdateKeys": [ "Nexus:1915", ],
            }
            """;

        var (manifest, error) = _parser.ParseJson("\uFEFF" + json);

        Assert.Null(error);
        Assert.NotNull(manifest);
        Assert.Equal("Content Patcher", manifest.Name);
        Assert.Equal("Pathoschild", manifest.Author);
        Assert.Equal("2.4.1", manifest.Version);
        Assert.Equal("Pathoschild.ContentPatcher", manifest.UniqueID);
        Assert.Equal("ContentPatcher.dll", manifest.EntryDll);
        Assert.Equal("4.0.0", manifest.MinimumApiVersion);
        Assert.Single(manifest.UpdateKeys);
        Assert.Equal("Nexus:1915", manifest.UpdateKeys[0]);
    }

    [Fact]
    public void ParseJson_LegacyObjectVersionAndDependencies_Succeeds()
    {
        const string json = """
            {
              "name": "Cozy Farm Pack",
              "author": "Farmer",
              "version": { "MajorVersion": 1, "MinorVersion": 3, "PatchVersion": 0, "Build": "beta" },
              "uniqueID": "Farmer.CozyFarmPack",
              "contentPackFor": {
                "uniqueID": "Pathoschild.ContentPatcher",
                "minimumVersion": "2.0.0"
              },
              "dependencies": [
                { "UniqueID": "spacechase0.SpaceCore" },
                { "UniqueID": "Optional.Mod", "IsRequired": false }
              ]
            }
            """;

        var (manifest, error) = _parser.ParseJson(json);

        Assert.Null(error);
        Assert.NotNull(manifest);
        Assert.Equal("1.3.0-beta", manifest.Version);
        Assert.NotNull(manifest.ContentPackFor);
        Assert.Equal("Pathoschild.ContentPatcher", manifest.ContentPackFor.UniqueID);
        Assert.Equal(2, manifest.Dependencies.Count);
        Assert.True(manifest.Dependencies[0].IsRequired);
        Assert.False(manifest.Dependencies[1].IsRequired);
    }

    [Fact]
    public void ParseJson_InvalidJson_ReturnsErrorWithoutThrowing()
    {
        var (manifest, error) = _parser.ParseJson("{ \"Name\": \"Broken\", ");

        Assert.Null(manifest);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
