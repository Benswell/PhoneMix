namespace PhoneMix;

// 时间单位为毫秒。只使用单调时钟，睡眠唤醒或用户调整系统时间时不会反复重试。
internal sealed class LinkGuard
{
    private long generation;
    private bool active;
    private long? stoppedAt, closedAt, missingAt, heardAt;

    public long Start(long now)
    {
        active = true;
        closedAt = missingAt = heardAt = null;
        return ++generation;
    }

    public bool Owns(long id) => active && id == generation;

    public bool Stop(long id, long now)
    {
        if (!Owns(id)) return false;
        active = false;
        stoppedAt = now;
        closedAt = missingAt = heardAt = null;
        return true;
    }

    public int WaitBeforeOpen(long now) => stoppedAt is long last
        ? (int)Math.Clamp(1500 - (now - last), 0, 1500) : 0;

    public bool ConfirmLoss(long id, bool closed, bool missing, long now)
    {
        if (!Owns(id)) return false;
        closedAt = closed ? closedAt ?? now : null;
        missingAt = missing ? missingAt ?? now : null;
        return now - closedAt >= 2500 || now - missingAt >= 4000;
    }

    public void Sample(bool? signal, long now)
    {
        if (active && signal == true) heardAt = now;
    }

    public bool RecentSignal(long now) => active && now - heardAt < 3500;
    public void ClearSignal() => heardAt = null;

    public string Status(bool verifying, bool hasChannel, VolumeState volume, bool visible, long now)
    {
        if (verifying) return "正在确认连接";
        if (!hasChannel) return "已连接 · 等待播放";
        if (volume.Muted) return "已连接 · 已静音";
        if (volume.Level == 0) return "已连接 · 音量为零";
        return visible && RecentSignal(now) ? "正在接收音频" : "已连接 · 通道就绪";
    }
}
