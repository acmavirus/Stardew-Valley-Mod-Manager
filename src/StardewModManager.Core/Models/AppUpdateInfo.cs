namespace StardewModManager.Core.Models;

public sealed class AppUpdateAsset
{
    public string FileName { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string? Sha256 { get; set; }
}

public sealed class AppUpdateCheckResult
{
    public string CurrentVersion { get; set; } = string.Empty;
    public string LatestVersion { get; set; } = string.Empty;
    public bool IsUpdateAvailable { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string ReleasePageUrl { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public AppUpdateAsset? RecommendedAsset { get; set; }
    public string? ErrorMessage { get; set; }
}

public sealed record AppUpdateDownloadProgress(
    long BytesReceived,
    long? TotalBytes,
    double Percentage,
    string StageMessage);
