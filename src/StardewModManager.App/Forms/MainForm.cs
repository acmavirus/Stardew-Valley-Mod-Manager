using System.Diagnostics;
using Microsoft.VisualBasic.FileIO;
using StardewModManager.App.Controls;
using StardewModManager.App.Services;
using StardewModManager.App.Theme;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.App.Forms;

public sealed class MainForm : Form
{
    private readonly SettingsService _settingsService;
    private readonly ModsPathDetector _pathDetector;
    private readonly WindowsGameRegistryReader _registryReader;
    private readonly ModScannerService _scannerService;
    private readonly ModManagementService _managementService;
    private readonly ModZipInstallerService _zipInstallerService;
    private readonly EnvConfigLoader _envConfig;
    private readonly NexusModsService _nexusService;
    private readonly GameLauncherService _gameLauncher;

    private AppSettings _settings = new();
    private List<ModEntry> _allMods = new();
    private List<ModEntry> _filteredMods = new();
    private ModStatusFilter _activeFilter = ModStatusFilter.All;
    private bool _isLoading;
    private bool _isAutoDetecting;
    private bool _isDiscoverTabActive;
    private string? _lastScanError;

    // Header & Tab bar
    private Panel _headerPanel = null!;
    private Label _modsPathLabel = null!;
    private StardewButton _btnPlayGame = null!;
    private StardewButton _btnAutoDetect = null!;
    private StardewButton _btnBrowseMods = null!;
    private StardewButton _btnOpenModsFolder = null!;
    private StardewButton _btnRefresh = null!;
    private readonly ToolTip _toolTip = new();

    private Panel _tabBarPanel = null!;
    private StardewButton _btnTabInstalled = null!;
    private StardewButton _btnTabDiscover = null!;
    private Panel _installedModsHost = null!;
    private NexusDiscoverView _nexusDiscoverView = null!;

    // Toolbar
    private StardewSearchBox _searchBox = null!;
    private ComboBox _sortCombo = null!;
    private StardewButton _btnCheckUpdates = null!;
    private StardewButton _btnInstallZip = null!;
    private StardewButton _btnFilterAll = null!;
    private StardewButton _btnFilterEnabled = null!;
    private StardewButton _btnFilterDisabled = null!;
    private StardewButton _btnFilterWarnings = null!;

    // Left panel (List)
    private Label _listCountLabel = null!;
    private ModListControl _modList = null!;
    private Panel _listStatePanel = null!;
    private Label _listStateTitle = null!;
    private Label _listStateDescription = null!;
    private StardewButton _listStateActionBtn = null!;
    private Action? _listStateAction;

    // Right panel (Details)
    private Panel _detailScrollHost = null!;
    private Panel _detailEmptyPanel = null!;
    private FlowLayoutPanel _detailStack = null!;
    private Label _detailNameLabel = null!;
    private Label _detailSubLabel = null!;
    private Label _detailStatusLabel = null!;
    private StardewButton _btnDetailToggle = null!;
    private StardewButton _btnDetailUpdate = null!;
    private StardewButton _btnDetailOpenFolder = null!;
    private StardewButton _btnDetailDelete = null!;
    private Panel _detailWarningBox = null!;
    private Label _detailWarningText = null!;
    private Label _detailDescriptionText = null!;
    private Label _detailMetaUniqueId = null!;
    private Label _detailMetaType = null!;
    private Label _detailMetaMinApi = null!;
    private Label _detailMetaFolder = null!;
    private Label _detailMetaPath = null!;
    private Panel _detailDepsSection = null!;
    private Label _detailDepsText = null!;

    // Footer & Drag overlay
    private Panel _footerPanel = null!;
    private Label _statusMessageLabel = null!;
    private Label _statusStatsLabel = null!;
    private Panel _dragOverlay = null!;

    public MainForm()
    {
        _settingsService = new SettingsService();
        _pathDetector = new ModsPathDetector();
        _registryReader = new WindowsGameRegistryReader();
        _scannerService = new ModScannerService();
        _managementService = new ModManagementService();
        _zipInstallerService = new ModZipInstallerService();
        _envConfig = new EnvConfigLoader();
        _nexusService = new NexusModsService(envConfig: _envConfig);
        _gameLauncher = new GameLauncherService();

        InitializeWindow();
        BuildLayout();
        Shown += async (_, _) => await LoadInitialStateAsync();
    }

    private void InitializeWindow()
    {
        Text = "Stardew Valley Mod Manager";
        MinimumSize = new Size(1100, 660);
        Size = new Size(1240, 760);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = StardewPalette.WoodBackdrop;
        Font = StardewFonts.Body;
        DoubleBuffered = true;
        AllowDrop = true;
        Icon = StardewGraphics.CreateAppIcon();

        DragEnter += MainForm_DragEnter;
        DragLeave += MainForm_DragLeave;
        DragDrop += MainForm_DragDrop;
    }

    private void BuildLayout()
    {
        // 1. Header gỗ phía trên
        _headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 76,
            BackColor = StardewPalette.WoodHeader,
            Padding = new Padding(16, 10, 16, 10)
        };
        _headerPanel.Paint += HeaderPanel_Paint;

        var titleLabel = new Label
        {
            Text = "Stardew Valley Mod Manager",
            Font = StardewFonts.BannerTitle,
            ForeColor = StardewPalette.InkOnWood,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(62, 11)
        };

        _modsPathLabel = new Label
        {
            Text = "Thư mục Mods: Chưa chọn",
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkOnWoodMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Location = new Point(64, 42),
            Size = new Size(640, 20),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        var headerActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            BackColor = StardewPalette.WoodHeader,
            Padding = new Padding(4, 10, 0, 0),
            FlowDirection = FlowDirection.LeftToRight
        };

        _btnPlayGame = new StardewButton
        {
            Text = "▶ Chơi game",
            Variant = StardewButtonVariant.LeafGreen,
            Width = 124,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnPlayGame.Click += async (_, _) => await LaunchGameAsync();

        _btnAutoDetect = new StardewButton
        {
            Text = "Tự động tìm",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 116,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnAutoDetect.Click += async (_, _) => await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true);

        _btnBrowseMods = new StardewButton
        {
            Text = "Chọn thư mục...",
            Variant = StardewButtonVariant.Wood,
            Width = 138,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnBrowseMods.Click += (_, _) => ChooseModsFolder();

        _btnOpenModsFolder = new StardewButton
        {
            Text = "Mở thư mục",
            Variant = StardewButtonVariant.Wood,
            Width = 112,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnOpenModsFolder.Click += (_, _) => OpenModsFolderInExplorer();

        _btnRefresh = new StardewButton
        {
            Text = "Làm mới",
            Variant = StardewButtonVariant.Wood,
            Width = 92,
            Height = 34,
            Margin = new Padding(0)
        };
        _btnRefresh.Click += async (_, _) => await RefreshModsAsync();

        headerActions.Controls.AddRange(new Control[] { _btnPlayGame, _btnAutoDetect, _btnBrowseMods, _btnOpenModsFolder, _btnRefresh });
        _headerPanel.Controls.Add(titleLabel);
        _headerPanel.Controls.Add(_modsPathLabel);
        _headerPanel.Controls.Add(headerActions);
        _headerPanel.Resize += (_, _) =>
        {
            _modsPathLabel.Width = Math.Max(180, _headerPanel.ClientSize.Width - headerActions.Width - 90);
        };

        // 1b. Thanh chuyển Tab (Mod đã cài / Khám phá Mod trên Nexus Mods)
        _tabBarPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = StardewPalette.WoodBackdrop,
            Padding = new Padding(14, 8, 14, 2)
        };

        var tabFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            BackColor = StardewPalette.WoodBackdrop
        };

        _btnTabInstalled = new StardewButton
        {
            Text = "Mod đã cài (0)",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 156,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnTabInstalled.Click += async (_, _) => await SwitchTabAsync(showDiscover: false);

        _btnTabDiscover = new StardewButton
        {
            Text = "Khám phá Mod (Nexus Mods)",
            Variant = StardewButtonVariant.Wood,
            Width = 228,
            Height = 34,
            Margin = new Padding(0)
        };
        _btnTabDiscover.Click += async (_, _) => await SwitchTabAsync(showDiscover: true);

        tabFlow.Controls.Add(_btnTabInstalled);
        tabFlow.Controls.Add(_btnTabDiscover);
        _tabBarPanel.Controls.Add(tabFlow);

        // 2. Nội dung Tab 1: Mod đã cài
        _installedModsHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.WoodBackdrop
        };

        var toolbarOuter = new Panel
        {
            Dock = DockStyle.Top,
            Height = 106,
            BackColor = StardewPalette.WoodBackdrop,
            Padding = new Padding(14, 8, 14, 4)
        };

        var toolbarParchment = new ParchmentPanel
        {
            Dock = DockStyle.Fill,
            ParchmentColor = StardewPalette.ParchmentMain,
            Padding = new Padding(14, 10, 14, 10)
        };

        var toolbarGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        toolbarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        toolbarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        // Dòng 1: Search + Sort + Kiểm tra cập nhật + Cài Mod (.zip)
        var topRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = StardewPalette.ParchmentMain,
            Margin = new Padding(0)
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));

        _searchBox = new StardewSearchBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 10, 1)
        };
        _searchBox.SearchTextChanged += (_, _) => ApplyFilterAndRender();

        var sortLabel = new Label
        {
            Text = "Sắp xếp:",
            Font = StardewFonts.SmallBold,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 6, 0)
        };

        _sortCombo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = StardewFonts.Body,
            BackColor = StardewPalette.ParchmentLight,
            ForeColor = StardewPalette.InkPrimary,
            FlatStyle = FlatStyle.Flat,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 3, 10, 0)
        };
        _sortCombo.Items.AddRange(new object[]
        {
            "Tên A → Z",
            "Tên Z → A",
            "Tác giả A → Z",
            "Đang bật trước"
        });
        _sortCombo.SelectedIndex = 0;
        _sortCombo.SelectedIndexChanged += (_, _) =>
        {
            _settings.SortOption = GetSelectedSortOption();
            SaveSettingsSilently();
            ApplyFilterAndRender();
        };

        _btnCheckUpdates = new StardewButton
        {
            Text = "Kiểm tra cập nhật",
            Variant = StardewButtonVariant.Parchment,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 8, 1)
        };
        _btnCheckUpdates.Click += async (_, _) => await CheckModUpdatesAsync();

        _btnInstallZip = new StardewButton
        {
            Text = "+ Cài Mod (.zip)",
            Variant = StardewButtonVariant.PrimaryGold,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 0, 1)
        };
        _btnInstallZip.Click += async (_, _) => await BrowseAndInstallZipAsync();

        topRow.Controls.Add(_searchBox, 0, 0);
        topRow.Controls.Add(sortLabel, 1, 0);
        topRow.Controls.Add(_sortCombo, 2, 0);
        topRow.Controls.Add(_btnCheckUpdates, 3, 0);
        topRow.Controls.Add(_btnInstallZip, 4, 0);

        // Dòng 2: Filter chips + Gợi ý kéo-thả
        var filterRow = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 4, 0, 0)
        };

        var chipsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent
        };

        _btnFilterAll = CreateFilterChip("Tất cả (0)", ModStatusFilter.All);
        _btnFilterEnabled = CreateFilterChip("Đang bật (0)", ModStatusFilter.Enabled);
        _btnFilterDisabled = CreateFilterChip("Đang tắt (0)", ModStatusFilter.Disabled);
        _btnFilterWarnings = CreateFilterChip("Cảnh báo (0)", ModStatusFilter.Warnings);

        chipsFlow.Controls.AddRange(new Control[]
        {
            _btnFilterAll, _btnFilterEnabled, _btnFilterDisabled, _btnFilterWarnings
        });

        var dragHintLabel = new Label
        {
            Text = "Mẹo: Kéo thả tệp .zip vào cửa sổ để cài mod nhanh",
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Dock = DockStyle.Right,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 5, 0, 0)
        };

        filterRow.Controls.Add(chipsFlow);
        filterRow.Controls.Add(dragHintLabel);

        toolbarGrid.Controls.Add(topRow, 0, 0);
        toolbarGrid.Controls.Add(filterRow, 0, 1);
        toolbarParchment.Controls.Add(toolbarGrid);
        toolbarOuter.Controls.Add(toolbarParchment);

        // 3. Nội dung chính 2 cột (Trái: Danh sách Mod 60%, Phải: Chi tiết Mod 40%)
        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = StardewPalette.WoodBackdrop,
            Padding = new Padding(14, 6, 14, 10)
        };
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var leftPanel = BuildModListPanel();
        var rightPanel = BuildModDetailPanel();

        mainSplit.Controls.Add(leftPanel, 0, 0);
        mainSplit.Controls.Add(rightPanel, 1, 0);

        // 4. Footer gỗ trạng thái
        _footerPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            BackColor = StardewPalette.WoodFooter,
            Padding = new Padding(16, 0, 16, 0)
        };
        _footerPanel.Paint += FooterPanel_Paint;

        _statusMessageLabel = new Label
        {
            Text = "Sẵn sàng.",
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkOnWood,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        _statusStatsLabel = new Label
        {
            Text = "Tổng: 0  •  Đang bật: 0  •  Đang tắt: 0",
            Font = StardewFonts.SmallBold,
            ForeColor = StardewPalette.InkOnWoodMuted,
            BackColor = Color.Transparent,
            Dock = DockStyle.Right,
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(12, 9, 0, 0)
        };

        _footerPanel.Controls.Add(_statusMessageLabel);
        _footerPanel.Controls.Add(_statusStatsLabel);

        // 5. Lớp phủ khi kéo-thả tệp .zip
        _dragOverlay = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(245, 232, 190),
            Visible = false
        };
        _dragOverlay.Paint += (_, e) =>
        {
            StardewGraphics.DrawStardewParchmentFrame(e.Graphics, _dragOverlay.ClientRectangle, StardewPalette.ParchmentLight);
            using var dashPen = new Pen(StardewPalette.WoodMid, 3) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            var inner = Rectangle.Inflate(_dragOverlay.ClientRectangle, -28, -28);
            e.Graphics.DrawRectangle(dashPen, inner);
        };

        var dragOverlayText = new Label
        {
            Text = "Thả tệp .zip vào đây để cài đặt Mod\n(Hỗ trợ kéo thả một hoặc nhiều tệp .zip cùng lúc)",
            Font = StardewFonts.BannerTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };
        _dragOverlay.Controls.Add(dragOverlayText);

        _installedModsHost.Controls.Add(mainSplit);
        _installedModsHost.Controls.Add(toolbarOuter);

        // 2b. Nội dung Tab 2: Khám phá Mod (Nexus Mods qua api.thuc.app)
        _nexusDiscoverView = new NexusDiscoverView(
            _nexusService,
            SetStatusMessage)
        {
            Dock = DockStyle.Fill,
            Visible = false
        };

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.WoodBackdrop
        };
        contentHost.Controls.Add(_installedModsHost);
        contentHost.Controls.Add(_nexusDiscoverView);

        // Thứ tự thêm vào Controls để Dock hoạt động chính xác
        Controls.Add(contentHost);
        Controls.Add(_tabBarPanel);
        Controls.Add(_headerPanel);
        Controls.Add(_footerPanel);
        Controls.Add(_dragOverlay);
        _dragOverlay.BringToFront();

        EnableZipDragDropRecursive(this);
        UpdateFilterChipVisuals();
        UpdateTabButtonVisuals();
    }

    private ParchmentPanel BuildModListPanel()
    {
        var panel = new ParchmentPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(12)
        };

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = StardewPalette.ParchmentMain,
            Padding = new Padding(4, 2, 4, 4)
        };

        var title = new Label
        {
            Text = "Danh sách Mod",
            Font = StardewFonts.SectionTitle,
            ForeColor = StardewPalette.InkPrimary,
            AutoSize = true,
            Dock = DockStyle.Left
        };

        _listCountLabel = new Label
        {
            Text = "0 mod",
            Font = StardewFonts.SmallBold,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Dock = DockStyle.Right,
            Padding = new Padding(0, 4, 0, 0)
        };

        var divider = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = StardewPalette.DividerLine
        };

        header.Controls.Add(title);
        header.Controls.Add(_listCountLabel);
        header.Controls.Add(divider);

        var bodyHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.ParchmentMain,
            Padding = new Padding(0, 6, 0, 0)
        };

        _modList = new ModListControl
        {
            Dock = DockStyle.Fill
        };
        _modList.SelectedIndexChanged += (_, _) => UpdateDetailPanel();
        _modList.ModToggleRequested += async (_, mod) => await ToggleModAsync(mod);

        // Panel hiển thị trạng thái Loading / Empty / Error
        _listStatePanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.ParchmentMain,
            Visible = false
        };

        var stateInner = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        stateInner.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        _listStateTitle = new Label
        {
            Text = "",
            Font = StardewFonts.DetailTitle,
            ForeColor = StardewPalette.InkPrimary,
            AutoSize = true,
            Anchor = AnchorStyles.None,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(16, 0, 16, 8)
        };

        _listStateDescription = new Label
        {
            Text = "",
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkSecondary,
            MaximumSize = new Size(440, 0),
            AutoSize = true,
            Anchor = AnchorStyles.None,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(16, 0, 16, 16)
        };

        _listStateActionBtn = new StardewButton
        {
            Text = "Chọn thư mục Mods",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 176,
            Height = 36,
            Anchor = AnchorStyles.None,
            Visible = false
        };
        _listStateActionBtn.Click += (_, _) => _listStateAction?.Invoke();

        stateInner.Controls.Add(_listStateTitle, 0, 1);
        stateInner.Controls.Add(_listStateDescription, 0, 2);
        stateInner.Controls.Add(_listStateActionBtn, 0, 3);
        _listStatePanel.Controls.Add(stateInner);

        bodyHost.Controls.Add(_modList);
        bodyHost.Controls.Add(_listStatePanel);

        panel.Controls.Add(bodyHost);
        panel.Controls.Add(header);
        return panel;
    }

    private ParchmentPanel BuildModDetailPanel()
    {
        var panel = new ParchmentPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(6, 0, 0, 0),
            Padding = new Padding(12),
            ParchmentColor = StardewPalette.ParchmentCard
        };

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = StardewPalette.ParchmentCard,
            Padding = new Padding(4, 2, 4, 4)
        };

        var title = new Label
        {
            Text = "Chi tiết Mod",
            Font = StardewFonts.SectionTitle,
            ForeColor = StardewPalette.InkPrimary,
            AutoSize = true,
            Dock = DockStyle.Left
        };

        var divider = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = StardewPalette.DividerLine
        };

        header.Controls.Add(title);
        header.Controls.Add(divider);

        _detailScrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = StardewPalette.ParchmentCard,
            Padding = new Padding(4, 8, 4, 8)
        };

        _detailEmptyPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.ParchmentCard
        };
        _detailEmptyPanel.Controls.Add(new Label
        {
            Text = "Chọn một mod ở danh sách bên trái\nđể xem chi tiết và thao tác.",
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkSecondary,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        });

        _detailStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = StardewPalette.ParchmentCard,
            Location = new Point(4, 8),
            Visible = false
        };

        _detailNameLabel = new Label
        {
            Font = StardewFonts.DetailTitle,
            ForeColor = StardewPalette.InkPrimary,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        _detailSubLabel = new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };

        _detailStatusLabel = new Label
        {
            Font = StardewFonts.SmallBold,
            AutoSize = true,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(0, 0, 0, 12)
        };

        // Nhóm nút thao tác nhanh
        var actionBar = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 12)
        };

        _btnDetailToggle = new StardewButton
        {
            Text = "Tắt Mod",
            Variant = StardewButtonVariant.Parchment,
            Width = 104,
            Height = 32,
            Margin = new Padding(0, 0, 8, 6)
        };
        _btnDetailToggle.Click += async (_, _) =>
        {
            if (_modList.SelectedMod is { } mod)
                await ToggleModAsync(mod);
        };

        _btnDetailUpdate = new StardewButton
        {
            Text = "Tải bản mới",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 116,
            Height = 32,
            Margin = new Padding(0, 0, 8, 6),
            Visible = false
        };
        _btnDetailUpdate.Click += (_, _) =>
        {
            var url = _modList.SelectedMod?.AvailableUpdate?.UpdateUrl;
            if (!string.IsNullOrWhiteSpace(url))
                OpenUrlInBrowser(url);
        };

        _btnDetailOpenFolder = new StardewButton
        {
            Text = "Mở thư mục",
            Variant = StardewButtonVariant.Parchment,
            Width = 108,
            Height = 32,
            Margin = new Padding(0, 0, 8, 6)
        };
        _btnDetailOpenFolder.Click += (_, _) =>
        {
            if (_modList.SelectedMod is { } mod)
                OpenFolderInExplorer(mod.FolderPath);
        };

        _btnDetailDelete = new StardewButton
        {
            Text = "Gỡ cài đặt",
            Variant = StardewButtonVariant.BerryDanger,
            Width = 102,
            Height = 32,
            Margin = new Padding(0, 0, 0, 6)
        };
        _btnDetailDelete.Click += async (_, _) =>
        {
            if (_modList.SelectedMod is { } mod)
                await DeleteModAsync(mod);
        };

        actionBar.Controls.AddRange(new Control[] { _btnDetailToggle, _btnDetailUpdate, _btnDetailOpenFolder, _btnDetailDelete });

        // Hộp cảnh báo (lỗi manifest / thiếu phụ thuộc)
        _detailWarningBox = new Panel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = StardewPalette.AmberFill,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 12),
            Visible = false
        };
        _detailWarningBox.Paint += (_, e) =>
        {
            using var pen = new Pen(StardewPalette.AmberBorder, 1.5f);
            e.Graphics.DrawRectangle(pen, 0, 0, _detailWarningBox.Width - 1, _detailWarningBox.Height - 1);
        };

        _detailWarningText = new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.AmberText,
            AutoSize = true,
            Dock = DockStyle.Fill
        };
        _detailWarningBox.Controls.Add(_detailWarningText);

        // Mô tả
        var descHeader = CreateDetailSectionLabel("Mô tả");
        _detailDescriptionText = new Label
        {
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkPrimary,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 14)
        };

        // Thông tin chi tiết
        var metaHeader = CreateDetailSectionLabel("Thông tin chi tiết");
        _detailMetaUniqueId = CreateMetaLine();
        _detailMetaType = CreateMetaLine();
        _detailMetaMinApi = CreateMetaLine();
        _detailMetaFolder = CreateMetaLine();
        _detailMetaPath = CreateMetaLine();
        _detailMetaPath.Margin = new Padding(0, 2, 0, 14);

        // Phụ thuộc
        _detailDepsSection = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        var depsHeader = CreateDetailSectionLabel("Mod phụ thuộc");
        _detailDepsText = new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 8)
        };
        _detailDepsSection.Controls.Add(depsHeader);
        _detailDepsSection.Controls.Add(_detailDepsText);

        _detailStack.Controls.AddRange(new Control[]
        {
            _detailNameLabel,
            _detailSubLabel,
            _detailStatusLabel,
            actionBar,
            _detailWarningBox,
            descHeader,
            _detailDescriptionText,
            metaHeader,
            _detailMetaUniqueId,
            _detailMetaType,
            _detailMetaMinApi,
            _detailMetaFolder,
            _detailMetaPath,
            _detailDepsSection
        });

        _detailScrollHost.Resize += (_, _) => UpdateDetailWrapWidths();
        _detailScrollHost.Controls.Add(_detailStack);
        _detailScrollHost.Controls.Add(_detailEmptyPanel);

        panel.Controls.Add(_detailScrollHost);
        panel.Controls.Add(header);
        return panel;
    }

    private StardewButton CreateFilterChip(string text, ModStatusFilter filter)
    {
        var btn = new StardewButton
        {
            Text = text,
            Variant = StardewButtonVariant.FilterChip,
            Height = 28,
            AutoSize = false,
            Width = 112,
            Font = StardewFonts.SmallBold,
            Margin = new Padding(0, 0, 6, 0)
        };
        btn.Click += (_, _) =>
        {
            _activeFilter = filter;
            UpdateFilterChipVisuals();
            ApplyFilterAndRender();
        };
        return btn;
    }

    private static Label CreateDetailSectionLabel(string text)
    {
        return new Label
        {
            Text = text,
            Font = StardewFonts.BodyBold,
            ForeColor = StardewPalette.WoodOuter,
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 2)
        };
    }

    private static Label CreateMetaLine()
    {
        return new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 2)
        };
    }

    private void UpdateDetailWrapWidths()
    {
        var maxWidth = Math.Max(200, _detailScrollHost.ClientSize.Width - 28);
        _detailStack.MaximumSize = new Size(maxWidth + 8, 0);
        _detailNameLabel.MaximumSize = new Size(maxWidth, 0);
        _detailSubLabel.MaximumSize = new Size(maxWidth, 0);
        _detailWarningBox.MaximumSize = new Size(maxWidth, 0);
        _detailWarningText.MaximumSize = new Size(maxWidth - 22, 0);
        _detailDescriptionText.MaximumSize = new Size(maxWidth, 0);
        _detailMetaUniqueId.MaximumSize = new Size(maxWidth, 0);
        _detailMetaType.MaximumSize = new Size(maxWidth, 0);
        _detailMetaMinApi.MaximumSize = new Size(maxWidth, 0);
        _detailMetaFolder.MaximumSize = new Size(maxWidth, 0);
        _detailMetaPath.MaximumSize = new Size(maxWidth, 0);
        _detailDepsText.MaximumSize = new Size(maxWidth, 0);
    }

    private void HeaderPanel_Paint(object? sender, PaintEventArgs e)
    {
        StardewGraphics.DrawWoodBanner(e.Graphics, _headerPanel.ClientRectangle, StardewPalette.WoodHeader);
        StardewGraphics.DrawStarEmblem(e.Graphics, new Rectangle(16, 16, 38, 38));
    }

    private void FooterPanel_Paint(object? sender, PaintEventArgs e)
    {
        StardewGraphics.DrawWoodBanner(e.Graphics, _footerPanel.ClientRectangle, StardewPalette.WoodFooter, drawBottomBorder: false);
        using var topPen = new Pen(StardewPalette.WoodDarkBorder, 2);
        using var highlightPen = new Pen(StardewPalette.WoodBevelLight, 1);
        e.Graphics.DrawLine(topPen, 0, 0, _footerPanel.Width, 0);
        e.Graphics.DrawLine(highlightPen, 0, 2, _footerPanel.Width, 2);
    }

    private async Task LoadInitialStateAsync()
    {
        _settings = _settingsService.Load();

        // Khôi phục chế độ sắp xếp đã lưu
        _sortCombo.SelectedIndex = _settings.SortOption switch
        {
            ModSortOption.NameDesc => 1,
            ModSortOption.AuthorAsc => 2,
            ModSortOption.StatusEnabledFirst => 3,
            _ => 0
        };

        // Nếu chưa có đường dẫn lưu trữ (hoặc thư mục không còn tồn tại), tự động tìm nhanh thư mục game/Mods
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
                // Tìm thấy thư mục game nhưng chưa có thư mục Mods -> vẫn thông báo cho người dùng
                SetStatusMessage($"Tìm thấy thư mục game tại \"{quickResults[0].GameFolderPath}\" (chưa có thư mục Mods). Nhấn 'Tự động tìm' để tạo và kết nối.");
            }
        }

        UpdateModsPathDisplay();
        await RefreshModsAsync();
        _ = CheckAppVersionSilentlyAsync();
    }

    private void UpdateModsPathDisplay()
    {
        var hasValidPath = !string.IsNullOrWhiteSpace(_settings.ModsFolderPath) &&
                           Directory.Exists(_settings.ModsFolderPath);

        _modsPathLabel.Text = hasValidPath
            ? $"Thư mục Mods: {_settings.ModsFolderPath}"
            : "Thư mục Mods: Chưa chọn thư mục hợp lệ";

        _toolTip.SetToolTip(_modsPathLabel, hasValidPath ? _settings.ModsFolderPath : "Nhấn 'Chọn thư mục...' để trỏ đến thư mục Mods của Stardew Valley.");
        _btnOpenModsFolder.Enabled = hasValidPath;
        _btnInstallZip.Enabled = hasValidPath;

        var target = _gameLauncher.ResolveLaunchTarget(_settings.ModsFolderPath);
        _toolTip.SetToolTip(
            _btnPlayGame,
            target is null
                ? "Khởi chạy Stardew Valley (tự động tìm thư mục game nếu chưa chọn)"
                : target.IsSmapi
                    ? $"Khởi chạy qua SMAPI ({target.ExecutablePath})"
                    : $"Khởi chạy bản gốc ({target.ExecutablePath})");
    }

    private async Task RefreshModsAsync(string? keepSelectedFolderPath = null)
    {
        var path = _settings.ModsFolderPath;
        _lastScanError = null;

        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            _allMods = new List<ModEntry>();
            _filteredMods = new List<ModEntry>();
            _isLoading = false;
            UpdateCountsAndChips();
            RenderListState();
            UpdateDetailPanel();
            return;
        }

        _isLoading = true;
        SetStatusMessage("Đang quét thư mục Mods...");
        RenderListState();

        try
        {
            var scanned = await Task.Run(() => _scannerService.ScanMods(path));
            _allMods = scanned;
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
            _isLoading = false;
        }

        UpdateCountsAndChips();
        ApplyFilterAndRender(keepSelectedFolderPath);
    }

    private void ApplyFilterAndRender(string? keepSelectedFolderPath = null)
    {
        var selectedBefore = keepSelectedFolderPath ?? _modList.SelectedMod?.FolderPath;

        var options = new ModFilterOptions
        {
            SearchText = _searchBox.SearchText,
            StatusFilter = _activeFilter,
            SortBy = GetSelectedSortOption()
        };

        _filteredMods = _managementService.ApplyFilterAndSort(_allMods, options);
        _modList.SetMods(_filteredMods, selectedBefore);
        _listCountLabel.Text = $"Hiển thị {_filteredMods.Count} / {_allMods.Count} mod";

        RenderListState();
        UpdateDetailPanel();
    }

    private void RenderListState()
    {
        if (_isLoading)
        {
            ShowListState(
                "Đang quét thư mục Mods...",
                "Vui lòng đợi trong giây lát trong khi ứng dụng đọc thông tin manifest.json.",
                null,
                null);
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath) || !Directory.Exists(_settings.ModsFolderPath))
        {
            ShowListState(
                "Chưa chọn thư mục Mods",
                "Ứng dụng có thể tự động quét Registry, Steam, GOG, Xbox, SMAPI Log và các ổ đĩa để tìm Stardew Valley,\nhoặc bạn có thể nhấn 'Chọn thư mục...' ở góc trên để chọn thủ công.",
                "Tự động tìm game",
                async () => await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true));
            return;
        }

        if (!string.IsNullOrWhiteSpace(_lastScanError))
        {
            ShowListState(
                "Không thể đọc thư mục Mods",
                _lastScanError,
                "Thử lại",
                async () => await RefreshModsAsync());
            return;
        }

        if (_allMods.Count == 0)
        {
            ShowListState(
                "Thư mục Mods đang trống",
                "Chưa tìm thấy mod nào có tệp manifest.json trong thư mục này.\nBạn có thể kéo thả tệp .zip vào cửa sổ hoặc nhấn '+ Cài Mod (.zip)' để cài đặt.",
                "+ Cài Mod (.zip)",
                async () => await BrowseAndInstallZipAsync());
            return;
        }

        if (_filteredMods.Count == 0)
        {
            ShowListState(
                "Không tìm thấy mod phù hợp",
                "Không có mod nào khớp với từ khóa tìm kiếm hoặc bộ lọc bạn đang chọn.",
                "Xóa bộ lọc",
                () =>
                {
                    _searchBox.SearchText = string.Empty;
                    _activeFilter = ModStatusFilter.All;
                    UpdateFilterChipVisuals();
                    ApplyFilterAndRender();
                });
            return;
        }

        _listStatePanel.Visible = false;
        _modList.Visible = true;
    }

    private void ShowListState(string title, string description, string? buttonText, Action? action)
    {
        _listStateTitle.Text = title;
        _listStateDescription.Text = description;
        _listStateAction = action;

        if (!string.IsNullOrWhiteSpace(buttonText) && action is not null)
        {
            _listStateActionBtn.Text = buttonText;
            _listStateActionBtn.Visible = true;
        }
        else
        {
            _listStateActionBtn.Visible = false;
        }

        _modList.Visible = false;
        _listStatePanel.Visible = true;
        _listStatePanel.BringToFront();
    }

    private void UpdateDetailPanel()
    {
        var mod = _modList.SelectedMod;
        if (mod is null || !_modList.Visible)
        {
            _detailStack.Visible = false;
            _detailEmptyPanel.Visible = true;
            return;
        }

        _detailEmptyPanel.Visible = false;
        _detailStack.Visible = true;
        UpdateDetailWrapWidths();

        _detailNameLabel.Text = mod.DisplayName;
        _detailSubLabel.Text = $"Phiên bản {mod.DisplayVersion}   •   Tác giả: {mod.DisplayAuthor}";

        if (mod.HasManifestError)
        {
            _detailStatusLabel.Text = "● Lỗi manifest.json";
            _detailStatusLabel.BackColor = StardewPalette.BerryFill;
            _detailStatusLabel.ForeColor = StardewPalette.BerryText;
        }
        else if (mod.IsEnabled)
        {
            _detailStatusLabel.Text = "● Đang bật (SMAPI sẽ tải mod này)";
            _detailStatusLabel.BackColor = StardewPalette.LeafFill;
            _detailStatusLabel.ForeColor = StardewPalette.LeafText;
        }
        else if (mod.IsDisabledByParent)
        {
            _detailStatusLabel.Text = "● Đang tắt (theo thư mục cha)";
            _detailStatusLabel.BackColor = StardewPalette.StoneFill;
            _detailStatusLabel.ForeColor = StardewPalette.StoneText;
        }
        else
        {
            _detailStatusLabel.Text = "● Đang tắt (SMAPI bỏ qua thư mục có dấu chấm)";
            _detailStatusLabel.BackColor = StardewPalette.StoneFill;
            _detailStatusLabel.ForeColor = StardewPalette.StoneText;
        }

        _btnDetailToggle.Text = mod.IsEnabled ? "Tắt Mod" : "Bật Mod";
        _btnDetailToggle.Variant = mod.IsEnabled ? StardewButtonVariant.Parchment : StardewButtonVariant.LeafGreen;
        _btnDetailToggle.Enabled = !mod.IsDisabledByParent;

        var hasUpdate = mod.AvailableUpdate?.HasUpdate == true;
        _btnDetailUpdate.Visible = hasUpdate && !string.IsNullOrWhiteSpace(mod.AvailableUpdate?.UpdateUrl);
        if (hasUpdate)
            _btnDetailUpdate.Text = $"Cập nhật v{mod.AvailableUpdate!.LatestVersion}";

        // Cảnh báo
        var warnings = new List<string>();
        if (mod.HasManifestError && !string.IsNullOrWhiteSpace(mod.ManifestErrorMessage))
            warnings.Add($"• {mod.ManifestErrorMessage}");
        if (mod.IsDisabledByParent)
            warnings.Add("• Thư mục cha của mod này đang có dấu chấm (.) ở đầu tên. Hãy đổi tên thư mục cha để bật.");

        foreach (var issue in mod.DependencyIssues.Where(d => d.IsRequired))
        {
            var role = issue.IsContentPackHost ? "Mod nền (ContentPackFor)" : "Mod phụ thuộc";
            var reason = issue.Kind == DependencyIssueKind.Missing ? "chưa được cài đặt" : "đang bị tắt";
            warnings.Add($"• {role} \"{issue.RequiredUniqueId}\" {reason}.");
        }

        if (warnings.Count > 0)
        {
            _detailWarningText.Text = string.Join(Environment.NewLine, warnings);
            _detailWarningBox.BackColor = mod.HasManifestError ? StardewPalette.BerryFill : StardewPalette.AmberFill;
            _detailWarningText.ForeColor = mod.HasManifestError ? StardewPalette.BerryText : StardewPalette.AmberText;
            _detailWarningBox.Visible = true;
        }
        else
        {
            _detailWarningBox.Visible = false;
        }

        _detailDescriptionText.Text = !string.IsNullOrWhiteSpace(mod.Manifest?.Description)
            ? mod.Manifest.Description.Trim()
            : "Mod này không có mô tả trong manifest.json.";

        _detailMetaUniqueId.Text = $"Mã định danh (UniqueID): {(string.IsNullOrWhiteSpace(mod.UniqueId) ? "Không có" : mod.UniqueId)}";
        _detailMetaType.Text = mod.IsContentPack
            ? $"Loại: Gói nội dung (Content Pack) cho {mod.Manifest!.ContentPackFor!.UniqueID}"
            : !string.IsNullOrWhiteSpace(mod.Manifest?.EntryDll)
                ? $"Loại: SMAPI Mod ({mod.Manifest.EntryDll})"
                : "Loại: SMAPI Mod";
        _detailMetaMinApi.Text = $"SMAPI tối thiểu: {(!string.IsNullOrWhiteSpace(mod.Manifest?.MinimumApiVersion) ? mod.Manifest.MinimumApiVersion : "Không yêu cầu")}";
        _detailMetaFolder.Text = $"Thư mục: {mod.RelativePath}";
        _detailMetaPath.Text = $"Đường dẫn: {mod.FolderPath}";

        // Danh sách phụ thuộc
        var depLines = new List<string>();
        if (mod.Manifest?.ContentPackFor is { } host && !string.IsNullOrWhiteSpace(host.UniqueID))
        {
            depLines.Add(FormatDependencyLine(host.UniqueID, host.MinimumVersion, isRequired: true, isHost: true, mod.DependencyIssues));
        }

        if (mod.Manifest?.Dependencies is { Count: > 0 } deps)
        {
            foreach (var dep in deps)
            {
                if (string.IsNullOrWhiteSpace(dep.UniqueID))
                    continue;
                depLines.Add(FormatDependencyLine(dep.UniqueID, dep.MinimumVersion, dep.IsRequired, isHost: false, mod.DependencyIssues));
            }
        }

        _detailDepsText.Text = depLines.Count > 0
            ? string.Join(Environment.NewLine, depLines)
            : "Không yêu cầu mod phụ thuộc nào.";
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

        var suffix = isHost
            ? " (Content Pack)"
            : isRequired ? "" : " (Tùy chọn)";

        var ver = !string.IsNullOrWhiteSpace(minVersion) ? $" >= {minVersion}" : "";
        return $"{status} {uniqueId}{ver}{suffix}";
    }

    private void UpdateCountsAndChips()
    {
        var total = _allMods.Count;
        var enabled = _allMods.Count(m => m.IsEnabled);
        var disabled = total - enabled;
        var warnings = _allMods.Count(m => m.HasRequiredWarnings);

        _btnFilterAll.Text = $"Tất cả ({total})";
        _btnFilterEnabled.Text = $"Đang bật ({enabled})";
        _btnFilterDisabled.Text = $"Đang tắt ({disabled})";
        _btnFilterWarnings.Text = $"Cảnh báo ({warnings})";
        _btnTabInstalled.Text = $"Mod đã cài ({total})";
        _nexusDiscoverView.UpdateInstalledNexusIds(NexusModsService.ExtractInstalledNexusIds(_allMods));

        _statusStatsLabel.Text = warnings > 0
            ? $"Tổng: {total}  •  Đang bật: {enabled}  •  Đang tắt: {disabled}  •  Cảnh báo: {warnings}"
            : $"Tổng: {total}  •  Đang bật: {enabled}  •  Đang tắt: {disabled}";
    }

    private void UpdateFilterChipVisuals()
    {
        _btnFilterAll.Variant = _activeFilter == ModStatusFilter.All
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _btnFilterEnabled.Variant = _activeFilter == ModStatusFilter.Enabled
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _btnFilterDisabled.Variant = _activeFilter == ModStatusFilter.Disabled
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _btnFilterWarnings.Variant = _activeFilter == ModStatusFilter.Warnings
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
    }

    private ModSortOption GetSelectedSortOption()
    {
        return _sortCombo.SelectedIndex switch
        {
            1 => ModSortOption.NameDesc,
            2 => ModSortOption.AuthorAsc,
            3 => ModSortOption.StatusEnabledFirst,
            _ => ModSortOption.NameAsc
        };
    }

    private async Task AutoDetectGameFolderAsync(bool allowDeepScan, bool interactive)
    {
        if (_isAutoDetecting)
            return;

        _isAutoDetecting = true;
        _btnAutoDetect.Enabled = false;
        UseWaitCursor = true;

        try
        {
            SetStatusMessage("Đang tìm thư mục Stardew Valley từ Steam, GOG, Xbox, Registry và SMAPI Log...");
            var (steamRoots, regGameFolders) = await Task.Run(() => _registryReader.ReadInstalledPaths());
            var results = await Task.Run(() => _pathDetector.DetectQuick(steamRoots, regGameFolders));

            if (results.Count == 0 && allowDeepScan)
            {
                var progress = new Progress<string>(dir =>
                {
                    SetStatusMessage($"Đang quét ổ đĩa tìm Stardew Valley: {dir}");
                });
                results = await _pathDetector.DeepScanDrivesAsync(progress);
            }

            if (results.Count == 0)
            {
                SetStatusMessage("Không tìm thấy thư mục Stardew Valley trên máy.");
                if (interactive)
                {
                    var pickManual = MessageBox.Show(
                        this,
                        "Không tìm thấy thư mục cài đặt Stardew Valley (đã kiểm tra Steam, GOG, Xbox, Registry, SMAPI Log và quét các ổ đĩa).\n\nBạn có muốn chọn thư mục game hoặc thư mục Mods thủ công không?",
                        "Không tìm thấy Stardew Valley",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);

                    if (pickManual == DialogResult.Yes)
                        ChooseModsFolder();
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
                using var picker = new GameFolderPickerDialog(results);
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedResult is null)
                {
                    SetStatusMessage("Đã hủy chọn thư mục game.");
                    return;
                }
                chosen = picker.SelectedResult;
            }

            if (!chosen.ModsFolderExists)
            {
                var createMods = MessageBox.Show(
                    this,
                    $"Đã tìm thấy Stardew Valley tại:\n{chosen.GameFolderPath}\n\nThư mục \"Mods\" chưa tồn tại trong thư mục game này. Bạn có muốn tạo thư mục \"Mods\" ngay bây giờ không?",
                    "Tìm thấy thư mục game",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (createMods != DialogResult.Yes)
                {
                    SetStatusMessage("Đã tìm thấy thư mục game nhưng chưa tạo thư mục Mods.");
                    return;
                }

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
            SetStatusMessage($"Lỗi khi tự động tìm thư mục game: {ex.Message}");
            if (interactive)
            {
                MessageBox.Show(this, $"Lỗi khi tự động tìm thư mục game:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            UseWaitCursor = false;
            _btnAutoDetect.Enabled = true;
            _isAutoDetecting = false;
        }
    }

    private async void ChooseModsFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Chọn thư mục Stardew Valley hoặc thư mục Mods bên trong",
            UseDescriptionForTitle = true,
            InitialDirectory = Directory.Exists(_settings.ModsFolderPath)
                ? _settings.ModsFolderPath!
                : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        var selectedPath = dialog.SelectedPath;

        // Nếu người dùng chọn thư mục gốc của game thay vì thư mục Mods, tự động nhận diện thư mục Mods bên trong
        if (ModsPathDetector.IsValidStardewGameFolder(selectedPath))
        {
            var innerMods = Path.Combine(selectedPath, "Mods");
            if (Directory.Exists(innerMods))
            {
                selectedPath = innerMods;
            }
            else
            {
                var createInner = MessageBox.Show(
                    this,
                    $"Bạn đã chọn thư mục cài đặt Stardew Valley:\n{selectedPath}\n\nThư mục \"Mods\" chưa tồn tại bên trong. Bạn có muốn tạo và sử dụng \"{innerMods}\" không?",
                    "Nhận diện thư mục game",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (createInner == DialogResult.Yes)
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
        _ = CheckAppVersionSilentlyAsync();
    }

    private async Task ToggleModAsync(ModEntry mod)
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            return;

        var result = _managementService.ToggleMod(mod, _settings.ModsFolderPath);
        if (!result.Success)
        {
            SetStatusMessage(result.Message);
            MessageBox.Show(this, result.Message, "Không thể đổi trạng thái mod", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetStatusMessage(result.Message);
        await RefreshModsAsync(keepSelectedFolderPath: result.UpdatedFolderPath);
    }

    private async Task DeleteModAsync(ModEntry mod)
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            return;

        var confirm = MessageBox.Show(
            this,
            $"Bạn có chắc muốn gỡ cài đặt mod \"{mod.DisplayName}\"?\n\nThư mục mod sẽ được chuyển vào Thùng rác Windows (Recycle Bin) để bạn có thể khôi phục khi cần.",
            "Xác nhận gỡ cài đặt mod",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (confirm != DialogResult.Yes)
            return;

        var result = _managementService.DeleteMod(
            mod,
            _settings.ModsFolderPath,
            folderPath => FileSystem.DeleteDirectory(
                folderPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin));

        if (!result.Success)
        {
            SetStatusMessage(result.Message);
            MessageBox.Show(this, result.Message, "Không thể gỡ cài đặt", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        SetStatusMessage(result.Message);
        await RefreshModsAsync();
    }

    private async Task BrowseAndInstallZipAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.ModsFolderPath) || !Directory.Exists(_settings.ModsFolderPath))
        {
            MessageBox.Show(
                this,
                "Vui lòng chọn thư mục Mods hợp lệ trước khi cài đặt mod.",
                "Chưa chọn thư mục Mods",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Chọn tệp mod (.zip) để cài đặt",
            Filter = "Tệp nén Mod (*.zip)|*.zip",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.FileNames.Length == 0)
            return;

        await InstallZipFilesAsync(dialog.FileNames);
    }

    private async Task InstallZipFilesAsync(string[] zipFiles)
    {
        var modsRoot = _settings.ModsFolderPath;
        if (string.IsNullOrWhiteSpace(modsRoot) || !Directory.Exists(modsRoot))
        {
            MessageBox.Show(
                this,
                "Vui lòng chọn thư mục Mods hợp lệ trước khi cài đặt mod.",
                "Chưa chọn thư mục Mods",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        UseWaitCursor = true;
        _btnInstallZip.Enabled = false;
        var summaryMessages = new List<string>();
        var errorMessages = new List<string>();
        string? lastInstalledFolder = null;

        try
        {
            foreach (var zipFile in zipFiles)
            {
                SetStatusMessage($"Đang cài đặt \"{Path.GetFileName(zipFile)}\"...");

                var result = await Task.Run(() => _zipInstallerService.InstallFromZip(
                    zipFile,
                    modsRoot,
                    existingFolderName => ConfirmOverwriteOnUiThread(existingFolderName),
                    xnbCount => ConfirmConvertXnbOnUiThread(Path.GetFileName(zipFile), xnbCount)));

                if (result.Status == ModInstallStatus.SmapiInstallerDetected &&
                    !string.IsNullOrWhiteSpace(result.SmapiInstallerBatPath))
                {
                    UseWaitCursor = false;
                    var runInstaller = MessageBox.Show(
                        this,
                        $"Tệp \"{Path.GetFileName(zipFile)}\" là bộ cài đặt SMAPI (công cụ nền để chạy mod), không phải mod thường để chép vào thư mục Mods.\n\nBạn có muốn mở trình cài đặt SMAPI (install on Windows.bat) ngay bây giờ để cài SMAPI vào game không?",
                        "Phát hiện bộ cài đặt SMAPI",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Information);

                    if (runInstaller == DialogResult.Yes)
                    {
                        await RunSmapiInstallerAsync(result.SmapiInstallerBatPath);
                        summaryMessages.Add("Đã chạy trình cài đặt SMAPI.");
                    }
                    else
                    {
                        summaryMessages.Add("Đã hủy chạy trình cài đặt SMAPI.");
                    }
                    UseWaitCursor = true;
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
            UseWaitCursor = false;
            _btnInstallZip.Enabled = true;
        }

        await RefreshModsAsync(keepSelectedFolderPath: lastInstalledFolder);

        if (errorMessages.Count > 0)
        {
            var msg = "Một số tệp không thể cài đặt:\n\n" + string.Join("\n", errorMessages);
            if (summaryMessages.Count > 0)
                msg += "\n\nThành công:\n" + string.Join("\n", summaryMessages.Select(s => "• " + s));

            MessageBox.Show(this, msg, "Kết quả cài đặt Mod", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            SetStatusMessage("Hoàn tất cài đặt (có một số tệp lỗi).");
        }
        else if (summaryMessages.Count > 0)
        {
            SetStatusMessage(summaryMessages.Last());
        }
    }

    private async Task RunSmapiInstallerAsync(string batFilePath)
    {
        try
        {
            SetStatusMessage("Đang mở trình cài đặt SMAPI... Hãy làm theo hướng dẫn trên cửa sổ lệnh.");
            var workingDir = Path.GetDirectoryName(batFilePath) ?? Path.GetTempPath();
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = batFilePath,
                WorkingDirectory = workingDir,
                UseShellExecute = true
            });

            if (process is not null)
                await process.WaitForExitAsync();

            UpdateModsPathDisplay();
            SetStatusMessage("Trình cài đặt SMAPI đã đóng. Đang cập nhật lại thư mục Mods...");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Không thể khởi chạy trình cài đặt SMAPI:\n{ex.Message}",
                "Lỗi mở trình cài đặt SMAPI",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private bool ConfirmConvertXnbOnUiThread(string zipFileName, int xnbFileCount)
    {
        if (InvokeRequired)
            return Invoke(() => ConfirmConvertXnbOnUiThread(zipFileName, xnbFileCount));

        var answer = MessageBox.Show(
            this,
            $"Tệp \"{zipFileName}\" là mod dạng XNB cũ ({xnbFileCount} tệp .xnb, chưa có manifest.json).\n\nBạn có muốn ứng dụng TỰ ĐỘNG chuyển đổi tệp này thành gói Content Patcher ([CP]) để cài an toàn vào thư mục Mods và bật/tắt bằng SMAPI không?",
            "Chuyển đổi mod XNB → Content Patcher",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        return answer == DialogResult.Yes;
    }

    private bool ConfirmOverwriteOnUiThread(string folderName)
    {
        if (InvokeRequired)
            return Invoke(() => ConfirmOverwriteOnUiThread(folderName));

        var answer = MessageBox.Show(
            this,
            $"Thư mục mod \"{folderName}\" đã tồn tại trong thư mục Mods.\n\nBạn có muốn ghi đè bản cũ bằng phiên bản trong tệp .zip không?",
            "Mod đã tồn tại",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        return answer == DialogResult.Yes;
    }

    private void EnableZipDragDropRecursive(Control root)
    {
        foreach (Control child in root.Controls)
        {
            if (child is TextBox or ComboBox)
                continue;

            child.AllowDrop = true;
            child.DragEnter += MainForm_DragEnter;
            child.DragLeave += MainForm_DragLeave;
            child.DragDrop += MainForm_DragDrop;

            if (child.HasChildren)
                EnableZipDragDropRecursive(child);
        }
    }

    private void MainForm_DragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true &&
            e.Data.GetData(DataFormats.FileDrop) is string[] files &&
            files.Any(f => string.Equals(Path.GetExtension(f), ".zip", StringComparison.OrdinalIgnoreCase)))
        {
            e.Effect = DragDropEffects.Copy;
            if (!_dragOverlay.Visible)
            {
                _dragOverlay.Visible = true;
                _dragOverlay.BringToFront();
            }
        }
        else
        {
            e.Effect = DragDropEffects.None;
        }
    }

    private void MainForm_DragLeave(object? sender, EventArgs e)
    {
        // Chỉ ẩn lớp phủ khi con trỏ thực sự rời khỏi phạm vi cửa sổ
        var cursorPos = PointToClient(Cursor.Position);
        if (!ClientRectangle.Contains(cursorPos))
        {
            _dragOverlay.Visible = false;
        }
    }

    private async void MainForm_DragDrop(object? sender, DragEventArgs e)
    {
        _dragOverlay.Visible = false;

        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files)
            return;

        var zipFiles = files
            .Where(f => File.Exists(f) && string.Equals(Path.GetExtension(f), ".zip", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (zipFiles.Length == 0)
            return;

        await InstallZipFilesAsync(zipFiles);
    }

    private async Task LaunchGameAsync()
    {
        var target = _gameLauncher.ResolveLaunchTarget(_settings.ModsFolderPath);

        if (target is null)
        {
            var (steamRoots, regGameFolders) = await Task.Run(() => _registryReader.ReadInstalledPaths());
            var quick = await Task.Run(() => _pathDetector.DetectQuick(steamRoots, regGameFolders));
            target = _gameLauncher.ResolveLaunchTarget(
                _settings.ModsFolderPath,
                quick.Select(q => q.GameFolderPath));
        }

        if (target is null)
        {
            var askDetect = MessageBox.Show(
                this,
                "Chưa tìm thấy tệp khởi chạy Stardew Valley (StardewModdingAPI.exe hoặc Stardew Valley.exe).\n\nBạn có muốn chạy \"Tự động tìm\" để dò thư mục game ngay không?",
                "Chưa tìm thấy game",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (askDetect == DialogResult.Yes)
                await AutoDetectGameFolderAsync(allowDeepScan: true, interactive: true);
            return;
        }

        if (!target.IsSmapi)
        {
            var runVanilla = MessageBox.Show(
                this,
                $"Không tìm thấy StardewModdingAPI.exe (SMAPI) trong:\n{target.GameFolderPath}\n\nNếu chạy trực tiếp Stardew Valley.exe thì các mod sẽ KHÔNG được tải. Bạn vẫn muốn mở game bản gốc chứ?",
                "Chưa cài SMAPI",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (runVanilla != DialogResult.Yes)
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
            MessageBox.Show(this, $"Không thể khởi chạy game:\n{ex.Message}", "Lỗi khởi chạy", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenModsFolderInExplorer()
    {
        if (!string.IsNullOrWhiteSpace(_settings.ModsFolderPath))
            OpenFolderInExplorer(_settings.ModsFolderPath);
    }

    private void OpenFolderInExplorer(string folderPath)
    {
        if (!Directory.Exists(folderPath))
        {
            MessageBox.Show(this, "Thư mục không còn tồn tại.", "Không thể mở thư mục", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{folderPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không thể mở Windows Explorer: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetStatusMessage(string message)
    {
        _statusMessageLabel.Text = message;
    }

    private async Task SwitchTabAsync(bool showDiscover)
    {
        _isDiscoverTabActive = showDiscover;
        _installedModsHost.Visible = !showDiscover;
        _nexusDiscoverView.Visible = showDiscover;
        UpdateTabButtonVisuals();

        if (showDiscover)
        {
            await _nexusDiscoverView.EnsureInitializedAsync();
        }
    }

    private void UpdateTabButtonVisuals()
    {
        _btnTabInstalled.Variant = !_isDiscoverTabActive
            ? StardewButtonVariant.PrimaryGold
            : StardewButtonVariant.Wood;
        _btnTabDiscover.Variant = _isDiscoverTabActive
            ? StardewButtonVariant.PrimaryGold
            : StardewButtonVariant.Wood;
    }

    private async Task CheckModUpdatesAsync()
    {
        if (_allMods.Count == 0)
        {
            MessageBox.Show(this, "Chưa có mod nào để kiểm tra cập nhật.", "Kiểm tra cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _btnCheckUpdates.Enabled = false;
        UseWaitCursor = true;
        SetStatusMessage($"Đang kiểm tra cập nhật cho {_allMods.Count} mod...");

        try
        {
            var result = await _nexusService.CheckModUpdatesAsync(_allMods);
            var lookup = result.Updates
                .Where(u => !string.IsNullOrWhiteSpace(u.Id))
                .ToDictionary(u => u.Id, StringComparer.OrdinalIgnoreCase);

            foreach (var mod in _allMods)
            {
                if (!string.IsNullOrWhiteSpace(mod.UniqueId) && lookup.TryGetValue(mod.UniqueId, out var upd))
                    mod.AvailableUpdate = upd;
                else
                    mod.AvailableUpdate = null;
            }

            _modList.Invalidate();
            UpdateDetailPanel();

            var msg = result.UpdatesAvailable > 0
                ? $"Tìm thấy {result.UpdatesAvailable} mod có bản cập nhật mới (trong tổng số {result.TotalChecked} mod)."
                : $"Tất cả {result.TotalChecked} mod của bạn đều đang ở phiên bản mới nhất.";
            SetStatusMessage(msg);
        }
        catch (Exception ex)
        {
            SetStatusMessage($"Không thể kiểm tra cập nhật: {ex.Message}");
            MessageBox.Show(
                this,
                $"Không thể kết nối máy chủ API để kiểm tra cập nhật:\n{ex.Message}",
                "Lỗi kiểm tra cập nhật",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
            _btnCheckUpdates.Enabled = true;
        }
    }

    private async Task CheckAppVersionSilentlyAsync()
    {
        const string currentAppVersion = "1.2.0";
        var info = await _nexusService.GetAppVersionAsync();
        if (IsDisposed || info is null || string.IsNullOrWhiteSpace(info.LatestVersion))
            return;

        if (Version.TryParse(info.LatestVersion, out var latest) &&
            Version.TryParse(currentAppVersion, out var current) &&
            latest > current)
        {
            SetStatusMessage($"Đã có phiên bản Stardew Valley Mod Manager mới: v{info.LatestVersion}!");
        }
    }

    private void OpenUrlInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không thể mở trình duyệt: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void SaveSettingsSilently()
    {
        try
        {
            _settingsService.Save(_settings);
        }
        catch
        {
            // Bỏ qua lỗi lưu cấu hình tạm thời để không làm gián đoạn trải nghiệm
        }
    }
}
