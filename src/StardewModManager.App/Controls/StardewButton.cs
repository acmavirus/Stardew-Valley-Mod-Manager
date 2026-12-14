using System.Drawing.Drawing2D;
using StardewModManager.App.Theme;

namespace StardewModManager.App.Controls;

public enum StardewButtonVariant
{
    PrimaryGold,
    Parchment,
    Wood,
    LeafGreen,
    BerryDanger,
    FilterChip,
    FilterChipActive
}

public sealed class StardewButton : Button
{
    private bool _isHovered;
    private bool _isPressed;
    private StardewButtonVariant _variant = StardewButtonVariant.Parchment;

    public StardewButtonVariant Variant
    {
        get => _variant;
        set
        {
            _variant = value;
            Invalidate();
        }
    }

    public StardewButton()
    {
        SetStyle(
            ControlStyles.Opaque |
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = StardewFonts.Button;
        Height = 34;
        Padding = new Padding(10, 0, 10, 0);
    }

    protected override void OnPaintBackground(PaintEventArgs pevent)
    {
        // Toàn bộ bề mặt (kể cả 4 góc bo) được g.Clear và vẽ trọn vẹn trong OnPaint
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        _isPressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left)
        {
            _isPressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        _isPressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        if (Width <= 4 || Height <= 4)
            return;

        var g = pevent.Graphics;
        g.Clear(ResolveOpaqueParentBackColor());

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var (bg, hoverBg, pressBg, border, topHighlight, textColor) = GetColors();

        var fill = !Enabled
            ? StardewPalette.StoneFill
            : _isPressed
                ? pressBg
                : _isHovered
                    ? hoverBg
                    : bg;

        var borderCol = !Enabled ? StardewPalette.StoneBorder : border;
        var fg = !Enabled ? StardewPalette.StoneText : textColor;

        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        var radius = _variant is StardewButtonVariant.FilterChip or StardewButtonVariant.FilterChipActive ? 6 : 5;

        using var path = StardewGraphics.CreateRoundedRect(bounds, radius);
        using var fillBrush = new SolidBrush(fill);
        using var borderPen = new Pen(borderCol, 1.5f);

        g.FillPath(fillBrush, path);

        // Ánh sáng nổi phía trên tạo cảm giác nút gỗ / nút bấm Stardew
        if (Enabled && !_isPressed)
        {
            using var highlightPen = new Pen(topHighlight, 1.2f);
            g.DrawLine(highlightPen, bounds.Left + radius, bounds.Top + 2, bounds.Right - radius, bounds.Top + 2);
        }

        g.DrawPath(borderPen, path);

        var textRect = new Rectangle(
            bounds.X + 6,
            bounds.Y + (_isPressed ? 1 : 0),
            bounds.Width - 12,
            bounds.Height);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        if (Focused && ShowFocusCues)
        {
            var focusRect = Rectangle.Inflate(bounds, -3, -3);
            using var focusPen = new Pen(StardewPalette.GoldHighlight, 1) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(focusPen, focusRect);
        }
    }

    private Color ResolveOpaqueParentBackColor()
    {
        var current = Parent;
        while (current is not null)
        {
            if (current.BackColor != Color.Transparent && current.BackColor.A == 255)
                return current.BackColor;
            current = current.Parent;
        }

        return StardewPalette.ParchmentMain;
    }

    private (Color Bg, Color Hover, Color Press, Color Border, Color TopHighlight, Color Text) GetColors()
    {
        return _variant switch
        {
            StardewButtonVariant.PrimaryGold => (
                StardewPalette.GoldFill,
                StardewPalette.GoldHover,
                StardewPalette.GoldPressed,
                StardewPalette.WoodDarkBorder,
                StardewPalette.GoldHighlight,
                StardewPalette.InkPrimary),

            StardewButtonVariant.Wood => (
                StardewPalette.WoodMid,
                Color.FromArgb(168, 102, 48),
                StardewPalette.WoodOuter,
                StardewPalette.WoodDarkBorder,
                StardewPalette.WoodBevelLight,
                StardewPalette.InkOnWood),

            StardewButtonVariant.LeafGreen => (
                StardewPalette.LeafButtonFill,
                StardewPalette.LeafButtonHover,
                StardewPalette.LeafButtonPressed,
                StardewPalette.LeafText,
                Color.FromArgb(148, 210, 126),
                Color.FromArgb(254, 250, 236)),

            StardewButtonVariant.BerryDanger => (
                StardewPalette.BerryButtonFill,
                StardewPalette.BerryButtonHover,
                StardewPalette.BerryButtonPressed,
                StardewPalette.BerryText,
                Color.FromArgb(228, 134, 124),
                Color.FromArgb(255, 246, 240)),

            StardewButtonVariant.FilterChip => (
                StardewPalette.ParchmentCard,
                StardewPalette.ParchmentHover,
                StardewPalette.ParchmentInset,
                StardewPalette.ParchmentBorderInner,
                StardewPalette.ParchmentLight,
                StardewPalette.InkSecondary),

            StardewButtonVariant.FilterChipActive => (
                StardewPalette.WoodOuter,
                StardewPalette.WoodMid,
                StardewPalette.WoodHeader,
                StardewPalette.WoodDarkBorder,
                StardewPalette.WoodBevelLight,
                StardewPalette.InkOnWood),

            _ => (
                StardewPalette.ParchmentLight,
                StardewPalette.ParchmentHover,
                StardewPalette.ParchmentInset,
                StardewPalette.WoodOuter,
                Color.FromArgb(255, 250, 232),
                StardewPalette.InkPrimary)
        };
    }
}
