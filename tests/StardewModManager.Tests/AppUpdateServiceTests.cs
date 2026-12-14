using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.Tests;

public sealed class AppUpdateServiceTests
{
    [Fact]
    public void CompareVersions_HandlesSemVerAndPrereleaseCorrectly()
    {
        Assert.Equal(1, AppUpdateService.CompareVersions("1.3.0", "1.2.0"));
        Assert.Equal(0, AppUpdateService.CompareVersions("v1.2.0.0", "1.2.0"));
        Assert.Equal(1, AppUpdateService.CompareVersions("1.2.0", "1.2.0-beta.1"));
        Assert.Equal(-1, AppUpdateService.CompareVersions("1.1.9", "1.2.0"));
    }

    [Fact]
    public void SelectBestAssetForCurrentPlatform_MatchesEachOsAndArch()
    {
        var assets = new List<AppUpdateAsset>
        {
            new() { FileName = "StardewValleyModManager-v1.3.0-win-x64-setup.exe", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/win-x64-setup.exe" },
            new() { FileName = "StardewValleyModManager-v1.3.0-win-arm64-setup.exe", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/win-arm64-setup.exe" },
            new() { FileName = "StardewValleyModManager-v1.3.0-macos-arm64.dmg", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/macos-arm64.dmg" },
            new() { FileName = "StardewValleyModManager-v1.3.0-macos-x64.dmg", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/macos-x64.dmg" },
            new() { FileName = "StardewValleyModManager-v1.3.0-linux-x64.AppImage", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/linux-x64.AppImage" },
            new() { FileName = "StardewValleyModManager-v1.3.0-linux-arm64.deb", DownloadUrl = "https://github.com/a/b/releases/download/v1.3.0/linux-arm64.deb" }
        };

        Assert.EndsWith("win-x64-setup.exe", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.Windows, Architecture.X64)?.FileName);
        Assert.EndsWith("win-arm64-setup.exe", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.Windows, Architecture.Arm64)?.FileName);
        Assert.EndsWith("macos-arm64.dmg", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.OSX, Architecture.Arm64)?.FileName);
        Assert.EndsWith("macos-x64.dmg", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.OSX, Architecture.X64)?.FileName);
        Assert.EndsWith("linux-x64.AppImage", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.Linux, Architecture.X64)?.FileName);
        Assert.EndsWith("linux-arm64.deb", AppUpdateService.SelectBestAssetForCurrentPlatform(assets, OSPlatform.Linux, Architecture.Arm64)?.FileName);
    }

    [Fact]
    public async Task CheckForUpdateAsync_ParsesLatestJsonManifestAndDetectsUpdate()
    {
        var handler = new StubHandler((req, _) =>
        {
            if (req.RequestUri!.ToString().EndsWith("latest.json"))
            {
                const string manifestJson = """
                    {
                      "version": "1.3.0",
                      "tag": "v1.3.0",
                      "publishedAt": "2026-12-20T00:00:00Z",
                      "assets": {
                        "StardewValleyModManager-v1.3.0-win-x64-setup.exe": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-win-x64-setup.exe",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        },
                        "StardewValleyModManager-v1.3.0-win-arm64-setup.exe": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-win-arm64-setup.exe",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        },
                        "StardewValleyModManager-v1.3.0-macos-arm64.dmg": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-macos-arm64.dmg",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        },
                        "StardewValleyModManager-v1.3.0-macos-x64.dmg": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-macos-x64.dmg",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        },
                        "StardewValleyModManager-v1.3.0-linux-x64.AppImage": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-linux-x64.AppImage",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        },
                        "StardewValleyModManager-v1.3.0-linux-arm64.deb": {
                          "url": "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/StardewValleyModManager-v1.3.0-linux-arm64.deb",
                          "sizeBytes": 52428800,
                          "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
                        }
                      }
                    }
                    """;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifestJson, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"body":"- Tính năng mới"}""", Encoding.UTF8, "application/json")
            });
        });

        using var client = new HttpClient(handler);
        var service = new AppUpdateService(client);

        var result = await service.CheckForUpdateAsync("1.2.0");

        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("1.3.0", result.LatestVersion);
        Assert.Equal("- Tính năng mới", result.ReleaseNotes);
        Assert.NotNull(result.RecommendedAsset);
    }

    [Fact]
    public async Task DownloadAndVerifyAssetAsync_VerifiesSha256AndRejectsTamperedOrUntrusted()
    {
        var fakePayload = Encoding.UTF8.GetBytes("installer-binary-content-test");
        var validSha = Convert.ToHexString(SHA256.HashData(fakePayload)).ToLowerInvariant();

        var handler = new StubHandler((req, _) =>
        {
            var msg = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(fakePayload),
                RequestMessage = req
            };
            return Task.FromResult(msg);
        });

        using var client = new HttpClient(handler);
        var service = new AppUpdateService(client);

        // 1. Chặn domain không tin cậy
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DownloadAndVerifyAssetAsync(new AppUpdateAsset
            {
                FileName = "evil.exe",
                DownloadUrl = "https://evil.example.com/evil.exe"
            }));

        // 2. Chặn SHA-256 sai
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.DownloadAndVerifyAssetAsync(new AppUpdateAsset
            {
                FileName = "tampered-setup.exe",
                DownloadUrl = "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/tampered-setup.exe",
                Sha256 = "0000000000000000000000000000000000000000000000000000000000000000"
            }));

        // 3. Hợp lệ -> tải thành công & lưu tệp
        var downloadedPath = await service.DownloadAndVerifyAssetAsync(new AppUpdateAsset
        {
            FileName = "valid-test-setup.exe",
            DownloadUrl = "https://github.com/acmavirus/Stardew-Valley-Mod-Manager/releases/download/v1.3.0/valid-test-setup.exe",
            Sha256 = validSha
        });

        try
        {
            Assert.True(File.Exists(downloadedPath));
            Assert.Equal(fakePayload, File.ReadAllBytes(downloadedPath));
        }
        finally
        {
            if (File.Exists(downloadedPath))
                File.Delete(downloadedPath);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;
        public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) => _responder = responder;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _responder(request, cancellationToken);
    }
}
