using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace PhoneMix;

internal static class Theme
{
    public static readonly Color Surface = Color.FromArgb(16, 18, 21);
    public static readonly Color Layer = Color.FromArgb(27, 30, 34);
    public static readonly Color Raised = Color.FromArgb(49, 54, 61);
    public static readonly Color Ink = Color.FromArgb(240, 244, 247);
    public static readonly Color Muted = Color.FromArgb(167, 177, 188);
    public static readonly Color Accent = Color.FromArgb(110, 231, 211);
    public static readonly Color Pale = Color.FromArgb(39, 58, 59);
    public static readonly Color Border = Color.FromArgb(51, 55, 61);
    public const TextFormatFlags Line = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
}

internal enum Glyph { None, Speaker, Silence, Bluetooth, Plus, Refresh, Minimize, Exit, Down, Output }

internal sealed class FlatAction : Button
{
    private bool hover, down;
    [DefaultValue(Glyph.None)]
    internal Glyph Symbol { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Color Fill { get; set; } = Color.Transparent;
    [DefaultValue(false)]
    internal bool Device { get; set; }

    public FlatAction()
    {
        SetStyle(ControlStyles.Opaque | ControlStyles.OptimizedDoubleBuffer, true);
        UseVisualStyleBackColor = false;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = FlatAppearance.MouseDownBackColor = Color.Transparent;
        BackColor = Theme.Layer;
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        // 自绘 ButtonBase 不会为每次绘制清空复用的缓冲区，先覆盖整个控件。
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f;
        bool highlight = hover && Enabled;
        Color fill = Fill;
        if (fill != Color.Transparent && !Enabled) fill = Theme.Raised;
        if (highlight && !Device)
            fill = Symbol == Glyph.Exit ? Color.FromArgb(188,56,66) :
                fill == Color.Transparent ? Theme.Raised :
                down ? ControlPaint.Dark(fill, .08f) : ControlPaint.Light(fill, .16f);
        if (fill != Color.Transparent)
        {
            using var bg = new SolidBrush(fill);
            g.FillRoundedRectangle(bg, ClientRectangle, new SizeF(17*s,17*s));
        }
        var color = Device ? highlight ? Theme.Accent : Theme.Ink :
                    Enabled ? ForeColor : Color.FromArgb(142,151,160);
        var size = TextRenderer.MeasureText(g, Text, Font, new Size(16384,2048),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        int icon = (int)(18*s), gap = Text.Length != 0 ? (int)(8*s) : 0;
        if (Device)
        {
            int w = Enabled ? Width - icon - gap : Width;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,w,Height),color,Theme.Line);
            if (Enabled) DrawGlyph(g, Glyph.Down, Math.Min(size.Width,w)+gap, (Height-icon)/2f, icon, Theme.Muted);
        }
        else
        {
            var box = ClientRectangle;
            if (Symbol != Glyph.None)
            {
                int x = (Width-icon-gap-size.Width)/2;
                DrawGlyph(g,Symbol,x,(Height-icon)/2f,icon,color);
                box.X = x + icon + gap;
                box.Width = Width - box.X;
            }
            if (Text.Length > 0)
                TextRenderer.DrawText(g,Text,Font,box,color,Theme.Line |
                    (Symbol == Glyph.None ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle,-3,-3),color,
            fill == Color.Transparent ? BackColor : fill);
    }

    public static void DrawGlyph(Graphics g, Glyph symbol, float x, float y, float width, Color color)
    {
        var transform = g.Save();
        g.TranslateTransform(x,y);
        g.ScaleTransform(width/20,width/20);
        using var pen = new Pen(color, 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        void Line(params Point[] points) => g.DrawLines(pen, points);
        switch (symbol)
        {
            case Glyph.Plus: g.DrawLine(pen,4,10,16,10); g.DrawLine(pen,10,4,10,16); break;
            case Glyph.Down: Line(new(5,8),new(10,13),new(15,8)); break;
            case Glyph.Exit: g.DrawLine(pen,4,4,16,16); g.DrawLine(pen,16,4,4,16); break;
            case Glyph.Minimize: g.DrawLine(pen,3,10,17,10); break;
            case Glyph.Refresh:
                g.DrawArc(pen,3,3,14,14,-30,302); Line(new(12,1),new(16,3),new(12,6)); break;
            case Glyph.Bluetooth: Line(new(5,5),new(15,15),new(10,19),new(10,1),new(15,5),new(5,15)); break;
            case Glyph.Speaker:
            case Glyph.Silence:
                Line(new(2,7),new(5,7),new(10,3),new(10,17),new(5,13),new(2,13),new(2,7));
                if (symbol == Glyph.Speaker) { g.DrawArc(pen,6,5,9,10,-46,92); g.DrawArc(pen,3,2,15,16,-42,84); }
                else { g.DrawLine(pen,14,8,18,12); g.DrawLine(pen,14,12,18,8); }
                break;
            case Glyph.Output:
                g.DrawArc(pen,2,2,16,16,180,180);
                g.DrawRoundedRectangle(pen,new Rectangle(2,10,4,7),new Size(2,2));
                g.DrawRoundedRectangle(pen,new Rectangle(14,10,4,7),new Size(2,2));
                break;
        }
        g.Restore(transform);
    }
}

internal sealed class VolumeBar : Control
{
    private int level;
    [DefaultValue(0)]
    internal int Value
    {
        get => level;
        set
        {
            int next = Math.Clamp(value, 0, 100);
            if (level == next) return;
            level = next;
            AccessibleDescription = $"{level}%";
            Invalidate();
        }
    }
    public event EventHandler? Scroll;
    public VolumeBar()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
        BackColor = Theme.Layer;
        Cursor = Cursors.Hand;
    }
    private int MarginX => LogicalToDeviceUnits(10);
    private void Set(int n)
    {
        if (!Enabled) return;
        int previous = Value;
        Value = n;
        if (Value != previous) Scroll?.Invoke(this, EventArgs.Empty);
    }
    private void At(int x) => Set((int)Math.Round((x-MarginX)*100.0/Math.Max(1,Width-2*MarginX)));
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { Focus(); Capture = true; At(e.X); }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture && e.Button == MouseButtons.Left) At(e.X);
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Capture = false; }
    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down
            or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control || e.Alt || e.Handled) return;
        int step = e.Shift ? 5 : 1;
        int? next = e.KeyCode switch
        {
            Keys.Left or Keys.Down => Value - step, Keys.Right or Keys.Up => Value + step,
            Keys.Home => 0, Keys.End => 100, Keys.PageUp => Value + 5, Keys.PageDown => Value - 5, _ => null
        };
        if (next.HasValue) { Set(next.Value); e.SuppressKeyPress = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f, y = Height/2f;
        float pos = MarginX + (Width-2*MarginX)*(Value/100f);
        using var pen = new Pen(Color.FromArgb(60,65,72), 5*s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen,MarginX,y,Width-MarginX,y);
        if (Enabled && Value > 0) { pen.Color = Theme.Accent; g.DrawLine(pen,MarginX,y,pos,y); }
        float r = (Enabled ? 8 : 6)*s;
        using var knob = new SolidBrush(Enabled ? Theme.Ink : Color.FromArgb(105,113,121));
        g.FillEllipse(knob,pos-r,y-r,2*r,2*r);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle);
    }
}

internal sealed class SwitchRow : CheckBox
{
    public SwitchRow()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.Opaque, true);
        AutoSize = false;
        BackColor = Theme.Surface;
        Cursor = Cursors.Hand;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi/96f;
        float x = Width - 39*s, y = (Height-22*s)/2;
        using var fill = new SolidBrush(Checked ? Theme.Accent : Color.FromArgb(64,70,79));
        g.FillRoundedRectangle(fill,new RectangleF(x,y,38*s,22*s),new SizeF(22*s,22*s));
        fill.Color = Checked ? Theme.Surface : Theme.Ink;
        g.FillEllipse(fill,x+(Checked ? 19 : 3)*s,y+3*s,16*s,16*s);
        TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,Width-LogicalToDeviceUnits(44),Height),ForeColor,Theme.Line);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}
