using System.Drawing.Drawing2D;
using StardewModManager.App.Theme;
using StardewModManager.Core.Models;
using StardewModManager.Core.Services;

namespace StardewModManager.App.Controls;

public sealed class NexusModListControl : DoubleBufferedListBox
{
    private int _hoveredIndex = -1;
    private readonly Dictionary<int, Image> _thumbnails = new();
    private HashSet<int> _installedNexusIds = new();

    public NexusModListControl()
    {
        ItemHeight = 86;
        BackColor = StardewPalette.ParchmentMain;
    }

    public NexusModItem? SelectedNexusMod => SelectedItem as NexusModItem;

    public void SetInstalledNexusIds(HashSet<int> installedIds)
    {
        _installedNexusIds = installedIds ?? new HashSet<int>();
        Invalidate();
    }

    public void SetMods(IReadOnlyList<NexusModItem> mods)
    {
        BeginUpdate();
        try
        {
            Items.Clear();
            foreach (var mod in mods)
                Items.Add(mod);

            if (Items.Count > 0)
                SelectedIndex = 0;
        }
        finally
        {
            EndUpdate();
            Invalidate();
        }
    }

    public void SetThumbnail(int modId, Image image)
    {
        if (_thumbnails.TryGetValue(modId, out var oldImage))
            oldImage.Dispose();

        _thumbnails[modId] = image;

        for (int i = 0; i < Items.Count; i++)
        {
            if (Items[i] is NexusModItem item && item.ModId == modId)
            {
                var rect = GetItemRectangle(i);
                if (rect.Bottom >= 0 && rect.Top < ClientRectangle.Height)
                    Invalidate(rect);
                break;
            }
        }
    }

    public Image? GetCachedThumbnail(int modId)
    {
        return _thumbnails.TryGetValue(modId, out var img) ? img : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexFromPoint(e.Location);
        if (index != _hoveredIndex)
        {
            var old = _hoveredIndex;
            _hoveredIndex = index;
            if (old >= 0 && old < Items.Count)
                Invalidate(GetItemRectangle(old));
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
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || e.Bounds.Width <= 20 || e.Bounds.Height <= 20)
            return;

        if (Items[e.Index] is not NexusModItem mod)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var bgBrush = new SolidBrush(StardewPalette.ParchmentMain))
        {
            g.FillRectangle(bgBrush, e.Bounds);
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
                : StardewPalette.ParchmentCard;

        var cardBorder = isSelected ? StardewPalette.WoodMid : StardewPalette.DividerLine;

        using (var path = StardewGraphics.CreateRoundedRect(cardRect, 6))
        using (var fillBrush = new SolidBrush(cardFill))
        using (var borderPen = new Pen(cardBorder, isSelected ? 2f : 1f))
        {
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);
        }

        if (isSelected)
        {
            using var accentBrush = new SolidBrush(StardewPalette.GoldFill);
            g.FillRectangle(accentBrush, cardRect.Left + 2, cardRect.Top + 6, 4, cardRect.Height - 12);
        }

        // 1. Ảnh thu nhỏ bên trái
        var thumbRect = new Rectangle(cardRect.Left + 12, cardRect.Top + 8, 92, cardRect.Height - 16);
        DrawThumbnail(g, thumbRect, mod.ModId);

        // 2. Cột thống kê bên phải
        const int statsWidth = 112;
        var statsLeft = cardRect.Right - statsWidth - 10;

        var isInstalled = _installedNexusIds.Contains(mod.ModId);
        if (isInstalled)
        {
            var installedRect = new Rectangle(cardRect.Right - 72, cardRect.Top + 8, 62, 20);
            StardewGraphics.DrawPillBadge(
                g,
                installedRect,
                "Đã cài",
                StardewFonts.Badge,
                StardewPalette.LeafFill,
                StardewPalette.LeafBorder,
                StardewPalette.LeafText);
        }

        var statsTop = isInstalled ? cardRect.Top + 32 : cardRect.Top + 14;
        var dlText = $"Tải: {NexusModsService.FormatCompactNumber(mod.Downloads)}";
        var endorseText = $"Đề cử: {NexusModsService.FormatCompactNumber(mod.Endorsements)}";
        var dateText = (mod.UpdatedAt ?? mod.CreatedAt)?.ToLocalTime().ToString("dd/MM/yyyy") ?? "";

        TextRenderer.DrawText(
            g,
            dlText,
            StardewFonts.SmallBold,
            new Rectangle(statsLeft, statsTop, statsWidth, 17),
            StardewPalette.InkSecondary,
            TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            endorseText,
            StardewFonts.Small,
            new Rectangle(statsLeft, statsTop + 17, statsWidth, 16),
            StardewPalette.InkSecondary,
            TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrEmpty(dateText) && !isInstalled)
        {
            TextRenderer.DrawText(
                g,
                dateText,
                StardewFonts.Small,
                new Rectangle(statsLeft, statsTop + 34, statsWidth, 16),
                StardewPalette.InkMuted,
                TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        // 3. Nội dung chính ở giữa
        var textLeft = thumbRect.Right + 12;
        var availableWidth = Math.Max(80, statsLeft - textLeft - 8);

        var versionText = $"v{mod.DisplayVersion}";
        var verSize = TextRenderer.MeasureText(g, versionText, StardewFonts.Badge);
        var nameSize = TextRenderer.MeasureText(g, mod.DisplayName, StardewFonts.ModName);
        var maxNameWidth = Math.Max(60, availableWidth - verSize.Width - 14);
        var actualNameWidth = Math.Min(nameSize.Width, maxNameWidth);

        TextRenderer.DrawText(
            g,
            mod.DisplayName,
            StardewFonts.ModName,
            new Rectangle(textLeft, cardRect.Top + 8, maxNameWidth, 22),
            StardewPalette.InkPrimary,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (availableWidth > actualNameWidth + verSize.Width + 10)
        {
            var verRect = new Rectangle(textLeft + actualNameWidth + 6, cardRect.Top + 10, verSize.Width + 6, 18);
            StardewGraphics.DrawPillBadge(
                g,
                verRect,
                versionText,
                StardewFonts.Badge,
                StardewPalette.ParchmentLight,
                StardewPalette.ParchmentBorderInner,
                StardewPalette.InkSecondary);
        }

        TextRenderer.DrawText(
            g,
            $"Tác giả: {mod.DisplayAuthor}   •   Nexus #{mod.ModId}",
            StardewFonts.Small,
            new Rectangle(textLeft, cardRect.Top + 31, availableWidth, 18),
            StardewPalette.InkSecondary,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var summaryLine = string.IsNullOrWhiteSpace(mod.Summary)
            ? "Không có mô tả ngắn."
            : mod.Summary.Replace('\r', ' ').Replace('\n', ' ');

        TextRenderer.DrawText(
            g,
            summaryLine,
            StardewFonts.Small,
            new Rectangle(textLeft, cardRect.Top + 51, availableWidth, 18),
            StardewPalette.InkMuted,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void DrawThumbnail(Graphics g, Rectangle rect, int modId)
    {
        using var bgBrush = new SolidBrush(StardewPalette.ParchmentInset);
        using var borderPen = new Pen(StardewPalette.ParchmentBorderInner, 1.2f);
        g.FillRectangle(bgBrush, rect);

        if (_thumbnails.TryGetValue(modId, out var img))
        {
            var prevInterp = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var drawRect = FitCover(img.Size, rect);
            var prevClip = g.Clip;
            g.SetClip(rect);
            g.DrawImage(img, drawRect);
            g.Clip = prevClip;
            g.InterpolationMode = prevInterp;
        }
        else
        {
            TextRenderer.DrawText(
                g,
                "Nexus",
                StardewFonts.SmallBold,
                rect,
                StardewPalette.InkMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        g.DrawRectangle(borderPen, rect);
    }

    private static Rectangle FitCover(Size source, Rectangle target)
    {
        if (source.Width <= 0 || source.Height <= 0)
            return target;

        var scale = Math.Max((float)target.Width / source.Width, (float)target.Height / source.Height);
        var w = (int)(source.Width * scale);
        var h = (int)(source.Height * scale);
        var x = target.X + (target.Width - w) / 2;
        var y = target.Y + (target.Height - h) / 2;
        return new Rectangle(x, y, w, h);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var img in _thumbnails.Values)
                img.Dispose();
            _thumbnails.Clear();
        }

        base.Dispose(disposing);
    }
}
