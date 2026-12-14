using System.Text.Json;
using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed class ManifestParser
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public (ModManifest? Manifest, string? ErrorMessage) ParseFile(string manifestFilePath)
    {
        try
        {
            if (!File.Exists(manifestFilePath))
                return (null, "Không tìm thấy tệp manifest.json.");

            var content = File.ReadAllText(manifestFilePath);
            return ParseJson(content);
        }
        catch (Exception ex)
        {
            return (null, $"Không thể đọc manifest.json: {ex.Message}");
        }
    }

    public (ModManifest? Manifest, string? ErrorMessage) ParseJson(string jsonContent)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
            return (null, "Tệp manifest.json đang trống.");

        try
        {
            // Loại bỏ ký tự BOM nếu có
            var cleaned = jsonContent.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            using var doc = JsonDocument.Parse(cleaned, DocumentOptions);

            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return (null, "Cấu trúc manifest.json không phải JSON object hợp lệ.");

            var root = doc.RootElement;
            var manifest = new ModManifest
            {
                Name = ReadString(root, "Name") ?? string.Empty,
                Author = ReadString(root, "Author") ?? string.Empty,
                Version = ReadVersion(root, "Version") ?? string.Empty,
                Description = ReadString(root, "Description") ?? string.Empty,
                UniqueID = ReadString(root, "UniqueID") ?? string.Empty,
                MinimumApiVersion = ReadVersion(root, "MinimumApiVersion"),
                EntryDll = ReadString(root, "EntryDll"),
                ContentPackFor = ReadContentPackFor(root),
                Dependencies = ReadDependencies(root),
                UpdateKeys = ReadStringList(root, "UpdateKeys")
            };

            if (string.IsNullOrWhiteSpace(manifest.Name) && string.IsNullOrWhiteSpace(manifest.UniqueID))
            {
                return (manifest, "Thiếu cả Name và UniqueID trong manifest.json.");
            }

            return (manifest, null);
        }
        catch (JsonException ex)
        {
            return (null, $"Lỗi cú pháp JSON trong manifest.json: {ex.Message}");
        }
        catch (Exception ex)
        {
            return (null, $"Lỗi phân tích manifest.json: {ex.Message}");
        }
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement element, string propertyName, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
            {
                if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        if (!TryGetPropertyIgnoreCase(element, propertyName, out var prop))
            return null;

        return prop.ValueKind switch
        {
            JsonValueKind.String => prop.GetString(),
            JsonValueKind.Number => prop.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }

    private static string? ReadVersion(JsonElement element, string propertyName)
    {
        if (!TryGetPropertyIgnoreCase(element, propertyName, out var prop))
            return null;

        if (prop.ValueKind == JsonValueKind.String)
            return prop.GetString();

        if (prop.ValueKind == JsonValueKind.Number)
            return prop.GetRawText();

        // Hỗ trợ định dạng Version kiểu object của SMAPI cũ: { MajorVersion, MinorVersion, PatchVersion, Build }
        if (prop.ValueKind == JsonValueKind.Object)
        {
            var major = ReadString(prop, "MajorVersion") ?? "0";
            var minor = ReadString(prop, "MinorVersion") ?? "0";
            var patch = ReadString(prop, "PatchVersion") ?? "0";
            var build = ReadString(prop, "Build");

            var baseVersion = $"{major}.{minor}.{patch}";
            return string.IsNullOrWhiteSpace(build) ? baseVersion : $"{baseVersion}-{build}";
        }

        return null;
    }

    private static ModContentPackFor? ReadContentPackFor(JsonElement root)
    {
        if (!TryGetPropertyIgnoreCase(root, "ContentPackFor", out var prop) ||
            prop.ValueKind != JsonValueKind.Object)
            return null;

        var uniqueId = ReadString(prop, "UniqueID");
        if (string.IsNullOrWhiteSpace(uniqueId))
            return null;

        return new ModContentPackFor
        {
            UniqueID = uniqueId.Trim(),
            MinimumVersion = ReadVersion(prop, "MinimumVersion")
        };
    }

    private static List<ModDependency> ReadDependencies(JsonElement root)
    {
        var result = new List<ModDependency>();
        if (!TryGetPropertyIgnoreCase(root, "Dependencies", out var prop) ||
            prop.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
                continue;

            var uniqueId = ReadString(item, "UniqueID");
            if (string.IsNullOrWhiteSpace(uniqueId))
                continue;

            var isRequired = true;
            if (TryGetPropertyIgnoreCase(item, "IsRequired", out var reqProp))
            {
                if (reqProp.ValueKind == JsonValueKind.False)
                    isRequired = false;
                else if (reqProp.ValueKind == JsonValueKind.True)
                    isRequired = true;
                else if (reqProp.ValueKind == JsonValueKind.String &&
                         bool.TryParse(reqProp.GetString(), out var parsed))
                    isRequired = parsed;
            }

            result.Add(new ModDependency
            {
                UniqueID = uniqueId.Trim(),
                MinimumVersion = ReadVersion(item, "MinimumVersion"),
                IsRequired = isRequired
            });
        }

        return result;
    }

    private static List<string> ReadStringList(JsonElement root, string propertyName)
    {
        var list = new List<string>();
        if (!TryGetPropertyIgnoreCase(root, propertyName, out var prop) ||
            prop.ValueKind != JsonValueKind.Array)
            return list;

        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                var value = item.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                    list.Add(value.Trim());
            }
        }

        return list;
    }
}
