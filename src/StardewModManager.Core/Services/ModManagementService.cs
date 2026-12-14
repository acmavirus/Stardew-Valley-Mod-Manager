using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed class ModActionResult
{
    public bool Success { get; }
    public string Message { get; }
    public string? UpdatedFolderPath { get; }

    public ModActionResult(bool success, string message, string? updatedFolderPath = null)
    {
        Success = success;
        Message = message;
        UpdatedFolderPath = updatedFolderPath;
    }
}

public sealed class ModManagementService
{
    public ModActionResult ToggleMod(ModEntry mod, string modsRootPath)
    {
        if (mod is null)
            return new ModActionResult(false, "Không có mod nào được chọn.");

        if (!IsPathInsideRoot(mod.FolderPath, modsRootPath))
            return new ModActionResult(false, "Đường dẫn mod nằm ngoài thư mục Mods hiện tại.");

        if (!Directory.Exists(mod.FolderPath))
            return new ModActionResult(false, "Thư mục mod không còn tồn tại trên máy.");

        if (mod.IsDisabledByParent)
        {
            return new ModActionResult(
                false,
                "Mod này đang bị tắt do thư mục cha có dấu chấm (.) ở đầu tên. Hãy bật lại thư mục cha để kích hoạt.");
        }

        var parentDir = Path.GetDirectoryName(mod.FolderPath);
        if (string.IsNullOrWhiteSpace(parentDir))
            return new ModActionResult(false, "Không xác định được thư mục chứa mod.");

        var currentName = Path.GetFileName(mod.FolderPath);
        var currentlyDisabled = currentName.StartsWith('.');
        var targetName = currentlyDisabled
            ? currentName.TrimStart('.')
            : "." + currentName;

        if (string.IsNullOrWhiteSpace(targetName))
            return new ModActionResult(false, "Tên thư mục mod không hợp lệ.");

        var targetPath = Path.Combine(parentDir, targetName);
        if (Directory.Exists(targetPath))
        {
            return new ModActionResult(
                false,
                $"Không thể đổi trạng thái vì thư mục \"{targetName}\" đã tồn tại.");
        }

        try
        {
            Directory.Move(mod.FolderPath, targetPath);
            var actionText = currentlyDisabled ? "Đã bật" : "Đã tắt";
            return new ModActionResult(true, $"{actionText} mod \"{mod.DisplayName}\".", targetPath);
        }
        catch (IOException)
        {
            return new ModActionResult(
                false,
                $"Không thể đổi tên thư mục \"{mod.DisplayName}\" vì tệp đang được sử dụng. Hãy đóng game rồi thử lại.");
        }
        catch (UnauthorizedAccessException)
        {
            return new ModActionResult(
                false,
                $"Không có quyền thay đổi thư mục \"{mod.DisplayName}\".");
        }
        catch (Exception ex)
        {
            return new ModActionResult(false, $"Lỗi khi đổi trạng thái mod: {ex.Message}");
        }
    }

    public ModActionResult DeleteMod(
        ModEntry mod,
        string modsRootPath,
        Action<string>? deleteDirectoryAction = null)
    {
        if (mod is null)
            return new ModActionResult(false, "Không có mod nào được chọn.");

        if (!IsPathInsideRoot(mod.FolderPath, modsRootPath))
            return new ModActionResult(false, "Đường dẫn mod nằm ngoài thư mục Mods hiện tại.");

        if (!Directory.Exists(mod.FolderPath))
            return new ModActionResult(false, "Thư mục mod không còn tồn tại.");

        try
        {
            if (deleteDirectoryAction is not null)
                deleteDirectoryAction(mod.FolderPath);
            else
                Directory.Delete(mod.FolderPath, recursive: true);

            return new ModActionResult(true, $"Đã gỡ cài đặt mod \"{mod.DisplayName}\".");
        }
        catch (IOException)
        {
            return new ModActionResult(
                false,
                $"Không thể xóa \"{mod.DisplayName}\" vì tệp đang được sử dụng. Hãy đóng game rồi thử lại.");
        }
        catch (UnauthorizedAccessException)
        {
            return new ModActionResult(
                false,
                $"Không có quyền xóa thư mục \"{mod.DisplayName}\".");
        }
        catch (Exception ex)
        {
            return new ModActionResult(false, $"Lỗi khi gỡ cài đặt mod: {ex.Message}");
        }
    }

    public List<ModEntry> ApplyFilterAndSort(IEnumerable<ModEntry> mods, ModFilterOptions options)
    {
        IEnumerable<ModEntry> query = mods;

        query = options.StatusFilter switch
        {
            ModStatusFilter.Enabled => query.Where(m => m.IsEnabled),
            ModStatusFilter.Disabled => query.Where(m => !m.IsEnabled),
            ModStatusFilter.Warnings => query.Where(m => m.HasRequiredWarnings),
            _ => query
        };

        var search = options.SearchText?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(m =>
                ContainsIgnoreCase(m.DisplayName, search) ||
                ContainsIgnoreCase(m.DisplayAuthor, search) ||
                ContainsIgnoreCase(m.UniqueId, search) ||
                ContainsIgnoreCase(m.Manifest?.Description, search) ||
                ContainsIgnoreCase(m.RelativePath, search) ||
                ContainsIgnoreCase(m.FolderName, search));
        }

        query = options.SortBy switch
        {
            ModSortOption.NameDesc => query.OrderByDescending(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            ModSortOption.AuthorAsc => query
                .OrderBy(m => m.DisplayAuthor, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            ModSortOption.StatusEnabledFirst => query
                .OrderByDescending(m => m.IsEnabled)
                .ThenBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => query.OrderBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase)
        };

        return query.ToList();
    }

    private static bool ContainsIgnoreCase(string? source, string value)
    {
        return !string.IsNullOrEmpty(source) &&
               source.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPathInsideRoot(string targetPath, string rootPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath) || string.IsNullOrWhiteSpace(rootPath))
            return false;

        var fullTarget = Path.GetFullPath(targetPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fullRoot = Path.GetFullPath(rootPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        if (string.Equals(fullTarget, fullRoot, StringComparison.OrdinalIgnoreCase))
            return false;

        return fullTarget.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
