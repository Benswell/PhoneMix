using Timer = System.Windows.Forms.Timer;

namespace PhoneMix;

internal sealed partial class MainForm
{
    private readonly SwitchRow batterySwitch = new();
    private readonly BatterySchedule batterySchedule = new();
    private readonly Timer batteryTimer = new();
    private CancellationTokenSource? batteryRead;
    private const string BatteryTitle = "定时刷新手机电量";
    private const string BatteryTip = "仅在连接音频时尝试读取手机电量，每 10 分钟一次。\n低功耗蓝牙可能短暂连接，Windows 电量显示可能滞后。";

    private void BatteryLabel(string status, string? tip = null)
    {
        batterySwitch.Text = $"{BatteryTitle}     {status}";
        batterySwitch.AccessibleDescription = status;
        tips.SetToolTip(batterySwitch, tip ?? BatteryTip);
        batterySwitch.Invalidate();
    }

    private void StopBattery()
    {
        batteryTimer.Stop();
        batterySchedule.SetTarget(null, Environment.TickCount64);
        var pending = batteryRead;
        batteryRead = null;
        try { pending?.Cancel(); } catch (Exception) { /* 已经释放的 WinRT 请求 */ }
        if (!closing) BatteryLabel(batterySwitch.Checked ? "等待连接" : "每 10 分钟");
    }

    private void StartBattery()
    {
        StopBattery();
        if (closing || !batterySwitch.Checked || !bluetooth.Connected || bluetooth.Current is not { } phone) return;
        batterySchedule.SetTarget(phone.Id, Environment.TickCount64);
        BatteryLabel("准备读取");
        ScheduleBattery(5000);
    }

    private void ScheduleBattery(int delay)
    {
        batteryTimer.Stop();
        batteryTimer.Interval = delay;
        batteryTimer.Start();
    }

    private async void ReadBattery(object? sender, EventArgs args)
    {
        batteryTimer.Stop();
        if (closing || !batterySwitch.Checked || !bluetooth.Connected || bluetooth.Current is not { } phone ||
            batterySchedule.Paused || batteryRead != null) return;
        // 正在核对 A2DP 连接或计时器稍早唤醒时，等到下一次检查再决定。
        if (!bluetooth.Ready || !batterySchedule.TryBegin(Environment.TickCount64, out long operation))
        {
            ScheduleBattery(2000);
            return;
        }

        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        batteryRead = request;
        BatteryLabel("正在读取…");
        BatteryResult result = default;
        try
        {
            var current = devices.FirstOrDefault(d => d.HasId(phone.Id)) ?? phone;
            if (!current.Ambiguous(devices) || BatteryIdentity.Valid(current.Container))
            {
                if (current.Ambiguous(devices)) current = current with { Name = "" };
                result = await PhoneBattery.RefreshAsync(current, request.Token);
            }
        }
        catch (Exception) { /* 不支持电量服务、超时或取消时，不影响媒体连接。 */ }
        if (closing || batteryRead != request) return;
        batteryRead = null;
        if (!batterySchedule.Complete(operation, result.Confirmed, Environment.TickCount64)) return;
        if (batterySchedule.Paused)
        {
            BatteryLabel("已暂停 · 重新开启可重试", "连续 3 次未确认新读数。关闭再开启此选项，或重新连接音频后恢复。");
            return;
        }
        BatteryLabel(result.Describe(DateTime.Now), BatteryTip +
            (result.Direct.HasValue ? "\n数值来自手机电量服务，时间为本次读取时间。" :
            "\n系统记录可能是旧值。请以手机上显示的电量为准。"));
        ScheduleBattery(BatterySchedule.IntervalMs);
    }
}
