using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed class ModScannerService
{
    private static readonly HashSet<string> IgnoredDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "__MACOSX",
        ".git",
        ".vs",
        ".idea"
    };

    private readonly ManifestParser _manifestParser;

    public ModScannerService(ManifestParser? manifestParser = null)
    {
        _manifestParser = manifestParser ?? new ManifestParser();
    }

    public List<ModEntry> ScanMods(string modsRootPath)
    {
        if (string.IsNullOrWhiteSpace(modsRootPath))
            throw new ArgumentException("Đường dẫn thư mục Mods không được để trống.", nameof(modsRootPath));

        if (!Directory.Exists(modsRootPath))
            throw new DirectoryNotFoundException($"Thư mục Mods không tồn tại: {modsRootPath}");

        var normalizedRoot = Path.GetFullPath(modsRootPath);
        var entries = new List<ModEntry>();

        ScanDirectoryRecursive(normalizedRoot, normalizedRoot, entries);
        EvaluateDependencies(entries);

        return entries
            .OrderBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void ScanDirectoryRecursive(string modsRoot, string currentDir, List<ModEntry> results)
    {
        IEnumerable<string> subDirs;
        try
        {
            subDirs = Directory.EnumerateDirectories(currentDir);
        }
        catch
        {
            return;
        }

        foreach (var dir in subDirs)
        {
            var folderName = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(folderName) || IgnoredDirectoryNames.Contains(folderName))
                continue;

            var manifestPath = FindManifestFile(dir);
            if (manifestPath is not null)
            {
                results.Add(BuildModEntry(modsRoot, dir, folderName, manifestPath));
                // SMAPI không lồng mod khác vào bên trong một thư mục đã có manifest.json
                continue;
            }

            // Tiếp tục duyệt thư mục con (hỗ trợ mod pack hoặc thư mục nhóm)
            ScanDirectoryRecursive(modsRoot, dir, results);
        }
    }

    private static string? FindManifestFile(string directoryPath)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directoryPath))
            {
                if (string.Equals(Path.GetFileName(file), "manifest.json", StringComparison.OrdinalIgnoreCase))
                    return file;
            }
        }
        catch
        {
            // Bỏ qua thư mục không có quyền truy cập
        }

        return null;
    }

    private ModEntry BuildModEntry(string modsRoot, string modDir, string folderName, string manifestPath)
    {
        var relativePath = Path.GetRelativePath(modsRoot, modDir);
        var segments = relativePath.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        var isDisabledByParent = segments.Length > 1 &&
            segments.Take(segments.Length - 1).Any(s => s.StartsWith('.'));
        var isOwnFolderDisabled = folderName.StartsWith('.');

        var (manifest, errorMessage) = _manifestParser.ParseFile(manifestPath);

        return new ModEntry
        {
            FolderPath = modDir,
            FolderName = folderName,
            RelativePath = relativePath,
            ManifestPath = manifestPath,
            IsDisabledByParent = isDisabledByParent,
            IsEnabled = !isOwnFolderDisabled && !isDisabledByParent,
            HasManifestError = errorMessage is not null,
            ManifestErrorMessage = errorMessage,
            Manifest = manifest
        };
    }

    private static void EvaluateDependencies(List<ModEntry> entries)
    {
        var modsByUniqueId = new Dictionary<string, List<ModEntry>>(StringComparer.OrdinalIgnoreCase);

        foreach (var mod in entries)
        {
            if (string.IsNullOrWhiteSpace(mod.UniqueId))
                continue;

            if (!modsByUniqueId.TryGetValue(mod.UniqueId, out var list))
            {
                list = new List<ModEntry>();
                modsByUniqueId[mod.UniqueId] = list;
            }

            list.Add(mod);
        }

        foreach (var mod in entries)
        {
            mod.DependencyIssues.Clear();
            if (mod.Manifest is null)
                continue;

            if (mod.Manifest.ContentPackFor is { } host && !string.IsNullOrWhiteSpace(host.UniqueID))
            {
                CheckDependency(
                    mod,
                    host.UniqueID,
                    host.MinimumVersion,
                    isRequired: true,
                    isContentPackHost: true,
                    modsByUniqueId);
            }

            foreach (var dep in mod.Manifest.Dependencies)
            {
                if (string.IsNullOrWhiteSpace(dep.UniqueID))
                    continue;

                // Tránh kiểm tra trùng nếu đã khai báo ở ContentPackFor
                if (mod.Manifest.ContentPackFor is not null &&
                    string.Equals(dep.UniqueID, mod.Manifest.ContentPackFor.UniqueID, StringComparison.OrdinalIgnoreCase))
                    continue;

                CheckDependency(
                    mod,
                    dep.UniqueID,
                    dep.MinimumVersion,
                    isRequired: dep.IsRequired,
                    isContentPackHost: false,
                    modsByUniqueId);
            }
        }
    }

    private static void CheckDependency(
        ModEntry mod,
        string requiredUniqueId,
        string? minVersion,
        bool isRequired,
        bool isContentPackHost,
        Dictionary<string, List<ModEntry>> modsByUniqueId)
    {
        if (!modsByUniqueId.TryGetValue(requiredUniqueId, out var matched) || matched.Count == 0)
        {
            mod.DependencyIssues.Add(new DependencyIssue
            {
                RequiredUniqueId = requiredUniqueId,
                MinimumVersion = minVersion,
                IsRequired = isRequired,
                IsContentPackHost = isContentPackHost,
                Kind = DependencyIssueKind.Missing
            });
            return;
        }

        if (!matched.Any(m => m.IsEnabled))
        {
            mod.DependencyIssues.Add(new DependencyIssue
            {
                RequiredUniqueId = requiredUniqueId,
                MinimumVersion = minVersion,
                IsRequired = isRequired,
                IsContentPackHost = isContentPackHost,
                Kind = DependencyIssueKind.Disabled
            });
        }
    }
}
