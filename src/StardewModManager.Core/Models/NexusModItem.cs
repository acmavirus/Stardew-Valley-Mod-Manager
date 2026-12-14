namespace StardewModManager.Core.Models;

public sealed class NexusModItem
{
    public int ModId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? PictureUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
    public string? ThumbnailLargeUrl { get; set; }
    public long Downloads { get; set; }
    public long Endorsements { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public string ModPageUrl => $"https://www.nexusmods.com/stardewvalley/mods/{ModId}";
    public string FilesPageUrl => $"https://www.nexusmods.com/stardewvalley/mods/{ModId}?tab=files";

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"Mod #{ModId}" : Name.Trim();
    public string DisplayVersion => string.IsNullOrWhiteSpace(Version) ? "—" : Version.Trim();
    public string DisplayAuthor => string.IsNullOrWhiteSpace(Author) ? "Không rõ" : Author.Trim();
}

public sealed class NexusSearchResult
{
    public int TotalCount { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public List<NexusModItem> Items { get; set; } = new();

    public int TotalPages => PageSize <= 0
        ? 1
        : Math.Max(1, (int)Math.Ceiling((double)TotalCount / PageSize));
}
