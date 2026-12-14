namespace StardewModManager.App.Controls;

/// <summary>
/// ListBox vẽ tùy biến với bộ đệm đôi (Double Buffering) thực sự,
/// chặn WM_ERASEBKGND của Win32 để loại bỏ hoàn toàn hiện tượng nháy/giật khi hover, cuộn hoặc cập nhật ảnh.
/// </summary>
public abstract class DoubleBufferedListBox : ListBox
{
    private const int WM_ERASEBKGND = 0x0014;
    private const int WM_VSCROLL = 0x0115;
    private const int WM_MOUSEWHEEL = 0x020A;

    protected DoubleBufferedListBox()
    {
        SetStyle(
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.ResizeRedraw,
            true);

        DrawMode = DrawMode.OwnerDrawFixed;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_ERASEBKGND)
        {
            m.Result = (IntPtr)1;
            return;
        }

        base.WndProc(ref m);

        if (m.Msg == WM_VSCROLL || m.Msg == WM_MOUSEWHEEL)
        {
            Invalidate();
        }
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var bgBrush = new SolidBrush(BackColor);
        e.Graphics.FillRectangle(bgBrush, e.ClipRectangle);

        if (Items.Count == 0)
            return;

        var startIndex = Math.Max(0, TopIndex);
        for (int i = startIndex; i < Items.Count; i++)
        {
            var itemRect = GetItemRectangle(i);
            if (itemRect.Top >= ClientRectangle.Bottom)
                break;

            if (!e.ClipRectangle.IntersectsWith(itemRect))
                continue;

            var state = SelectedIndex == i
                ? DrawItemState.Selected
                : DrawItemState.Default;

            if (Focused && SelectedIndex == i)
                state |= DrawItemState.Focus;

            OnDrawItem(new DrawItemEventArgs(
                e.Graphics,
                Font,
                itemRect,
                i,
                state,
                ForeColor,
                BackColor));
        }
    }
}
