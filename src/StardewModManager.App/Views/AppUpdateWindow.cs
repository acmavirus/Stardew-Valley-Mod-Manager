using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using StardewModManager.App.Services;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.App.Views;

public sealed class AppUpdateWindow : Window
{
    private readonly AppUpdateService _updateService;
    private readonly AppUpdateCheckResult _updateInfo;
    private readonly ProgressBar _progressBar;
    private readonly TextBlock _progressText;
    private readonly Button _btnInstallNow;
    private readonly Button _btnSkipVersion;
    private readonly Button _btnOpenRelease;
    private readonly Button _btnLater;
    private CancellationTokenSource? _downloadCts;
    private bool _isDownloading;

    public bool ShouldSkipThisVersion { get; private set; }
    public bool ShouldCloseMainApp { get; private set; }

    public AppUpdateWindow(AppUpdateService updateService, AppUpdateCheckResult updateInfo)
    {
        _updateService = updateService;
        _updateInfo = updateInfo;

        Title = $"Cập nhật phiên bản mới v{updateInfo.LatestVersion}";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        MinHeight = 320;
        MaxHeight = 620;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = SolidColorBrush.Parse("#4A2812");

        var titleText = new TextBlock
        {
            Text = $"Đã có phiên bản mới: v{updateInfo.LatestVersion}",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse("#341808"),
            Margin = new Thickness(0, 0, 0, 4)
        };

        var dateStr = updateInfo.PublishedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "Mới phát hành";
        var subText = new TextBlock
        {
            Text = $"Phiên bản hiện tại: v{updateInfo.CurrentVersion}   •   Phát hành: {dateStr}",
            FontSize = 12.5,
            Foreground = SolidColorBrush.Parse("#603818"),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(titleText);
        stack.Children.Add(subText);

        // Khung thông tin gói cài đặt tự động chọn cho hệ điều hành hiện tại
        if (updateInfo.RecommendedAsset is { } asset)
        {
            var sizeStr = asset.SizeBytes > 0 ? $" ({AppUpdateService.FormatMegabytes(asset.SizeBytes)})" : "";
            var verifyTag = !string.IsNullOrWhiteSpace(asset.Sha256) ? "  •  Có xác thực SHA-256" : "";

            var assetBox = new Border
            {
                Background = SolidColorBrush.Parse("#D7F0C7"),
                BorderBrush = SolidColorBrush.Parse("#3E7E36"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7),
                Child = new TextBlock
                {
                    Text = $"Gói phù hợp cho máy bạn: {asset.FileName}{sizeStr}{verifyTag}",
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = SolidColorBrush.Parse("#23561E"),
                    TextWrapping = TextWrapping.Wrap
                }
            };
            stack.Children.Add(assetBox);
        }

        // Ghi chú phát hành (Release notes)
        var notesHeader = new TextBlock
        {
            Text = "Có gì mới trong phiên bản này:",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse("#78421C"),
            Margin = new Thickness(0, 4, 0, 0)
        };
        stack.Children.Add(notesHeader);

        var notesText = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(updateInfo.ReleaseNotes)
                ? "Bản phát hành cải thiện hiệu năng, giao diện và độ ổn định của Stardew Valley Mod Manager."
                : updateInfo.ReleaseNotes.Trim(),
            FontSize = 12.5,
            Foreground = SolidColorBrush.Parse("#341808"),
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 19
        };

        var notesBox = new Border
        {
            Background = SolidColorBrush.Parse("#FDF1CE"),
            BorderBrush = SolidColorBrush.Parse("#C49354"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8),
            MaxHeight = 200,
            Child = new ScrollViewer { Content = notesText }
        };
        stack.Children.Add(notesBox);

        // Thanh tiến trình tải về
        _progressBar = new ProgressBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Height = 10,
            IsVisible = false,
            Foreground = SolidColorBrush.Parse("#589C48"),
            Background = SolidColorBrush.Parse("#ECD198")
        };

        _progressText = new TextBlock
        {
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = SolidColorBrush.Parse("#603818"),
            IsVisible = false,
            TextWrapping = TextWrapping.Wrap
        };

        stack.Children.Add(_progressBar);
        stack.Children.Add(_progressText);

        // Nút thao tác
        var footer = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Margin = new Thickness(0, 8, 0, 0)
        };

        _btnSkipVersion = new Button { Content = "Bỏ qua bản này" };
        _btnSkipVersion.Classes.Add("stardew");
        _btnSkipVersion.Classes.Add("parchment");
        _btnSkipVersion.Click += (_, _) =>
        {
            ShouldSkipThisVersion = true;
            Close();
        };
        Grid.SetColumn(_btnSkipVersion, 0);

        var rightButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };

        _btnOpenRelease = new Button { Content = "Mở trang Release" };
        _btnOpenRelease.Classes.Add("stardew");
        _btnOpenRelease.Classes.Add("parchment");
        _btnOpenRelease.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_updateInfo.ReleasePageUrl))
                PlatformShellService.OpenUrl(_updateInfo.ReleasePageUrl);
        };

        _btnLater = new Button { Content = "Để sau" };
        _btnLater.Classes.Add("stardew");
        _btnLater.Classes.Add("wood");
        _btnLater.Click += (_, _) =>
        {
            if (_isDownloading)
                _downloadCts?.Cancel();
            else
                Close();
        };

        _btnInstallNow = new Button
        {
            Content = updateInfo.RecommendedAsset is not null ? "Tải & Cài đặt ngay" : "Mở trang tải về"
        };
        _btnInstallNow.Classes.Add("stardew");
        _btnInstallNow.Classes.Add("leaf");
        _btnInstallNow.Click += async (_, _) => await StartDownloadAndInstallAsync();

        rightButtons.Children.Add(_btnOpenRelease);
        rightButtons.Children.Add(_btnLater);
        rightButtons.Children.Add(_btnInstallNow);
        Grid.SetColumn(rightButtons, 2);

        footer.Children.Add(_btnSkipVersion);
        footer.Children.Add(rightButtons);
        stack.Children.Add(footer);

        var inner = new Border { Child = stack };
        inner.Classes.Add("parchment-inner");

        var outer = new Border { Margin = new Thickness(10), Child = inner };
        outer.Classes.Add("parchment-outer");

        Content = outer;
        Closed += (_, _) =>
        {
            _downloadCts?.Cancel();
            _downloadCts?.Dispose();
        };
    }

    private async Task StartDownloadAndInstallAsync()
    {
        if (_updateInfo.RecommendedAsset is null)
        {
            if (!string.IsNullOrWhiteSpace(_updateInfo.ReleasePageUrl))
                PlatformShellService.OpenUrl(_updateInfo.ReleasePageUrl);
            Close();
            return;
        }

        _isDownloading = true;
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();

        _btnInstallNow.IsEnabled = false;
        _btnSkipVersion.IsEnabled = false;
        _btnOpenRelease.IsEnabled = false;
        _btnLater.Content = "Hủy tải";
        _progressBar.IsVisible = true;
        _progressBar.Value = 0;
        _progressText.IsVisible = true;
        _progressText.Foreground = SolidColorBrush.Parse("#603818");
        _progressText.Text = "Đang chuẩn bị tải bản cập nhật...";

        try
        {
            var progress = new Progress<AppUpdateDownloadProgress>(p =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _progressBar.IsIndeterminate = !p.TotalBytes.HasValue && p.Percentage <= 0;
                    _progressBar.Value = p.Percentage;
                    _progressText.Text = p.StageMessage;
                });
            });

            var downloadedPath = await _updateService.DownloadAndVerifyAssetAsync(
                _updateInfo.RecommendedAsset,
                progress,
                _downloadCts.Token);

            _progressText.Foreground = SolidColorBrush.Parse("#23561E");
            _progressText.Text = "Đang mở trình cài đặt phiên bản mới...";

            ShouldCloseMainApp = PlatformShellService.LaunchDownloadedInstaller(downloadedPath);
            if (!ShouldCloseMainApp)
            {
                await StardewMessageDialog.ShowInfoAsync(
                    this,
                    "Đã tải xong bản cập nhật",
                    $"Tệp cài đặt đã được lưu và mở tại:\n{downloadedPath}\n\nHãy làm theo hướng dẫn trên màn hình để hoàn tất nâng cấp.");
            }

            Close();
        }
        catch (OperationCanceledException)
        {
            _progressBar.IsVisible = false;
            _progressText.Foreground = SolidColorBrush.Parse("#874805");
            _progressText.Text = "Đã hủy tải bản cập nhật.";
        }
        catch (Exception ex)
        {
            _progressBar.IsVisible = false;
            _progressText.Foreground = SolidColorBrush.Parse("#7C1E14");
            _progressText.Text = $"Không thể cập nhật tự động: {ex.Message}";
        }
        finally
        {
            _isDownloading = false;
            _btnInstallNow.IsEnabled = true;
            _btnSkipVersion.IsEnabled = true;
            _btnOpenRelease.IsEnabled = true;
            _btnLater.Content = "Để sau";
        }
    }
}
