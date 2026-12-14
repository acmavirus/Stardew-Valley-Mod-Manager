using System.Drawing.Drawing2D;
using StardewModManager.App.Theme;
using StardewModManager.Core.Models;

namespace StardewModManager.App.Controls;

public sealed class ModListControl : DoubleBufferedListBox
{
    private int _hoveredIndex = -1;
    private bool _isHoveringCheckbox;

    public event EventHandler<ModEntry>? ModToggleRequested;

    public ModListControl()
    {
        ItemHeight = 70;
        BackColor = StardewPalette.ParchmentMain;
    }

    public ModEntry? SelectedMod => SelectedItem as ModEntry;

    public void SetMods(IReadOnlyList<ModEntry> mods, string? keepSelectedFolderPath = null)
    {
        BeginUpdate();
        try
        {
            Items.Clear();
            int targetIndex = -1;

            for (int i = 0; i < mods.Count; i++)
            {
                Items.Add(mods[i]);
                if (!string.IsNullOrEmpty(keepSelectedFolderPath) &&
                    string.Equals(mods[i].FolderPath, keepSelectedFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = i;
                }
            }

            if (targetIndex >= 0)
            {
                SelectedIndex = targetIndex;
            }
            else if (Items.Count > 0)
            {
                SelectedIndex = 0;
            }
        }
        finally
        {
            EndUpdate();
            Invalidate();
        }
    }

    private static Rectangle GetCheckboxRect(Rectangle itemBounds)
    {
        const int size = 22;
        return new Rectangle(
            itemBounds.Left + 14,
            itemBounds.Top + (itemBounds.Height - size) / 2,
            size,
            size);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexFromPoint(e.Location);
        var hoveringCheckbox = false;

        if (index >= 0 && index < Items.Count)
        {
            var itemRect = GetItemRectangle(index);
            var hitCheckboxRect = Rectangle.Inflate(GetCheckboxRect(itemRect), 5, 5);
            hoveringCheckbox = hitCheckboxRect.Contains(e.Location);
        }

        if (index != _hoveredIndex || hoveringCheckbox != _isHoveringCheckbox)
        {
            var oldIndex = _hoveredIndex;
            _hoveredIndex = index;
            _isHoveringCheckbox = hoveringCheckbox;
            Cursor = hoveringCheckbox ? Cursors.Hand : Cursors.Default;

            if (oldIndex >= 0 && oldIndex < Items.Count)
                Invalidate(GetItemRectangle(oldIndex));
            if (_hoveredIndex >= 0 && _hoveredIndex < Items.Count)
                Invalidate(GetItemRectangle(_hoveredIndex));
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoveredIndex >= 0 && _hoveredIndex < Items.Count)
            Invalidate(GetItemRectangle(_hoveredIndex));
        _hoveredIndex = -1;
        _isHoveringCheckbox = false;
        Cursor = Cursors.Default;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        var index = IndexFromPoint(e.Location);
        if (index < 0 || index >= Items.Count)
            return;

        SelectedIndex = index;
        var itemRect = GetItemRectangle(index);
        var hitCheckboxRect = Rectangle.Inflate(GetCheckboxRect(itemRect), 5, 5);

        if (hitCheckboxRect.Contains(e.Location) && Items[index] is ModEntry mod)
        {
            ModToggleRequested?.Invoke(this, mod);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space && SelectedMod is { } mod)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            ModToggleRequested?.Invoke(this, mod);
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count)
            return;

        if (Items[e.Index] is not ModEntry mod)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Nền khoảng cách giữa các thẻ
        using (var backBrush = new SolidBrush(StardewPalette.ParchmentMain))
        {
            g.FillRectangle(backBrush, e.Bounds);
        }

        var isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var isHovered = e.Index == _hoveredIndex;

        var cardRect = new Rectangle(
            e.Bounds.Left + 4,
            e.Bounds.Top + 3,
            e.Bounds.Width - 10,
            e.Bounds.Height - 6);

        var cardFill = isSelected
            ? StardewPalette.ParchmentSelected
            : isHovered
                ? StardewPalette.ParchmentHover
                : mod.IsEnabled
                    ? StardewPalette.ParchmentCard
                    : StardewPalette.ParchmentInset;

        var cardBorder = isSelected
            ? StardewPalette.WoodMid
            : StardewPalette.DividerLine;

        using (var path = StardewGraphics.CreateRoundedRect(cardRect, 6))
        using (var fillBrush = new SolidBrush(cardFill))
        using (var borderPen = new Pen(cardBorder, isSelected ? 2f : 1f))
        {
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);
        }

        // Thanh nhấn màu bên trái thẻ khi đang chọn
        if (isSelected)
        {
            using var accentBrush = new SolidBrush(StardewPalette.GoldFill);
            g.FillRectangle(accentBrush, cardRect.Left + 2, cardRect.Top + 6, 4, cardRect.Height - 12);
        }

        // 1. Checkbox bật/tắt
        var checkboxRect = GetCheckboxRect(e.Bounds);
        StardewGraphics.DrawStardewCheckbox(
            g,
            checkboxRect,
            mod.IsEnabled,
            mod.IsDisabledByParent,
            isHovered && _isHoveringCheckbox);

        // 2. Nhãn trạng thái bên phải
        var rightCursor = cardRect.Right - 10;
        var statusText = mod.IsEnabled ? "Đang bật" : "Đang tắt";
        var statusFill = mod.IsEnabled ? StardewPalette.LeafFill : StardewPalette.StoneFill;
        var statusBorder = mod.IsEnabled ? StardewPalette.LeafBorder : StardewPalette.StoneBorder;
        var statusFg = mod.IsEnabled ? StardewPalette.LeafText : StardewPalette.StoneText;

        const int statusWidth = 74;
        const int badgeHeight = 22;
        var statusRect = new Rectangle(
            rightCursor - statusWidth,
            cardRect.Top + (cardRect.Height - badgeHeight) / 2,
            statusWidth,
            badgeHeight);

        StardewGraphics.DrawPillBadge(g, statusRect, statusText, StardewFonts.Badge, statusFill, statusBorder, statusFg);
        rightCursor = statusRect.Left - 6;

        if (mod.HasRequiredWarnings)
        {
            var warnText = mod.HasManifestError ? "Lỗi manifest" : "Thiếu phụ thuộc";
            var warnFill = mod.HasManifestError ? StardewPalette.BerryFill : StardewPalette.AmberFill;
            var warnBorder = mod.HasManifestError ? StardewPalette.BerryBorder : StardewPalette.AmberBorder;
            var warnFg = mod.HasManifestError ? StardewPalette.BerryText : StardewPalette.AmberText;
            var warnWidth = mod.HasManifestError ? 86 : 102;

            var warnRect = new Rectangle(
                rightCursor - warnWidth,
                cardRect.Top + (cardRect.Height - badgeHeight) / 2,
                warnWidth,
                badgeHeight);

            StardewGraphics.DrawPillBadge(g, warnRect, warnText, StardewFonts.Badge, warnFill, warnBorder, warnFg);
            rightCursor = warnRect.Left - 8;
        }
        else if (mod.AvailableUpdate?.HasUpdate == true)
        {
            var updText = $"Mới v{mod.AvailableUpdate.LatestVersion}";
            var updSize = TextRenderer.MeasureText(g, updText, StardewFonts.Badge);
            var updWidth = Math.Clamp(updSize.Width + 14, 72, 118);

            var updRect = new Rectangle(
                rightCursor - updWidth,
                cardRect.Top + (cardRect.Height - badgeHeight) / 2,
                updWidth,
                badgeHeight);

            StardewGraphics.DrawPillBadge(
                g,
                updRect,
                updText,
                StardewFonts.Badge,
                StardewPalette.GoldHighlight,
                StardewPalette.AmberBorder,
                StardewPalette.InkPrimary);
            rightCursor = updRect.Left - 8;
        }

        // 3. Nội dung văn bản ở giữa (Tên mod + Phiên bản + Tác giả/Thư mục)
        var textLeft = checkboxRect.Right + 12;
        var availableWidth = Math.Max(80, rightCursor - textLeft);

        var versionText = $"v{mod.DisplayVersion}";
        var versionSize = TextRenderer.MeasureText(g, versionText, StardewFonts.Badge);
        var nameSize = TextRenderer.MeasureText(g, mod.DisplayName, StardewFonts.ModName);
        var maxNameWidth = Math.Max(60, availableWidth - versionSize.Width - 14);
        var actualNameWidth = Math.Min(nameSize.Width, maxNameWidth);

        var titleColor = mod.IsEnabled ? StardewPalette.InkPrimary : StardewPalette.InkMuted;
        var subColor = mod.IsEnabled ? StardewPalette.InkSecondary : StardewPalette.InkMuted;

        var nameRect = new Rectangle(textLeft, cardRect.Top + 10, maxNameWidth, 22);
        TextRenderer.DrawText(
            g,
            mod.DisplayName,
            StardewFonts.ModName,
            nameRect,
            titleColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (availableWidth > actualNameWidth + versionSize.Width + 10)
        {
            var verRect = new Rectangle(textLeft + actualNameWidth + 6, cardRect.Top + 12, versionSize.Width + 6, 18);
            StardewGraphics.DrawPillBadge(
                g,
                verRect,
                versionText,
                StardewFonts.Badge,
                StardewPalette.ParchmentLight,
                StardewPalette.ParchmentBorderInner,
                StardewPalette.InkSecondary);
        }

        var subtitle = $"Tác giả: {mod.DisplayAuthor}   •   Thư mục: {mod.RelativePath}";
        var subRect = new Rectangle(textLeft, cardRect.Top + 34, availableWidth, 20);
        TextRenderer.DrawText(
            g,
            subtitle,
            StardewFonts.Small,
            subRect,
            subColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}
