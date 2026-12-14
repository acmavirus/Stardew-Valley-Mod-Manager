using System.Drawing.Drawing2D;
using StardewModManager.App.Theme;

namespace StardewModManager.App.Controls;

public sealed class StardewSearchBox : UserControl
{
    private readonly TextBox _textBox;
    private readonly Label _clearButton;
    private bool _isFocused;

    public event EventHandler? SearchTextChanged;
    public event EventHandler? SearchSubmitted;

    public string SearchText
    {
        get => _textBox.Text;
        set => _textBox.Text = value;
    }

    public string PlaceholderText
    {
        get => _textBox.PlaceholderText;
        set => _textBox.PlaceholderText = value;
    }

    public StardewSearchBox()
    {
        SetStyle(
            ControlStyles.Opaque |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = StardewPalette.ParchmentMain;

        _textBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = StardewPalette.ParchmentLight,
            ForeColor = StardewPalette.InkPrimary,
            Font = StardewFonts.Body,
            PlaceholderText = "Tìm theo tên mod, tác giả, mã mod...",
            Anchor = AnchorStyles.Left | AnchorStyles.Right
        };

        _clearButton = new Label
        {
            Text = "×",
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = StardewPalette.InkMuted,
            BackColor = StardewPalette.ParchmentLight,
            TextAlign = ContentAlignment.MiddleCenter,
            Width = 24,
            Height = 24,
            Cursor = Cursors.Hand,
            Visible = false
        };

        _textBox.TextChanged += (_, _) =>
        {
            _clearButton.Visible = !string.IsNullOrEmpty(_textBox.Text);
            SearchTextChanged?.Invoke(this, EventArgs.Empty);
        };

        _textBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                SearchSubmitted?.Invoke(this, EventArgs.Empty);
            }
        };

        _textBox.GotFocus += (_, _) =>
        {
            _isFocused = true;
            Invalidate();
        };

        _textBox.LostFocus += (_, _) =>
        {
            _isFocused = false;
            Invalidate();
        };

        _clearButton.Click += (_, _) =>
        {
            _textBox.Clear();
            _textBox.Focus();
        };

        _clearButton.MouseEnter += (_, _) => _clearButton.ForeColor = StardewPalette.BerryText;
        _clearButton.MouseLeave += (_, _) => _clearButton.ForeColor = StardewPalette.InkMuted;

        Controls.Add(_textBox);
        Controls.Add(_clearButton);
        Height = 34;
        LayoutInnerControls();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInnerControls();
        Invalidate();
    }

    private void LayoutInnerControls()
    {
        if (_textBox is null || _clearButton is null)
            return;

        const int leftIconWidth = 30;
        const int rightPadding = 28;
        var textTop = Math.Max(4, (Height - _textBox.PreferredHeight) / 2);

        _textBox.Location = new Point(leftIconWidth, textTop);
        _textBox.Width = Math.Max(40, Width - leftIconWidth - rightPadding);

        _clearButton.Location = new Point(Width - 28, Math.Max(2, (Height - _clearButton.Height) / 2));
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Đã xóa nền hoàn toàn bằng g.Clear trong OnPaint
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(ResolveOpaqueParentBackColor());
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var rect = new Rectangle(1, 1, Width - 3, Height - 3);
        using var path = StardewGraphics.CreateRoundedRect(rect, 5);
        using var bgBrush = new SolidBrush(StardewPalette.ParchmentLight);
        using var borderPen = new Pen(
            _isFocused ? StardewPalette.WoodMid : StardewPalette.ParchmentBorderInner,
            _isFocused ? 2f : 1.4f);

        g.FillPath(bgBrush, path);
        g.DrawPath(borderPen, path);

        // Vẽ kính lúp nhỏ bên trái
        using var iconPen = new Pen(StardewPalette.InkSecondary, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        var cy = Height / 2;
        g.DrawEllipse(iconPen, 10, cy - 6, 10, 10);
        g.DrawLine(iconPen, 18.5f, cy + 2.5f, 22.5f, cy + 6.5f);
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
}
