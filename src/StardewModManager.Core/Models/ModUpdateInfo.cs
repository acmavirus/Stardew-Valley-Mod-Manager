namespace StardewModManager.Core.Models;

public sealed class ModUpdateRequestItem
{
    public string id { get; set; } = string.Empty;
    public string installedVersion { get; set; } = string.Empty;
    public List<string> updateKeys { get; set; } = new();
}

public sealed class ModUpdateCheckRequest
{
    public List<ModUpdateRequestItem> mods { get; set; } = new();
}

public sealed class ModUpdateInfo
{
    public string Id { get; set; } = string.Empty;
    public string InstalledVersion { get; set; } = string.Empty;
    public string? LatestVersion { get; set; }
    public bool HasUpdate { get; set; }
    public string? UpdateUrl { get; set; }
    public string? CompatibilityStatus { get; set; }
    public string? CompatibilitySummary { get; set; }
}

public sealed class ModUpdateCheckResult
{
    public DateTimeOffset CheckedAt { get; set; }
    public int TotalChecked { get; set; }
    public int UpdatesAvailable { get; set; }
    public List<ModUpdateInfo> Updates { get; set; } = new();
}

public sealed class AppVersionInfo
{
    public string LatestVersion { get; set; } = string.Empty;
    public string MinimumVersion { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
}
