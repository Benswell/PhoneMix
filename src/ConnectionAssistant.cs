using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using Timer = System.Windows.Forms.Timer;
using static PhoneMix.Theme;

namespace PhoneMix;

internal sealed class ConnectionAssistant : UserControl
{
    private readonly Func<string> snapshot;
    private readonly Action<AssistantCommand> command;
    private readonly Timer refresh = new() { Interval = 700 };
    private readonly WebView2 view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Surface };
    private readonly Label fallback = new()
    {
        Text = "PhoneMix    ·    正在启动音频控制台…\n\n点击此处可使用精简模式", Cursor = Cursors.Hand, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
        BackColor = Surface, ForeColor = Ink
    };
    private string? last;
    private bool ready, failed;
    internal event Action? Fallback;

    internal ConnectionAssistant(Func<string> snapshot, Action<AssistantCommand> command, string? profile = null)
    {
        this.snapshot = snapshot;
        this.command = command;
        Dock = DockStyle.Fill;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Surface;
        fallback.Click += (_, _) => Failed();
        view.CreationProperties = new CoreWebView2CreationProperties
        {
            UserDataFolder = profile ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneMix","AssistantView")
        };
        Controls.Add(view);
        Controls.Add(fallback);
        fallback.BringToFront();
        refresh.Tick += (_, _) => Sync();
        VisibleChanged += (_, _) => UpdateRefresh();
        Load += Start;
    }

    private void UpdateRefresh()
    {
        if (!ready || IsDisposed || Disposing) return;
        // Hide() suspends UI polling. Keep audio, hotkeys and the watcher independent.
        refresh.Enabled = Visible;
        if (Visible) Sync();
    }

    private async void Start(object? sender, EventArgs e)
    {
        try
        {
            var startup = view.EnsureCoreWebView2Async();
            if (await Task.WhenAny(startup, Task.Delay(12000)) != startup) Failed();
            await startup;
            if (failed || IsDisposed || view.IsDisposed) return;
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsStatusBarEnabled = false;
            bool initial = true;
            core.NavigationStarting += (_,evt) =>
            {
                bool embedded = evt.Uri == "about:blank" || evt.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase);
                evt.Cancel = !initial || !embedded;
                initial = false;
            };
            core.NewWindowRequested += (_,evt) => evt.Handled = true;
            core.PermissionRequested += (_,evt) => evt.State = CoreWebView2PermissionState.Deny;
            core.NavigationCompleted += (_,evt) => { if (!evt.IsSuccess && !ready) Failed(); };
            core.ProcessFailed += (_,_) => Failed();
            core.WebMessageReceived += Receive;
            using var reader = new StreamReader(typeof(ConnectionAssistant).Assembly.GetManifestResourceStream("Assistant.html")!);
            core.NavigateToString(reader.ReadToEnd());
            await Task.Delay(10000);
            if (!IsDisposed && !ready) Failed();
        }
        catch (Exception) { Failed(); }
    }

    private void Failed()
    {
        if (IsDisposed || Disposing || failed) return;
        failed = true;
        ready = false;
        refresh.Stop();
        if (IsHandleCreated) BeginInvoke(() => Fallback?.Invoke());
    }

    internal void FocusSearch()
    {
        if (!ready || IsDisposed) return;
        try
        {
            view.Focus();
            view.CoreWebView2.PostWebMessageAsJson("{\"type\":\"search\"}");
        }
        catch (Exception) { Failed(); }
    }

    private void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (failed || IsDisposed || e.Source != "about:blank" || e.WebMessageAsJson.Length > 512) return;
        try
        {
            var request = JsonSerializer.Deserialize<AssistantCommand>(e.WebMessageAsJson);
            if (request == null) return;
            if (request.type == "ready")
            {
                ready = true;
                last = null;
                view.Visible = true;
                fallback.Visible = false;
                view.BringToFront();
                view.Focus();
                UpdateRefresh();
                return;
            }
            if (ready) BeginInvoke(() => { if (!IsDisposed && ready) command(request); });
        }
        catch (JsonException) { Notify("操作无效。",true); }
        catch (InvalidOperationException) { Failed(); }
    }

    internal void Sync()
    {
        if (!ready || IsDisposed || !Visible || FindForm()?.WindowState == FormWindowState.Minimized) return;
        try
        {
            string data = snapshot();
            if (last == data) return;
            view.CoreWebView2.PostWebMessageAsJson(data);
            last = data;
        }
        catch (Exception) { Failed(); }
    }

    internal void Notify(string message, bool error = false)
    {
        if (ready && !IsDisposed)
        {
            try { view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "notice", message, error })); }
            catch (Exception) { Failed(); }
        }
    }

    // Smoke-test the published single-file loader and message bridge. This path never constructs
    // MainForm or a Bluetooth watcher and cannot touch the real user's preferences or audio devices.
    internal static int CheckOffline()
    {
        int result = 1;
        string snapshot = JsonSerializer.Serialize(new
        {
            type = "state", rev = 3, selected = 0, devices = new[] { new { index = 0, label = "本机测试" } },
            scanning = false, busy = false, live = false, ready = false, choosing = false,
            canAdjust = false, current = "本机测试", status = "未连接", hint = "离线检查",
            channel = "未识别", output = "默认输出 · 测试", volume = (int?)null, muted = false,
            battery = "未开启", shortcut = "未开启"
        });
        string profile = Path.Combine(Path.GetTempPath(), "PhoneMix-OfflineCheck");
        using var panel = new ConnectionAssistant(() => snapshot, r =>
        {
            if (r is { type: "select", rev: 3, index: 0 }) result = 0;
        },profile);
        using var host = new Form { Opacity = 0, ShowInTaskbar = false, ClientSize = new Size(960,680) };
        host.Controls.Add(panel);
        host.Shown += async (_, _) =>
        {
            try
            {
                for (int i = 0; i < 120 && result != 0; i++)
                {
                    await Task.Delay(120);
                    if (panel.ready)
                    {
                        await panel.view.ExecuteScriptAsync("document.querySelector('[cmdk-item]')?.click()");
                        await Task.Delay(60);
                    }
                }
            }
            catch (Exception) { result = 2; }
            finally { host.Close(); }
        };
        Application.Run(host);
        return result;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { ready = false; refresh.Dispose(); }
        base.Dispose(disposing);
    }
}
