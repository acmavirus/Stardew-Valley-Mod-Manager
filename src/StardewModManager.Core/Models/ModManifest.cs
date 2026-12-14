namespace StardewModManager.Core.Models;

public sealed class ModManifest
{
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string UniqueID { get; set; } = string.Empty;
    public string? MinimumApiVersion { get; set; }
    public string? EntryDll { get; set; }
    public ModContentPackFor? ContentPackFor { get; set; }
    public List<ModDependency> Dependencies { get; set; } = new();
    public List<string> UpdateKeys { get; set; } = new();
}

public sealed class ModContentPackFor
{
    public string UniqueID { get; set; } = string.Empty;
    public string? MinimumVersion { get; set; }
}

public sealed class ModDependency
{
    public string UniqueID { get; set; } = string.Empty;
    public string? MinimumVersion { get; set; }
    public bool IsRequired { get; set; } = true;
}
