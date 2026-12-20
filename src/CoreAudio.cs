using System.Runtime.InteropServices;

namespace PhoneMix;

// SessionId 为 null 时，EndpointId 必须是手机的专用输入端点。
internal sealed record AudioTarget(string EndpointId, string? SessionId, string Name,
    string DeviceName, Guid Container, uint Pid);
internal readonly record struct VolumeState(int Level, bool Muted);

internal static class CoreAudio
{
    private const int Render = 0, Capture = 1, Multimedia = 1, Active = 1;
    private const uint ClsctxAll = 23;

    public static string DefaultOutput()
    {
        try
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            using var deviceList = new Lease(devices);
            devices.GetDefaultAudioEndpoint(Render, Multimedia, out var device);
            using var endpoint = new Lease(device);
            return Describe(device).Name;
        }
        catch (COMException) { return ""; }
    }

    public static List<AudioTarget> Discover()
    {
        var result = new List<AudioTarget>();
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        using var deviceList = new Lease(devices);
        foreach (int flow in new[] { Capture, Render })
        {
            devices.EnumAudioEndpoints(flow, Active, out var collection);
            using var items = new Lease(collection);
            collection.GetCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                try
                {
                    collection.Item(i, out var device);
                    using var endpoint = new Lease(device);
                    device.GetId(out string id);
                    var (name, container) = Describe(device);
                    if (flow == Capture)
                    {
                        result.Add(new(id, null, name, name, container, 0));
                        continue;
                    }

                    foreach (var (instance, session) in Sessions(device))
                    {
                        try
                        {
                            session.GetProcessId(out uint pid);
                            session.GetDisplayName(out string display);
                            result.Add(new(id, instance, display ?? "", name, container, pid));
                        }
                        catch (COMException) { /* 会话已关闭，继续检查下一个。 */ }
                    }
                }
                catch (COMException) { /* 端点可能已拔出或被独占。 */ }
            }
        }
        return result;
    }

    public static VolumeState Access(AudioTarget target, int? level = null, bool toggleMute = false) =>
        AccessCore(target, level, toggleMute, inspect: false).State;

    // 峰值仅表示上一个设备周期的采样结果。读不到电平或暂时静音均不能据此判定断开。
    public static (VolumeState State, float? Peak) Inspect(AudioTarget target) =>
        AccessCore(target, null, false, inspect: true);

    private static (VolumeState State, float? Peak) AccessCore(
        AudioTarget target, int? level, bool toggleMute, bool inspect)
    {
        if ((inspect || level.HasValue || toggleMute) && !AudioPicker.CanChoose(target))
            throw new InvalidOperationException("该通道不是可选择的手机音源。");
        try
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            using var deviceList = new Lease(devices);
            devices.GetDevice(target.EndpointId, out var device);
            using var endpoint = new Lease(device);
            device.GetId(out string id);
            device.GetState(out int state);
            ((IMMEndpoint)device).GetDataFlow(out int flow);
            if (state != Active || id != target.EndpointId)
                throw new InvalidOperationException("原音频设备已断开，请重新检测。");

            float scalar = Math.Clamp(level.GetValueOrDefault(), 0, 100) / 100f;
            if (flow == Capture && target.SessionId is null)
            {
                // 即使传入过期的目标，也绝不在播放端点上激活主音量接口。
                var (name, container) = Describe(device);
                if (name != target.Name || container != target.Container)
                    throw new InvalidOperationException("音频输入设备已更换，请重新检测。");
                var iid = typeof(IAudioEndpointVolume).GUID;
                device.Activate(ref iid, ClsctxAll, 0, out var raw);
                using var input = new Lease(raw);
                var volume = (IAudioEndpointVolume)raw;
                if (level.HasValue) volume.SetMasterVolumeLevelScalar(scalar, 0);
                if (toggleMute)
                {
                    volume.GetMute(out int old);
                    volume.SetMute(old == 0 ? 1 : 0, 0);
                }
                volume.GetMasterVolumeLevelScalar(out float value);
                volume.GetMute(out int muted);
                float? peak = inspect && AudioPicker.IsSink(name) ? CapturePeak(device) : null;
                return (ToState(value, muted), peak);
            }

            if (flow == Render && target.SessionId is not null)
            {
                foreach (var (instance, session) in Sessions(device))
                {
                    if (instance != target.SessionId) continue;
                    var volume = (ISimpleAudioVolume)session;
                    if (level.HasValue) volume.SetMasterVolume(scalar, 0);
                    if (toggleMute)
                    {
                        volume.GetMute(out int old);
                        volume.SetMute(old == 0 ? 1 : 0, 0);
                    }
                    volume.GetMasterVolume(out float value);
                    volume.GetMute(out int muted);
                    // 只查询所选播放会话，不在输出设备上激活总电平表。
                    return (ToState(value, muted), inspect ? ReadPeak(session) : null);
                }
            }
            throw new InvalidOperationException("未找到原音频会话，请在手机播放时重新检测。");
        }
        catch (COMException ex)
        {
            throw new InvalidOperationException($"无法访问音频通道，请重新检测 (0x{ex.HResult:X8})。", ex);
        }
    }

    private static float? CapturePeak(IMMDevice input)
    {
        try
        {
            var iid = typeof(IAudioMeterInformation).GUID;
            input.Activate(ref iid, ClsctxAll, 0, out var raw);
            using var meter = new Lease(raw);
            return ReadPeak(raw);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException
            or NotSupportedException or InvalidComObjectException) { return null; }
    }

    private static float? ReadPeak(object source)
    {
        try
        {
            if (source is not IAudioMeterInformation meter || meter.GetPeakValue(out float peak) != 0)
                return null;
            return peak is >= 0f and <= 1f ? peak : null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException)
        {
            return null;
        }
    }

    private static VolumeState ToState(float level, int muted) =>
        new(Math.Clamp((int)Math.Round(level * 100), 0, 100), muted != 0);

    // 迭代器只在 foreach 当前轮借出接口，提前 return 也会释放全部本地引用。
    private static IEnumerable<(string, IAudioSessionControl2)> Sessions(IMMDevice device)
    {
        var iid = typeof(IAudioSessionManager2).GUID;
        device.Activate(ref iid, ClsctxAll, 0, out var raw);
        using var manager = new Lease(raw);
        ((IAudioSessionManager2)raw).GetSessionEnumerator(out var sessions);
        using var list = new Lease(sessions);
        sessions.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            object item;
            try { sessions.GetSession(i, out item); }
            catch (COMException) { continue; }
            using var lease = new Lease(item);
            if (item is not IAudioSessionControl2 session) continue;
            string instance;
            try
            {
                session.GetState(out int state);
                // IsSystemSoundsSession 只有 S_FALSE (1) 才表示确认不是系统声音。
                if (state != Active || session.IsSystemSoundsSession() != 1) continue;
                session.GetSessionInstanceIdentifier(out instance);
            }
            catch (COMException) { continue; }
            if (!string.IsNullOrEmpty(instance)) yield return (instance, session);
        }
    }

    private static (string Name, Guid Container) Describe(IMMDevice device)
    {
        device.OpenPropertyStore(0, out var store);
        using var properties = new Lease(store);
        var friendlyName = new PropertyKey(new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
        var containerId = new PropertyKey(new("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
        string name = "";
        Guid container = Guid.Empty;
        if (store.GetValue(ref friendlyName, out var text) >= 0)
        {
            try
            {
                if (text.Type == 31) name = Marshal.PtrToStringUni(text.Pointer) ?? ""; // VT_LPWSTR
            }
            finally { PropVariantClear(ref text); }
        }

        if (store.GetValue(ref containerId, out var key) >= 0)
        {
            try
            {
                if (key.Type == 72 && key.Pointer != 0) // VT_CLSID
                    container = Marshal.PtrToStructure<Guid>(key.Pointer);
                else if (key.Type == 31)
                    Guid.TryParse(Marshal.PtrToStringUni(key.Pointer), out container);
            }
            finally { PropVariantClear(ref key); }
        }
        return (name, container);
    }

    // 每个 COM 出参只释放一次。强制转换到同一对象的其他接口不会创建新租约。
    private readonly struct Lease(object value) : IDisposable
    {
        public void Dispose() => Marshal.ReleaseComObject(value);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey(Guid format, uint id)
    {
        public Guid Format = format;
        public uint Id = id;
    }

    // PROPVARIANT 的数据从第 8 字节开始，联合体在 64 位上最多占 16 字节。
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    // 以下方法严格按 Windows SDK 的 vtable 排列，仅声明至使用的最后一个槽位。
    // 未标 PreserveSig 的 HRESULT 错误由运行时转为异常，LPWSTR 出参由封送器释放。
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection collection);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore(uint mode, out IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int state);
    }

    [ComImport, Guid("1BE09788-6894-4089-8586-9A2A6C265AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMEndpoint
    {
        void GetDataFlow(out int flow);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(nint group, uint flags, out nint control);
        void GetSimpleAudioVolume(nint group, uint flags, out nint volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object control);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName(nint name, nint context);
        void GetIconPath(out nint path);
        void SetIconPath(nint path, nint context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, nint context);
        void RegisterAudioSessionNotification(nint events);
        void UnregisterAudioSessionNotification(nint events);
        void GetSessionIdentifier(out nint id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, nint context);
        void GetMasterVolume(out float level);
        void SetMute(int mute, nint context);
        void GetMute(out int mute);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(nint handler);
        void UnregisterControlChangeNotify(nint handler);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db, nint context);
        void SetMasterVolumeLevelScalar(float level, nint context);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel, float db, nint context);
        void SetChannelVolumeLevelScalar(uint channel, float level, nint context);
        void GetChannelVolumeLevel(uint channel, out float db);
        void GetChannelVolumeLevelScalar(uint channel, out float level);
        void SetMute(int mute, nint context);
        void GetMute(out int mute);
    }
}
