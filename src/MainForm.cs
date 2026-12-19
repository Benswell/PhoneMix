using System.Diagnostics;
using static PhoneMix.Theme;
using Timer = System.Windows.Forms.Timer;

namespace PhoneMix;

internal sealed partial class MainForm : Form
{
    private Preferences preferences = Preferences.Load();
    private readonly Bluetooth bluetooth;
    private readonly Timer probe = new() { Interval = 1200 };
    private readonly Timer volumeWrite = new() { Interval = 75 };
    private bool startup, scanning, registered, closing, choosing;
    private string shortcut = "Ctrl + Shift + F9";
    private int revision, attempts;
    private AudioTarget? target;
    private VolumeState state;
    private Phone? Selected { get; set; }
    private string? scanPreference;

    public MainForm()
    {
        bluetooth = new(this);
        BuildView();
        bluetooth.DevicesChanged += DevicesChanged;
        bluetooth.Disconnected += reason =>
        {
            probe.Stop();
            ClearVolume("连接后播放音乐，即可检测独立音量通道。");
            Info(reason);
            UpdateShortcut();
            UpdateActions();
            if (!Visible) Notify(reason);
        };
        bluetooth.ScanFailed += ScanFailed;
        probe.Tick += (_, _) => Probe();
        volumeWrite.Tick += (_, _) => CommitLevel();
        Shown += (_, _) =>
        {
            startup = preferences.AutoConnect && !ModifierKeys.HasFlag(Keys.Shift);
            UpdateOutput();
            Scan();
        };
        Activated += (_, _) =>
        {
            if (closing) return;
            UpdateOutput();
            if (bluetooth.Connected && !choosing) Probe();
        };
        ClearVolume(route.Text);
        UpdateActions();
    }

    private void Scan()
    {
        if (bluetooth.Current != null || closing) return;
        revision++;
        if (!scanning) scanPreference = Selected?.Id ?? preferences.LastId;
        devices = [];
        Selected = null;
        scanning = true;
        Info("正在查找已配对的手机…");
        UpdateActions();
        try { bluetooth.Scan(); }
        catch (Exception ex) { ScanFailed($"无法扫描 (0x{ex.HResult:X8})，请检查蓝牙后刷新。"); }
    }

    private void ScanFailed(string message)
    {
        scanning = startup = false;
        Info(message);
        UpdateActions();
    }

    private async void DevicesChanged(Phone[] devices, bool complete)
    {
        if (closing) return;
        int generation = ++revision;
        bool wasEmpty = this.devices.Length == 0;
        string? wanted = bluetooth.Current?.Id ?? (scanning ? scanPreference : Selected?.Id) ?? preferences.LastId;
        this.devices = devices;
        Selected = Phone.Select(devices, wanted);
        bool finished = complete && scanning;
        scanning = !complete;
        UpdateActions();
        if (!complete || bluetooth.Current != null) return;
        bool auto = startup && Selected?.HasId(preferences.LastId) == true;
        startup = false;
        if (devices.Length == 0)
        {
            Info("还没有可用的手机音源，请先完成蓝牙配对。");
            var message = await Bluetooth.EmptyHintAsync();
            if (!closing && generation == revision) Info(message);
        }
        else if (auto) await ToggleAsync();
        else if (finished || wasEmpty) Info("连接后，请在手机的音频输出列表中选择这台电脑。");
    }

    private async Task ToggleAsync()
    {
        if (closing) return;
        if (bluetooth.Current != null)
        {
            bluetooth.Close(bluetooth.Connected ? "已断开手机音频。" : "已取消连接。");
            return;
        }
        if (Selected is not { } phone || scanning) { RestoreWindow(); return; }
        Info("正在连接，请保持手机蓝牙开启…");
        var request = bluetooth.OpenAsync(phone);
        UpdateActions();
        if (!await request || closing || bluetooth.Current != phone || !bluetooth.Connected) return;
        preferences = preferences with { LastId = phone.Id };
        SaveOptions();
        Info("请在手机上播放音乐。若无声，检查媒体输出是否选中电脑。");
        attempts = 0;
        UpdateActions();
        UpdateShortcut();
        Probe();
    }

    private void SaveOptions()
    {
        preferences = preferences with { AutoConnect = autoConnect.Checked, HotKey = hotKey.Checked };
        if (!preferences.Save()) Notify("设置暂时无法保存，本次使用仍然有效。");
    }

    private void UpdateActions()
    {
        bool busy = bluetooth.Current != null;
        bool live = bluetooth.Connected;
        phones.Text = Selected?.Label(devices) ?? (scanning ? "正在查找设备" : "未发现手机音源");
        phones.AccessibleName = phones.Text;
        tips.SetToolTip(phones, phones.Text);
        phones.Enabled = !busy && !scanning && Selected != null;
        refresh.Enabled = !busy;
        connect.Enabled = busy || phones.Enabled;
        connect.Text = live ? "断开音频" : busy ? "取消连接" : "连接音频";
        connect.Fill = live ? Raised : Accent;
        connect.ForeColor = live ? Ink : Surface;
        connect.AccessibleName = connect.Text;
        choose.Enabled = live && !choosing;
        string status = live ? "已连接" : busy ? "连接中" : scanning ? "搜索中" : "未连接";
        badge.Text = "●  " + status;
        badge.ForeColor = live ? Accent : Muted;
        trayConnect.Text = connect.Text;
        trayConnect.Enabled = connect.Enabled;
        tray.Text = "PhoneMix · " + status + (live && target != null && state.Muted ? " · 已静音" : "");
    }

    private void UpdateShortcut()
    {
        bool requested = !closing && bluetooth.Connected && hotKey.Checked;
        if (registered && !requested)
        {
            Native.UnregisterHotKey(Handle, Native.HotKeyId);
            registered = false;
        }
        if (requested && !registered)
        {
            shortcut = "Ctrl + Shift + F9";
            registered = Native.RegisterHotKey(Handle, Native.HotKeyId, 0x4006, (uint)Keys.F9);
            if (!registered)
            {
                shortcut = "Ctrl + Alt + F10";
                registered = Native.RegisterHotKey(Handle, Native.HotKeyId, 0x4003, (uint)Keys.F10);
            }
        }
        if (!requested) shortcut = "Ctrl + Shift + F9";
        bool conflict = requested && !registered;
        hotKey.Text = conflict ? "快捷键注册失败，请检查冲突" : $"快捷静音     {shortcut}";
        trayMute.ShortcutKeyDisplayString = registered ? shortcut : "";
        hotKey.ForeColor = conflict ? Color.Salmon : Ink;
        if (conflict && !Visible) Notify("全局快捷键注册失败，仍可从托盘静音。");
    }

    protected override void WndProc(ref Message m)
    {
        if (!closing && m.Msg == Native.WmHotKey && registered && (int)m.WParam == Native.HotKeyId)
        {
            ToggleMute();
            return;
        }
        if (!closing && Native.ShowMessage != 0 && m.Msg == Native.ShowMessage)
        {
            RestoreWindow();
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == 0x84 && m.Result == 1) // WM_NCHITTEST，允许拖动标题栏
        {
            int xy = unchecked((int)(long)m.LParam);
            var pt = PointToClient(new Point((short)xy, (short)(xy >> 16)));
            if (pt.Y < LogicalToDeviceUnits(62) && pt.X < LogicalToDeviceUnits(282)) m.Result = 2;
        }
    }

    private void Probe()
    {
        probe.Stop();
        if (closing || choosing || !bluetooth.Connected || bluetooth.Current is not { } phone) return;
        try
        {
            if (target == null)
            {
                var latest = devices.FirstOrDefault(p => p.HasId(phone.Id)) ?? phone;
                bool duplicate = latest.Ambiguous(devices);
                var options = CoreAudio.Discover();
                while (AudioPicker.Auto(latest, options, duplicate) is { } candidate)
                {
                    try
                    {
                        var initial = CoreAudio.Access(candidate);
                        target = candidate;
                        ShowVolume(initial);
                        attempts = 0;
                        break;
                    }
                    catch (Exception) { options.Remove(candidate); }
                }
                if (target == null)
                    ClearVolume(attempts < 4 ? "请在手机播放音乐，正在检测独立音量通道…" :
                        "未识别通道。请点「选择通道」或用手机音量键。");
            }
            else
            {
                if (!volumeWrite.Enabled && !slider.Capture)
                    ShowVolume(CoreAudio.Access(target));
                attempts = 0;
            }
        }
        catch (Exception) { ClearVolume("音频通道不可用，请在播放时点「选择通道」。"); }
        ScheduleProbe();
    }

    private void ScheduleProbe()
    {
        probe.Stop();
        if (closing || !bluetooth.Connected || choosing) return;
        if (target != null)
        {
            if (!Visible) return;
            probe.Interval = 3000;
        }
        else
        {
            probe.Interval = Math.Min(1000 << Math.Clamp(attempts - 3, 0, 5), Visible ? 8000 : 30000);
            attempts = Math.Min(6, attempts + 1);
        }
        probe.Start();
    }

    private void SelectChannel()
    {
        if (choosing || bluetooth.Current is not { } phone || !bluetooth.Connected) return;
        choosing = true;
        probe.Stop();
        CommitLevel();
        UpdateActions();
        try
        {
            var choices = CoreAudio.Discover().Where(AudioPicker.CanChoose)
                .OrderByDescending(t => AudioPicker.IsSink(t.Name)).ToArray();
            var selected = AudioPicker.Choose(this, choices, target);
            if (selected != null && ReferenceEquals(phone, bluetooth.Current) && bluetooth.Connected)
            {
                var value = CoreAudio.Access(selected);
                target = selected;
                ShowVolume(value);
            }
        }
        catch (Exception) { ClearVolume("选择失败，请确认手机正在播放并重新检测。"); }
        finally
        {
            choosing = false;
            if (!closing) { UpdateActions(); ScheduleProbe(); }
        }
    }

    private void ShowVolume(VolumeState value)
    {
        if (target == null) return;
        state = value;
        slider.Value = value.Level;
        amount.Text = $"{value.Level}%";
        slider.Enabled = mute.Enabled = trayMute.Enabled = true;
        mute.Text = value.Muted ? "恢复声音" : "静音";
        mute.Symbol = value.Muted ? Glyph.Speaker : Glyph.Silence;
        mute.Fill = value.Muted ? Accent : Raised;
        mute.ForeColor = value.Muted ? Surface : Ink;
        mute.AccessibleName = mute.Text;
        trayMute.Text = value.Muted ? "恢复手机声音" : "手机静音";
        route.Text = (value.Muted ? "已静音  ·  " : "") + (string.IsNullOrWhiteSpace(target.Name) ? "PhoneMix" : target.Name);
        tips.SetToolTip(route, AudioPicker.Describe(target));
        UpdateActions();
    }

    private void ClearVolume(string message)
    {
        volumeWrite.Stop();
        target = null;
        slider.Enabled = mute.Enabled = trayMute.Enabled = false;
        slider.Value = 0;
        amount.Text = "—";
        mute.Text = "静音";
        mute.Symbol = Glyph.Silence;
        mute.Fill = Raised;
        mute.ForeColor = Ink;
        mute.AccessibleName = mute.Text;
        trayMute.Text = "手机静音";
        route.Text = message;
        tips.SetToolTip(route, message);
        UpdateActions();
    }

    private void QueueLevel()
    {
        if (target == null) return;
        amount.Text = $"{slider.Value}%";
        if (!volumeWrite.Enabled) volumeWrite.Start();
    }

    private void CommitLevel()
    {
        if (!volumeWrite.Enabled) return;
        volumeWrite.Stop();
        ChangeVolume(slider.Value, false);
    }

    private void ToggleMute()
    {
        if (choosing || !bluetooth.Connected) return;
        CommitLevel();
        // 手机暂停、来电或切换输出后，旧会话可能已消失。只在写入前尝试重新识别。
        if (target != null && !Visible)
        {
            try { CoreAudio.Access(target); }
            catch (Exception) { ClearVolume("音频通道已变化，正在重新检测。"); }
        }
        if (target == null) Probe();
        if (target == null)
        {
            Notify("未识别手机通道，请播放音乐并点「选择通道」。");
            return;
        }
        ChangeVolume(null, true);
    }

    private void ChangeVolume(int? level, bool toggle)
    {
        if (target == null || !bluetooth.Connected) return;
        try { ShowVolume(CoreAudio.Access(target, level, toggle)); }
        catch (Exception)
        {
            // 写入失败时不把同一次操作重放到别的通道。
            ClearVolume("通道已变化，本次操作未确认，请重新检测后再试。");
            if (!Visible) Notify(route.Text);
            ScheduleProbe();
        }
    }

    private void UpdateOutput()
    {
        string name;
        try { name = CoreAudio.DefaultOutput(); }
        catch (Exception) { name = ""; }
        string shortName = name.Split(" (", StringSplitOptions.None)[0];
        output.Text = "默认输出  ·  " + (shortName.Length == 0 ? "未检测到" : shortName);
        tips.SetToolTip(output, name + "\n切换耳机后若仍无声，请断开手机再连接。");
    }

    private void Info(string text)
    {
        hint.Text = text;
        tips.SetToolTip(hint, text);
    }

    private void Settings(string page)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true })?.Dispose(); }
        catch (Exception) { Info("请按 Win + I 打开 Windows 设置。"); }
    }

    private void Notify(string text)
    {
        if (!closing) tray.ShowBalloonTip(2400, "PhoneMix", text, ToolTipIcon.Info);
    }

    private void RestoreWindow()
    {
        if (closing || choosing) return;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!closing && WindowState == FormWindowState.Minimized) Hide();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!closing && !Visible && target != null) probe.Stop();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing = true;
        UpdateShortcut();
        probe.Dispose();
        volumeWrite.Dispose();
        bluetooth.Dispose();
        tray.Visible = false;
        tray.Dispose();
        menu.Dispose();
        picker.Dispose();
        tips.Dispose();
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            foreach (var font in typefaces) font.Dispose();
            typefaces.Clear();
            backdrop?.Dispose();
            logo.Dispose();
        }
    }
}
