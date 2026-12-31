using PhoneMix;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Audio;

internal static class Checks
{
    private static int passed;
    private static void Verify(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        passed++;
    }

    // 将同一个自绘控件画到两块留有不同旧内容的缓冲区，结果必须逐像素相同。
    private sealed class PaintCheck : Control
    {
        public void Check(Control child, int width, int height)
        {
            using (child)
            using (var a = new Bitmap(width, height))
            using (var b = new Bitmap(width, height))
            {
                child.Size = new Size(width, height);
                void Draw(Bitmap image, Color previous)
                {
                    using var graphics = Graphics.FromImage(image);
                    graphics.Clear(previous);
                    using var args = new PaintEventArgs(graphics, child.ClientRectangle);
                    InvokePaint(child, args);
                }
                Draw(a, Color.Magenta);
                Draw(b, Color.Lime);
                for (int y = 0; y < height; ++y)
                for (int x = 0; x < width; ++x)
                    if (a.GetPixel(x, y) != b.GetPixel(x, y))
                        throw new InvalidOperationException($"{child.GetType().Name} 在 ({x},{y}) 残留了旧画面。");
            }
        }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        var id = Guid.NewGuid();
        var phone = new Phone("phone", "小雨的 iPhone", id);
        var mic = new AudioTarget("input", null, "麦克风 (Realtek)", "Mic", id, 0);
        var game = new AudioTarget("speaker", "game", "Game", "Headset", Guid.Empty, 0);
        var input = mic with { Name = "线路 (小雨的 iPhone A2DP SNK)" };
        var session = game with { Name = "Microphone (小雨的 iPhone A2DP Sink)" };
        var other = session with { Name = "Microphone (小雨的 iPhone 2 A2DP Sink)" };
        var generic = session with { Name = "麦克风" };
        var ours = game with { Pid = (uint)Environment.ProcessId, Name = "" };
        Verify(AudioPicker.Auto(phone, [game, mic, other, generic], false) == null, "unrelated");
        Verify(!AudioPicker.CanChoose(mic) && !AudioPicker.CanChoose(game), "unsafe candidates");
        Verify(AudioPicker.CanChoose(generic), "manual render");
        Verify(AudioPicker.Auto(phone, [input, session], false) == input, "container");
        Verify(AudioPicker.Auto(phone, [game, session, mic], false) == session, "name");
        Verify(AudioPicker.Auto(phone, [session, session with { SessionId = "other" }], false) == null, "ambiguous");
        Verify(AudioPicker.Auto(phone, [session], true) == null, "duplicate");
        Verify(AudioPicker.Auto(phone, [ours, session], true) == ours, "own");
        Verify(!AudioPicker.MatchesName("Line (John's iPhone A2DP SNK)", "iPhone"), "substring");
        Verify(AudioPicker.MatchesName("Line (John’s iPhone A2DP SNK)", "John's iPhone"), "quote");
        Verify(AudioPicker.MatchesName("线路（小雨的 iPhone A2DP SNK）", phone.Name), "localized");
        Verify(!AudioPicker.MatchesName("小雨的 iPhone Hands-Free", phone.Name), "hfp");
        Verify(AudioPicker.Auto(phone, [input with { Container = Guid.Empty }], false) != null, "missing id");
        Verify(AudioPicker.Auto(phone, [input with { Container = Guid.NewGuid() }], false) == null, "different id");
        Console.WriteLine($"{passed} matching checks passed");
        Console.WriteLine($"{ModelChecks.Run()} model and route checks passed");
        Console.WriteLine($"{ConnectionChecks.Run()} connection checks passed");
        Console.WriteLine($"{BatteryChecks.Run()} battery checks passed");
        Console.WriteLine($"{AssistantChecks.Run()} assistant and keyboard checks passed");
        var first = new Phone("dev-A", "Pixel 9", Guid.NewGuid());
        var second = new Phone("dev-B", "Ｐｉｘｅｌ  9", Guid.NewGuid());
        var apple = new Phone("dev-C", "iPhone", Guid.NewGuid());
        Phone[] roster = [first, apple, second];
        int prior = passed;
        Verify(Phone.Select(roster, null) == first, "no brand preference");
        Verify(Phone.Select(roster, "DEV-b") == second, "remembered interface");
        Verify(Phone.Select(roster, "missing")?.HasId("missing") == false, "no reconnect by name");
        Verify(Phone.Select([], "dev-A") == null, "empty discovery");
        Verify(first.Ambiguous(roster) && second.Ambiguous(roster) && !apple.Ambiguous(roster), "normalized duplicates");
        Verify(first.Label(roster) == "[1] Pixel 9" && second.Label(roster).StartsWith("[2]"), "disambiguation");
        Verify(second.Label(roster.Reverse().ToArray()) == second.Label(roster), "stable ordinal");
        Verify(Phone.DisplayName("  ", null, " Galaxy S24 ") == "Galaxy S24", "fallback name");
        Verify(Phone.DisplayName("Pixel\n9", "other") == "Pixel 9", "single line");
        Verify(new Phone("unknown", Phone.DisplayName(null, ""), Guid.Empty).Ambiguous([]), "unnamed device");
        Console.WriteLine($"{passed-prior} device selection checks passed");
        using (var paint = new PaintCheck())
        {
            paint.Check(new FlatAction { Text = "手机名称", Device = true }, 284, 44);
            paint.Check(new FlatAction { Text = "连接音频", Fill = Theme.Accent, Symbol = Glyph.Bluetooth }, 130, 42);
            paint.Check(new SwitchRow { Text = "启动时自动连接上次的手机", Checked = true }, 460, 45);
            paint.Check(new VolumeBar { Value = 65 }, 321, 32);
        }
        Console.WriteLine("4 repaint checks passed");
        if (args.Contains("--test-volume")) VolumeCheck.Run();
        if (!args.Contains("--devices")) return;

        // 只读检查，不连接、不录音，也不调用任何音量写入方法。
        Console.WriteLine($"Windows {Environment.OSVersion.Version}");
        Console.WriteLine($"Default output present: {CoreAudio.DefaultOutput().Length > 0}");
        var targets = CoreAudio.Discover();
        Console.WriteLine($"Active inputs: {targets.Count(t => t.SessionId == null)}, render sessions: {targets.Count(t => t.SessionId != null)}");
        foreach (var target in targets)
        {
            var volume = CoreAudio.Access(target);
            Verify(volume.Level is >= 0 and <= 100, "level read");
        }
        Console.WriteLine($"Read {targets.Count} volume states");
        var sources = DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector(),
            Phone.Properties).AsTask().WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
        Console.WriteLine($"A2DP sources: {sources.Select(Phone.From).Count()}");
        var radios = Radio.GetRadiosAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
        Console.WriteLine("Bluetooth radio: " + string.Join(", ", radios.Where(r => r.Kind == RadioKind.Bluetooth).Select(r => r.State)));
    }
}
