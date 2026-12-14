using System.Net;
using System.Text;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class NexusModsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public NexusModsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SVMM_NexusTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public void EnvConfigLoader_ReadsQuotedAndPlainValuesAndIgnoresComments()
    {
        var envPath = Path.Combine(_tempDir, ".env");
        File.WriteAllText(envPath, """
            # Comment line
            TEST_KEY_PLAIN=abc123
            TEST_KEY_QUOTED="hello=world"
            """);

        var loader = new EnvConfigLoader(envPath);

        Assert.Equal("abc123", loader.GetValue("TEST_KEY_PLAIN"));
        Assert.Equal("hello=world", loader.GetValue("TEST_KEY_QUOTED"));
        Assert.Equal("fallback", loader.GetValue("MISSING_KEY", "fallback"));
    }

    [Fact]
    public async Task SearchModsAsync_CallsBackendApiWithoutClientKeyAndParsesResult()
    {
        Uri? capturedUri = null;
        bool hadApiKeyHeader = false;

        var handler = new StubHttpMessageHandler((req, _) =>
        {
            capturedUri = req.RequestUri;
            hadApiKeyHeader = req.Headers.Contains("apikey");

            const string responseJson = """
                {
                  "totalCount": 36351,
                  "page": 1,
                  "pageSize": 20,
                  "items": [
                    {
                      "modId": 3753,
                      "name": "Stardew Valley Expanded",
                      "version": "1.15.11",
                      "author": "FlashShifter",
                      "summary": "Adds new locations & NPCs",
                      "pictureUrl": "/api/v1/images?url=https%3A%2F%2Fstaticdelivery.nexusmods.com%2Ffull.png",
                      "thumbnailUrl": "/api/v1/images?url=https%3A%2F%2Fstaticdelivery.nexusmods.com%2Fthumb.png",
                      "downloads": 22636276,
                      "endorsements": 123456,
                      "createdAt": "2019-04-06T00:00:00Z",
                      "updatedAt": "2026-06-30T23:19:24Z"
                    }
                  ]
                }
                """;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var service = new NexusModsService(client, explicitApiBaseUrl: "https://api.thuc.app");

        var result = await service.SearchModsAsync(
            new NexusSearchOptions { SearchText = "Expanded", SortBy = NexusModSort.MostDownloaded, Page = 1, PageSize = 20 });

        Assert.False(hadApiKeyHeader);
        Assert.NotNull(capturedUri);
        Assert.Equal("https://api.thuc.app/api/v1/mods?sort=most_downloaded&page=1&pageSize=20&search=Expanded", capturedUri.ToString());
        Assert.Equal(36351, result.TotalCount);
        var mod = Assert.Single(result.Items);
        Assert.Equal(3753, mod.ModId);
        Assert.Equal("Stardew Valley Expanded", mod.Name);
        Assert.StartsWith("/api/v1/images?url=", mod.ThumbnailUrl);
    }

    [Fact]
    public async Task CheckModUpdatesAsync_PostsInstalledModsAndParsesUpdates()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            const string json = """
                {
                  "checkedAt": "2026-12-15T00:00:00Z",
                  "totalChecked": 1,
                  "updatesAvailable": 1,
                  "updates": [
                    {
                      "id": "Pathoschild.ContentPatcher",
                      "installedVersion": "2.0.0",
                      "latestVersion": "2.9.1",
                      "hasUpdate": true,
                      "updateUrl": "https://www.nexusmods.com/stardewvalley/mods/1915"
                    }
                  ]
                }
                """;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var service = new NexusModsService(client, explicitApiBaseUrl: "https://api.thuc.app");

        var mods = new List<ModEntry>
        {
            new()
            {
                Manifest = new ModManifest
                {
                    UniqueID = "Pathoschild.ContentPatcher",
                    Version = "2.0.0",
                    UpdateKeys = new List<string> { "Nexus:1915" }
                }
            }
        };

        var res = await service.CheckModUpdatesAsync(mods);

        Assert.Equal(1, res.UpdatesAvailable);
        Assert.Single(res.Updates);
        Assert.True(res.Updates[0].HasUpdate);
        Assert.Equal("2.9.1", res.Updates[0].LatestVersion);
    }

    [Fact]
    public async Task DownloadThumbnailAsync_ResolvesRelativeProxyPathAgainstApiBaseUrl()
    {
        Uri? capturedUri = null;
        var handler = new StubHttpMessageHandler((req, _) =>
        {
            capturedUri = req.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[] { 1, 2, 3, 4 })
            });
        });

        using var client = new HttpClient(handler);
        var service = new NexusModsService(client, explicitApiBaseUrl: "http://localhost:9080");

        var bytes = await service.DownloadThumbnailAsync("/api/v1/images?url=https%3A%2F%2Fstaticdelivery.nexusmods.com%2Fa.png");

        Assert.NotNull(bytes);
        Assert.Equal(4, bytes.Length);
        Assert.Equal("http://localhost:9080/api/v1/images?url=https%3A%2F%2Fstaticdelivery.nexusmods.com%2Fa.png", capturedUri?.ToString());
    }

    [Fact]
    public void ApiRequestSigner_GeneratesValidHmacHeaders()
    {
        var signer = new ApiRequestSigner("unit-test-secret-key");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.thuc.app/api/v1/mods/check-updates");
        var bodyBytes = Encoding.UTF8.GetBytes("{\"mods\":[]}");

        signer.SignRequest(req, bodyBytes);

        Assert.True(req.Headers.TryGetValues("X-Client-Ts", out var tsVals));
        Assert.True(req.Headers.TryGetValues("X-Client-Nonce", out var nonceVals));
        Assert.True(req.Headers.TryGetValues("X-Client-Sig", out var sigVals));

        var sig = Assert.Single(sigVals);
        Assert.Equal(64, sig.Length);
        Assert.Matches("^[a-f0-9]{64}$", sig);
        Assert.NotEmpty(Assert.Single(tsVals));
        Assert.Equal(32, Assert.Single(nonceVals).Length);
    }

    [Fact]
    public void ExtractInstalledNexusIds_ParsesUpdateKeys()
    {
        var mods = new List<ModEntry>
        {
            new() { Manifest = new ModManifest { UpdateKeys = new List<string> { "Nexus:3753", "GitHub:Author/Repo" } } },
            new() { Manifest = new ModManifest { UpdateKeys = new List<string> { "nexus:1915@optional" } } }
        };

        var ids = NexusModsService.ExtractInstalledNexusIds(mods);

        Assert.Contains(3753, ids);
        Assert.Contains(1915, ids);
        Assert.Equal(2, ids.Count);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _responder(request, cancellationToken);
        }
    }
}
