using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace StardewModManager.App.Theme;

public static class StardewGraphics
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    public static void DrawStardewParchmentFrame(Graphics g, Rectangle bounds, Color fillColor)
    {
        if (bounds.Width <= 10 || bounds.Height <= 10)
            return;

        g.SmoothingMode = SmoothingMode.None;

        var outer = new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        var woodBand = Rectangle.Inflate(outer, -1, -1);
        var goldTrim = Rectangle.Inflate(outer, -4, -4);
        var innerShadow = Rectangle.Inflate(outer, -5, -5);
        var fillRect = Rectangle.Inflate(outer, -6, -6);

        // Nền giấy da
        using (var fillBrush = new SolidBrush(fillColor))
        {
            g.FillRectangle(fillBrush, fillRect);
        }

        // Khung gỗ 3 lớp kiểu bảng thông báo Stardew Valley
        using (var woodPen = new Pen(StardewPalette.WoodMid, 3))
        {
            g.DrawRectangle(woodPen, woodBand.X + 1, woodBand.Y + 1, woodBand.Width - 2, woodBand.Height - 2);
        }

        // Viền ngoài nâu đậm
        using (var darkPen = new Pen(StardewPalette.WoodDarkBorder, 1))
        {
            g.DrawRectangle(darkPen, outer);
        }

        // Viền highlight ánh vàng mặt trên/trái
        using (var lightPen = new Pen(StardewPalette.WoodBevelLight, 1))
        {
            g.DrawLine(lightPen, woodBand.Left, woodBand.Top, woodBand.Right, woodBand.Top);
            g.DrawLine(lightPen, woodBand.Left, woodBand.Top, woodBand.Left, woodBand.Bottom);
        }

        // Viền tối mặt dưới/phải của khung gỗ
        using (var deepWoodPen = new Pen(StardewPalette.WoodOuter, 1))
        {
            g.DrawLine(deepWoodPen, woodBand.Left, woodBand.Bottom, woodBand.Right, woodBand.Bottom);
            g.DrawLine(deepWoodPen, woodBand.Right, woodBand.Top, woodBand.Right, woodBand.Bottom);
        }

        // Viền lồng vàng ấm và bóng lõm nhẹ
        using (var trimPen = new Pen(StardewPalette.WoodBevelLight, 1))
        {
            g.DrawRectangle(trimPen, goldTrim);
        }

        using (var shadowPen = new Pen(StardewPalette.ParchmentBorderInner, 1))
        {
            g.DrawRectangle(shadowPen, innerShadow);
        }

        // Chốt gỗ nhỏ ở 4 góc tạo cảm giác thủ công cozy
        using var pegBrush = new SolidBrush(StardewPalette.WoodDarkBorder);
        using var pegHighlight = new SolidBrush(StardewPalette.GoldHighlight);
        var pegs = new[]
        {
            new Point(outer.Left + 2, outer.Top + 2),
            new Point(outer.Right - 4, outer.Top + 2),
            new Point(outer.Left + 2, outer.Bottom - 4),
            new Point(outer.Right - 4, outer.Bottom - 4)
        };
        foreach (var peg in pegs)
        {
            g.FillRectangle(pegBrush, peg.X, peg.Y, 3, 3);
            g.FillRectangle(pegHighlight, peg.X, peg.Y, 1, 1);
        }
    }

    public static void DrawWoodBanner(Graphics g, Rectangle bounds, Color baseColor, bool drawBottomBorder = true)
    {
        using var baseBrush = new SolidBrush(baseColor);
        g.FillRectangle(baseBrush, bounds);

        // Đường vân gỗ ngang tinh tế
        using var grainLight = new Pen(Color.FromArgb(26, 255, 224, 166), 1);
        using var grainDark = new Pen(Color.FromArgb(36, 28, 12, 4), 1);
        for (int y = bounds.Top + 6; y < bounds.Bottom - 4; y += 14)
        {
            g.DrawLine(grainLight, bounds.Left, y, bounds.Right, y);
            g.DrawLine(grainDark, bounds.Left, y + 1, bounds.Right, y + 1);
        }

        if (drawBottomBorder)
        {
            using var bevelLight = new Pen(StardewPalette.WoodBevelLight, 1);
            using var bevelDark = new Pen(StardewPalette.WoodDarkBorder, 2);
            g.DrawLine(bevelLight, bounds.Left, bounds.Bottom - 3, bounds.Right, bounds.Bottom - 3);
            g.DrawLine(bevelDark, bounds.Left, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        }
    }

    public static void DrawPillBadge(
        Graphics g,
        Rectangle rect,
        string text,
        Font font,
        Color fill,
        Color border,
        Color textColor)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        using var path = CreateRoundedRect(rect, 5);
        using var fillBrush = new SolidBrush(fill);
        using var borderPen = new Pen(border, 1);
        g.FillPath(fillBrush, path);
        g.DrawPath(borderPen, path);

        TextRenderer.DrawText(
            g,
            text,
            font,
            rect,
            textColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    public static void DrawStardewCheckbox(
        Graphics g,
        Rectangle rect,
        bool isChecked,
        bool isDisabledByParent,
        bool isHovered)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var fill = isDisabledByParent
            ? StardewPalette.StoneFill
            : isChecked
                ? StardewPalette.LeafButtonFill
                : isHovered
                    ? StardewPalette.ParchmentHover
                    : StardewPalette.ParchmentLight;

        var border = isDisabledByParent
            ? StardewPalette.StoneBorder
            : isChecked
                ? StardewPalette.LeafText
                : StardewPalette.WoodOuter;

        using (var path = CreateRoundedRect(rect, 4))
        using (var fillBrush = new SolidBrush(fill))
        using (var borderPen = new Pen(border, 1.8f))
        {
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);
        }

        if (isChecked)
        {
            using var checkPen = new Pen(Color.FromArgb(255, 250, 232), 2.5f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            var p1 = new PointF(rect.X + rect.Width * 0.24f, rect.Y + rect.Height * 0.52f);
            var p2 = new PointF(rect.X + rect.Width * 0.44f, rect.Y + rect.Height * 0.72f);
            var p3 = new PointF(rect.X + rect.Width * 0.78f, rect.Y + rect.Height * 0.30f);
            g.DrawLines(checkPen, new[] { p1, p2, p3 });
        }
        else if (isDisabledByParent)
        {
            using var dashPen = new Pen(StardewPalette.StoneText, 2f);
            g.DrawLine(
                dashPen,
                rect.X + 5,
                rect.Y + rect.Height / 2,
                rect.Right - 5,
                rect.Y + rect.Height / 2);
        }
    }

    public static void DrawStarEmblem(Graphics g, Rectangle rect)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Huy hiệu sao vàng kiểu Stardew Valley (Starfruit vibe)
        var cx = rect.X + rect.Width / 2f;
        var cy = rect.Y + rect.Height / 2f + 1f;
        var outerR = Math.Min(rect.Width, rect.Height) * 0.44f;
        var innerR = outerR * 0.46f;

        var points = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            var angle = -Math.PI / 2 + i * Math.PI / 5;
            var r = i % 2 == 0 ? outerR : innerR;
            points[i] = new PointF(
                cx + (float)(Math.Cos(angle) * r),
                cy + (float)(Math.Sin(angle) * r));
        }

        // Lá xanh nhỏ phía trên
        using (var leafBrush = new SolidBrush(StardewPalette.LeafButtonFill))
        using (var leafPen = new Pen(StardewPalette.LeafText, 1.3f))
        {
            var leafRect = new RectangleF(cx - 4, rect.Y + 1, 9, 6);
            g.FillEllipse(leafBrush, leafRect);
            g.DrawEllipse(leafPen, leafRect);
        }

        // Thân sao vàng
        using (var starBrush = new LinearGradientBrush(
                   rect,
                   StardewPalette.GoldHighlight,
                   StardewPalette.GoldPressed,
                   LinearGradientMode.Vertical))
        using (var starPen = new Pen(StardewPalette.WoodDarkBorder, 1.8f) { LineJoin = LineJoin.Round })
        {
            g.FillPolygon(starBrush, points);
            g.DrawPolygon(starPen, points);
        }

        // Mắt nhỏ dễ thương kiểu Starfruit/Junimo
        using var eyeBrush = new SolidBrush(StardewPalette.WoodDarkBorder);
        g.FillEllipse(eyeBrush, cx - 4.5f, cy - 1.5f, 2.5f, 2.8f);
        g.FillEllipse(eyeBrush, cx + 2.0f, cy - 1.5f, 2.5f, 2.8f);
    }

    public static Icon CreateAppIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            DrawStarEmblem(g, new Rectangle(1, 1, 30, 30));
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    public static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        if (diameter > bounds.Width) diameter = bounds.Width;
        if (diameter > bounds.Height) diameter = bounds.Height;

        if (diameter <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }
}
