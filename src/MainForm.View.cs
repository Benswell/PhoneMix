using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static PhoneMix.Theme;

namespace PhoneMix;

internal sealed partial class MainForm
{
    private Phone[] devices = [];
    private readonly FlatAction phones = new() { Device = true }, connect = new(), refresh = new(), choose = new(), mute = new();
    private readonly Label badge = new(), hint = new(), route = new(), amount = new(), output = new();
    private readonly VolumeBar slider = new();
    private readonly SwitchRow autoConnect = new(), hotKey = new();
    private readonly ToolTip tips = new() { AutoPopDelay = 12000 };
    private readonly ContextMenuStrip menu = new(), picker = new();
    private readonly NotifyIcon tray = new();
    private readonly ToolStripMenuItem trayConnect = new(), trayMute = new();
    private readonly List<Font> typefaces = new();
    private readonly Icon logo = LoadIcon(32);
    private Bitmap? backdrop;
    private bool viewReady;

    private static Icon LoadIcon(int size)
    {
        using var data = typeof(MainForm).Assembly.GetManifestResourceStream("PhoneMix.ico")!;
        using var image = new Icon(data, size, size);
        return (Icon)image.Clone();
    }

    private Font Face(float size, bool bold = false, string family = "Microsoft YaHei UI")
    {
        var font = new Font(family, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        typefaces.Add(font);
        return font;
    }

    private void BuildView()
    {
        SuspendLayout();
        Text = "PhoneMix  ·  手机音频";
        Icon = logo;
        BackColor = Surface;
        ForeColor = Ink;
        Font = Face(10);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = false;
        DoubleBuffered = true;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(516, 564);
        var section = Face(11, true);
        var small = Face(9.25f);
        var action = Face(10, true);
        var regular = Face(10);

        void Place(Control c, int x, int y, int w, int h, string text)
        {
            c.Bounds = new Rectangle(x,y,w,h);
            c.Text = text;
            Controls.Add(c);
        }
        void Caption(Label label, int x, int y, int w, int h, string text, Font face, Color color)
        {
            label.Font = face;
            label.AutoSize = false;
            label.AutoEllipsis = true;
            label.ForeColor = color;
            label.BackColor = Layer;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            Place(label,x,y,w,h,text);
        }
        void ButtonAt(FlatAction b,int x,int y,int w,int h,string text,Glyph glyph,Color fill,Color fg,
                      Font font,EventHandler handler,string? description = null)
        {
            b.Fill = fill;
            b.BackColor = y < 64 ? Surface : Layer;
            b.ForeColor = fg;
            b.Symbol = glyph;
            b.Font = font;
            b.Click += handler;
            b.AccessibleName = description ?? text;
            if (description != null) tips.SetToolTip(b, description);
            Place(b,x,y,w,h,text);
        }

        ButtonAt(new(),183,15,95,34,"完整模式",Glyph.None,Pale,Accent,small,(_,_)=>OpenAssistant(),"完整模式 · Ctrl + K");
        ButtonAt(new(),282,15,122,34,"配对新设备",Glyph.Plus,Color.Transparent,Muted,small,(_,_)=>Settings("bluetooth"));
        ButtonAt(new(),418,14,36,36,"",Glyph.Minimize,Color.Transparent,Ink,Font,(_,_)=>WindowState=FormWindowState.Minimized,"收起到托盘");
        ButtonAt(new(),460,14,36,36,"",Glyph.Exit,Color.Transparent,Ink,Font,(_,_)=>Close(),"退出 PhoneMix");

        Caption(badge,39,78,220,31,"●  未连接",small,Muted);
        ButtonAt(phones,42,111,284,44,"选择手机",Glyph.Down,Color.Transparent,Ink,Face(16,true),(_,_)=>ShowPhones(),"选择已配对的手机");
        ButtonAt(connect,343,112,130,42,"连接音频",Glyph.Bluetooth,Accent,Surface,action,async (_,_)=>await ToggleAsync());
        ButtonAt(refresh,401,77,80,32,"刷新",Glyph.Refresh,Color.Transparent,Muted,small,async (_,_)=>await RefreshAsync(),"刷新设备列表");
        Caption(hint,39,161,437,33,"正在查找已配对的手机…",small,Muted);

        Caption(new(),39,236,106,28,"手机音量",section,Ink);
        Caption(amount,255,234,95,30,"—",Face(13,true,"Segoe UI"),Accent);
        amount.TextAlign = ContentAlignment.MiddleRight;
        ButtonAt(mute,365,253,108,40,"静音",Glyph.Silence,Raised,Ink,regular,(_,_)=>ToggleMute());
        slider.AccessibleName = "手机音量百分比";
        slider.AccessibleDescription = "方向键微调 1%，按住 Shift 调整 5%。";
        tips.SetToolTip(slider, "方向键微调 1%，按住 Shift 调整 5%。");
        slider.Scroll += (_,_)=>QueueLevel();
        Place(slider,35,266,321,32,"");
        Caption(route,39,298,332,31,"播放手机音频后可单独调整音量。",small,Muted);
        ButtonAt(choose,382,296,98,34,"选择通道",Glyph.None,Color.Transparent,Accent,small,(_,_)=>SelectChannel());
        Caption(output,66,346,247,42,"",small,Ink);
        ButtonAt(new(),319,350,84,35,"声音设置",Glyph.None,Color.Transparent,Accent,small,(_,_)=>Settings("sound"));
        ButtonAt(new(),405,350,75,35,"混音器",Glyph.None,Color.Transparent,Accent,small,(_,_)=>Settings("apps-volume"));

        autoConnect.Checked = preferences.AutoConnect;
        autoConnect.Font = regular;
        Place(autoConnect,28,410,460,45,"启动时自动连接上次的手机");
        autoConnect.CheckedChanged += (_,_)=>SaveOptions();
        hotKey.Checked = preferences.HotKey;
        hotKey.Font = regular;
        Place(hotKey,28,458,460,45,"快捷静音     Ctrl + Shift + F9");
        hotKey.CheckedChanged += (_,_)=>{ SaveOptions(); UpdateShortcut(); };
        batterySwitch.Font = regular;
        batterySwitch.Checked = preferences.RefreshBattery;
        Place(batterySwitch,28,506,460,45,BatteryTitle);
        batterySwitch.AccessibleName = BatteryTitle;
        BatteryLabel(batterySwitch.Checked ? "等待连接" : "每 10 分钟");
        batterySwitch.CheckedChanged += (_,_)=>{ SaveOptions(); StartBattery(); };
        batteryTimer.Tick += ReadBattery;

        foreach (var strip in new[] {menu,picker})
        {
            strip.ShowImageMargin = false;
            strip.Font = regular;
            strip.Renderer = new MenuRenderer();
            strip.BackColor = Layer;
            strip.ForeColor = Ink;
            strip.Padding = new Padding(5);
        }
        menu.Items.Add("打开 PhoneMix",null,(_,_)=>RestoreWindow());
        menu.Items.Add("完整模式",null,(_,_)=>{ RestoreWindow(); OpenAssistant(); });
        menu.Items.Add("精简模式",null,(_,_)=>{ RestoreWindow(); ShowClassic(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(trayConnect);
        trayConnect.Click += async (_,_)=>await ToggleAsync();
        menu.Items.Add(trayMute);
        trayMute.Click += (_,_)=>ToggleMute();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("声音设置",null,(_,_)=>Settings("sound"));
        menu.Items.Add("退出",null,(_,_)=>Close());
        tray.ContextMenuStrip = menu;
        tray.Icon = logo;
        tray.Text = "PhoneMix";
        tray.MouseClick += (_,e)=>{ if (e.Button == MouseButtons.Left) RestoreWindow(); };
        tray.BalloonTipClicked += (_,_)=>RestoreWindow();
        tray.Visible = true;
        tips.SetToolTip(autoConnect,"仅在启动时尝试一次。按住 Shift 打开程序可跳过。");
        tips.SetToolTip(hotKey,"仅在连接期间注册。若被占用会尝试 Ctrl + Alt + F10。");
        tips.SetToolTip(choose,"播放时重新检测或手动选择手机音量通道");
        viewReady = true;
        ResumeLayout(true);
    }

    private void ShowPhones()
    {
        if (devices.Length == 0 || bluetooth.Current != null) return;
        foreach (var old in picker.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        picker.Items.Clear();
        foreach (var phone in devices)
        {
            string name = phone.Label(devices).Replace("&","&&");
            var entry = picker.Items.Add((phone == Selected ? "✓   " : "     ") + name);
            entry.Padding = new Padding(8,7,12,7);
            entry.Click += (_,_) =>
            {
                if (bluetooth.Current != null || !devices.Contains(phone)) return;
                Selected = phone;
                UpdateActions();
            };
        }
        picker.Show(phones, new Point(0,phones.Height));
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() { RoundedEdges = false; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(Layer);
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            using var brush = new SolidBrush(e.Item.Selected ? Raised : Layer);
            e.Graphics.FillRectangle(brush,new Rectangle(Point.Empty,e.Item.Size));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Ink : Muted;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Border);
            e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style |= 0x00020000 | 0x00080000; // WS_MINIMIZEBOX | WS_SYSMENU
            return cp;
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))
        {
            int round = 2, dark = 1;
            DwmSetWindowAttribute(Handle,33,ref round,sizeof(int));
            DwmSetWindowAttribute(Handle,20,ref dark,sizeof(int));
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (ClientSize.Width < 1 || ClientSize.Height < 1 || !viewReady) return;
        if (backdrop == null || backdrop.Size != ClientSize)
        {
            backdrop?.Dispose();
            backdrop = DrawBackdrop();
        }
        e.Graphics.DrawImageUnscaled(backdrop,0,0);
    }

    private Bitmap DrawBackdrop()
    {
        var picture = new Bitmap(ClientSize.Width,ClientSize.Height);
        using var g = Graphics.FromImage(picture);
        g.Clear(Surface);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float scale = DeviceDpi/96f;
        g.ScaleTransform(scale,scale);
        using var line = new Pen(Border);
        using var bg = new SolidBrush(Layer);
        using var icon = LoadIcon(128);
        using var logoImage = icon.ToBitmap();
        g.DrawImage(logoImage,20,15,34,34);
        using var white = new SolidBrush(Ink);
        using var brandFace = new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel);
        g.DrawString("PhoneMix",brandFace,white,58,18);
        g.DrawLine(line,411,23,411,41);

        foreach (var panel in new[] { new Rectangle(20,64,476,144), new Rectangle(20,222,476,174) })
        {
            g.FillRoundedRectangle(bg,panel,new Size(30,30));
            g.DrawRoundedRectangle(line,panel,new Size(30,30));
        }
        g.DrawLine(line,41,336,474,336);
        FlatAction.DrawGlyph(g,Glyph.Output,41,358,19,Muted);
        g.DrawLine(line,28,456,488,456);
        g.DrawLine(line,28,504,488,504);
        g.DrawRectangle(line,0,0,515,563);
        return picture;
    }
}
