using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Audio;

namespace PhoneMix;

internal sealed record Phone(string Id, string Name, Guid Container)
{
    private const string Unknown = "未命名的蓝牙音源";
    internal static readonly string[] Properties = ["System.Devices.ContainerId", "System.Devices.FriendlyName", "System.ItemNameDisplay"];
    public override string ToString() => Name;
    public static Phone From(DeviceInformation item)
    {
        item.Properties.TryGetValue("System.Devices.ContainerId", out var value);
        Guid.TryParse(value?.ToString(), out var container);
        item.Properties.TryGetValue("System.Devices.FriendlyName", out var friendly);
        item.Properties.TryGetValue("System.ItemNameDisplay", out var display);
        return new(item.Id, DisplayName(item.Name, friendly as string, display as string), container);
    }

    internal static string DisplayName(params string?[] labels)
    {
        foreach (string? label in labels)
        {
            if (string.IsNullOrWhiteSpace(label)) continue;
            string singleLine = label.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (AudioPicker.NameKey(singleLine).Length != 0) return singleLine;
        }
        return Unknown;
    }

    internal bool HasId(string? id) => string.Equals(Id, id, StringComparison.OrdinalIgnoreCase);

    // 名称只用于显示和识别音量通道，实际重连必须使用同一个设备接口 ID。
    internal static Phone? Select(Phone[] list, string? preferred) =>
        list.FirstOrDefault(p => p.HasId(preferred)) ?? list.FirstOrDefault();

    private IEnumerable<Phone> Namesakes(Phone[] list)
    {
        var key = AudioPicker.NameKey(Name);
        return list.Where(p => string.Equals(key, AudioPicker.NameKey(p.Name), StringComparison.OrdinalIgnoreCase));
    }

    internal bool Ambiguous(Phone[] list) => Name == Unknown || Namesakes(list).Any(p => !p.HasId(Id));

    internal string Label(Phone[] list)
    {
        var group = Namesakes(list).OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToArray();
        int index = Array.FindIndex(group, p => p.HasId(Id));
        return group.Length > 1 && index >= 0 ? $"[{index+1}] {Name}" : Name;
    }
}

// 所有状态更改在创建窗口的线程执行。退订后的排队事件由实例检查丢弃。
internal sealed class Bluetooth(Control ui) : IDisposable
{
    private DeviceWatcher? watcher;
    private AudioPlaybackConnection? connection;
    private CancellationTokenSource? pending;
    private readonly Dictionary<string, DeviceInformation> devices = new(StringComparer.OrdinalIgnoreCase);
    public Phone? Current { get; private set; }
    public bool Connected => connection != null && pending == null;
    public event Action<Phone[], bool>? DevicesChanged;
    public event Action<string>? Disconnected;
    public event Action<string>? ScanFailed;
    private bool enumerated;

    private void Post(Action callback)
    {
        try { if (ui.IsHandleCreated) ui.BeginInvoke(callback); }
        catch (InvalidOperationException) { /* 窗口正在关闭 */ }
    }

    public void Scan()
    {
        StopScan();
        devices.Clear();
        enumerated = false;
        var source = DeviceInformation.CreateWatcher(AudioPlaybackConnection.GetDeviceSelector(), Phone.Properties);
        watcher = source;
        source.Added += Added;
        source.Updated += Updated;
        source.Removed += Removed;
        source.EnumerationCompleted += Completed;
        source.Stopped += Stopped;
        source.Start();
    }

    private void StopScan()
    {
        var old = watcher;
        watcher = null;
        if (old == null) return;
        old.Added -= Added;
        old.Updated -= Updated;
        old.Removed -= Removed;
        old.EnumerationCompleted -= Completed;
        old.Stopped -= Stopped;
        if (old.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            old.Stop();
    }

    private void Update(DeviceWatcher source, Action action) => Post(() =>
    {
        if (watcher != source) return;
        try
        {
            action();
            DevicesChanged?.Invoke(devices.Values.Select(Phone.From)
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToArray(), enumerated);
        }
        catch (Exception ex) { ScanFailed?.Invoke($"读取设备失败 (0x{ex.HResult:X8})，请刷新。"); }
    });

    private void Added(DeviceWatcher source, DeviceInformation d) =>
        Update(source, () => devices[d.Id] = d);

    private void Updated(DeviceWatcher source, DeviceInformationUpdate d) =>
        Update(source, () => { if (devices.TryGetValue(d.Id, out var device)) device.Update(d); });

    private void Removed(DeviceWatcher source, DeviceInformationUpdate d) =>
        Update(source, () =>
        {
            devices.Remove(d.Id);
            if (string.Equals(Current?.Id, d.Id, StringComparison.OrdinalIgnoreCase))
                Close("设备已移除，请检查蓝牙或重新配对。");
        });

    private void Completed(DeviceWatcher source, object _) => Update(source, () => enumerated = true);
    private void Stopped(DeviceWatcher source, object _) => Post(() =>
    {
        if (watcher == source) ScanFailed?.Invoke("蓝牙设备扫描已停止，请检查蓝牙后刷新。");
    });

    public static async Task<string> EmptyHintAsync()
    {
        try
        {
            var radios = await Radio.GetRadiosAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            if (radios.Any(r => r.Kind == RadioKind.Bluetooth) &&
                !radios.Any(r => r.Kind == RadioKind.Bluetooth && r.State == RadioState.On))
                return "电脑蓝牙已关闭。请打开蓝牙，再与手机配对。";
        }
        catch (Exception) { /* 无法读取开关时仍可使用配对指引 */ }
        return "在手机上打开蓝牙设置，再点上方「配对新设备」。";
    }

    public async Task<bool> OpenAsync(Phone phone)
    {
        if (Current != null) return false;
        Current = phone;
        using var scope = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        pending = scope;
        try
        {
            var link = AudioPlaybackConnection.TryCreateFromId(phone.Id)
                ?? throw new InvalidOperationException("设备不支持蓝牙媒体接收，请重新配对。");
            connection = link;
            link.StateChanged += StateChanged;
            await link.StartAsync().AsTask(scope.Token).WaitAsync(scope.Token);
            scope.Token.ThrowIfCancellationRequested();
            if (pending != scope) return false;
            var result = await link.OpenAsync().AsTask(scope.Token).WaitAsync(scope.Token);
            if (pending != scope) return false;
            scope.Token.ThrowIfCancellationRequested();
            string? error = result.Status switch
            {
                AudioPlaybackConnectionOpenResultStatus.Success => null,
                AudioPlaybackConnectionOpenResultStatus.RequestTimedOut => "连接超时，请解锁手机后重试。",
                AudioPlaybackConnectionOpenResultStatus.DeniedBySystem => "系统拒绝连接，请检查蓝牙和设备配对。",
                _ => $"连接失败 (0x{result.ExtendedError?.HResult ?? 0:X8})，请重新配对。"
            };
            if (error != null || link.State != AudioPlaybackConnectionState.Opened)
            {
                Close(error ?? "音频连接已关闭，请重新连接。");
                return false;
            }
            pending = null;
            return true;
        }
        catch (Exception ex)
        {
            if (pending == scope)
                Close(ex switch
                {
                    OperationCanceledException => "连接超时，请确认手机在附近并已打开蓝牙。",
                    InvalidOperationException => ex.Message,
                    _ => $"连接失败 (0x{ex.HResult:X8})，请检查蓝牙后重试。"
                });
            return false;
        }
    }

    private void StateChanged(AudioPlaybackConnection sender, object args) => Post(() =>
    {
        if (sender != connection || !Connected) return;
        try { if (sender.State == AudioPlaybackConnectionState.Opened) return; }
        catch (Exception) { /* 失效的连接也要释放 */ }
        Close("手机已断开音频连接。");
    });

    public void Close(string reason = "已断开，你可以随时重新连接。")
    {
        var old = connection;
        var operation = pending;
        pending = null;
        connection = null;
        Current = null;
        try { operation?.Cancel(); } catch (Exception) { }
        if (old != null)
        {
            try { old.StateChanged -= StateChanged; } catch (Exception) { }
            try { old.Dispose(); } catch (Exception) { reason = "系统未能释放连接，请退出后重新打开。"; }
        }
        Disconnected?.Invoke(reason);
    }

    public void Dispose()
    {
        Disconnected = null;
        try { StopScan(); } catch (Exception) { }
        Close();
    }
}
