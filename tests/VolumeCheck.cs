using System.Runtime.InteropServices;
using PhoneMix;

// 给测试进程播放全零的短 PCM，仅对这个进程新建的会话验证写入和恢复。
internal static class VolumeCheck
{
    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", SetLastError = true)]
    private static extern bool PlaySound(IntPtr data, IntPtr module, uint flags);

    internal static void Run()
    {
        using var pcm = new MemoryStream();
        using var data = new BinaryWriter(pcm);
        const int length = 16000 * 4;
        data.Write("RIFF"u8); data.Write(36 + length); data.Write("WAVEfmt "u8);
        data.Write(16); data.Write((short)1); data.Write((short)1);
        data.Write(8000); data.Write(16000); data.Write((short)2); data.Write((short)16);
        data.Write("data"u8); data.Write(length); data.Write(new byte[length]);
        var pin = GCHandle.Alloc(pcm.ToArray(), GCHandleType.Pinned);
        try
        {
            if (!PlaySound(pin.AddrOfPinnedObject(), 0, 0x0001 | 0x0002 | 0x0004))
                throw new InvalidOperationException("无法创建测试音频流。");
            AudioTarget? session = null;
            for (int i = 0; i < 12 && session == null; i++)
            {
                Thread.Sleep(100);
                session = CoreAudio.Discover().SingleOrDefault(AudioPicker.IsOurs);
            }
            if (session == null) throw new InvalidOperationException("未找到此测试进程的专用会话，已跳过写入。");
            var before = CoreAudio.Access(session);
            try
            {
                int desired = before.Level == 37 ? 24 : 37;
                var changed = CoreAudio.Access(session, desired);
                if (changed.Level != desired || changed.Muted != before.Muted)
                    throw new InvalidOperationException("音量回读不一致。");
                if (CoreAudio.Access(session, toggleMute: true).Muted == before.Muted)
                    throw new InvalidOperationException("静音切换失败。");
                Console.WriteLine("Private silent test stream: level and mute passed");
            }
            finally
            {
                var restored = CoreAudio.Access(session, before.Level, CoreAudio.Access(session).Muted != before.Muted);
                if (restored != before) throw new InvalidOperationException("测试音量恢复失败。");
                Console.WriteLine("Test stream volume and mute restored");
            }
        }
        finally
        {
            PlaySound(0, 0, 0);
            pin.Free();
        }
    }
}
