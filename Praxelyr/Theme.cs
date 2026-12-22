using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Praxelyr;

internal static class UiExtensions
{
    public static int S(this Control control, int px) => control.LogicalToDeviceUnits(px);

    public static Font CreateSmallRowFont(this Control control) =>
        new(control.Font.FontFamily, control.Font.Size * (8.5F / 9F), FontStyle.Regular);

    public static void ScaleLayoutOnDpiChange(this Control root, int oldDpi, int newDpi)
    {
        if (oldDpi <= 0 || newDpi <= 0 || oldDpi == newDpi) return;
        var factor = (float)newDpi / oldDpi;
        ScaleTableLayouts(root, factor);
    }

    private static void ScaleTableLayouts(Control parent, float factor)
    {
        foreach (Control child in parent.Controls)
        {
            if (child is TableLayoutPanel tlp)
            {
                foreach (ColumnStyle col in tlp.ColumnStyles)
                {
                    if (col.SizeType == SizeType.Absolute && col.Width > 0)
                    {
                        col.Width = MathF.Round(col.Width * factor);
                    }
                }
                foreach (RowStyle row in tlp.RowStyles)
                {
                    if (row.SizeType == SizeType.Absolute && row.Height > 0)
                    {
                        row.Height = MathF.Round(row.Height * factor);
                    }
                }
            }
            if (child.HasChildren)
            {
                ScaleTableLayouts(child, factor);
            }
        }
    }
}

internal static class Theme
{
    public static readonly Color WindowBg = Color.FromArgb(0x1E, 0x1E, 0x1E);
    public static readonly Color SurfaceBg = Color.FromArgb(0x25, 0x25, 0x26);
    public static readonly Color HeaderBg = Color.FromArgb(0x2D, 0x2D, 0x2D);
    public static readonly Color ControlBg = Color.FromArgb(0x2D, 0x2D, 0x2D);
    public static readonly Color ControlHoverBg = Color.FromArgb(0x3C, 0x3C, 0x3C);
    public static readonly Color ControlPressBg = Color.FromArgb(0x4A, 0x4A, 0x4A);
    public static readonly Color RowHoverBg = Color.FromArgb(0x2A, 0x2D, 0x2E);
    public static readonly Color RowSelectedBg = Color.FromArgb(0x37, 0x37, 0x3D);
    public static readonly Color RowDivider = Color.FromArgb(0x2B, 0x2B, 0x2C);
    public static readonly Color Border = Color.FromArgb(0x3C, 0x3C, 0x3C);
    public static readonly Color BorderFocus = Color.FromArgb(0x68, 0x68, 0x68);
    public static readonly Color TextPrimary = Color.FromArgb(0xCC, 0xCC, 0xCC);
    public static readonly Color TextBright = Color.FromArgb(0xE0, 0xE0, 0xE0);
    public static readonly Color TextMuted = Color.FromArgb(0x85, 0x85, 0x85);
    public static readonly Color TextDisabled = Color.FromArgb(0x5A, 0x5A, 0x5A);
    public static readonly Color BarFill = Color.FromArgb(0x7A, 0x7A, 0x7A);

    public static readonly Font RegularFont = new("Segoe UI", 9F, FontStyle.Regular);
    public static readonly Font SemiboldFont = new("Segoe UI Semibold", 9F, FontStyle.Regular);
    public static readonly Font SmallFont = new("Segoe UI", 8.5F, FontStyle.Regular);
}

internal static class NativeTheme
{
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    public static void ApplyWindowChrome(Form form)
    {
        if (form.IsHandleCreated) SetChromeAttributes(form.Handle);
        form.HandleCreated += (_, _) => SetChromeAttributes(form.Handle);
    }

    public static void ApplyDarkScrollbars(Control control)
    {
        if (control.IsHandleCreated) _ = SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        control.HandleCreated += (_, _) => _ = SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
    }

    public static void ApplyDarkThemeToHandle(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) _ = SetWindowTheme(hwnd, "DarkMode_Explorer", null);
    }

    private static void SetChromeAttributes(IntPtr hwnd)
    {
        var enabled = 1;
        if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
        {
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));
        }

        var captionColor = ToColorRef(Theme.WindowBg);
        var textColor = ToColorRef(Theme.TextPrimary);
        var borderColor = ToColorRef(Theme.Border);
        _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));
    }

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);
}

internal sealed class DarkButton : Button
{
    private bool hovered;
    private bool pressed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool ShowBorder { get; set; } = true;

    public DarkButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Theme.ControlBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;
        Cursor = Cursors.Default;
        TabStop = true;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left)
        {
            pressed = true;
            Invalidate();
        }
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseMove(MouseEventArgs mevent)
    {
        if ((mevent.Button & MouseButtons.Left) != 0)
        {
            var inside = ClientRectangle.Contains(mevent.Location);
            if (pressed != inside)
            {
                pressed = inside;
                Invalidate();
            }
        }
        base.OnMouseMove(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        pressed = false;
        hovered = ClientRectangle.Contains(mevent.Location);
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled)
        {
            hovered = false;
            pressed = false;
        }
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        var rect = ClientRectangle;

        Color bg;
        if (!Enabled) bg = Theme.SurfaceBg;
        else if (pressed) bg = Theme.ControlPressBg;
        else if (hovered) bg = Theme.ControlHoverBg;
        else bg = BackColor;

        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, rect);

        if (rect.Width > 1 && rect.Height > 1)
        {
            var drawFocus = Focused && ShowFocusCues;
            if (ShowBorder || drawFocus)
            {
                var borderColor = drawFocus ? Theme.BorderFocus : Theme.Border;
                using var borderPen = new Pen(borderColor);
                g.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);
            }
        }

        var textColor = Enabled ? ForeColor : Theme.TextDisabled;
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g, Text, Font, rect, textColor, flags);
    }
}

internal sealed class DarkComboBox : ComboBox
{
    private const int WmPaint = 0x000F;
    private const int WmEraseBkgnd = 0x0014;
    private const int WmLButtonUp = 0x0202;
    private const int WmCaptureChanged = 0x0215;
    private bool hovered;

    public DarkComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        ItemHeight = 20;
        BackColor = Theme.ControlBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(16, LogicalToDeviceUnits(20));

        var info = new ComboBoxInfo { CbSize = Marshal.SizeOf<ComboBoxInfo>() };
        if (GetComboBoxInfo(Handle, ref info) && info.HwndList != IntPtr.Zero)
        {
            NativeTheme.ApplyDarkThemeToHandle(info.HwndList);
        }
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = Math.Max(16, LogicalToDeviceUnits(20));
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnDropDown(EventArgs e)
    {
        Invalidate();
        base.OnDropDown(e);
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        Invalidate();
        base.OnDropDownClosed(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled) hovered = false;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        if ((e.State & DrawItemState.ComboBoxEdit) != 0) return;

        var selected = (e.State & DrawItemState.Selected) != 0;
        var bg = selected ? Theme.RowSelectedBg : Theme.SurfaceBg;
        var fg = Enabled ? (selected ? Theme.TextBright : Theme.TextPrimary) : Theme.TextDisabled;

        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        var pad = LogicalToDeviceUnits(8);
        var textRect = new Rectangle(e.Bounds.X + pad, e.Bounds.Y, Math.Max(1, e.Bounds.Width - (pad * 2)), e.Bounds.Height);
        var text = Items[e.Index]?.ToString() ?? string.Empty;
        TextRenderer.DrawText(e.Graphics, text, Font, textRect, fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmEraseBkgnd)
        {
            m.Result = (IntPtr)1;
            return;
        }

        if (m.Msg == WmPaint)
        {
            if (!IsHandleCreated || IsDisposed)
            {
                base.WndProc(ref m);
                return;
            }

            var hdc = BeginPaint(Handle, out var ps);
            try
            {
                var rect = ClientRectangle;
                if (hdc != IntPtr.Zero && rect.Width > 2 && rect.Height > 2)
                {
                    using var buffered = BufferedGraphicsManager.Current.Allocate(hdc, rect);
                    PaintControlSurface(buffered.Graphics, rect);
                    buffered.Render();
                }
            }
            finally
            {
                EndPaint(Handle, ref ps);
            }
            m.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref m);
        if (m.Msg is WmLButtonUp or WmCaptureChanged)
        {
            Invalidate();
        }
    }

    private void PaintControlSurface(Graphics g, Rectangle rect)
    {
        var bg = Enabled ? Theme.ControlBg : Theme.SurfaceBg;
        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, rect);

        var borderColor = Enabled && (Focused || hovered || DroppedDown) ? Theme.BorderFocus : Theme.Border;
        using var borderPen = new Pen(borderColor);
        g.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);

        var textColor = Enabled ? Theme.TextPrimary : Theme.TextDisabled;
        var text = SelectedIndex >= 0 ? (Items[SelectedIndex]?.ToString() ?? string.Empty) : string.Empty;
        var padLeft = this.S(8);
        var padRight = this.S(26);
        var textRect = new Rectangle(padLeft, 0, Math.Max(1, rect.Width - padLeft - padRight), rect.Height);
        TextRenderer.DrawText(g, text, Font, textRect, textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var chevronHalf = this.S(3);
        var cx = rect.Width - this.S(14);
        var cy = (rect.Height - chevronHalf) / 2;
        using var chevronPen = new Pen(textColor, Math.Max(1.2F, this.S(14) / 10F));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.DrawLines(chevronPen, [new Point(cx - chevronHalf, cy), new Point(cx, cy + chevronHalf), new Point(cx + chevronHalf, cy)]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintStruct
    {
        public IntPtr Hdc;
        public bool FErase;
        public Rectangle RcPaint;
        public bool FRestore;
        public bool FIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[]? RgbReserved;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr hWnd, out PaintStruct lpPaint);

    [DllImport("user32.dll")]
    private static extern bool EndPaint(IntPtr hWnd, ref PaintStruct lpPaint);

    [StructLayout(LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        public int CbSize;
        public Rectangle RcItem;
        public Rectangle RcButton;
        public int ButtonState;
        public IntPtr HwndCombo;
        public IntPtr HwndEdit;
        public IntPtr HwndList;
    }

    [DllImport("user32.dll")]
    private static extern bool GetComboBoxInfo(IntPtr hwnd, ref ComboBoxInfo info);
}

internal sealed class DarkCheckBox : CheckBox
{
    private bool hovered;

    public DarkCheckBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AutoSize = false;
        BackColor = Theme.SurfaceBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled) hovered = false;
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.Clear(BackColor);

        var boxSize = LogicalToDeviceUnits(14);
        var gap = LogicalToDeviceUnits(8);
        var boxY = (Height - boxSize) / 2;
        var boxRect = new Rectangle(0, boxY, boxSize - 1, boxSize - 1);

        using var boxBrush = new SolidBrush(Theme.SurfaceBg);
        g.FillRectangle(boxBrush, boxRect);

        var borderColor = !Enabled ? Theme.TextDisabled : (hovered || Focused ? Theme.TextMuted : Theme.BorderFocus);
        using var borderPen = new Pen(borderColor);
        g.DrawRectangle(borderPen, boxRect);

        if (Checked)
        {
            using var checkPen = new Pen(Enabled ? Theme.TextPrimary : Theme.TextDisabled, Math.Max(1.4F, boxSize / 9F));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawLines(checkPen, [
                new Point(boxSize * 3 / 14, boxY + (boxSize * 7 / 14)),
                new Point(boxSize * 6 / 14, boxY + (boxSize * 10 / 14)),
                new Point(boxSize * 11 / 14, boxY + (boxSize * 4 / 14))
            ]);
            g.SmoothingMode = SmoothingMode.Default;
        }

        var textRect = new Rectangle(boxSize + gap, 0, Math.Max(1, Width - boxSize - gap), Height);
        var fg = Enabled ? ForeColor : Theme.TextDisabled;
        TextRenderer.DrawText(g, Text, Font, textRect, fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class DarkListBox : ListBox
{
    private const int WmEraseBkgnd = 0x0014;
    private const int WmVScroll = 0x0115;

    public int HoveredIndex { get; private set; } = -1;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int LogicalItemHeight { get; set; } = 32;

    public DarkListBox()
    {
        DoubleBuffered = true;
        DrawMode = DrawMode.OwnerDrawFixed;
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.SurfaceBg;
        ForeColor = Theme.TextPrimary;
        Font = Theme.RegularFont;
        NativeTheme.ApplyDarkScrollbars(this);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = Math.Max(16, LogicalToDeviceUnits(LogicalItemHeight));
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ItemHeight = Math.Max(16, LogicalToDeviceUnits(LogicalItemHeight));
        Invalidate();
    }

    public void ResetHover()
    {
        if (HoveredIndex == -1) return;
        var previous = HoveredIndex;
        HoveredIndex = -1;
        if (previous >= 0 && previous < Items.Count) Invalidate(GetItemRectangle(previous));
    }

    private void UpdateHover(Point location)
    {
        var index = IndexFromPoint(location);
        if (index == HoveredIndex) return;

        var previous = HoveredIndex;
        HoveredIndex = index;
        if (previous >= 0 && previous < Items.Count) Invalidate(GetItemRectangle(previous));
        if (HoveredIndex >= 0 && HoveredIndex < Items.Count) Invalidate(GetItemRectangle(HoveredIndex));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        UpdateHover(e.Location);
        base.OnMouseMove(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        UpdateHover(PointToClient(Cursor.Position));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        UpdateHover(PointToClient(Cursor.Position));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        ResetHover();
        base.OnMouseLeave(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmEraseBkgnd)
        {
            if (m.WParam != IntPtr.Zero)
            {
                if (Items.Count == 0)
                {
                    using var g = Graphics.FromHdc(m.WParam);
                    using var brush = new SolidBrush(BackColor);
                    g.FillRectangle(brush, ClientRectangle);
                }
                else
                {
                    var lastRect = GetItemRectangle(Items.Count - 1);
                    var top = Math.Max(0, lastRect.Bottom);
                    if (top < ClientRectangle.Bottom)
                    {
                        using var g = Graphics.FromHdc(m.WParam);
                        using var brush = new SolidBrush(BackColor);
                        g.FillRectangle(brush, 0, top, ClientRectangle.Width, ClientRectangle.Bottom - top);
                    }
                }
            }
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == WmVScroll)
        {
            UpdateHover(PointToClient(Cursor.Position));
        }
    }
}

internal sealed class MemoryBar : Control
{
    private int percent;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Percent
    {
        get => percent;
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            if (percent == clamped) return;
            percent = clamped;
            Invalidate();
        }
    }

    public MemoryBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = 8;
        TabStop = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = ClientRectangle;
        if (rect.Width < 2 || rect.Height < 2) return;

        using var bgBrush = new SolidBrush(Theme.WindowBg);
        g.FillRectangle(bgBrush, rect);

        var innerWidth = rect.Width - 2;
        var fillWidth = (int)Math.Round(innerWidth * (percent / 100.0));
        if (fillWidth > 0)
        {
            using var fillBrush = new SolidBrush(Theme.BarFill);
            g.FillRectangle(fillBrush, 1, 1, fillWidth, rect.Height - 2);
        }

        using var borderPen = new Pen(Theme.Border);
        g.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);
    }
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.TextPrimary : Theme.TextDisabled;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(Theme.Border);
        e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.SurfaceBg;
        public override Color ImageMarginGradientBegin => Theme.SurfaceBg;
        public override Color ImageMarginGradientMiddle => Theme.SurfaceBg;
        public override Color ImageMarginGradientEnd => Theme.SurfaceBg;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Theme.Border;
        public override Color MenuItemSelected => Theme.RowSelectedBg;
        public override Color MenuItemSelectedGradientBegin => Theme.RowSelectedBg;
        public override Color MenuItemSelectedGradientEnd => Theme.RowSelectedBg;
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Theme.Border;
    }
}
