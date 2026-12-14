using StardewModManager.App.Controls;
using StardewModManager.App.Theme;
using StardewModManager.Core.Models;

namespace StardewModManager.App.Forms;

public sealed class GameFolderPickerDialog : Form
{
    private readonly ListBox _listBox;

    public GameDetectionResult? SelectedResult { get; private set; }

    public GameFolderPickerDialog(IReadOnlyList<GameDetectionResult> results)
    {
        Text = "Chọn thư mục Stardew Valley";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 340);
        BackColor = StardewPalette.WoodBackdrop;
        Padding = new Padding(12);
        Font = StardewFonts.Body;

        var frame = new ParchmentPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14)
        };

        var title = new Label
        {
            Text = $"Tìm thấy {results.Count} bản cài đặt Stardew Valley",
            Font = StardewFonts.SectionTitle,
            ForeColor = StardewPalette.InkPrimary,
            BackColor = StardewPalette.ParchmentMain,
            Dock = DockStyle.Top,
            Height = 28
        };

        var sub = new Label
        {
            Text = "Hãy chọn thư mục game bạn muốn quản lý mod:",
            Font = StardewFonts.Small,
            ForeColor = StardewPalette.InkSecondary,
            BackColor = StardewPalette.ParchmentMain,
            Dock = DockStyle.Top,
            Height = 24
        };

        _listBox = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = StardewPalette.ParchmentLight,
            ForeColor = StardewPalette.InkPrimary,
            Font = StardewFonts.Body,
            ItemHeight = 44,
            DrawMode = DrawMode.OwnerDrawFixed,
            BorderStyle = BorderStyle.FixedSingle
        };

        foreach (var item in results)
            _listBox.Items.Add(item);

        if (_listBox.Items.Count > 0)
            _listBox.SelectedIndex = 0;

        _listBox.DrawItem += ListBox_DrawItem;
        _listBox.DoubleClick += (_, _) => ConfirmSelection();

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 44,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 0)
        };

        var btnOk = new StardewButton
        {
            Text = "Chọn thư mục này",
            Variant = StardewButtonVariant.PrimaryGold,
            Width = 148,
            Height = 34
        };
        btnOk.Click += (_, _) => ConfirmSelection();

        var btnCancel = new StardewButton
        {
            Text = "Hủy",
            Variant = StardewButtonVariant.Parchment,
            Width = 84,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        btnCancel.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        footer.Controls.Add(btnOk);
        footer.Controls.Add(btnCancel);

        frame.Controls.Add(_listBox);
        frame.Controls.Add(footer);
        frame.Controls.Add(sub);
        frame.Controls.Add(title);
        Controls.Add(frame);

        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    private void ListBox_DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _listBox.Items.Count)
            return;

        if (_listBox.Items[e.Index] is not GameDetectionResult item)
            return;

        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var bg = selected ? StardewPalette.ParchmentSelected : StardewPalette.ParchmentLight;

        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, e.Bounds);

        using var pen = new Pen(StardewPalette.DividerLine, 1);
        e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

        var pathRect = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 4, e.Bounds.Width - 16, 20);
        TextRenderer.DrawText(
            e.Graphics,
            item.GameFolderPath,
            StardewFonts.BodyBold,
            pathRect,
            StardewPalette.InkPrimary,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var smapiTag = item.HasSmapi ? "Có SMAPI" : "Chưa thấy SMAPI";
        var modsTag = item.ModsFolderExists ? "Đã có thư mục Mods" : "Chưa có thư mục Mods";
        var meta = $"Nguồn: {item.Source}  •  {smapiTag}  •  {modsTag}";
        var metaRect = new Rectangle(e.Bounds.Left + 8, e.Bounds.Top + 23, e.Bounds.Width - 16, 18);
        TextRenderer.DrawText(
            e.Graphics,
            meta,
            StardewFonts.Small,
            metaRect,
            StardewPalette.InkSecondary,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void ConfirmSelection()
    {
        if (_listBox.SelectedItem is GameDetectionResult result)
        {
            SelectedResult = result;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
