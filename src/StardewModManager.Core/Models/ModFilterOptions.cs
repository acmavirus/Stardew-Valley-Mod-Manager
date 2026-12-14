namespace StardewModManager.Core.Models;

public enum ModStatusFilter
{
    All,
    Enabled,
    Disabled,
    Warnings
}

public enum ModSortOption
{
    NameAsc,
    NameDesc,
    AuthorAsc,
    StatusEnabledFirst
}

public sealed class ModFilterOptions
{
    public string SearchText { get; set; } = string.Empty;
    public ModStatusFilter StatusFilter { get; set; } = ModStatusFilter.All;
    public ModSortOption SortBy { get; set; } = ModSortOption.NameAsc;
}
