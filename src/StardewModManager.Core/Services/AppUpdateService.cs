using System.Net.Security;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed class AppUpdateService
{
    private const string DefaultRepository = "acmavirus/Stardew-Valley-Mod-Manager";
    private const long MaxInstallerSizeBytes = 250L * 1024 * 1024; // 250 MB

    private static readonly HashSet<string> AllowedDownloadHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com",
        "api.thuc.app"
    };

    private readonly HttpClient _httpClient;
    private readonly NexusModsService? _backendApiService;
    private readonly string _repository;

    public string ReleasePageBaseUrl => $"https://github.com/{_repository}/releases";

    public AppUpdateService(
        HttpClient? httpClient = null,
        NexusModsService? backendApiService = null,
        string repository = DefaultRepository)
    {
        _httpClient = httpClient ?? CreateDefaultHttpClient();
        _backendApiService = backendApiService;
        _repository = repository;
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrent = NormalizeVersion(currentVersion);

        // 1. Ưu tiên đọc latest.json trực tiếp từ GitHub Releases (luôn khớp với mọi bản phát hành tự động)
        var fromManifest = await TryCheckFromLatestManifestAsync(normalizedCurrent, cancellationToken);
        if (fromManifest is not null)
        {
            // Bổ sung release notes từ GitHub Releases API nếu có bản mới
            if (fromManifest.IsUpdateAvailable && string.IsNullOrWhiteSpace(fromManifest.ReleaseNotes))
            {
                var notes = await TryFetchGitHubReleaseNotesAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(notes))
                    fromManifest.ReleaseNotes = notes;
            }
            return fromManifest;
        }

        // 2. Dự phòng đọc GitHub Releases API (hữu ích nếu release cũ chưa có latest.json)
        var fromGitHubApi = await TryCheckFromGitHubReleasesApiAsync(normalizedCurrent, cancellationToken);
        if (fromGitHubApi is not null)
            return fromGitHubApi;

        // 3. Dự phòng cuối cùng: đọc từ máy chủ API api.thuc.app/api/v1/app/version
        if (_backendApiService is not null)
        {
            var backendInfo = await _backendApiService.GetAppVersionAsync(cancellationToken);
            if (backendInfo is not null && !string.IsNullOrWhiteSpace(backendInfo.LatestVersion))
            {
                var latest = NormalizeVersion(backendInfo.LatestVersion);
                return new AppUpdateCheckResult
                {
                    CurrentVersion = normalizedCurrent,
                    LatestVersion = latest,
                    IsUpdateAvailable = CompareVersions(latest, normalizedCurrent) > 0,
                    ReleasePageUrl = !string.IsNullOrWhiteSpace(backendInfo.DownloadUrl)
                        ? backendInfo.DownloadUrl
                        : ReleasePageBaseUrl,
                    ReleaseNotes = backendInfo.ReleaseNotes
                };
            }
        }

        return new AppUpdateCheckResult
        {
            CurrentVersion = normalizedCurrent,
            LatestVersion = normalizedCurrent,
            IsUpdateAvailable = false,
            ReleasePageUrl = ReleasePageBaseUrl,
            ErrorMessage = "Không thể kiểm tra phiên bản mới lúc này. Vui lòng kiểm tra kết nối mạng."
        };
    }

    public async Task<string> DownloadAndVerifyAssetAsync(
        AppUpdateAsset asset,
        IProgress<AppUpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (asset is null || string.IsNullOrWhiteSpace(asset.DownloadUrl))
            throw new ArgumentException("Không có đường dẫn tải bản cập nhật hợp lệ.", nameof(asset));

        ValidateDownloadUrl(asset.DownloadUrl);

        var updatesDir = Path.Combine(Path.GetTempPath(), "StardewModManager_Updates");
        Directory.CreateDirectory(updatesDir);

        var safeFileName = SanitizeFileName(asset.FileName);
        var destinationPath = Path.Combine(updatesDir, safeFileName);
        var tempPartPath = destinationPath + ".part";

        try
        {
            progress?.Report(new AppUpdateDownloadProgress(0, asset.SizeBytes > 0 ? asset.SizeBytes : null, 0, "Đang kết nối máy chủ tải về..."));

            using var response = await _httpClient.GetAsync(
                asset.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            // Xác minh URL cuối cùng sau redirect vẫn thuộc host tin cậy
            if (response.RequestMessage?.RequestUri is { } finalUri)
                ValidateDownloadUrl(finalUri.ToString());

            var totalBytes = response.Content.Headers.ContentLength ?? (asset.SizeBytes > 0 ? asset.SizeBytes : null);
            if (totalBytes is > MaxInstallerSizeBytes)
                throw new InvalidOperationException("Kích thước tệp cập nhật vượt quá giới hạn an toàn.");

            await using (var networkStream = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var fileStream = new FileStream(tempPartPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                var lastReportTick = Environment.TickCount64;

                while ((read = await networkStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    received += read;
                    if (received > MaxInstallerSizeBytes)
                        throw new InvalidOperationException("Kích thước tệp tải về vượt quá giới hạn an toàn.");

                    await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);

                    var now = Environment.TickCount64;
                    if (now - lastReportTick >= 120 || (totalBytes.HasValue && received >= totalBytes.Value))
                    {
                        lastReportTick = now;
                        var pct = totalBytes is > 0 ? Math.Min(100.0, received * 100.0 / totalBytes.Value) : 0;
                        var sizeText = totalBytes is > 0
                            ? $"{FormatMegabytes(received)} / {FormatMegabytes(totalBytes.Value)}"
                            : FormatMegabytes(received);
                        progress?.Report(new AppUpdateDownloadProgress(
                            received,
                            totalBytes,
                            pct,
                            $"Đang tải bản cập nhật... {pct:0}% ({sizeText})"));
                    }
                }
            }

            // Kiểm tra mã băm SHA-256 nếu bản phát hành cung cấp
            if (!string.IsNullOrWhiteSpace(asset.Sha256))
            {
                progress?.Report(new AppUpdateDownloadProgress(
                    asset.SizeBytes,
                    asset.SizeBytes > 0 ? asset.SizeBytes : null,
                    100,
                    "Đang xác thực toàn vẹn SHA-256..."));

                var actualHash = await ComputeFileSha256Async(tempPartPath, cancellationToken);
                var expectedHash = asset.Sha256.Trim().ToLowerInvariant();
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(tempPartPath);
                    throw new InvalidOperationException("Mã kiểm tra SHA-256 không khớp! Tệp tải về có thể bị lỗi hoặc bị can thiệp nên đã bị hủy.");
                }
            }

            if (File.Exists(destinationPath))
                File.Delete(destinationPath);

            File.Move(tempPartPath, destinationPath);
            progress?.Report(new AppUpdateDownloadProgress(
                asset.SizeBytes,
                asset.SizeBytes > 0 ? asset.SizeBytes : null,
                100,
                "Tải về và xác thực thành công!"));

            return destinationPath;
        }
        catch
        {
            TryDeleteFile(tempPartPath);
            throw;
        }
    }

    public static AppUpdateAsset? SelectBestAssetForCurrentPlatform(
        IEnumerable<AppUpdateAsset> assets,
        OSPlatform? overrideOs = null,
        Architecture? overrideArch = null)
    {
        var list = assets.Where(a => !string.IsNullOrWhiteSpace(a.FileName) && !string.IsNullOrWhiteSpace(a.DownloadUrl)).ToList();
        if (list.Count == 0)
            return null;

        var isWin = overrideOs.HasValue ? overrideOs.Value == OSPlatform.Windows : OperatingSystem.IsWindows();
        var isMac = overrideOs.HasValue ? overrideOs.Value == OSPlatform.OSX : OperatingSystem.IsMacOS();
        var isLinux = overrideOs.HasValue ? overrideOs.Value == OSPlatform.Linux : OperatingSystem.IsLinux();
        var arch = overrideArch ?? RuntimeInformation.OSArchitecture;
        var isArm64 = arch == Architecture.Arm64;

        AppUpdateAsset? FindByPattern(params string[] suffixes)
        {
            foreach (var suffix in suffixes)
            {
                var found = list.FirstOrDefault(a =>
                    a.FileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
                if (found is not null)
                    return found;
            }
            return null;
        }

        if (isWin)
        {
            return isArm64
                ? FindByPattern("win-arm64-setup.exe", "win-x64-setup.exe", "win-x64.msi", "win-x64-portable.zip")
                : FindByPattern("win-x64-setup.exe", "win-x64.msi", "win-x64-portable.zip");
        }

        if (isMac)
        {
            return isArm64
                ? FindByPattern("macos-arm64.dmg", "macos-x64.dmg")
                : FindByPattern("macos-x64.dmg", "macos-arm64.dmg");
        }

        if (isLinux)
        {
            return isArm64
                ? FindByPattern("linux-arm64.deb", "linux-x64.AppImage", "linux-x64.tar.gz")
                : FindByPattern("linux-x64.AppImage", "linux-x64.deb", "linux-x64.tar.gz");
        }

        return list.FirstOrDefault();
    }

    public static int CompareVersions(string? a, string? b)
    {
        static (int[] Nums, string Prerelease) Parse(string? v)
        {
            var cleaned = NormalizeVersion(v);
            var parts = cleaned.Split('-', 2);
            var nums = parts[0]
                .Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out var n) ? n : 0)
                .ToArray();
            var pre = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;
            return (nums, pre);
        }

        var va = Parse(a);
        var vb = Parse(b);
        var maxLen = Math.Max(va.Nums.Length, vb.Nums.Length);

        for (int i = 0; i < maxLen; i++)
        {
            var na = i < va.Nums.Length ? va.Nums[i] : 0;
            var nb = i < vb.Nums.Length ? vb.Nums[i] : 0;
            if (na != nb) return na > nb ? 1 : -1;
        }

        if (va.Prerelease == vb.Prerelease) return 0;
        if (string.IsNullOrEmpty(va.Prerelease)) return 1;
        if (string.IsNullOrEmpty(vb.Prerelease)) return -1;
        return string.Compare(va.Prerelease, vb.Prerelease, StringComparison.OrdinalIgnoreCase);
    }

    public static string NormalizeVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
            return "0.0.0";

        var cleaned = version.Trim().TrimStart('v', 'V');
        var plusIdx = cleaned.IndexOf('+');
        if (plusIdx > 0)
            cleaned = cleaned[..plusIdx];

        // Bỏ phần .0 thứ 4 của AssemblyVersion nếu là dạng 1.2.0.0
        var dotParts = cleaned.Split('.');
        if (dotParts.Length == 4 && dotParts[3] == "0")
            cleaned = string.Join('.', dotParts[..3]);

        return cleaned;
    }

    public static string FormatMegabytes(long bytes)
    {
        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
    }

    private async Task<AppUpdateCheckResult?> TryCheckFromLatestManifestAsync(string currentVersion, CancellationToken ct)
    {
        var manifestUrl = $"https://github.com/{_repository}/releases/latest/download/latest.json";
        try
        {
            using var response = await _httpClient.GetAsync(manifestUrl, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var latestRaw = root.TryGetProperty("version", out var vProp) ? vProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(latestRaw))
                return null;

            var latest = NormalizeVersion(latestRaw);
            var tag = root.TryGetProperty("tag", out var tProp) ? tProp.GetString() : $"v{latest}";
            DateTimeOffset? publishedAt = root.TryGetProperty("publishedAt", out var pProp) &&
                                          DateTimeOffset.TryParse(pProp.GetString(), out var parsedDate)
                ? parsedDate
                : null;

            var assets = new List<AppUpdateAsset>();
            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in assetsProp.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object)
                        continue;

                    var url = prop.Value.TryGetProperty("url", out var uProp) ? uProp.GetString() : null;
                    var size = prop.Value.TryGetProperty("sizeBytes", out var sProp) && sProp.TryGetInt64(out var sVal) ? sVal : 0;
                    var sha = prop.Value.TryGetProperty("sha256", out var hProp) ? hProp.GetString() : null;

                    if (!string.IsNullOrWhiteSpace(url))
                    {
                        assets.Add(new AppUpdateAsset
                        {
                            FileName = prop.Name,
                            DownloadUrl = url,
                            SizeBytes = size,
                            Sha256 = sha
                        });
                    }
                }
            }

            return new AppUpdateCheckResult
            {
                CurrentVersion = currentVersion,
                LatestVersion = latest,
                IsUpdateAvailable = CompareVersions(latest, currentVersion) > 0,
                PublishedAt = publishedAt,
                ReleasePageUrl = $"https://github.com/{_repository}/releases/tag/{tag}",
                RecommendedAsset = SelectBestAssetForCurrentPlatform(assets)
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<AppUpdateCheckResult?> TryCheckFromGitHubReleasesApiAsync(string currentVersion, CancellationToken ct)
    {
        var apiUrl = $"https://api.github.com/repos/{_repository}/releases/latest";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, apiUrl);
            req.Headers.Add("Accept", "application/vnd.github+json");
            using var response = await _httpClient.SendAsync(req, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tagName = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            if (string.IsNullOrWhiteSpace(tagName))
                return null;

            var latest = NormalizeVersion(tagName);
            var htmlUrl = root.TryGetProperty("html_url", out var hProp) ? hProp.GetString() : ReleasePageBaseUrl;
            var body = root.TryGetProperty("body", out var bProp) ? bProp.GetString() : string.Empty;
            DateTimeOffset? publishedAt = root.TryGetProperty("published_at", out var pProp) &&
                                          DateTimeOffset.TryParse(pProp.GetString(), out var dt)
                ? dt
                : null;

            var assets = new List<AppUpdateAsset>();
            if (root.TryGetProperty("assets", out var assetsProp) && assetsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var a in assetsProp.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var nProp) ? nProp.GetString() : null;
                    var dlUrl = a.TryGetProperty("browser_download_url", out var uProp) ? uProp.GetString() : null;
                    var size = a.TryGetProperty("size", out var sProp) && sProp.TryGetInt64(out var sv) ? sv : 0;

                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(dlUrl))
                    {
                        assets.Add(new AppUpdateAsset
                        {
                            FileName = name,
                            DownloadUrl = dlUrl,
                            SizeBytes = size
                        });
                    }
                }
            }

            return new AppUpdateCheckResult
            {
                CurrentVersion = currentVersion,
                LatestVersion = latest,
                IsUpdateAvailable = CompareVersions(latest, currentVersion) > 0,
                PublishedAt = publishedAt,
                ReleasePageUrl = htmlUrl ?? ReleasePageBaseUrl,
                ReleaseNotes = body ?? string.Empty,
                RecommendedAsset = SelectBestAssetForCurrentPlatform(assets)
            };
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> TryFetchGitHubReleaseNotesAsync(CancellationToken ct)
    {
        var apiUrl = $"https://api.github.com/repos/{_repository}/releases/latest";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, apiUrl);
            req.Headers.Add("Accept", "application/vnd.github+json");
            using var response = await _httpClient.SendAsync(req, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("body", out var bProp) ? bProp.GetString() : null;
        }
        catch
        {
            return null;
        }
    }

    private static void ValidateDownloadUrl(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
            !AllowedDownloadHosts.Contains(uri.Host))
        {
            throw new InvalidOperationException("Đường dẫn tải bản cập nhật không nằm trong danh sách máy chủ tin cậy.");
        }
    }

    private static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken ct)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hashBytes = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static string SanitizeFileName(string name)
    {
        var baseName = Path.GetFileName(name);
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(baseName.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "StardewModManager_Update.bin" : cleaned;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Bỏ qua lỗi xóa file tạm
        }
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            SslOptions = new SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }
        };

        var client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromMinutes(5)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("StardewValleyModManager/1.2");
        return client;
    }
}
