using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewModManager.Core.Models;

namespace StardewModManager.Core.Services;

public sealed partial class NexusModsService
{
    private static readonly string DefaultApiBaseUrl = "https://api.thuc.app";
    private const int MaxImageBytes = 5 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [GeneratedRegex(@"^Nexus\s*:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex NexusUpdateKeyRegex();

    private readonly HttpClient _httpClient;
    private readonly Uri _apiBaseUri;
    private readonly ApiRequestSigner _signer;

    public string ApiBaseUrl => _apiBaseUri.ToString().TrimEnd('/');

    public NexusModsService(
        HttpClient? httpClient = null,
        EnvConfigLoader? envConfig = null,
        string? explicitApiBaseUrl = null,
        ApiRequestSigner? requestSigner = null)
    {
        _httpClient = httpClient ?? CreateDefaultHttpClient();
        _signer = requestSigner ?? new ApiRequestSigner();

        string rawBase;
        if (!string.IsNullOrWhiteSpace(explicitApiBaseUrl))
        {
            rawBase = explicitApiBaseUrl;
        }
        else
        {
#if DEBUG
            var config = envConfig ?? new EnvConfigLoader();
            rawBase = config.GetValue("API_BASE_URL", DefaultApiBaseUrl)!;
#else
            // Bản Release khóa cứng HTTPS về api.thuc.app để tránh bị chèn .env chuyển hướng sang máy chủ giả mạo
            rawBase = DefaultApiBaseUrl;
#endif
        }

        rawBase = rawBase.Trim().TrimEnd('/') + "/";
        _apiBaseUri = new Uri(rawBase, UriKind.Absolute);

#if !DEBUG
        if (string.IsNullOrWhiteSpace(explicitApiBaseUrl) &&
            !string.Equals(_apiBaseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Bản phát hành yêu cầu kết nối HTTPS an toàn.");
        }
#endif
    }

    public async Task<NexusSearchResult> SearchModsAsync(
        NexusSearchOptions options,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, options.Page);
        var pageSize = Math.Clamp(options.PageSize, 1, 50);
        var sort = options.SortBy switch
        {
            NexusModSort.LatestUpdated => "latest_updated",
            NexusModSort.MostDownloaded => "most_downloaded",
            NexusModSort.MostEndorsed => "most_endorsed",
            _ => "latest_added"
        };

        var queryBuilder = new StringBuilder($"api/v1/mods?sort={sort}&page={page}&pageSize={pageSize}");
        var search = options.SearchText?.Trim();
        if (!string.IsNullOrEmpty(search))
            queryBuilder.Append("&search=").Append(Uri.EscapeDataString(search));

        var requestUri = new Uri(_apiBaseUri, queryBuilder.ToString());
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        _signer.SignRequest(request);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = TryReadApiError(body)
                ?? (response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Bạn gửi yêu cầu quá nhanh. Vui lòng thử lại sau ít phút."
                    : $"Không thể tải dữ liệu từ máy chủ (HTTP {(int)response.StatusCode}).");
            throw new HttpRequestException(errMsg);
        }

        var result = JsonSerializer.Deserialize<NexusSearchResult>(body, JsonOptions);
        return result ?? new NexusSearchResult { Page = page, PageSize = pageSize };
    }

    public async Task<ModUpdateCheckResult> CheckModUpdatesAsync(
        IEnumerable<ModEntry> installedMods,
        CancellationToken cancellationToken = default)
    {
        var payloadMods = installedMods
            .Where(m => !string.IsNullOrWhiteSpace(m.UniqueId) && !m.HasManifestError)
            .Select(m => new ModUpdateRequestItem
            {
                id = m.UniqueId,
                installedVersion = m.DisplayVersion == "—" ? string.Empty : m.DisplayVersion,
                updateKeys = m.Manifest?.UpdateKeys ?? new List<string>()
            })
            .Take(300)
            .ToList();

        if (payloadMods.Count == 0)
        {
            return new ModUpdateCheckResult
            {
                CheckedAt = DateTimeOffset.UtcNow,
                TotalChecked = 0,
                UpdatesAvailable = 0
            };
        }

        var requestUri = new Uri(_apiBaseUri, "api/v1/mods/check-updates");
        var jsonPayload = JsonSerializer.Serialize(new ModUpdateCheckRequest { mods = payloadMods });
        var bodyBytes = Encoding.UTF8.GetBytes(jsonPayload);

        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = new ByteArrayContent(bodyBytes)
        };
        request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json")
        {
            CharSet = "utf-8"
        };
        _signer.SignRequest(request, bodyBytes);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = TryReadApiError(body)
                ?? $"Không thể kiểm tra cập nhật mod (HTTP {(int)response.StatusCode}).";
            throw new HttpRequestException(errMsg);
        }

        return JsonSerializer.Deserialize<ModUpdateCheckResult>(body, JsonOptions)
            ?? new ModUpdateCheckResult { CheckedAt = DateTimeOffset.UtcNow };
    }

    public async Task<AppVersionInfo?> GetAppVersionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var requestUri = new Uri(_apiBaseUri, "api/v1/app/version");
            using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
            _signer.SignRequest(request);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonSerializer.Deserialize<AppVersionInfo>(body, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public async Task<byte[]?> DownloadThumbnailAsync(string? imageUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            return null;

        Uri uri;
        var isApiProxyRequest = false;
        if (imageUrl.StartsWith('/'))
        {
            uri = new Uri(_apiBaseUri, imageUrl);
            isApiProxyRequest = true;
        }
        else if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var parsed) &&
                 (string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(parsed.Host, _apiBaseUri.Host, StringComparison.OrdinalIgnoreCase)))
        {
            uri = parsed;
            isApiProxyRequest = string.Equals(parsed.Host, _apiBaseUri.Host, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            if (isApiProxyRequest)
                _signer.SignRequest(request);

            using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;

            if (response.Content.Headers.ContentLength is > MaxImageBytes)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            int totalRead = 0;
            int read;

            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                totalRead += read;
                if (totalRead > MaxImageBytes)
                    return null;
                ms.Write(buffer, 0, read);
            }

            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    public static HashSet<int> ExtractInstalledNexusIds(IEnumerable<ModEntry> installedMods)
    {
        var ids = new HashSet<int>();
        foreach (var mod in installedMods)
        {
            var keys = mod.Manifest?.UpdateKeys;
            if (keys is null)
                continue;

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                var match = NexusUpdateKeyRegex().Match(key.Trim());
                if (match.Success && int.TryParse(match.Groups[1].Value, out var modId) && modId > 0)
                    ids.Add(modId);
            }
        }

        return ids;
    }

    public static string FormatCompactNumber(long number)
    {
        if (number >= 1_000_000)
            return $"{number / 1_000_000.0:0.#}M";
        if (number >= 1_000)
            return $"{number / 1_000.0:0.#}K";
        return number.ToString("N0");
    }

    private static string? TryReadApiError(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("error", out var errProp) &&
                errProp.ValueKind == JsonValueKind.String)
                return errProp.GetString();
        }
        catch
        {
            // Bỏ qua nếu response không phải JSON
        }

        return null;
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
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("StardewValleyModManager/1.2");
        return client;
    }
}
