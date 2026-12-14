using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using StardewModManager.App.Services;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.App.Views;

public partial class MainWindow : Window
{
    private const string CurrentAppVersion = "1.2.0";
    private const int DiscoverPageSize = 20;

    private readonly SettingsService _settingsService = new();
    private readonly ModsPathDetector _pathDetector = new();
    private readonly WindowsGameRegistryReader _registryReader = new();
    private readonly ModScannerService _scannerService = new();
    private readonly ModManagementService _managementService = new();
    private readonly ModZipInstallerService _zipInstallerService = new();
    private readonly EnvConfigLoader _envConfig;
    private readonly NexusModsService _nexusService;
    private readonly AppUpdateService _appUpdateService;
    private readonly GameLauncherService _gameLauncher = new();
    private readonly string _currentAppVersion;

    private AppSettings _settings = new();
    private AppUpdateCheckResult? _latestAppUpdate;
    private bool _isCheckingAppUpdate;
    private List<ModEntry> _allMods = new();
    private List<ModEntry> _filteredMods = new();
    private HashSet<int> _installedNexusIds = new();
    private ModStatusFilter _activeFilter = ModStatusFilter.All;
    private bool _isLoadingLocal;
    private bool _isAutoDetecting;
    private bool _isDiscoverTabActive;
    private string? _lastScanError;
    private Action? _installedStateAction;

    // Discover tab state
    private NexusModSort _discoverSort = NexusModSort.LatestAdded;
    private int _discoverPage = 1;
    private int _discoverTotalPages = 1;
    private int _discoverTotalCount;
    private bool _discoverLoading;
    private bool _discoverLoadedOnce;
    private string? _discoverError;
    private Action? _discoverStateAction;
    private CancellationTokenSource? _discoverLoadCts;
    private CancellationTokenSource? _thumbLoadCts;
    private CancellationTokenSource? _previewLoadCts;
    private readonly Dictionary<int, Bitmap> _thumbCache = new();
    private readonly Dictionary<int, Bitmap> _previewCache = new();
    private readonly Dictionary<int, Image> _activeThumbControls = new();

    public MainWindow()
    {
        InitializeComponent();

        _envConfig = new EnvConfigLoader();
        _nexusService = new NexusModsService(envConfig: _envConfig);
        _appUpdateService = new AppUpdateService(backendApiService: _nexusService);
        _currentAppVersion = ResolveCurrentAppVersion();
        BtnCheckAppUpdate.Content = $"v{_currentAppVersion} • Cập nhật app";

        WireEvents();
        Opened += async (_, _) => await LoadInitialStateAsync();
        Closed += (_, _) => CleanupResources();
    }

    private void WireEvents()
    {
        // Header buttons
        BtnPlayGame.Click += async (_, _) => await LaunchGameAsync();
        BtnAutoDetect.Click += async (_, _) => await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true);
        BtnBrowseMods.Click += async (_, _) => await ChooseModsFolderAsync();
        BtnOpenMods.Click += async (_, _) => await OpenModsFolderAsync();
        BtnRefresh.Click += async (_, _) => await RefreshModsAsync();

        // App update buttons
        BtnCheckAppUpdate.Click += async (_, _) => await CheckAppUpdateAsync(interactive: true);
        BtnBannerUpdateNow.Click += async (_, _) => await OpenAppUpdateDialogAsync();
        BtnBannerDismiss.Click += (_, _) => AppUpdateBanner.IsVisible = false;

        // Tab buttons
        BtnTabInstalled.Click += async (_, _) => await SwitchTabAsync(showDiscover: false);
        BtnTabDiscover.Click += async (_, _) => await SwitchTabAsync(showDiscover: true);

        // Tab 1 controls
        InstalledSearchBox.TextChanged += (_, _) => ApplyFilterAndRender();
        SortComboBox.SelectionChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            _settings.SortOption = GetSelectedSortOption();
            SaveSettingsSilently();
            ApplyFilterAndRender();
        };
        BtnCheckUpdates.Click += async (_, _) => await CheckModUpdatesAsync();
        BtnInstallZip.Click += async (_, _) => await BrowseAndInstallZipAsync();

        BtnFilterAll.Click += (_, _) => SetStatusFilter(ModStatusFilter.All);
        BtnFilterEnabled.Click += (_, _) => SetStatusFilter(ModStatusFilter.Enabled);
        BtnFilterDisabled.Click += (_, _) => SetStatusFilter(ModStatusFilter.Disabled);
        BtnFilterWarnings.Click += (_, _) => SetStatusFilter(ModStatusFilter.Warnings);

        InstalledModList.SelectionChanged += (_, _) => UpdateInstalledDetailPanel();
        InstalledModList.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Space && GetSelectedInstalledMod() is { } mod)
            {
                e.Handled = true;
                await ToggleModAsync(mod);
            }
        };
        InstalledStateBtn.Click += (_, _) => _installedStateAction?.Invoke();

        BtnDetailToggle.Click += async (_, _) =>
        {
            if (GetSelectedInstalledMod() is { } mod)
                await ToggleModAsync(mod);
        };
        BtnDetailUpdate.Click += (_, _) =>
        {
            var url = GetSelectedInstalledMod()?.AvailableUpdate?.UpdateUrl;
            if (!string.IsNullOrWhiteSpace(url))
                OpenUrlSafe(url);
        };
        BtnDetailOpenFolder.Click += async (_, _) =>
        {
            if (GetSelectedInstalledMod() is { } mod)
                await OpenFolderSafeAsync(mod.FolderPath);
        };
        BtnDetailDelete.Click += async (_, _) =>
        {
            if (GetSelectedInstalledMod() is { } mod)
                await DeleteModAsync(mod);
        };

        // Tab 2 controls
        DiscoverSearchBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await LoadDiscoverPageAsync(1);
            }
        };
        BtnDiscoverSearch.Click += async (_, _) => await LoadDiscoverPageAsync(1);
        BtnDiscoverReload.Click += async (_, _) => await LoadDiscoverPageAsync(_discoverPage);

        BtnSortLatest.Click += async (_, _) => await SetDiscoverSortAsync(NexusModSort.LatestAdded);
        BtnSortUpdated.Click += async (_, _) => await SetDiscoverSortAsync(NexusModSort.LatestUpdated);
        BtnSortPopular.Click += async (_, _) => await SetDiscoverSortAsync(NexusModSort.MostDownloaded);
        BtnSortEndorsed.Click += async (_, _) => await SetDiscoverSortAsync(NexusModSort.MostEndorsed);

        BtnPrevPage.Click += async (_, _) =>
        {
            if (_discoverPage > 1)
                await LoadDiscoverPageAsync(_discoverPage - 1);
        };
        BtnNextPage.Click += async (_, _) =>
        {
            if (_discoverPage < _discoverTotalPages)
                await LoadDiscoverPageAsync(_discoverPage + 1);
        };

        DiscoverModList.SelectionChanged += (_, _) => UpdateDiscoverDetailPanel();
        DiscoverModList.DoubleTapped += (_, _) =>
        {
            if (GetSelectedDiscoverMod() is { } mod)
                OpenUrlSafe(mod.FilesPageUrl);
        };
        DiscoverStateBtn.Click += (_, _) => _discoverStateAction?.Invoke();

        BtnOpenFilesPage.Click += (_, _) =>
        {
            if (GetSelectedDiscoverMod() is { } mod)
                OpenUrlSafe(mod.FilesPageUrl);
        };
        BtnOpenModPage.Click += (_, _) =>
        {
            if (GetSelectedDiscoverMod() is { } mod)
                OpenUrlSafe(mod.ModPageUrl);
        };

        // Drag & Drop .zip toàn cửa sổ
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnWindowDragLeave);
        AddHandler(DragDrop.DropEvent, OnWindowDrop);
    }

    private async Task LoadInitialStateAsync()
    {
        _settings = _settingsService.Load();

        SortComboBox.SelectedIndex = _settings.SortOption switch
        {
            ModSortOption.NameDesc => 1,
            ModSortOption.AuthorAsc => 2,
            ModSortOption.StatusEnabledFirst => 3,
            _ => 0
        };

        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath) || !Directory.Exists(_settings.ModsFolderPath))
        {
            var (steamRoots, regGameFolders) = await Task.Run(() => _registryReader.ReadInstalledPaths());
            var quickResults = await Task.Run(() => _pathDetector.DetectQuick(steamRoots, regGameFolders));
            var bestWithMods = quickResults.FirstOrDefault(r => r.ModsFolderExists);

            if (bestWithMods is not null)
            {
                _settings.ModsFolderPath = bestWithMods.ModsFolderPath;
                SaveSettingsSilently();
                SetStatusMessage($"Đã tự động nhận diện thư mục Mods ({bestWithMods.Source}).");
            }
            else if (quickResults.Count > 0)
            {
                SetStatusMessage($"Tìm thấy thư mục game tại \"{quickResults[0].GameFolderPath}\" (chưa có thư mục Mods). Nhấn 'Tự động tìm' để tạo.");
            }
        }

        UpdateModsPathDisplay();
        await RefreshModsAsync();
        _ = CheckAppUpdateAsync(interactive: false);
    }

    private void UpdateModsPathDisplay()
    {
        var hasValidPath = !string.IsNullOrWhiteSpace(_settings.ModsFolderPath) &&
                           Directory.Exists(_settings.ModsFolderPath);

        ModsPathText.Text = hasValidPath
            ? $"Thư mục Mods: {_settings.ModsFolderPath}"
            : "Thư mục Mods: Chưa chọn thư mục hợp lệ";

        ToolTip.SetTip(ModsPathText, hasValidPath
            ? _settings.ModsFolderPath
            : "Nhấn 'Tự động tìm' hoặc 'Chọn thư mục...' để kết nối thư mục Mods của Stardew Valley.");

        BtnOpenMods.IsEnabled = hasValidPath;
        BtnInstallZip.IsEnabled = hasValidPath;

        var target = _gameLauncher.ResolveLaunchTarget(_settings.ModsFolderPath);
        ToolTip.SetTip(BtnPlayGame, target is null
            ? "Khởi chạy Stardew Valley"
            : target.IsSmapi
                ? $"Khởi chạy qua SMAPI ({target.ExecutablePath})"
                : $"Khởi chạy bản gốc ({target.ExecutablePath})");
    }

    private async Task SwitchTabAsync(bool showDiscover)
    {
        _isDiscoverTabActive = showDiscover;
        InstalledTabPanel.IsVisible = !showDiscover;
        DiscoverTabPanel.IsVisible = showDiscover;

        SetButtonVariant(BtnTabInstalled, !showDiscover ? "gold" : "wood");
        SetButtonVariant(BtnTabDiscover, showDiscover ? "gold" : "wood");

        if (showDiscover && !_discoverLoadedOnce)
        {
            _discoverLoadedOnce = true;
            await LoadDiscoverPageAsync(1);
        }
    }

    #region Tab 1 - Mod đã cài

    private async Task RefreshModsAsync(string? keepSelectedFolderPath = null)
    {
        var path = _settings.ModsFolderPath;
        _lastScanError = null;

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            _allMods = new List<ModEntry>();
            _filteredMods = new List<ModEntry>();
            _isLoadingLocal = false;
            UpdateCountsAndChips();
            RenderInstalledListState();
            UpdateInstalledDetailPanel();
            return;
        }

        _isLoadingLocal = true;
        SetStatusMessage("Đang quét thư mục Mods...");
        RenderInstalledListState();

        try
        {
            _allMods = await Task.Run(() => _scannerService.ScanMods(path));
            SetStatusMessage($"Đã tải {_allMods.Count} mod từ thư mục Mods.");
        }
        catch (Exception ex)
        {
            _allMods = new List<ModEntry>();
            _lastScanError = ex.Message;
            SetStatusMessage($"Lỗi quét thư mục: {ex.Message}");
        }
        finally
        {
            _isLoadingLocal = false;
        }

        UpdateCountsAndChips();
        ApplyFilterAndRender(keepSelectedFolderPath);
    }

    private void ApplyFilterAndRender(string? keepSelectedFolderPath = null)
    {
        var selectedBefore = keepSelectedFolderPath ?? GetSelectedInstalledMod()?.FolderPath;
        var options = new ModFilterOptions
        {
            SearchText = InstalledSearchBox.Text ?? string.Empty,
            StatusFilter = _activeFilter,
            SortBy = GetSelectedSortOption()
        };

        _filteredMods = _managementService.ApplyFilterAndSort(_allMods, options);
        RebuildInstalledListItems(selectedBefore);
        InstalledCountText.Text = $"Hiển thị {_filteredMods.Count} / {_allMods.Count} mod";

        RenderInstalledListState();
        UpdateInstalledDetailPanel();
    }

    private void RebuildInstalledListItems(string? keepSelectedFolderPath)
    {
        InstalledModList.Items.Clear();
        var targetIndex = -1;

        for (int i = 0; i < _filteredMods.Count; i++)
        {
            var mod = _filteredMods[i];
            if (!string.IsNullOrEmpty(keepSelectedFolderPath) &&
                string.Equals(mod.FolderPath, keepSelectedFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                targetIndex = i;
            }

            InstalledModList.Items.Add(new ListBoxItem
            {
                Tag = mod,
                Content = BuildInstalledModCard(mod)
            });
        }

        if (targetIndex >= 0)
            InstalledModList.SelectedIndex = targetIndex;
        else if (InstalledModList.Items.Count > 0)
            InstalledModList.SelectedIndex = 0;
    }

    private Control BuildInstalledModCard(ModEntry mod)
    {
        var bg = mod.IsEnabled ? "#FCECC5" : "#ECD198";
        var border = new Border
        {
            Background = SolidColorBrush.Parse(bg),
            BorderBrush = SolidColorBrush.Parse("#D4B076"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 8)
        };
        border.Classes.Add("mod-card");

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };

        // 1. Nút checkbox bật/tắt trực tiếp
        var checkBtn = new Button
        {
            Width = 26,
            Height = 26,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1.5),
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
            IsEnabled = !mod.IsDisabledByParent,
            Background = SolidColorBrush.Parse(
                mod.IsDisabledByParent ? "#E6D9BE" : mod.IsEnabled ? "#589C48" : "#FDF1CE"),
            BorderBrush = SolidColorBrush.Parse(
                mod.IsDisabledByParent ? "#8E7B5E" : mod.IsEnabled ? "#23561E" : "#78421C"),
            Content = new TextBlock
            {
                Text = mod.IsEnabled ? "✓" : mod.IsDisabledByParent ? "—" : "",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = SolidColorBrush.Parse(mod.IsEnabled ? "#FEFAEC" : "#64543E"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        checkBtn.Click += async (_, _) => await ToggleModAsync(mod);
        Grid.SetColumn(checkBtn, 0);

        // 2. Tên mod + phiên bản + tác giả/thư mục
        var middle = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        titleRow.Children.Add(new TextBlock
        {
            Text = mod.DisplayName,
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse(mod.IsEnabled ? "#341808" : "#74502E"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titleRow.Children.Add(CreatePill($"v{mod.DisplayVersion}", "#FDF1CE", "#C49354", "#603818"));

        middle.Children.Add(titleRow);
        middle.Children.Add(new TextBlock
        {
            Text = $"Tác giả: {mod.DisplayAuthor}   •   Thư mục: {mod.RelativePath}",
            FontSize = 12,
            Foreground = SolidColorBrush.Parse(mod.IsEnabled ? "#603818" : "#74502E"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(middle, 1);

        // 3. Nhãn trạng thái / cảnh báo / bản mới bên phải
        var badges = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };

        if (mod.HasRequiredWarnings)
        {
            badges.Children.Add(mod.HasManifestError
                ? CreatePill("Lỗi manifest", "#F9D6CE", "#A4382B", "#7C1E14")
                : CreatePill("Thiếu phụ thuộc", "#FDE3AE", "#BA6E15", "#874805"));
        }
        else if (mod.AvailableUpdate?.HasUpdate == true)
        {
            badges.Children.Add(CreatePill(
                $"Mới v{mod.AvailableUpdate.LatestVersion}",
                "#FFE292",
                "#BA6E15",
                "#341808"));
        }

        badges.Children.Add(mod.IsEnabled
            ? CreatePill("Đang bật", "#D7F0C7", "#3E7E36", "#23561E")
            : CreatePill("Đang tắt", "#E6D9BE", "#8E7B5E", "#64543E"));

        Grid.SetColumn(badges, 2);

        grid.Children.Add(checkBtn);
        grid.Children.Add(middle);
        grid.Children.Add(badges);
        border.Child = grid;
        return border;
    }

    private void RenderInstalledListState()
    {
        if (_isLoadingLocal)
        {
            ShowInstalledState("Đang quét thư mục Mods...", "Vui lòng đợi trong giây lát trong khi đọc manifest.json.", null, null);
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath) || !Directory.Exists(_settings.ModsFolderPath))
        {
            ShowInstalledState(
                "Chưa chọn thư mục Mods",
                "Ứng dụng có thể tự động tìm Stardew Valley trên Windows, macOS và Linux / Steam Deck,\nhoặc nhấn 'Chọn thư mục...' ở góc trên.",
                "Tự động tìm game",
                async () => await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true));
            return;
        }

        if (!string.IsNullOrWhiteSpace(_lastScanError))
        {
            ShowInstalledState("Không thể đọc thư mục Mods", _lastScanError, "Thử lại", async () => await RefreshModsAsync());
            return;
        }

        if (_allMods.Count == 0)
        {
            ShowInstalledState(
                "Thư mục Mods đang trống",
                "Chưa tìm thấy mod nào có manifest.json.\nHãy kéo thả tệp .zip vào cửa sổ hoặc nhấn '+ Cài Mod (.zip)' để cài đặt.",
                "+ Cài Mod (.zip)",
                async () => await BrowseAndInstallZipAsync());
            return;
        }

        if (_filteredMods.Count == 0)
        {
            ShowInstalledState(
                "Không tìm thấy mod phù hợp",
                "Không có mod nào khớp với từ khóa hoặc bộ lọc đang chọn.",
                "Xóa bộ lọc",
                () =>
                {
                    InstalledSearchBox.Text = string.Empty;
                    SetStatusFilter(ModStatusFilter.All);
                });
            return;
        }

        InstalledStatePanel.IsVisible = false;
        InstalledModList.IsVisible = true;
    }

    private void ShowInstalledState(string title, string desc, string? btnText, Action? action)
    {
        InstalledStateTitle.Text = title;
        InstalledStateDesc.Text = desc;
        _installedStateAction = action;
        InstalledStateBtn.IsVisible = !string.IsNullOrWhiteSpace(btnText) && action is not null;
        if (btnText is not null)
            InstalledStateBtn.Content = btnText;

        InstalledModList.IsVisible = false;
        InstalledStatePanel.IsVisible = true;
    }

    private void UpdateInstalledDetailPanel()
    {
        var mod = GetSelectedInstalledMod();
        if (mod is null || !InstalledModList.IsVisible)
        {
            InstalledDetailScroll.IsVisible = false;
            InstalledDetailEmptyText.IsVisible = true;
            return;
        }

        InstalledDetailEmptyText.IsVisible = false;
        InstalledDetailScroll.IsVisible = true;

        DetailNameText.Text = mod.DisplayName;
        DetailSubText.Text = $"Phiên bản {mod.DisplayVersion}   •   Tác giả: {mod.DisplayAuthor}";

        if (mod.HasManifestError)
        {
            SetBadgeColors(DetailStatusBadge, DetailStatusText, "● Lỗi manifest.json", "#F9D6CE", "#A4382B", "#7C1E14");
        }
        else if (mod.IsEnabled)
        {
            SetBadgeColors(DetailStatusBadge, DetailStatusText, "● Đang bật (SMAPI sẽ tải mod này)", "#D7F0C7", "#3E7E36", "#23561E");
        }
        else if (mod.IsDisabledByParent)
        {
            SetBadgeColors(DetailStatusBadge, DetailStatusText, "● Đang tắt (theo thư mục cha)", "#E6D9BE", "#8E7B5E", "#64543E");
        }
        else
        {
            SetBadgeColors(DetailStatusBadge, DetailStatusText, "● Đang tắt (SMAPI bỏ qua thư mục có dấu chấm)", "#E6D9BE", "#8E7B5E", "#64543E");
        }

        BtnDetailToggle.Content = mod.IsEnabled ? "Tắt Mod" : "Bật Mod";
        SetButtonVariant(BtnDetailToggle, mod.IsEnabled ? "parchment" : "leaf");
        BtnDetailToggle.IsEnabled = !mod.IsDisabledByParent;

        var hasUpdate = mod.AvailableUpdate?.HasUpdate == true;
        BtnDetailUpdate.IsVisible = hasUpdate && !string.IsNullOrWhiteSpace(mod.AvailableUpdate?.UpdateUrl);
        if (hasUpdate)
            BtnDetailUpdate.Content = $"Cập nhật v{mod.AvailableUpdate!.LatestVersion}";

        var warnings = new List<string>();
        if (mod.HasManifestError && !string.IsNullOrWhiteSpace(mod.ManifestErrorMessage))
            warnings.Add($"• {mod.ManifestErrorMessage}");
        if (mod.IsDisabledByParent)
            warnings.Add("• Thư mục cha của mod này đang có dấu chấm (.) ở đầu tên.");

        foreach (var issue in mod.DependencyIssues.Where(d => d.IsRequired))
        {
            var role = issue.IsContentPackHost ? "Mod nền (ContentPackFor)" : "Mod phụ thuộc";
            var reason = issue.Kind == DependencyIssueKind.Missing ? "chưa được cài đặt" : "đang bị tắt";
            warnings.Add($"• {role} \"{issue.RequiredUniqueId}\" {reason}.");
        }

        if (warnings.Count > 0)
        {
            DetailWarningText.Text = string.Join(Environment.NewLine, warnings);
            DetailWarningBox.Background = SolidColorBrush.Parse(mod.HasManifestError ? "#F9D6CE" : "#FDE3AE");
            DetailWarningBox.BorderBrush = SolidColorBrush.Parse(mod.HasManifestError ? "#A4382B" : "#BA6E15");
            DetailWarningText.Foreground = SolidColorBrush.Parse(mod.HasManifestError ? "#7C1E14" : "#874805");
            DetailWarningBox.IsVisible = true;
        }
        else
        {
            DetailWarningBox.IsVisible = false;
        }

        DetailDescText.Text = !string.IsNullOrWhiteSpace(mod.Manifest?.Description)
            ? mod.Manifest.Description.Trim()
            : "Mod này không có mô tả trong manifest.json.";

        var modType = mod.IsContentPack
            ? $"Gói nội dung (Content Pack) cho {mod.Manifest!.ContentPackFor!.UniqueID}"
            : !string.IsNullOrWhiteSpace(mod.Manifest?.EntryDll)
                ? $"SMAPI Mod ({mod.Manifest.EntryDll})"
                : "SMAPI Mod";

        DetailMetaText.Text =
            $"Mã định danh (UniqueID): {(string.IsNullOrWhiteSpace(mod.UniqueId) ? "Không có" : mod.UniqueId)}\n" +
            $"Loại: {modType}\n" +
            $"SMAPI tối thiểu: {(!string.IsNullOrWhiteSpace(mod.Manifest?.MinimumApiVersion) ? mod.Manifest.MinimumApiVersion : "Không yêu cầu")}\n" +
            $"Thư mục: {mod.RelativePath}\n" +
            $"Đường dẫn: {mod.FolderPath}";

        var depLines = new List<string>();
        if (mod.Manifest?.ContentPackFor is { } host && !string.IsNullOrWhiteSpace(host.UniqueID))
            depLines.Add(FormatDependencyLine(host.UniqueID, host.MinimumVersion, isRequired: true, isHost: true, mod.DependencyIssues));

        if (mod.Manifest?.Dependencies is { Count: > 0 } deps)
        {
            foreach (var dep in deps)
            {
                if (!string.IsNullOrWhiteSpace(dep.UniqueID))
                    depLines.Add(FormatDependencyLine(dep.UniqueID, dep.MinimumVersion, dep.IsRequired, isHost: false, mod.DependencyIssues));
            }
        }

        DetailDepsText.Text = depLines.Count > 0
            ? string.Join(Environment.NewLine, depLines)
            : "Không yêu cầu mod phụ thuộc nào.";
    }

    private void UpdateCountsAndChips()
    {
        var total = _allMods.Count;
        var enabled = _allMods.Count(m => m.IsEnabled);
        var disabled = total - enabled;
        var warnings = _allMods.Count(m => m.HasRequiredWarnings);

        BtnFilterAll.Content = $"Tất cả ({total})";
        BtnFilterEnabled.Content = $"Đang bật ({enabled})";
        BtnFilterDisabled.Content = $"Đang tắt ({disabled})";
        BtnFilterWarnings.Content = $"Cảnh báo ({warnings})";
        BtnTabInstalled.Content = $"Mod đã cài ({total})";

        _installedNexusIds = NexusModsService.ExtractInstalledNexusIds(_allMods);

        StatusStatsText.Text = warnings > 0
            ? $"Tổng: {total}  •  Đang bật: {enabled}  •  Đang tắt: {disabled}  •  Cảnh báo: {warnings}"
            : $"Tổng: {total}  •  Đang bật: {enabled}  •  Đang tắt: {disabled}";
    }

    private void SetStatusFilter(ModStatusFilter filter)
    {
        _activeFilter = filter;
        SetChipActive(BtnFilterAll, filter == ModStatusFilter.All);
        SetChipActive(BtnFilterEnabled, filter == ModStatusFilter.Enabled);
        SetChipActive(BtnFilterDisabled, filter == ModStatusFilter.Disabled);
        SetChipActive(BtnFilterWarnings, filter == ModStatusFilter.Warnings);
        ApplyFilterAndRender();
    }

    private ModEntry? GetSelectedInstalledMod()
        => (InstalledModList.SelectedItem as ListBoxItem)?.Tag as ModEntry;

    private ModSortOption GetSelectedSortOption()
        => SortComboBox.SelectedIndex switch
        {
            1 => ModSortOption.NameDesc,
            2 => ModSortOption.AuthorAsc,
            3 => ModSortOption.StatusEnabledFirst,
            _ => ModSortOption.NameAsc
        };

    private async Task ToggleModAsync(ModEntry mod)
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            return;

        var result = _managementService.ToggleMod(mod, _settings.ModsFolderPath);
        if (!result.Success)
        {
            SetStatusMessage(result.Message);
            await StardewMessageDialog.ShowInfoAsync(this, "Không thể đổi trạng thái mod", result.Message);
            return;
        }

        SetStatusMessage(result.Message);
        await RefreshModsAsync(keepSelectedFolderPath: result.UpdatedFolderPath);
    }

    private async Task DeleteModAsync(ModEntry mod)
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            return;

        var ok = await StardewMessageDialog.ShowConfirmAsync(
            this,
            "Xác nhận gỡ cài đặt mod",
            $"Bạn có chắc muốn gỡ cài đặt mod \"{mod.DisplayName}\"?\n\nThư mục mod sẽ được chuyển vào Thùng rác (Trash / Recycle Bin) để có thể khôi phục khi cần.",
            yesText: "Gỡ cài đặt",
            noText: "Hủy");

        if (!ok)
            return;

        var result = _managementService.DeleteMod(
            mod,
            _settings.ModsFolderPath,
            PlatformShellService.DeleteDirectorySafely);

        if (!result.Success)
        {
            SetStatusMessage(result.Message);
            await StardewMessageDialog.ShowInfoAsync(this, "Không thể gỡ cài đặt", result.Message);
            return;
        }

        SetStatusMessage(result.Message);
        await RefreshModsAsync();
    }

    private async Task CheckModUpdatesAsync()
    {
        if (_allMods.Count == 0)
        {
            await StardewMessageDialog.ShowInfoAsync(this, "Kiểm tra cập nhật", "Chưa có mod nào để kiểm tra cập nhật.");
            return;
        }

        BtnCheckUpdates.IsEnabled = false;
        SetStatusMessage($"Đang kiểm tra cập nhật cho {_allMods.Count} mod...");

        try
        {
            var result = await _nexusService.CheckModUpdatesAsync(_allMods);
            var lookup = result.Updates
                .Where(u => !string.IsNullOrWhiteSpace(u.Id))
                .ToDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase);

            foreach (var mod in _allMods)
            {
                mod.AvailableUpdate = !string.IsNullOrWhiteSpace(mod.UniqueId) && lookup.TryGetValue(mod.UniqueId, out var upd)
                    ? upd
                    : null;
            }

            ApplyFilterAndRender();

            var msg = result.UpdatesAvailable > 0
                ? $"Tìm thấy {result.UpdatesAvailable} mod có bản cập nhật mới (trong tổng số {result.TotalChecked} mod)."
                : $"Tất cả {result.TotalChecked} mod của bạn đều đang ở phiên bản mới nhất.";
            SetStatusMessage(msg);
        }
        catch (Exception ex)
        {
            SetStatusMessage($"Không thể kiểm tra cập nhật: {ex.Message}");
            await StardewMessageDialog.ShowInfoAsync(this, "Lỗi kiểm tra cập nhật", $"Không thể kết nối máy chủ API:\n{ex.Message}");
        }
        finally
        {
            BtnCheckUpdates.IsEnabled = true;
        }
    }

    #endregion

    #region Tab 2 - Khám phá Mod (Nexus Mods qua api.thuc.app)

    private async Task SetDiscoverSortAsync(NexusModSort sort)
    {
        if (_discoverSort == sort && _discoverLoadedOnce)
            return;

        _discoverSort = sort;
        SetChipActive(BtnSortLatest, sort == NexusModSort.LatestAdded);
        SetChipActive(BtnSortUpdated, sort == NexusModSort.LatestUpdated);
        SetChipActive(BtnSortPopular, sort == NexusModSort.MostDownloaded);
        SetChipActive(BtnSortEndorsed, sort == NexusModSort.MostEndorsed);

        await LoadDiscoverPageAsync(1);
    }

    private async Task LoadDiscoverPageAsync(int page)
    {
        _discoverLoadCts?.Cancel();
        _discoverLoadCts?.Dispose();
        _discoverLoadCts = new CancellationTokenSource();
        var ct = _discoverLoadCts.Token;

        _thumbLoadCts?.Cancel();
        _thumbLoadCts?.Dispose();
        _thumbLoadCts = new CancellationTokenSource();

        _discoverLoading = true;
        _discoverError = null;
        BtnDiscoverSearch.IsEnabled = false;
        BtnDiscoverReload.IsEnabled = false;
        BtnPrevPage.IsEnabled = false;
        BtnNextPage.IsEnabled = false;
        SetStatusMessage("Đang tải danh sách mod...");
        RenderDiscoverState();

        try
        {
            var options = new NexusSearchOptions
            {
                SearchText = DiscoverSearchBox.Text ?? string.Empty,
                SortBy = _discoverSort,
                Page = page,
                PageSize = DiscoverPageSize
            };

            var result = await _nexusService.SearchModsAsync(options, ct);
            if (ct.IsCancellationRequested)
                return;

            _discoverPage = result.Page;
            _discoverTotalPages = result.TotalPages;
            _discoverTotalCount = result.TotalCount;

            RebuildDiscoverListItems(result.Items);
            DiscoverCountText.Text = $"{_discoverTotalCount:N0} mod";
            DiscoverPageText.Text = $"Trang {_discoverPage:N0} / {_discoverTotalPages:N0}";
            SetStatusMessage($"Đã tải {result.Items.Count} mod (Trang {_discoverPage}/{_discoverTotalPages}).");

            _ = LoadDiscoverThumbnailsAsync(result.Items, _thumbLoadCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _discoverError = ex.Message;
            DiscoverModList.Items.Clear();
            SetStatusMessage($"Không thể tải danh sách mod: {ex.Message}");
        }
        finally
        {
            _discoverLoading = false;
            BtnDiscoverSearch.IsEnabled = true;
            BtnDiscoverReload.IsEnabled = true;
            BtnPrevPage.IsEnabled = _discoverPage > 1 && _discoverError is null;
            BtnNextPage.IsEnabled = _discoverPage < _discoverTotalPages && _discoverError is null;
            RenderDiscoverState();
            UpdateDiscoverDetailPanel();
        }
    }

    private void RebuildDiscoverListItems(IReadOnlyList<NexusModItem> items)
    {
        DiscoverModList.Items.Clear();
        _activeThumbControls.Clear();

        foreach (var mod in items)
        {
            DiscoverModList.Items.Add(new ListBoxItem
            {
                Tag = mod,
                Content = BuildDiscoverModCard(mod)
            });
        }

        if (DiscoverModList.Items.Count > 0)
            DiscoverModList.SelectedIndex = 0;
    }

    private Control BuildDiscoverModCard(NexusModItem mod)
    {
        var border = new Border
        {
            Background = SolidColorBrush.Parse("#FCECC5"),
            BorderBrush = SolidColorBrush.Parse("#D4B076"),
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 8)
        };
        border.Classes.Add("mod-card");

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto")
        };

        // 1. Ảnh thumbnail WebP bên trái
        var thumbImg = new Image
        {
            Stretch = Stretch.UniformToFill,
            Source = _thumbCache.TryGetValue(mod.ModId, out var cachedBmp) ? cachedBmp : null
        };
        _activeThumbControls[mod.ModId] = thumbImg;

        var thumbBox = new Border
        {
            Width = 96,
            Height = 64,
            Background = SolidColorBrush.Parse("#ECD198"),
            BorderBrush = SolidColorBrush.Parse("#C49354"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 12, 0),
            Child = thumbImg
        };
        Grid.SetColumn(thumbBox, 0);

        // 2. Thông tin chính ở giữa
        var middle = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        titleRow.Children.Add(new TextBlock
        {
            Text = mod.DisplayName,
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Foreground = SolidColorBrush.Parse("#341808"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titleRow.Children.Add(CreatePill($"v{mod.DisplayVersion}", "#FDF1CE", "#C49354", "#603818"));
        middle.Children.Add(titleRow);

        middle.Children.Add(new TextBlock
        {
            Text = $"Tác giả: {mod.DisplayAuthor}   •   Nexus #{mod.ModId}",
            FontSize = 12,
            Foreground = SolidColorBrush.Parse("#603818"),
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        var summaryLine = string.IsNullOrWhiteSpace(mod.Summary)
            ? "Không có mô tả ngắn."
            : mod.Summary.Replace('\r', ' ').Replace('\n', ' ');

        middle.Children.Add(new TextBlock
        {
            Text = summaryLine,
            FontSize = 11.5,
            Foreground = SolidColorBrush.Parse("#74502E"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        });
        Grid.SetColumn(middle, 1);

        // 3. Thống kê bên phải
        var right = new StackPanel
        {
            Spacing = 3,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(10, 0, 0, 0)
        };

        if (_installedNexusIds.Contains(mod.ModId))
        {
            var pill = CreatePill("Đã cài", "#D7F0C7", "#3E7E36", "#23561E");
            pill.HorizontalAlignment = HorizontalAlignment.Right;
            right.Children.Add(pill);
        }

        right.Children.Add(new TextBlock
        {
            Text = $"Tải: {NexusModsService.FormatCompactNumber(mod.Downloads)}",
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = SolidColorBrush.Parse("#603818"),
            HorizontalAlignment = HorizontalAlignment.Right
        });
        right.Children.Add(new TextBlock
        {
            Text = $"Đề cử: {NexusModsService.FormatCompactNumber(mod.Endorsements)}",
            FontSize = 11.5,
            Foreground = SolidColorBrush.Parse("#74502E"),
            HorizontalAlignment = HorizontalAlignment.Right
        });
        Grid.SetColumn(right, 2);

        grid.Children.Add(thumbBox);
        grid.Children.Add(middle);
        grid.Children.Add(right);
        border.Child = grid;
        return border;
    }

    private async Task LoadDiscoverThumbnailsAsync(IReadOnlyList<NexusModItem> items, CancellationToken ct)
    {
        using var semaphore = new SemaphoreSlim(6);
        var tasks = items.Select(async item =>
        {
            var url = item.ThumbnailUrl ?? item.ThumbnailLargeUrl ?? item.PictureUrl;
            if (string.IsNullOrWhiteSpace(url) || _thumbCache.ContainsKey(item.ModId))
                return;

            await semaphore.WaitAsync(ct);
            try
            {
                var bytes = await _nexusService.DownloadThumbnailAsync(url, ct);
                if (bytes is null || bytes.Length == 0 || ct.IsCancellationRequested)
                    return;

                var bmp = await Task.Run(() => DecodeAvaloniaBitmap(bytes), ct);
                if (bmp is null || ct.IsCancellationRequested)
                {
                    bmp?.Dispose();
                    return;
                }

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (_thumbCache.TryGetValue(item.ModId, out var old))
                        old.Dispose();

                    _thumbCache[item.ModId] = bmp;

                    if (_activeThumbControls.TryGetValue(item.ModId, out var imgCtrl))
                        imgCtrl.Source = bmp;

                    if (GetSelectedDiscoverMod()?.ModId == item.ModId && !_previewCache.ContainsKey(item.ModId))
                        DiscoverBannerImage.Source = bmp;
                });
            }
            catch
            {
                // Bỏ qua nếu ảnh lỗi
            }
            finally
            {
                semaphore.Release();
            }
        });

        try
        {
            await Task.WhenAll(tasks);
        }
        catch
        {
            // Bỏ qua khi bị hủy do chuyển trang
        }
    }

    private async Task LoadDiscoverPreviewAsync(NexusModItem mod)
    {
        var previewUrl = mod.PictureUrl ?? mod.ThumbnailLargeUrl ?? mod.ThumbnailUrl;
        if (string.IsNullOrWhiteSpace(previewUrl) || _previewCache.ContainsKey(mod.ModId))
            return;

        _previewLoadCts?.Cancel();
        _previewLoadCts?.Dispose();
        _previewLoadCts = new CancellationTokenSource();
        var ct = _previewLoadCts.Token;

        try
        {
            var bytes = await _nexusService.DownloadThumbnailAsync(previewUrl, ct);
            if (bytes is null || bytes.Length == 0 || ct.IsCancellationRequested)
                return;

            var bmp = await Task.Run(() => DecodeAvaloniaBitmap(bytes), ct);
            if (bmp is null || ct.IsCancellationRequested)
            {
                bmp?.Dispose();
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_previewCache.TryGetValue(mod.ModId, out var old))
                    old.Dispose();

                _previewCache[mod.ModId] = bmp;

                if (GetSelectedDiscoverMod()?.ModId == mod.ModId)
                    DiscoverBannerImage.Source = bmp;
            });
        }
        catch
        {
            // Giữ ảnh thumbnail nếu ảnh lớn lỗi
        }
    }

    private void RenderDiscoverState()
    {
        if (_discoverLoading)
        {
            ShowDiscoverState("Đang tải danh sách mod...", "Đang lấy dữ liệu mod Stardew Valley mới nhất.", null, null);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_discoverError))
        {
            ShowDiscoverState("Không thể kết nối máy chủ", _discoverError, "Thử lại", async () => await LoadDiscoverPageAsync(_discoverPage));
            return;
        }

        if (DiscoverModList.Items.Count == 0)
        {
            ShowDiscoverState(
                "Không tìm thấy mod nào",
                "Không có mod Stardew Valley nào khớp với từ khóa của bạn.",
                "Xóa từ khóa",
                async () =>
                {
                    DiscoverSearchBox.Text = string.Empty;
                    await LoadDiscoverPageAsync(1);
                });
            return;
        }

        DiscoverStatePanel.IsVisible = false;
        DiscoverModList.IsVisible = true;
    }

    private void ShowDiscoverState(string title, string desc, string? btnText, Action? action)
    {
        DiscoverStateTitle.Text = title;
        DiscoverStateDesc.Text = desc;
        _discoverStateAction = action;
        DiscoverStateBtn.IsVisible = !string.IsNullOrWhiteSpace(btnText) && action is not null;
        if (btnText is not null)
            DiscoverStateBtn.Content = btnText;

        DiscoverModList.IsVisible = false;
        DiscoverStatePanel.IsVisible = true;
    }

    private void UpdateDiscoverDetailPanel()
    {
        var mod = GetSelectedDiscoverMod();
        if (mod is null || !DiscoverModList.IsVisible)
        {
            DiscoverDetailScroll.IsVisible = false;
            DiscoverDetailEmptyText.IsVisible = true;
            return;
        }

        DiscoverDetailEmptyText.IsVisible = false;
        DiscoverDetailScroll.IsVisible = true;

        DiscoverBannerImage.Source = _previewCache.TryGetValue(mod.ModId, out var hiRes)
            ? hiRes
            : _thumbCache.TryGetValue(mod.ModId, out var thumb) ? thumb : null;

        _ = LoadDiscoverPreviewAsync(mod);

        DiscoverDetailName.Text = mod.DisplayName;
        DiscoverDetailSub.Text = $"Phiên bản {mod.DisplayVersion}   •   Tác giả: {mod.DisplayAuthor}   •   Nexus #{mod.ModId}";
        DiscoverInstalledBadge.IsVisible = _installedNexusIds.Contains(mod.ModId);

        var created = mod.CreatedAt?.ToLocalTime().ToString("dd/MM/yyyy") ?? "—";
        var updated = mod.UpdatedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "—";
        DiscoverStatsText.Text =
            $"Lượt tải: {mod.Downloads:N0}   •   Lượt đề cử: {mod.Endorsements:N0}\n" +
            $"Ngày đăng: {created}   •   Cập nhật lần cuối: {updated}";

        DiscoverSummaryText.Text = string.IsNullOrWhiteSpace(mod.Summary)
            ? "Mod này chưa có mô tả ngắn."
            : mod.Summary;
    }

    private NexusModItem? GetSelectedDiscoverMod()
        => (DiscoverModList.SelectedItem as ListBoxItem)?.Tag as NexusModItem;

    private static Bitmap? DecodeAvaloniaBitmap(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            return new Bitmap(ms);
        }
        catch
        {
            return null;
        }
    }

    #endregion

    #region Cài đặt .zip, Kéo-thả, Tự động tìm game & Chơi game

    private async Task AutoDetectGameFolderAsync(bool allowDeepScan, bool interactive)
    {
        if (_isAutoDetecting)
            return;

        _isAutoDetecting = true;
        BtnAutoDetect.IsEnabled = false;

        try
        {
            SetStatusMessage("Đang tìm thư mục Stardew Valley từ Steam, GOG, Xbox, Registry và SMAPI Log...");
            var (steamRoots, regGameFolders) = await Task.Run(() => _registryReader.ReadInstalledPaths());
            var results = await Task.Run(() => _pathDetector.DetectQuick(steamRoots, regGameFolders));

            if (results.Count == 0 && allowDeepScan)
            {
                var progress = new Progress<string>(dir =>
                {
                    Dispatcher.UIThread.Post(() => SetStatusMessage($"Đang quét ổ đĩa tìm Stardew Valley: {dir}"));
                });
                results = await _pathDetector.DeepScanDrivesAsync(progress);
            }

            if (results.Count == 0)
            {
                SetStatusMessage("Không tìm thấy thư mục Stardew Valley trên máy.");
                if (interactive)
                {
                    var pickManual = await StardewMessageDialog.ShowConfirmAsync(
                        this,
                        "Không tìm thấy Stardew Valley",
                        "Không tự động tìm thấy thư mục cài đặt Stardew Valley.\n\nBạn có muốn chọn thư mục game hoặc thư mục Mods thủ công không?",
                        yesText: "Chọn thủ công",
                        noText: "Đóng");

                    if (pickManual)
                        await ChooseModsFolderAsync();
                }
                return;
            }

            GameDetectionResult? chosen;
            if (results.Count == 1)
            {
                chosen = results[0];
            }
            else
            {
                var picker = new GameFolderPickerWindow(results);
                await picker.ShowDialog(this);
                chosen = picker.SelectedResult;
                if (chosen is null)
                {
                    SetStatusMessage("Đã hủy chọn thư mục game.");
                    return;
                }
            }

            if (!chosen.ModsFolderExists)
            {
                var create = await StardewMessageDialog.ShowConfirmAsync(
                    this,
                    "Tìm thấy thư mục game",
                    $"Đã tìm thấy Stardew Valley tại:\n{chosen.GameFolderPath}\n\nThư mục \"Mods\" chưa tồn tại. Bạn có muốn tạo thư mục \"Mods\" ngay không?",
                    yesText: "Tạo thư mục Mods",
                    noText: "Hủy");

                if (!create)
                    return;

                Directory.CreateDirectory(chosen.ModsFolderPath);
            }

            _settings.ModsFolderPath = chosen.ModsFolderPath;
            SaveSettingsSilently();
            UpdateModsPathDisplay();
            await RefreshModsAsync();
            SetStatusMessage($"Đã kết nối thư mục Mods từ {chosen.Source}: {chosen.ModsFolderPath}");
        }
        catch (Exception ex)
        {
            SetStatusMessage($"Lỗi tự động tìm game: {ex.Message}");
            if (interactive)
                await StardewMessageDialog.ShowInfoAsync(this, "Lỗi tự động tìm game", ex.Message);
        }
        finally
        {
            BtnAutoDetect.IsEnabled = true;
            _isAutoDetecting = false;
        }
    }

    private async Task ChooseModsFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Chọn thư mục Stardew Valley hoặc thư mục Mods",
            AllowMultiple = false
        });

        var selectedPath = folders.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(selectedPath))
            return;

        if (ModsPathDetector.IsValidStardewGameFolder(selectedPath))
        {
            var innerMods = Path.Combine(selectedPath, "Mods");
            if (Directory.Exists(innerMods))
            {
                selectedPath = innerMods;
            }
            else
            {
                var createInner = await StardewMessageDialog.ShowConfirmAsync(
                    this,
                    "Nhận diện thư mục game",
                    $"Bạn đã chọn thư mục cài đặt Stardew Valley:\n{selectedPath}\n\nThư mục \"Mods\" chưa tồn tại bên trong. Tạo và dùng \"{innerMods}\" ngay không?",
                    yesText: "Tạo & dùng Mods",
                    noText: "Dùng thư mục đã chọn");

                if (createInner)
                {
                    Directory.CreateDirectory(innerMods);
                    selectedPath = innerMods;
                }
            }
        }

        _settings.ModsFolderPath = selectedPath;
        SaveSettingsSilently();
        UpdateModsPathDisplay();
        await RefreshModsAsync();
    }

    private async Task BrowseAndInstallZipAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath) || !Directory.Exists(_settings.ModsFolderPath))
        {
            await StardewMessageDialog.ShowInfoAsync(this, "Chưa chọn thư mục Mods", "Vui lòng chọn thư mục Mods hợp lệ trước khi cài đặt.");
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn tệp mod (.zip) để cài đặt",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Tệp nén Mod (*.zip)") { Patterns = new[] { "*.zip" } }
            }
        });

        var zipPaths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Cast<string>()
            .ToArray();

        if (zipPaths.Length > 0)
            await InstallZipFilesAsync(zipPaths);
    }

    private async Task InstallZipFilesAsync(string[] zipFiles)
    {
        var modsRoot = _settings.ModsFolderPath;
        if (string.IsNullOrWhiteSpace(modsRoot) || !Directory.Exists(modsRoot))
        {
            await StardewMessageDialog.ShowInfoAsync(this, "Chưa chọn thư mục Mods", "Vui lòng chọn thư mục Mods hợp lệ trước khi cài đặt.");
            return;
        }

        BtnInstallZip.IsEnabled = false;
        var summaryMessages = new List<string>();
        var errorMessages = new List<string>();
        string? lastInstalledFolder = null;

        try
        {
            foreach (var zipFile in zipFiles)
            {
                SetStatusMessage($"Đang xử lý \"{Path.GetFileName(zipFile)}\"...");

                var result = await Task.Run(() => _zipInstallerService.InstallFromZip(
                    zipFile,
                    modsRoot,
                    existingFolder => AskConfirmOnUiThread(
                        "Mod đã tồn tại",
                        $"Thư mục mod \"{existingFolder}\" đã tồn tại trong Mods.\n\nBạn có muốn ghi đè bản cũ không?",
                        "Ghi đè",
                        "Bỏ qua"),
                    xnbCount => AskConfirmOnUiThread(
                        "Chuyển đổi mod XNB → Content Patcher",
                        $"Tệp \"{Path.GetFileName(zipFile)}\" là mod dạng XNB cũ ({xnbCount} tệp .xnb, chưa có manifest.json).\n\nBạn có muốn ứng dụng TỰ ĐỘNG chuyển đổi thành gói Content Patcher ([CP]) để cài an toàn và bật/tắt bằng SMAPI không?",
                        "Tự động chuyển đổi",
                        "Bỏ qua")));

                if (result.Status == ModInstallStatus.SmapiInstallerDetected &&
                    !string.IsNullOrWhiteSpace(result.SmapiInstallerBatPath))
                {
                    var runInstaller = await StardewMessageDialog.ShowConfirmAsync(
                        this,
                        "Phát hiện bộ cài đặt SMAPI",
                        $"Tệp \"{Path.GetFileName(zipFile)}\" là bộ cài đặt SMAPI (công cụ nền để chạy mod), không phải mod thường.\n\nBạn có muốn mở trình cài đặt SMAPI ngay bây giờ không?",
                        yesText: "Mở bộ cài SMAPI",
                        noText: "Hủy");

                    if (runInstaller)
                    {
                        try
                        {
                            SetStatusMessage("Đang mở trình cài đặt SMAPI...");
                            await PlatformShellService.RunSmapiInstallerAsync(result.SmapiInstallerBatPath);
                            UpdateModsPathDisplay();
                            summaryMessages.Add("Đã chạy trình cài đặt SMAPI.");
                        }
                        catch (Exception ex)
                        {
                            errorMessages.Add($"• Không thể mở trình cài SMAPI: {ex.Message}");
                        }
                    }
                }
                else if (result.Status == ModInstallStatus.Failed)
                {
                    errorMessages.Add($"• {Path.GetFileName(zipFile)}: {result.Message}");
                }
                else
                {
                    summaryMessages.Add(result.Message);
                    if (result.InstalledFolders.Count > 0)
                        lastInstalledFolder = result.InstalledFolders[0];
                }
            }
        }
        finally
        {
            BtnInstallZip.IsEnabled = true;
        }

        await RefreshModsAsync(keepSelectedFolderPath: lastInstalledFolder);

        if (errorMessages.Count > 0)
        {
            var msg = "Một số tệp không thể cài đặt:\n\n" + string.Join("\n", errorMessages);
            if (summaryMessages.Count > 0)
                msg += "\n\nThành công:\n" + string.Join("\n", summaryMessages.Select(s => "• " + s));

            await StardewMessageDialog.ShowInfoAsync(this, "Kết quả cài đặt Mod", msg);
            SetStatusMessage("Hoàn tất cài đặt (có một số tệp lỗi).");
        }
        else if (summaryMessages.Count > 0)
        {
            SetStatusMessage(summaryMessages.Last());
        }
    }

    private bool AskConfirmOnUiThread(string title, string message, string yesText, string noText)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
            await StardewMessageDialog.ShowConfirmAsync(this, title, message, yesText, noText))
            .GetAwaiter()
            .GetResult();
    }

    private void OnWindowDragOver(object? sender, DragEventArgs e)
    {
        var files = e.Data.GetFiles();
        var hasZip = files is not null && files.Any(f =>
        {
            var p = f.TryGetLocalPath();
            return !string.IsNullOrWhiteSpace(p) &&
                   string.Equals(Path.GetExtension(p), ".zip", StringComparison.OrdinalIgnoreCase);
        });

        e.DragEffects = hasZip ? DragDropEffects.Copy : DragDropEffects.None;
        DragOverlay.IsVisible = hasZip;
    }

    private void OnWindowDragLeave(object? sender, DragEventArgs e)
    {
        DragOverlay.IsVisible = false;
    }

    private async void OnWindowDrop(object? sender, DragEventArgs e)
    {
        DragOverlay.IsVisible = false;
        var files = e.Data.GetFiles();
        if (files is null)
            return;

        var zipPaths = files
            .Select(f => f.TryGetLocalPath())
            .Where(p => !string.IsNullOrWhiteSpace(p) &&
                        File.Exists(p) &&
                        string.Equals(Path.GetExtension(p), ".zip", StringComparison.OrdinalIgnoreCase))
            .Cast<string>()
            .ToArray();

        if (zipPaths.Length > 0)
            await InstallZipFilesAsync(zipPaths);
    }

    private async Task LaunchGameAsync()
    {
        var target = _gameLauncher.ResolveLaunchTarget(_settings.ModsFolderPath);
        if (target is null)
        {
            var (steamRoots, regGameFolders) = await Task.Run(() => _registryReader.ReadInstalledPaths());
            var quick = await Task.Run(() => _pathDetector.DetectQuick(steamRoots, regGameFolders));
            target = _gameLauncher.ResolveLaunchTarget(_settings.ModsFolderPath, quick.Select(q => q.GameFolderPath));
        }

        if (target is null)
        {
            var ask = await StardewMessageDialog.ShowConfirmAsync(
                this,
                "Chưa tìm thấy game",
                "Chưa tìm thấy tệp khởi chạy Stardew Valley (SMAPI hoặc bản gốc).\n\nBạn có muốn chạy 'Tự động tìm' để dò thư mục game ngay không?",
                yesText: "Tự động tìm",
                noText: "Đóng");

            if (ask)
                await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true);
            return;
        }

        if (!target.IsSmapi)
        {
            var runVanilla = await StardewMessageDialog.ShowConfirmAsync(
                this,
                "Chưa cài SMAPI",
                $"Không tìm thấy SMAPI trong:\n{target.GameFolderPath}\n\nNếu chạy trực tiếp bản gốc thì các mod sẽ KHÔNG được tải. Bạn vẫn muốn mở game chứ?",
                yesText: "Chạy bản gốc",
                noText: "Hủy");

            if (!runVanilla)
                return;
        }

        try
        {
            _gameLauncher.Launch(target);
            SetStatusMessage(target.IsSmapi
                ? "Đang khởi chạy Stardew Valley qua SMAPI..."
                : "Đang khởi chạy Stardew Valley (bản gốc)...");
        }
        catch (Exception ex)
        {
            SetStatusMessage($"Không thể khởi chạy game: {ex.Message}");
            await StardewMessageDialog.ShowInfoAsync(this, "Lỗi khởi chạy", $"Không thể khởi chạy game:\n{ex.Message}");
        }
    }

    private async Task OpenModsFolderAsync()
    {
        if (!string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            await OpenFolderSafeAsync(_settings.ModsFolderPath);
    }

    private async Task OpenFolderSafeAsync(string folderPath)
    {
        try
        {
            PlatformShellService.OpenFolder(folderPath);
        }
        catch (Exception ex)
        {
            await StardewMessageDialog.ShowInfoAsync(this, "Không thể mở thư mục", ex.Message);
        }
    }

    private void OpenUrlSafe(string url)
    {
        try
        {
            PlatformShellService.OpenUrl(url);
        }
        catch (Exception ex)
        {
            SetStatusMessage($"Không thể mở trình duyệt: {ex.Message}");
        }
    }

    private async Task CheckAppUpdateAsync(bool interactive)
    {
        if (_isCheckingAppUpdate)
            return;

        _isCheckingAppUpdate = true;
        BtnCheckAppUpdate.IsEnabled = false;
        if (interactive)
            SetStatusMessage("Đang kiểm tra phiên bản ứng dụng mới...");

        try
        {
            var result = await _appUpdateService.CheckForUpdateAsync(_currentAppVersion);
            _latestAppUpdate = result;

            if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
            {
                if (interactive)
                {
                    SetStatusMessage(result.ErrorMessage);
                    await StardewMessageDialog.ShowInfoAsync(this, "Kiểm tra cập nhật ứng dụng", result.ErrorMessage);
                }
                return;
            }

            if (result.IsUpdateAvailable)
            {
                var isSkipped = !interactive &&
                                string.Equals(_settings.SkippedAppVersion, result.LatestVersion, StringComparison.OrdinalIgnoreCase);

                if (!isSkipped)
                {
                    AppUpdateBannerText.Text = $"★ Đã có phiên bản Stardew Valley Mod Manager v{result.LatestVersion} (đang dùng v{_currentAppVersion})";
                    AppUpdateBanner.IsVisible = true;
                }

                SetStatusMessage($"Đã có phiên bản ứng dụng mới: v{result.LatestVersion}!");

                if (interactive)
                    await OpenAppUpdateDialogAsync();
            }
            else if (interactive)
            {
                AppUpdateBanner.IsVisible = false;
                SetStatusMessage($"Bạn đang sử dụng phiên bản mới nhất (v{_currentAppVersion}).");
                await StardewMessageDialog.ShowInfoAsync(
                    this,
                    "Ứng dụng đã là bản mới nhất",
                    $"Stardew Valley Mod Manager v{_currentAppVersion} hiện là phiên bản mới nhất.");
            }
        }
        finally
        {
            BtnCheckAppUpdate.IsEnabled = true;
            _isCheckingAppUpdate = false;
        }
    }

    private async Task OpenAppUpdateDialogAsync()
    {
        if (_latestAppUpdate is null || !_latestAppUpdate.IsUpdateAvailable)
        {
            await CheckAppUpdateAsync(interactive: true);
            return;
        }

        var dialog = new AppUpdateWindow(_appUpdateService, _latestAppUpdate);
        await dialog.ShowDialog(this);

        if (dialog.ShouldSkipThisVersion)
        {
            _settings.SkippedAppVersion = _latestAppUpdate.LatestVersion;
            SaveSettingsSilently();
            AppUpdateBanner.IsVisible = false;
            SetStatusMessage($"Đã bỏ qua thông báo cho phiên bản v{_latestAppUpdate.LatestVersion}.");
        }
        else if (dialog.ShouldCloseMainApp)
        {
            Close();
        }
    }

    private static string ResolveCurrentAppVersion()
    {
        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
            return AppUpdateService.NormalizeVersion(infoVer);

        var ver = asm.GetName().Version;
        return ver is not null ? AppUpdateService.NormalizeVersion(ver.ToString()) : CurrentAppVersion;
    }

    #endregion

    #region Helpers

    private static Border CreatePill(string text, string bgHex, string borderHex, string fgHex)
    {
        return new Border
        {
            Background = SolidColorBrush.Parse(bgHex),
            BorderBrush = SolidColorBrush.Parse(borderHex),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = SolidColorBrush.Parse(fgHex)
            }
        };
    }

    private static void SetBadgeColors(Border border, TextBlock label, string text, string bgHex, string borderHex, string fgHex)
    {
        border.Background = SolidColorBrush.Parse(bgHex);
        border.BorderBrush = SolidColorBrush.Parse(borderHex);
        label.Foreground = SolidColorBrush.Parse(fgHex);
        label.Text = text;
    }

    private static void SetButtonVariant(Button btn, string variant)
    {
        btn.Classes.Remove("gold");
        btn.Classes.Remove("wood");
        btn.Classes.Remove("parchment");
        btn.Classes.Remove("leaf");
        btn.Classes.Remove("berry");
        btn.Classes.Add(variant);
    }

    private static void SetChipActive(Button btn, bool active)
    {
        btn.Classes.Remove("chip");
        btn.Classes.Remove("chip-active");
        btn.Classes.Add(active ? "chip-active" : "chip");
    }

    private static string FormatDependencyLine(
        string uniqueId,
        string? minVersion,
        bool isRequired,
        bool isHost,
        List<DependencyIssue> issues)
    {
        var issue = issues.FirstOrDefault(i =>
            string.Equals(i.RequiredUniqueId, uniqueId, StringComparison.OrdinalIgnoreCase));

        var status = issue?.Kind switch
        {
            DependencyIssueKind.Missing => "[Chưa cài]",
            DependencyIssueKind.Disabled => "[Đang tắt]",
            _ => "[Đã bật]"
        };

        var suffix = isHost ? " (Content Pack)" : isRequired ? "" : " (Tùy chọn)";
        var ver = !string.IsNullOrWhiteSpace(minVersion) ? $" >= {minVersion}" : "";
        return $"{status} {uniqueId}{ver}{suffix}";
    }

    private void SetStatusMessage(string message) => StatusMessageText.Text = message;

    private void SaveSettingsSilently()
    {
        try
        {
            _settingsService.Save(_settings);
        }
        catch
        {
            // Bỏ qua lỗi ghi cài đặt tạm thời
        }
    }

    private void CleanupResources()
    {
        _discoverLoadCts?.Cancel();
        _discoverLoadCts?.Dispose();
        _thumbLoadCts?.Cancel();
        _thumbLoadCts?.Dispose();
        _previewLoadCts?.Cancel();
        _previewLoadCts?.Dispose();

        foreach (var b in _thumbCache.Values) b.Dispose();
        _thumbCache.Clear();
        foreach (var b in _previewCache.Values) b.Dispose();
        _previewCache.Clear();
    }

    #endregion
}
