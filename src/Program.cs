using System.Runtime.InteropServices;
using System.Text.Json;

namespace PhoneMix;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            MessageBox.Show("需要 Windows 10 版本 2004（19041）或更新版本。", "PhoneMix");
            return;
        }

        if (args.Contains("--check-assistant"))
        {
            Environment.ExitCode = ConnectionAssistant.CheckOffline();
            return;
        }
        using var instance = new Mutex(true, @"Local\PhoneMix.66b3ddc7-91c5-4a6d-a4c7-22759b400fa1", out bool first);
        if (!first)
        {
            if (Native.ShowMessage != 0)
                Native.PostMessage(new IntPtr(0xffff), Native.ShowMessage, IntPtr.Zero, IntPtr.Zero);
            return;
        }
        try
        {
            using var window = new MainForm(args.Contains("--connect-last"), args.Contains("--classic"));
            Application.Run(window);
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "PhoneMix 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal static class Native
{
    internal const int HotKeyId = 0x504D;
    internal const int WmHotKey = 0x0312;
    internal static readonly int ShowMessage = RegisterWindowMessage("PhoneMix.Show.66b3ddc7-91c5-4a6d-a4c7-22759b400fa1");

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr window, int id);
}

internal sealed record Preferences(string? LastId = null, bool AutoConnect = false, bool HotKey = true,
    bool RefreshBattery = false)
{
    private static readonly string FileName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhoneMix", "settings.json");

    internal static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this));
            File.Move(FileName + ".tmp", FileName, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
