namespace StardewModManager.Core.Models;

public sealed class GameDetectionResult
{
    public string GameFolderPath { get; set; } = string.Empty;
    public string ModsFolderPath { get; set; } = string.Empty;
    public bool ModsFolderExists { get; set; }
    public bool HasSmapi { get; set; }
    public string Source { get; set; } = string.Empty;
}
