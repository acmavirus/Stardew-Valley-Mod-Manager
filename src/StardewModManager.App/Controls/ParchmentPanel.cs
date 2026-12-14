using StardewModManager.App.Theme;

namespace StardewModManager.App.Controls;

public sealed class ParchmentPanel : Panel
{
    private Color _parchmentColor = StardewPalette.ParchmentMain;

    public Color ParchmentColor
    {
        get => _parchmentColor;
        set
        {
            _parchmentColor = value;
            BackColor = value;
            Invalidate();
        }
    }

    public ParchmentPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Padding = new Padding(12);
        BackColor = _parchmentColor;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        StardewGraphics.DrawStardewParchmentFrame(e.Graphics, ClientRectangle, _parchmentColor);
    }
}
