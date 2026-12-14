using System.Diagnostics;
using StardewModManager.App.Controls;
using StardewModManager.App.Services;
using StardewModManager.App.Theme;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.App.Forms;

public sealed class NexusDiscoverView : UserControl
{
    private const int PageSize = 20;

    private readonly NexusModsService _nexusService;
    private readonly Action<string> _onStatusChanged;

    private NexusModSort _activeSort = NexusModSort.LatestAdded;
    private int _currentPage = 1;
    private int _totalPages = 1;
    private int _totalCount;
    private bool _isLoading;
    private bool _hasLoadedOnce;
    private string? _lastError;
    private HashSet<int> _installedNexusIds = new();
    private readonly Dictionary<int, Image> _previewCache = new();
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _thumbCts;
    private CancellationTokenSource? _previewCts;

    // Toolbar
    private StardewSearchBox _searchBox = null!;
    private StardewButton _btnSearch = null!;
    private StardewButton _btnReload = null!;
    private StardewButton _chipLatest = null!;
    private StardewButton _chipUpdated = null!;
    private StardewButton _chipPopular = null!;
    private StardewButton _chipEndorsed = null!;
    private StardewButton _btnPrevPage = null!;
    private StardewButton _btnNextPage = null!;
    private Label _pageLabel = null!;

    // Left panel
    private Label _listCountLabel = null!;
    private NexusModListControl _modList = null!;
    private Panel _statePanel = null!;
    private Label _stateTitle = null!;
    private Label _stateDesc = null!;
    private StardewButton _stateActionBtn = null!;
    private Action? _stateAction;

    // Right panel
    private Panel _detailScrollHost = null!;
    private Panel _detailEmptyPanel = null!;
    private FlowLayoutPanel _detailStack = null!;
    private PictureBox _detailBanner = null!;
    private Label _detailNameLabel = null!;
    private Label _detailSubLabel = null!;
    private Label _detailInstalledBadge = null!;
    private StardewButton _btnOpenFiles = null!;
    private StardewButton _btnOpenPage = null!;
    private Label _detailStatsLabel = null!;
    private Label _detailSummaryLabel = null!;
    private Label _detailInstallTip = null!;

    public NexusDiscoverView(
        NexusModsService nexusService,
        Action<string> onStatusChanged)
    {
        _nexusService = nexusService;
        _onStatusChanged = onStatusChanged;

        Dock = DockStyle.Fill;
        BackColor = StardewPalette.WoodBackdrop;
        DoubleBuffered = true;

        BuildLayout();
        UpdateCategoryChipVisuals();
    }

    public void UpdateInstalledNexusIds(HashSet<int> installedIds)
    {
        _installedNexusIds = installedIds ?? new HashSet<int>();
        _modList.SetInstalledNexusIds(_installedNexusIds);
        UpdateDetailPanel();
    }

    public async Task EnsureInitializedAsync()
    {
        if (_hasLoadedOnce)
            return;

        _hasLoadedOnce = true;
        await LoadModsPageAsync(1);
    }

    private void BuildLayout()
    {
        // 1. Thanh tìm kiếm & bộ lọc Nexus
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
            BackColor = StardewPalette.ParchmentMain
        };
        toolbarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        toolbarGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));

        // Dòng 1: Ô tìm kiếm + nút Tìm + nút Làm mới
        var topRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = StardewPalette.ParchmentMain,
            Margin = new Padding(0)
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));

        _searchBox = new StardewSearchBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Tìm mod Stardew Valley (nhấn Enter)...",
            Margin = new Padding(0, 1, 8, 1)
        };
        _searchBox.SearchSubmitted += async (_, _) => await LoadModsPageAsync(1);

        _btnSearch = new StardewButton
        {
            Text = "Tìm kiếm",
            Variant = StardewButtonVariant.PrimaryGold,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 8, 1)
        };
        _btnSearch.Click += async (_, _) => await LoadModsPageAsync(1);

        _btnReload = new StardewButton
        {
            Text = "Làm mới",
            Variant = StardewButtonVariant.Parchment,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 0, 1)
        };
        _btnReload.Click += async (_, _) => await LoadModsPageAsync(_currentPage);

        topRow.Controls.Add(_searchBox, 0, 0);
        topRow.Controls.Add(_btnSearch, 1, 0);
        topRow.Controls.Add(_btnReload, 2, 0);

        // Dòng 2: Chips phân loại + Phân trang
        var secondRow = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.ParchmentMain,
            Padding = new Padding(0, 4, 0, 0)
        };

        var chipsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            BackColor = StardewPalette.ParchmentMain
        };

        _chipLatest = CreateCategoryChip("Mới đăng nhất", NexusModSort.LatestAdded, 114);
        _chipUpdated = CreateCategoryChip("Mới cập nhật", NexusModSort.LatestUpdated, 108);
        _chipPopular = CreateCategoryChip("Tải nhiều nhất", NexusModSort.MostDownloaded, 114);
        _chipEndorsed = CreateCategoryChip("Nhiều đề cử", NexusModSort.MostEndorsed, 104);

        chipsFlow.Controls.AddRange(new Control[] { _chipLatest, _chipUpdated, _chipPopular, _chipEndorsed });

        var pagerFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            BackColor = StardewPalette.ParchmentMain
        };

        _btnPrevPage = new StardewButton
        {
            Text = "◀ Trước",
            Variant = StardewButtonVariant.Parchment,
            Width = 78,
            Height = 28,
            Font = StardewFonts.SmallBold,
            Margin = new Padding(0, 0, 6, 0),
            Enabled = false
        };
        _btnPrevPage.Click += async (_, _) =>
        {
            if (_currentPage > 1)
                await LoadModsPageAsync(_currentPage - 1);
        };

        _pageLabel = new Label
        {
            Text = "Trang 1 / 1",
            Font = StardewFonts.SmallBold,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentMain,
            AutoSize = true,
            Padding = new Padding(4, 6, 4, 0)
        };

        _btnNextPage = new StardewButton
        {
            Text = "Sau ▶",
            Variant = StardewButtonVariant.Parchment,
            Width = 74,
            Height = 28,
            Font = StardewFonts.SmallBold,
            Margin = new Padding(6, 0, 0, 0),
            Enabled = false
        };
        _btnNextPage.Click += async (_, _) =>
        {
            if (_currentPage < _totalPages)
                await LoadModsPageAsync(_currentPage + 1);
        };

        pagerFlow.Controls.AddRange(new Control[] { _btnPrevPage, _pageLabel, _btnNextPage });

        secondRow.Controls.Add(chipsFlow);
        secondRow.Controls.Add(pagerFlow);

        toolbarGrid.Controls.Add(topRow, 0, 0);
        toolbarGrid.Controls.Add(secondRow, 0, 1);
        toolbarParchment.Controls.Add(toolbarGrid);
        toolbarOuter.Controls.Add(toolbarParchment);

        // 2. Chia đôi nội dung (60% danh sách / 40% chi tiết)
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

        mainSplit.Controls.Add(BuildListPanel(), 0, 0);
        mainSplit.Controls.Add(BuildDetailPanel(), 1, 0);

        Controls.Add(mainSplit);
        Controls.Add(toolbarOuter);
    }

    private ParchmentPanel BuildListPanel()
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
            Text = "Khám phá Mod trên Nexus Mods",
            Font = StardewFonts.SectionTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentMain,
            AutoSize = true,
            Dock = DockStyle.Left
        };

        _listCountLabel = new Label
        {
            Text = "",
            Font = StardewFonts.SmallBold,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentMain,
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

        _modList = new NexusModListControl { Dock = DockStyle.Fill };
        _modList.SelectedIndexChanged += (_, _) => UpdateDetailPanel();
        _modList.DoubleClick += (_, _) =>
        {
            if (_modList.SelectedNexusMod is { } mod)
                OpenUrl(mod.FilesPageUrl);
        };

        _statePanel = new Panel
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
            BackColor = StardewPalette.ParchmentMain
        };
        stateInner.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stateInner.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        _stateTitle = new Label
        {
            Font = StardewFonts.DetailTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentMain,
            AutoSize = true,
            Anchor = AnchorStyles.None,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(16, 0, 16, 8)
        };

        _stateDesc = new Label
        {
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentMain,
            MaximumSize = new Size(440, 0),
            AutoSize = true,
            Anchor = AnchorStyles.None,
            TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(16, 0, 16, 16)
        };

        _stateActionBtn = new StardewButton
        {
            Text = "Thử lại",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 148,
            Height = 34,
            Anchor = AnchorStyles.None,
            Visible = false
        };
        _stateActionBtn.Click += (_, _) => _stateAction?.Invoke();

        stateInner.Controls.Add(_stateTitle, 0, 1);
        stateInner.Controls.Add(_stateDesc, 0, 2);
        stateInner.Controls.Add(_stateActionBtn, 0, 3);
        _statePanel.Controls.Add(stateInner);

        bodyHost.Controls.Add(_modList);
        bodyHost.Controls.Add(_statePanel);

        panel.Controls.Add(bodyHost);
        panel.Controls.Add(header);
        return panel;
    }

    private ParchmentPanel BuildDetailPanel()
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

        header.Controls.Add(new Label
        {
            Text = "Thông tin Mod (Nexus Mods)",
            Font = StardewFonts.SectionTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Dock = DockStyle.Left
        });
        header.Controls.Add(new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 1,
            BackColor = StardewPalette.DividerLine
        });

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
            Text = "Chọn một mod bên trái để xem ảnh bìa,\nmô tả chi tiết và mở trang tải trên Nexus Mods.",
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentCard,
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

        _detailBanner = new PictureBox
        {
            Size = new Size(340, 170),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = StardewPalette.ParchmentInset,
            BorderStyle = BorderStyle.FixedSingle,
            Margin = new Padding(0, 0, 0, 12)
        };

        _detailNameLabel = new Label
        {
            Font = StardewFonts.DetailTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        _detailSubLabel = new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 8)
        };

        _detailInstalledBadge = new Label
        {
            Text = "● Mod này đã được cài trong thư mục Mods của bạn",
            Font = StardewFonts.SmallBold,
            BackColor = StardewPalette.LeafFill,
            ForeColor = StardewPalette.LeafText,
            AutoSize = true,
            Padding = new Padding(8, 3, 8, 3),
            Margin = new Padding(0, 0, 0, 10),
            Visible = false
        };

        var actionRow = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            BackColor = StardewPalette.ParchmentCard,
            Margin = new Padding(0, 0, 0, 12)
        };

        _btnOpenFiles = new StardewButton
        {
            Text = "Mở trang tải (.zip)",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 148,
            Height = 34,
            Margin = new Padding(0, 0, 8, 6)
        };
        _btnOpenFiles.Click += (_, _) =>
        {
            if (_modList.SelectedNexusMod is { } mod)
                OpenUrl(mod.FilesPageUrl);
        };

        _btnOpenPage = new StardewButton
        {
            Text = "Xem trang Mod",
            Variant = StardewButtonVariant.Parchment,
            Width = 122,
            Height = 34,
            Margin = new Padding(0, 0, 0, 6)
        };
        _btnOpenPage.Click += (_, _) =>
        {
            if (_modList.SelectedNexusMod is { } mod)
                OpenUrl(mod.ModPageUrl);
        };

        actionRow.Controls.AddRange(new Control[] { _btnOpenFiles, _btnOpenPage });

        var statsHeader = new Label
        {
            Text = "Thống kê",
            Font = StardewFonts.BodyBold,
            ForeColor = StardewPalette.WoodOuter,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 2)
        };

        _detailStatsLabel = new Label
        {
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 12)
        };

        var summaryHeader = new Label
        {
            Text = "Mô tả",
            Font = StardewFonts.BodyBold,
            ForeColor = StardewPalette.WoodOuter,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 2)
        };

        _detailSummaryLabel = new Label
        {
            Font = StardewFonts.Body,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentCard,
            AutoSize = true,
            Margin = new Padding(0, 2, 0, 14)
        };

        _detailInstallTip = new Label
        {
            Text = "Mẹo cài nhanh: Sau khi tải tệp .zip từ trang Files của Nexus Mods, hãy kéo thả thẳng tệp .zip vào cửa sổ này để cài đặt ngay vào thư mục Mods!",
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.AmberText,
            BackColor = StardewPalette.AmberFill,
            AutoSize = true,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 10)
        };

        _detailStack.Controls.AddRange(new Control[]
        {
            _detailBanner,
            _detailNameLabel,
            _detailSubLabel,
            _detailInstalledBadge,
            actionRow,
            statsHeader,
            _detailStatsLabel,
            summaryHeader,
            _detailSummaryLabel,
            _detailInstallTip
        });

        _detailScrollHost.Resize += (_, _) => UpdateDetailWrapWidths();
        _detailScrollHost.Controls.Add(_detailStack);
        _detailScrollHost.Controls.Add(_detailEmptyPanel);

        panel.Controls.Add(_detailScrollHost);
        panel.Controls.Add(header);
        return panel;
    }

    private StardewButton CreateCategoryChip(string text, NexusModSort sort, int width)
    {
        var btn = new StardewButton
        {
            Text = text,
            Variant = StardewButtonVariant.FilterChip,
            Width = width,
            Height = 28,
            Font = StardewFonts.SmallBold,
            Margin = new Padding(0, 0, 6, 0)
        };
        btn.Click += async (_, _) =>
        {
            if (_activeSort == sort && _hasLoadedOnce)
                return;

            _activeSort = sort;
            UpdateCategoryChipVisuals();
            await LoadModsPageAsync(1);
        };
        return btn;
    }

    private void UpdateCategoryChipVisuals()
    {
        _chipLatest.Variant = _activeSort == NexusModSort.LatestAdded
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _chipUpdated.Variant = _activeSort == NexusModSort.LatestUpdated
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _chipPopular.Variant = _activeSort == NexusModSort.MostDownloaded
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
        _chipEndorsed.Variant = _activeSort == NexusModSort.MostEndorsed
            ? StardewButtonVariant.FilterChipActive
            : StardewButtonVariant.FilterChip;
    }

    private void UpdateDetailWrapWidths()
    {
        var maxWidth = Math.Max(220, _detailScrollHost.ClientSize.Width - 28);
        _detailStack.MaximumSize = new Size(maxWidth + 8, 0);
        _detailBanner.Width = maxWidth;
        _detailBanner.Height = Math.Clamp((int)(maxWidth * 0.52), 140, 220);
        _detailNameLabel.MaximumSize = new Size(maxWidth, 0);
        _detailSubLabel.MaximumSize = new Size(maxWidth, 0);
        _detailStatsLabel.MaximumSize = new Size(maxWidth, 0);
        _detailSummaryLabel.MaximumSize = new Size(maxWidth, 0);
        _detailInstallTip.MaximumSize = new Size(maxWidth, 0);
    }

    private async Task LoadModsPageAsync(int page)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var ct = _loadCts.Token;

        _thumbCts?.Cancel();
        _thumbCts?.Dispose();
        _thumbCts = new CancellationTokenSource();

        _isLoading = true;
        _lastError = null;
        _btnSearch.Enabled = false;
        _btnReload.Enabled = false;
        _btnPrevPage.Enabled = false;
        _btnNextPage.Enabled = false;
        _onStatusChanged("Đang tải danh sách mod...");
        RenderState();

        try
        {
            var options = new NexusSearchOptions
            {
                SearchText = _searchBox.SearchText,
                SortBy = _activeSort,
                Page = page,
                PageSize = PageSize
            };

            var result = await _nexusService.SearchModsAsync(options, ct);
            if (ct.IsCancellationRequested || IsDisposed)
                return;

            _currentPage = result.Page;
            _totalPages = result.TotalPages;
            _totalCount = result.TotalCount;

            _modList.SetMods(result.Items);
            _listCountLabel.Text = $"{_totalCount:N0} mod";
            _pageLabel.Text = $"Trang {_currentPage:N0} / {_totalPages:N0}";
            _onStatusChanged($"Đã tải {result.Items.Count} mod (Trang {_currentPage}/{_totalPages}).");

            _ = LoadThumbnailsAsync(result.Items, _thumbCts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            _modList.SetMods(Array.Empty<NexusModItem>());
            _onStatusChanged($"Không thể tải danh sách mod: {ex.Message}");
        }
        finally
        {
            if (!IsDisposed)
            {
                _isLoading = false;
                _btnSearch.Enabled = true;
                _btnReload.Enabled = true;
                _btnPrevPage.Enabled = _currentPage > 1 && _lastError is null;
                _btnNextPage.Enabled = _currentPage < _totalPages && _lastError is null;
                RenderState();
                UpdateDetailPanel();
            }
        }
    }

    private async Task LoadThumbnailsAsync(IReadOnlyList<NexusModItem> items, CancellationToken ct)
    {
        using var semaphore = new SemaphoreSlim(6);
        var tasks = items.Select(async item =>
        {
            var thumbUrl = item.ThumbnailUrl ?? item.ThumbnailLargeUrl ?? item.PictureUrl;
            if (string.IsNullOrWhiteSpace(thumbUrl) || _modList.GetCachedThumbnail(item.ModId) is not null)
                return;

            await semaphore.WaitAsync(ct);
            try
            {
                var bytes = await _nexusService.DownloadThumbnailAsync(thumbUrl, ct);
                if (bytes is null || bytes.Length == 0 || ct.IsCancellationRequested || IsDisposed)
                    return;

                var decoded = ImageDecoder.DecodeToBitmap(bytes);
                if (decoded is null)
                    return;

                if (IsDisposed || ct.IsCancellationRequested)
                {
                    decoded.Dispose();
                    return;
                }

                BeginInvoke(() =>
                {
                    if (IsDisposed)
                    {
                        decoded.Dispose();
                        return;
                    }

                    _modList.SetThumbnail(item.ModId, decoded);
                    if (_modList.SelectedNexusMod?.ModId == item.ModId && !_previewCache.ContainsKey(item.ModId))
                        _detailBanner.Image = _modList.GetCachedThumbnail(item.ModId);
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

    private async Task LoadHighResPreviewAsync(NexusModItem mod)
    {
        var previewUrl = mod.PictureUrl ?? mod.ThumbnailLargeUrl ?? mod.ThumbnailUrl;
        if (string.IsNullOrWhiteSpace(previewUrl) || _previewCache.ContainsKey(mod.ModId))
            return;

        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;

        try
        {
            var bytes = await _nexusService.DownloadThumbnailAsync(previewUrl, ct);
            if (bytes is null || bytes.Length == 0 || ct.IsCancellationRequested || IsDisposed)
                return;

            var decoded = await Task.Run(() => ImageDecoder.DecodeToBitmap(bytes), ct);
            if (decoded is null)
                return;

            if (ct.IsCancellationRequested || IsDisposed)
            {
                decoded.Dispose();
                return;
            }

            if (_previewCache.TryGetValue(mod.ModId, out var oldImg))
                oldImg.Dispose();

            _previewCache[mod.ModId] = decoded;

            if (_modList.SelectedNexusMod?.ModId == mod.ModId)
                _detailBanner.Image = decoded;
        }
        catch
        {
            // Giữ ảnh thumbnail đang hiển thị nếu tải ảnh lớn thất bại
        }
    }

    private void RenderState()
    {
        if (_isLoading)
        {
            ShowState("Đang tải từ Nexus Mods...", "Đang lấy danh sách mod Stardew Valley mới nhất.", null, null);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_lastError))
        {
            ShowState("Không thể kết nối Nexus Mods", _lastError, "Thử lại", async () => await LoadModsPageAsync(_currentPage));
            return;
        }

        if (_modList.Items.Count == 0)
        {
            ShowState(
                "Không tìm thấy mod nào",
                "Không có mod Stardew Valley nào khớp với từ khóa tìm kiếm của bạn.",
                "Xóa từ khóa",
                async () =>
                {
                    _searchBox.SearchText = string.Empty;
                    await LoadModsPageAsync(1);
                });
            return;
        }

        _statePanel.Visible = false;
        _modList.Visible = true;
    }

    private void ShowState(string title, string desc, string? actionText, Action? action)
    {
        _stateTitle.Text = title;
        _stateDesc.Text = desc;
        _stateAction = action;

        if (!string.IsNullOrWhiteSpace(actionText) && action is not null)
        {
            _stateActionBtn.Text = actionText;
            _stateActionBtn.Visible = true;
        }
        else
        {
            _stateActionBtn.Visible = false;
        }

        _modList.Visible = false;
        _statePanel.Visible = true;
        _statePanel.BringToFront();
    }

    private void UpdateDetailPanel()
    {
        var mod = _modList.SelectedNexusMod;
        if (mod is null || !_modList.Visible)
        {
            _detailStack.Visible = false;
            _detailEmptyPanel.Visible = true;
            return;
        }

        _detailEmptyPanel.Visible = false;
        _detailStack.Visible = true;
        UpdateDetailWrapWidths();

        _detailBanner.Image = _previewCache.TryGetValue(mod.ModId, out var hiRes)
            ? hiRes
            : _modList.GetCachedThumbnail(mod.ModId);
        _ = LoadHighResPreviewAsync(mod);
        _detailNameLabel.Text = mod.DisplayName;
        _detailSubLabel.Text = $"Phiên bản {mod.DisplayVersion}   •   Tác giả: {mod.DisplayAuthor}   •   Nexus #{mod.ModId}";
        _detailInstalledBadge.Visible = _installedNexusIds.Contains(mod.ModId);

        var created = mod.CreatedAt?.ToLocalTime().ToString("dd/MM/yyyy") ?? "—";
        var updated = mod.UpdatedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "—";
        _detailStatsLabel.Text =
            $"Lượt tải: {mod.Downloads:N0}   •   Lượt đề cử: {mod.Endorsements:N0}\n" +
            $"Ngày đăng: {created}   •   Cập nhật lần cuối: {updated}";

        _detailSummaryLabel.Text = string.IsNullOrWhiteSpace(mod.Summary)
            ? "Mod này chưa có mô tả ngắn trên Nexus Mods."
            : mod.Summary;
    }

    private void OpenUrl(string url)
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
            MessageBox.Show(FindForm(), $"Không thể mở trình duyệt: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _thumbCts?.Cancel();
            _thumbCts?.Dispose();
            _previewCts?.Cancel();
            _previewCts?.Dispose();
            foreach (var img in _previewCache.Values)
                img.Dispose();
            _previewCache.Clear();
        }

        base.Dispose(disposing);
    }
}
