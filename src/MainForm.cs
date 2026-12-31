using System.Diagnostics;
using static PhoneMix.Theme;
using Timer = System.Windows.Forms.Timer;

namespace PhoneMix;

internal sealed partial class MainForm : Form
{
    private Preferences preferences = Preferences.Load();
    private readonly Bluetooth bluetooth;
    private readonly Timer probe = new() { Interval = 1200 };
    private readonly Timer scanTimeout = new() { Interval = 12000 };
    private readonly Timer volumeWrite = new() { Interval = 75 };
    private bool startup, scanning, registered, closing, choosing;
    private string shortcut = "Ctrl + Shift + F9";
    private int revision, attempts;
    private AudioTarget? target;
    private VolumeState state;
    private Phone? Selected { get; set; }
    private string? scanPreference;

    public MainForm(bool connectOnce = false, bool classic = false)
    {
        bluetooth = new(this);
        BuildView();
        bluetooth.DevicesChanged += DevicesChanged;
        bluetooth.VerificationChanged += () =>
        {
            if (closing) return;
            probe.Stop();
            volumeWrite.Stop();
            UpdateActions();
            if (bluetooth.Ready) Probe();
        };
        bluetooth.Disconnected += reason =>
        {
            StopBattery();
            probe.Stop();
            Selected = Phone.Select(devices, Selected?.Id ?? preferences.LastId);
            ClearVolume("连接后播放音乐，即可检测独立音量通道。");
            Info(reason);
            UpdateShortcut();
            UpdateActions();
            if (!Visible) Notify(reason);
        };
        bluetooth.ScanFailed += ScanFailed;
        scanTimeout.Tick += (_, _) =>
        {
            scanTimeout.Stop();
            if (closing || !scanning || bluetooth.Current != null) return;
            // Retire the watcher so late callbacks cannot repopulate a timed-out scan.
            ScanFailed("扫描超时，请检查电脑蓝牙是否开启，然后点「刷新」。");
        };
        probe.Tick += (_, _) => Probe();
        volumeWrite.Tick += (_, _) => CommitLevel();
        if (!classic) Load += (_, _) => OpenAssistant();
        Shown += (_, _) =>
        {
            startup = (connectOnce || preferences.AutoConnect) && !ModifierKeys.HasFlag(Keys.Shift);
            UpdateOutput();
            Scan();
        };
        Activated += (_, _) =>
        {
            if (closing) return;
            UpdateOutput();
            if (bluetooth.Ready && !choosing) Probe();
        };
        ClearVolume(route.Text);
        UpdateActions();
    }

    private async Task RefreshAsync()
    {
        if (closing || choosing) return;
        if (bluetooth.Current is not { } phone) { Scan(); return; }
        if (!bluetooth.Ready) return;
        // 只重连刚才的设备。即使列表重排，也不允许改连另一台手机。
        var same = devices.FirstOrDefault(p => p.HasId(phone.Id));
        if (same == null)
        {
            Info("设备列表中暂时没有这台手机，已保留当前音频连接。");
            return;
        }
        bluetooth.Close("正在重新连接同一台手机…");
        Selected = same;
        await ToggleAsync();
    }

    private void Scan()
    {
        if (bluetooth.Current != null || closing || scanning) return;
        revision++;
        scanTimeout.Start();
        scanPreference = Selected?.Id ?? preferences.LastId;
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
        if (closing) return;
        revision++;
        if (scanning)
        {
            bluetooth.CancelScan();
            devices = [];
            Selected = null;
        }
        scanTimeout.Stop();
        scanning = startup = false;
        if (bluetooth.Current == null) Info(message);
        UpdateActions();
    }

    private async void DevicesChanged(Phone[] devices, bool complete)
    {
        if (closing) return;
        int generation = ++revision;
        bool wasEmpty = this.devices.Length == 0;
        string? wanted = bluetooth.Current?.Id ?? (scanning ? scanPreference : Selected?.Id) ?? preferences.LastId;
        this.devices = devices;
        Selected = bluetooth.Current is { } current
            ? devices.FirstOrDefault(p => p.HasId(current.Id)) ?? current
            : Phone.Select(devices, wanted);
        if (complete) scanTimeout.Stop();
        else if (!scanTimeout.Enabled) scanTimeout.Start();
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
        attempts = 0;
        UpdateActions();
        UpdateShortcut();
        Probe();
        StartBattery();
    }

    private void SaveOptions()
    {
        preferences = preferences with { AutoConnect = autoConnect.Checked, HotKey = hotKey.Checked,
            RefreshBattery = batterySwitch.Checked };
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
        refresh.Enabled = !choosing && !scanning && (!busy || bluetooth.Ready);
        refresh.Text = live ? "重连" : "刷新";
        refresh.AccessibleName = live ? "断开并重新连接这台手机" : "刷新设备列表";
        tips.SetToolTip(refresh, refresh.AccessibleName);
        connect.Enabled = busy || phones.Enabled;
        connect.Text = live ? "断开音频" : busy ? "取消连接" : "连接音频";
        connect.Fill = live ? Raised : Accent;
        connect.ForeColor = live ? Ink : Surface;
        connect.AccessibleName = connect.Text;
        choose.Enabled = bluetooth.Ready && !choosing;
        slider.Enabled = mute.Enabled = trayMute.Enabled = choose.Enabled && target != null;
        trayConnect.Text = connect.Text;
        trayConnect.Enabled = connect.Enabled && !choosing;
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        bool live = bluetooth.Connected;
        string status = live
            ? bluetooth.Guard.Status(bluetooth.Verifying, target != null, state, Visible, Environment.TickCount64)
            : bluetooth.Current != null ? "连接中" : scanning ? "搜索中" : "未连接";
        string caption = "●  " + status;
        if (badge.Text != caption)
        {
            badge.Text = caption;
            badge.ForeColor = status == "正在接收音频" ? Accent :
                live || bluetooth.Current != null ? Color.FromArgb(244, 193, 112) : Muted;
            tray.Text = "PhoneMix · " + status;
        }
        if (!live) return;
        Info(status switch
        {
            "正在确认连接" => "连接有波动，正在确认。请稍等，无需反复点击。",
            "正在接收音频" => "电脑已收到手机声音。耳机没声音时，请检查下方输出。",
            "已连接 · 已静音" => "手机声音已静音，点「恢复声音」即可。",
            "已连接 · 音量为零" => "手机通道音量为零，请向右拖动音量条。",
            "已连接 · 通道就绪" => "通道已就绪，暂未检测到声音。请在手机上播放。",
            _ => "在 iPhone 控制中心或手机媒体输出中选这台电脑，再播放。"
        });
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
        if (assistant == null && m.Msg == 0x84 && m.Result == 1) // WM_NCHITTEST，允许拖动标题栏
        {
            int xy = unchecked((int)(long)m.LParam);
            var pt = PointToClient(new Point((short)xy, (short)(xy >> 16)));
            if (pt.Y < LogicalToDeviceUnits(62) && pt.X < LogicalToDeviceUnits(183)) m.Result = 2;
        }
    }

    private void Probe()
    {
        probe.Stop();
        if (closing || choosing || !bluetooth.Ready) return;
        bluetooth.Recheck();
        if (!bluetooth.Ready || bluetooth.Current is not { } phone) return;
        try
        {
            if (target != null && !volumeWrite.Enabled && !slider.Capture)
            {
                try { InspectChannel(target); }
                catch (Exception) { ClearVolume("手机通道已变化，正在重新检测。"); }
            }
            if (target == null)
            {
                var latest = devices.FirstOrDefault(p => p.HasId(phone.Id)) ?? phone;
                bool duplicate = latest.Ambiguous(devices);
                var options = CoreAudio.Discover();
                while (AudioPicker.Auto(latest, options, duplicate) is { } candidate)
                {
                    try
                    {
                        InspectChannel(candidate);
                        attempts = 0;
                        break;
                    }
                    catch (Exception) { options.Remove(candidate); }
                }
                if (target == null)
                    ClearVolume(attempts < 4 ? "播放后将自动识别手机音量通道。" :
                        "已在播放？点「选择通道」或用手机音量键。");
            }
        }
        catch (Exception) { ClearVolume("音频通道不可用，请在播放时点「选择通道」。"); }
        ScheduleProbe();
    }

    private void InspectChannel(AudioTarget candidate)
    {
        var (volume, peak) = CoreAudio.Inspect(candidate);
        bool changed = candidate != target;
        if (changed) bluetooth.Guard.ClearSignal();
        target = candidate;
        bluetooth.Guard.Sample(peak is null ? null : peak > 0.00001f, Environment.TickCount64);
        if (changed || volume != state || slider.Value != volume.Level) ShowVolume(volume);
        else UpdateStatus();
    }

    private void ScheduleProbe()
    {
        probe.Stop();
        if (closing || !bluetooth.Ready || choosing) return;
        if (target != null)
        {
            if (!Visible) return;
            probe.Interval = 850;
        }
        else
        {
            probe.Interval = Math.Min(1000 << Math.Clamp(attempts - 3, 0, 5), Visible ? 2000 : 30000);
            attempts = Math.Min(8, attempts + 1);
        }
        probe.Start();
    }

    private void SelectChannel()
    {
        if (choosing || bluetooth.Current is not { } phone || !bluetooth.Ready) return;
        choosing = true;
        probe.Stop();
        CommitLevel();
        UpdateActions();
        try
        {
            var choices = CoreAudio.Discover().Where(AudioPicker.CanChoose)
                .OrderByDescending(t => AudioPicker.IsSink(t.Name)).ToArray();
            var selected = AudioPicker.Choose(this, choices, target);
            if (selected != null && ReferenceEquals(phone, bluetooth.Current) && bluetooth.Ready)
            {
                InspectChannel(selected);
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
        UpdateOutput();
        UpdateActions();
    }

    private void ClearVolume(string message)
    {
        volumeWrite.Stop();
        if (target == null && route.Text == message && !slider.Enabled) { UpdateStatus(); return; }
        bool hadTarget = target != null;
        target = null;
        bluetooth.Guard.ClearSignal();
        if (hadTarget) UpdateOutput();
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
        if (target == null || !bluetooth.Ready) return;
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
        if (choosing || !bluetooth.Ready) return;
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
        if (target == null || !bluetooth.Ready) return;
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
        bool actual = target is { SessionId: not null, DeviceName.Length: > 0 };
        string name;
        try { name = actual ? target!.DeviceName : CoreAudio.DefaultOutput(); }
        catch (Exception) { name = ""; }
        string shortName = name.Split(" (", StringSplitOptions.None)[0];
        output.Text = (actual ? "手机输出  ·  " : "默认输出  ·  ") + (shortName.Length == 0 ? "未检测到" : shortName);
        tips.SetToolTip(output, name + "\n请在声音设置中选择耳机，必要时点右上角「重连」。");
    }

    private void Info(string text)
    {
        if (hint.Text == text) return;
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
        if (!closing && Visible) assistant?.Sync();
        if (!closing && !Visible && target != null)
        {
            probe.Stop();
            bluetooth.Guard.ClearSignal();
            UpdateStatus();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        closing = true;
        scanTimeout.Dispose();
        assistant?.Dispose();
        StopBattery();
        batteryTimer.Dispose();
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
