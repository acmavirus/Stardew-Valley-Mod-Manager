using System.Text.Json;
using System.Text.RegularExpressions;

namespace StardewModManager.Core.Services;

public sealed class XnbConversionResult
{
    public string PackFolderName { get; }
    public string ModDisplayName { get; }
    public string UniqueId { get; }
    public int ConvertedAssetCount { get; }
    public int SkippedDuplicateCount { get; }

    public XnbConversionResult(
        string packFolderName,
        string modDisplayName,
        string uniqueId,
        int convertedAssetCount,
        int skippedDuplicateCount)
    {
        PackFolderName = packFolderName;
        ModDisplayName = modDisplayName;
        UniqueId = uniqueId;
        ConvertedAssetCount = convertedAssetCount;
        SkippedDuplicateCount = skippedDuplicateCount;
    }
}

public sealed partial class XnbToContentPackConverter
{
    private static readonly HashSet<string> KnownContentRoots = new(StringComparer.OrdinalIgnoreCase)
    {
        "Animals",
        "Buildings",
        "Characters",
        "Data",
        "Effects",
        "Fonts",
        "LooseSprites",
        "Maps",
        "Minigames",
        "Portraits",
        "Strings",
        "TerrainFeatures",
        "TileSheets",
        "VolcanoLayouts"
    };

    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true
    };

    [GeneratedRegex(@"\b(\d+\.\d+(?:\.\d+)?)\b")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"[^A-Za-z0-9._-]+")]
    private static partial Regex NonUniqueIdCharRegex();

    [GeneratedRegex(@"\s+\d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z.*$", RegexOptions.IgnoreCase)]
    private static partial Regex NexusTimestampSuffixRegex();

    public XnbConversionResult ConvertStagingToContentPack(
        string stagingDir,
        string sourceZipFileName,
        string outputPackDir)
    {
        var xnbFiles = Directory.EnumerateFiles(stagingDir, "*.xnb", SearchOption.AllDirectories)
            .OrderBy(p => IsOptionalVariantPath(stagingDir, p) ? 1 : 0)
            .ThenBy(p => p.Length)
            .ToList();

        if (xnbFiles.Count == 0)
            throw new InvalidOperationException("Không tìm thấy tệp .xnb nào để chuyển đổi.");

        var baseName = DeriveCleanBaseName(sourceZipFileName);
        var displayName = baseName.StartsWith("[CP]", StringComparison.OrdinalIgnoreCase)
            ? baseName
            : $"[CP] {baseName}";
        var folderName = SanitizeFolderName(displayName);
        var uniqueId = BuildValidUniqueId(baseName);
        var version = ExtractVersionOrDefault(sourceZipFileName);
        var inferredFlatPrefix = InferFlatContentFolder(sourceZipFileName, stagingDir);

        Directory.CreateDirectory(outputPackDir);
        var assetsRoot = Path.Combine(outputPackDir, "assets");
        Directory.CreateDirectory(assetsRoot);

        var changes = new List<Dictionary<string, string>>();
        var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var skippedDuplicates = 0;

        foreach (var xnbFile in xnbFiles)
        {
            var targetAsset = ResolveStardewTargetAsset(stagingDir, xnbFile, inferredFlatPrefix);
            if (string.IsNullOrWhiteSpace(targetAsset))
                continue;

            if (!seenTargets.Add(targetAsset))
            {
                skippedDuplicates++;
                continue;
            }

            var relativeAssetPath = targetAsset.Replace('/', Path.DirectorySeparatorChar) + ".xnb";
            var destFile = Path.Combine(assetsRoot, relativeAssetPath);
            var destDir = Path.GetDirectoryName(destFile);
            if (!string.IsNullOrWhiteSpace(destDir))
                Directory.CreateDirectory(destDir);

            File.Copy(xnbFile, destFile, overwrite: true);

            changes.Add(new Dictionary<string, string>
            {
                ["Action"] = "Load",
                ["Target"] = targetAsset,
                ["FromFile"] = "assets/" + targetAsset + ".xnb"
            });
        }

        if (changes.Count == 0)
            throw new InvalidOperationException("Không thể xác định đường dẫn tài nguyên Stardew Valley cho các tệp .xnb.");

        var manifestObj = new Dictionary<string, object>
        {
            ["Name"] = displayName,
            ["Author"] = "Chuyển đổi từ XNB",
            ["Version"] = version,
            ["Description"] = $"Tự động chuyển đổi từ tệp XNB ({Path.GetFileName(sourceZipFileName)}) sang Content Patcher để bật/tắt an toàn bằng SMAPI.",
            ["UniqueID"] = uniqueId,
            ["ContentPackFor"] = new Dictionary<string, string>
            {
                ["UniqueID"] = "Pathoschild.ContentPatcher"
            }
        };

        var contentObj = new Dictionary<string, object>
        {
            ["Format"] = "2.0.0",
            ["Changes"] = changes
        };

        File.WriteAllText(
            Path.Combine(outputPackDir, "manifest.json"),
            JsonSerializer.Serialize(manifestObj, PrettyJsonOptions));

        File.WriteAllText(
            Path.Combine(outputPackDir, "content.json"),
            JsonSerializer.Serialize(contentObj, PrettyJsonOptions));

        return new XnbConversionResult(
            folderName,
            displayName,
            uniqueId,
            changes.Count,
            skippedDuplicates);
    }

    public static string ResolveStardewTargetAsset(string stagingDir, string xnbFilePath, string? flatFallbackPrefix)
    {
        var relative = Path.GetRelativePath(stagingDir, xnbFilePath);
        var segments = relative.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0)
            return string.Empty;

        // Ưu tiên tìm thư mục gốc chuẩn trong Content/ của Stardew Valley (Portraits, Characters, Maps, ...)
        var rootIdx = -1;
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (KnownContentRoots.Contains(segments[i]))
            {
                rootIdx = i;
                break;
            }
        }

        string[] targetSegments;
        if (rootIdx >= 0)
        {
            targetSegments = segments[rootIdx..];
        }
        else if (!string.IsNullOrWhiteSpace(flatFallbackPrefix))
        {
            targetSegments = new[] { flatFallbackPrefix, segments[^1] };
        }
        else
        {
            targetSegments = segments;
        }

        // Bỏ đuôi .xnb ở phần tên tệp cuối cùng
        var last = targetSegments[^1];
        if (last.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
            targetSegments[^1] = last[..^4];

        return string.Join('/', targetSegments);
    }

    public static string DeriveCleanBaseName(string sourceZipFileName)
    {
        var name = Path.GetFileNameWithoutExtension(sourceZipFileName).Trim();
        name = NexusTimestampSuffixRegex().Replace(name, string.Empty).Trim();
        name = Regex.Replace(name, @"\s+", " ").Trim();

        if (name.Length > 52)
            name = name[..52].Trim();

        return string.IsNullOrWhiteSpace(name) ? "Converted XNB Mod" : name;
    }

    private static string? InferFlatContentFolder(string sourceZipFileName, string stagingDir)
    {
        var combined = (sourceZipFileName + " " + string.Join(" ", Directory.EnumerateDirectories(stagingDir).Select(Path.GetFileName)))
            .ToLowerInvariant();

        if (combined.Contains("portrait")) return "Portraits";
        if (combined.Contains("character") || combined.Contains("sprite")) return "Characters";
        if (combined.Contains("building")) return "Buildings";
        if (combined.Contains("animal")) return "Animals";
        if (combined.Contains("tilesheet")) return "TileSheets";
        if (combined.Contains("map")) return "Maps";
        return null;
    }

    private static bool IsOptionalVariantPath(string stagingDir, string filePath)
    {
        var rel = Path.GetRelativePath(stagingDir, filePath).ToLowerInvariant();
        return rel.Contains("optional") || rel.Contains("alt") || rel.Contains("backup") || rel.Contains("extra");
    }

    private static string ExtractVersionOrDefault(string fileName)
    {
        var match = VersionRegex().Match(fileName);
        if (!match.Success)
            return "1.0.0";

        var v = match.Groups[1].Value;
        return v.Count(c => c == '.') == 1 ? v + ".0" : v;
    }

    private static string BuildValidUniqueId(string baseName)
    {
        var slug = NonUniqueIdCharRegex().Replace(baseName, string.Empty).Trim('.', '-', '_');
        if (string.IsNullOrWhiteSpace(slug))
            slug = "Mod" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        if (slug.Length > 48)
            slug = slug[..48];

        return $"LocalXnb.{slug}";
    }

    private static string SanitizeFolderName(string rawName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var cleaned = new string(rawName.Trim().TrimStart('.')
            .Select(ch => invalidChars.Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? "[CP] ConvertedXnbMod" : cleaned;
    }
}
