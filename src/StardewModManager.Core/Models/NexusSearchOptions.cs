namespace StardewModManager.Core.Models;

public enum NexusModSort
{
    LatestAdded,
    LatestUpdated,
    MostDownloaded,
    MostEndorsed
}

public sealed class NexusSearchOptions
{
    public string SearchText { get; set; } = string.Empty;
    public NexusModSort SortBy { get; set; } = NexusModSort.LatestAdded;
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}
