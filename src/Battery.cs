using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

namespace PhoneMix;

// 调度只依赖单调时钟。换设备、关闭开关时废弃旧请求，不允许把结果写回新设备。
internal sealed class BatterySchedule
{
    public const int IntervalMs = 10 * 60 * 1000;
    private string? current;
    private long next, sequence;
    private long? pending;
    private int failures;
    public bool Paused => failures >= 3;
    public void SetTarget(string? id, long now)
    {
        if (string.IsNullOrWhiteSpace(id)) id = null;
        if (string.Equals(current, id, StringComparison.OrdinalIgnoreCase)) return;
        current = id;
        pending = null;
        failures = 0;
        next = now;
    }

    public bool TryBegin(long now, out long token)
    {
        token = 0;
        if (current == null || pending != null || Paused || now < next) return false;
        token = ++sequence;
        pending = token;
        return true;
    }

    public bool Complete(long token, bool success, long now)
    {
        if (pending != token) return false;
        pending = null;
        failures = success ? 0 : failures + 1;
        next = now + IntervalMs;
        return true;
    }
}

internal static class BatteryIdentity
{
    private static readonly Guid Root = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
    public static bool Valid(Guid id) => id != Guid.Empty && id != Root;

    public static int Select(string expectedName, Guid expectedContainer,
        (string Name, Guid Container)[] candidates)
    {
        int match = -1;
        if (Valid(expectedContainer))
        {
            for (int i = 0; i < candidates.Length; ++i)
            {
                if (candidates[i].Container != expectedContainer) continue;
                if (match >= 0) return -1;
                match = i;
            }
            if (match >= 0) return match;
        }

        if (string.IsNullOrWhiteSpace(expectedName) || expectedName.Trim() == "未命名的蓝牙音源") return -1;
        for (int i = 0; i < candidates.Length; ++i)
        {
            if (!string.Equals(candidates[i].Name?.Trim(), expectedName.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            if (match >= 0 || Valid(expectedContainer) && Valid(candidates[i].Container)) return -1;
            match = i;
        }
        return match;
    }
}

internal readonly record struct BatteryResult(int? Direct, int? Before, int? Cached)
{
    public bool Confirmed => Direct is >= 0 and <= 100 ||
        (Before is >= 0 and <= 100 && Cached is >= 0 and <= 100 && Cached != Before);

    public string Describe(DateTime time) => Direct is >= 0 and <= 100 ? $"手机 {Direct}% · {time:HH:mm}" :
        Cached is >= 0 and <= 100 ? $"系统记录 {Cached}% · {(Confirmed ? "有变化" : "未确认")}" : "暂未获取";
}

internal static class PhoneBattery
{
    private const string ContainerKey = "System.Devices.Aep.ContainerId";
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";

    // 仅查询属于这个容器的低功耗蓝牙设备节点。该属性是 Windows 的记录，可能过期。
    internal static async Task<int?> CacheAsync(Guid container, CancellationToken token)
    {
        if (!BatteryIdentity.Valid(container)) return null;
        try
        {
            string query = $"System.Devices.Present:=System.StructuredQueryType.Boolean#True AND System.Devices.ContainerId:=\"{container:B}\"";
            var nodes = await DeviceInformation.FindAllAsync(query, new[] { BatteryKey },
                DeviceInformationKind.Device).AsTask(token).WaitAsync(token);
            int? value = null;
            foreach (var node in nodes)
            {
                if (!node.Id.StartsWith(@"BTHLE\", StringComparison.OrdinalIgnoreCase) ||
                    !node.Properties.TryGetValue(BatteryKey, out var raw) || raw is not byte percent || percent > 100) continue;
                if (value.HasValue) return null;
                value = percent;
            }
            return value;
        }
        catch (Exception) when (!token.IsCancellationRequested) { return null; }
    }

    internal static async Task<(string Id, Guid Container)?> ResolveAsync(Phone phone, CancellationToken token)
    {
        var list = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true),
            new[] { ContainerKey }, DeviceInformationKind.AssociationEndpoint).AsTask(token).WaitAsync(token);
        var identities = list.Select(device =>
        {
            device.Properties.TryGetValue(ContainerKey, out var raw);
            return (device.Name, Container: Guid.TryParse(raw?.ToString(), out var id) ? id : Guid.Empty);
        }).ToArray();
        int i = BatteryIdentity.Select(phone.Name, phone.Container, identities);
        if (i < 0) return null;
        return (list[i].Id, BatteryIdentity.Valid(identities[i].Container) ? identities[i].Container : phone.Container);
    }

    public static async Task<BatteryResult> RefreshAsync(Phone phone, CancellationToken token)
    {
        var selected = await ResolveAsync(phone, token);
        if (selected == null) return default;
        int? before = await CacheAsync(selected.Value.Container, token);
        token.ThrowIfCancellationRequested();
        int? direct = null;
        // 只做一次有时限的读操作。系统可能在刷新其设备属性时撤销应用的 GATT 对象。
        using (var request = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            request.CancelAfter(TimeSpan.FromSeconds(12));
            try { direct = await ReadOnceAsync(selected.Value.Id, request.Token); }
            catch (Exception) when (!token.IsCancellationRequested) { /* 另查 Windows 是否更新了缓存。 */ }
        }
        token.ThrowIfCancellationRequested();
        if (direct.HasValue) return new(direct, before, null);
        await Task.Delay(1600, token);
        int? after = await CacheAsync(selected.Value.Container, token);
        return new(null, before, after);
    }

    private static async Task<int?> ReadOnceAsync(string id, CancellationToken token)
    {
        using var device = await BluetoothLEDevice.FromIdAsync(id).AsTask(token).WaitAsync(token);
        if (device == null) return null;
        token.ThrowIfCancellationRequested();
        var services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached)
            .AsTask(token).WaitAsync(token);
        if (services.Status != GattCommunicationStatus.Success || services.Services.Count != 1)
        {
            foreach (var item in services.Services) item.Dispose();
            return null;
        }
        using var service = services.Services[0];
        var levels = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,
            BluetoothCacheMode.Cached).AsTask(token).WaitAsync(token);
        if (levels.Status != GattCommunicationStatus.Success || levels.Characteristics.Count != 1) return null;
        var level = levels.Characteristics[0];
        if (!level.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read)) return null;

        using var session = await GattSession.FromDeviceIdAsync(device.BluetoothDeviceId).AsTask(token).WaitAsync(token);
        bool held = false;
        try
        {
            token.ThrowIfCancellationRequested();
            if (session != null && session.CanMaintainConnection && !session.MaintainConnection &&
                device.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            {
                session.MaintainConnection = true;
                held = true;
                long until = Environment.TickCount64 + 4500;
                while (device.ConnectionStatus != BluetoothConnectionStatus.Connected &&
                       Environment.TickCount64 < until) await Task.Delay(200, token);
                if (device.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;
            }
            token.ThrowIfCancellationRequested();
            var read = await level.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(token).WaitAsync(token);
            if (read.Status != GattCommunicationStatus.Success || read.Value.Length != 1) return null;
            using var data = DataReader.FromBuffer(read.Value);
            int percent = data.ReadByte();
            return percent <= 100 ? percent : null;
        }
        finally
        {
            if (held && session != null)
            {
                try { session.MaintainConnection = false; }
                catch (Exception) { /* Windows 可能已经关闭这个会话，using 仍释放引用。 */ }
            }
        }
    }
}
