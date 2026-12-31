using System.Runtime.InteropServices;

namespace PhoneMix;

internal sealed partial class MainForm
{
    private ConnectionAssistant? assistant;
    private int assistantRevision;
    private readonly AssistantSnapshot snapshot = new();
    private (string?, string?, bool, bool, bool, bool, bool, AudioTarget?, bool)? lastContext;

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int msg, nint w, nint l);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData is Keys.F1 or (Keys.Control | Keys.K))
        {
            OpenAssistant();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // The same top-level HWND owns the tray icon, Bluetooth watcher and global hotkey
    // in either layout. No secondary controllers or duplicate audio sessions.
    private void LayoutMode(bool full)
    {
        var area = Screen.FromControl(this).WorkingArea;
        var size = LogicalToDeviceUnits(full ? new Size(960,680) : new Size(516,564));
        int width = full ? Math.Min(size.Width, area.Width) : size.Width;
        int height = full ? Math.Min(size.Height, area.Height) : size.Height;
        int left = Math.Clamp(Left + (Width-width)/2, area.Left, Math.Max(area.Left,area.Right-width));
        int top = Math.Clamp(Top + (Height-height)/2, area.Top, Math.Max(area.Top,area.Bottom-height));
        Bounds = new Rectangle(left,top,width,height);
        foreach (Control child in Controls)
            if (child != assistant) child.Visible = !full;
    }

    private void ShowClassic()
    {
        if (closing || choosing || assistant == null) return;
        SuspendLayout();
        var previous = assistant;
        assistant = null;
        Controls.Remove(previous);
        previous.Dispose();
        LayoutMode(false);
        ResumeLayout(true);
        if (phones.Enabled) phones.Focus();
        else connect.Focus();
        Invalidate();
    }

    private void OpenAssistant()
    {
        if (closing || choosing) return;
        if (assistant is { IsDisposed: false } existing)
        {
            existing.FocusSearch();
            return;
        }
        void Fallback()
        {
            ShowClassic();
            Info("已切换到精简模式。完整模式需要 WebView2 运行时。");
        }
        try
        {
            var panel = new ConnectionAssistant(AssistantState, HandleCommand);
            panel.Fallback += () => { if (assistant == panel && !closing) Fallback(); };
            assistant = panel;
            SuspendLayout();
            LayoutMode(true);
            Controls.Add(panel);
            panel.BringToFront();
        }
        catch (Exception) { Fallback(); }
        finally { ResumeLayout(true); }
    }

    private AssistantContext ReadContext()
    {
        var key = (Selected?.Id, bluetooth.Current?.Id, bluetooth.Connected, bluetooth.Ready,
                   scanning, choosing, slider.Enabled, target, state.Muted);
        // Ignore duplicate watcher messages. A change of audio channel invalidates queued UI gestures.
        bool changed = snapshot.UpdateDevices(devices);
        if (changed || lastContext != key) assistantRevision++;
        lastContext = key;
        return new(assistantRevision, devices.Length, snapshot.IndexOf(Selected),
                   scanning, bluetooth.Current != null, bluetooth.Connected, bluetooth.Ready, choosing, slider.Enabled);
    }

    private string AssistantState()
    {
        var c = ReadContext();
        return snapshot.Render(new AssistantDisplay
        {
            Context = c, Selected = this.Selected,
            Status = badge.Text,
            Hint = hint.Text,
            Channel = route.Text,
            Output = output.Text,
            Volume = c.CanAdjust ? slider.Value : (int?)null, Muted = c.CanAdjust && state.Muted,
            AutoEnabled = autoConnect.Checked, BatteryEnabled = batterySwitch.Checked, ShortcutEnabled = hotKey.Checked,
            Battery = batterySwitch.Checked ? batterySwitch.AccessibleDescription : "未开启",
            Shortcut = registered ? shortcut : !hotKey.Checked ? "未开启" : c.Live ? "快捷键被占用" : "连接后启用"
        });
    }

    private async void HandleCommand(AssistantCommand request)
    {
        if (closing || assistant is not { IsDisposed: false } panel) return;
        try
        {
            if (!ReadContext().Allows(request))
            {
                panel.Notify("设备或连接状态已变化，请重新操作。", true);
                return;
            }
            switch (request.type)
            {
                case "close": Close(); return;
                case "classic": ShowClassic(); return;
                case "minimize": WindowState = FormWindowState.Minimized; return;
                case "drag":
                    if (MouseButtons.HasFlag(MouseButtons.Left))
                    {
                        ReleaseCapture();
                        SendMessage(Handle, 0xA1, 2, 0); // WM_NCLBUTTONDOWN, HTCAPTION
                    }
                    return;
                case "pair": Settings("bluetooth"); break;
                case "sound": Settings("sound"); break;
                case "mixer": Settings("apps-volume"); break;
                case "refresh": Scan(); break;
                case "select":
                    Selected = devices[request.index];
                    UpdateActions();
                    break;
                case "connect":
                case "disconnect":
                case "cancel":
                case "reconnect":
                    var pending = request.type == "reconnect" ? RefreshAsync() : ToggleAsync();
                    panel.Sync();
                    await pending;
                    break;
                case "channel": SelectChannel(); break;
                case "level": slider.Value = request.value; QueueLevel(); break;
                case "mute": ToggleMute(); break;
                case "auto": autoConnect.Checked = request.value == 1; break;
                case "shortcut": hotKey.Checked = request.value == 1; break;
                case "battery": batterySwitch.Checked = request.value == 1; break;
            }
        }
        catch (Exception) { panel.Notify("操作未完成，请检查当前状态。", true); }
        finally { if (!closing && assistant == panel) panel.Sync(); }
    }
}
