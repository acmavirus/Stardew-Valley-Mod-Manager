namespace StardewModManager.Core.Models;

public enum DependencyIssueKind
{
    Missing,
    Disabled
}

public sealed class DependencyIssue
{
    public string RequiredUniqueId { get; set; } = string.Empty;
    public string? MinimumVersion { get; set; }
    public bool IsRequired { get; set; } = true;
    public bool IsContentPackHost { get; set; }
    public DependencyIssueKind Kind { get; set; }
}

public sealed class ModEntry
{
    public string FolderPath { get; set; } = string.Empty;
    public string FolderName { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string ManifestPath { get; set; } = string.Empty;
    public bool IsEnabled { get; set; }
    public bool IsDisabledByParent { get; set; }
    public bool HasManifestError { get; set; }
    public string? ManifestErrorMessage { get; set; }
    public ModManifest? Manifest { get; set; }
    public List<DependencyIssue> DependencyIssues { get; set; } = new();
    public ModUpdateInfo? AvailableUpdate { get; set; }

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Manifest?.Name))
                return Manifest.Name.Trim();

            return FolderName.TrimStart('.');
        }
    }

    public string DisplayVersion =>
        !string.IsNullOrWhiteSpace(Manifest?.Version) ? Manifest.Version.Trim() : "—";

    public string DisplayAuthor =>
        !string.IsNullOrWhiteSpace(Manifest?.Author) ? Manifest.Author.Trim() : "Không rõ";

    public string UniqueId => Manifest?.UniqueID?.Trim() ?? string.Empty;

    public bool IsContentPack =>
        Manifest?.ContentPackFor is not null &&
        !string.IsNullOrWhiteSpace(Manifest.ContentPackFor.UniqueID);

    public bool HasRequiredWarnings =>
        HasManifestError || (IsEnabled && DependencyIssues.Any(d => d.IsRequired));
}
