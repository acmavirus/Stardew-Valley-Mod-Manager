namespace StardewModManager.Core.Models;

public enum ModInstallStatus
{
    Installed,
    Overwritten,
    Skipped,
    SmapiInstallerDetected,
    Failed
}

public sealed class ModInstallResult
{
    public ModInstallStatus Status { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<string> InstalledFolders { get; set; } = new();
    public int InstalledModCount { get; set; }
    public string? SmapiInstallerBatPath { get; set; }
}
