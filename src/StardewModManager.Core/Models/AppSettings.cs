namespace StardewModManager.Core.Models;

public sealed class AppSettings
{
    public string? ModsFolderPath { get; set; }
    public ModSortOption SortOption { get; set; } = ModSortOption.NameAsc;
    public string? SkippedAppVersion { get; set; }
}
