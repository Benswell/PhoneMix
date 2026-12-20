using System;
using PhoneMix;

// 每段时间线都使用模拟的单调毫秒数，起点可为 0。
internal static class ConnectionChecks
{
    public static int Run()
    {
        int count = 0;
        void Test(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"连接状态测试失败，{message}");
            count++;
        }

        var link = new LinkGuard();
        Test(link.WaitBeforeOpen(0) == 0, "首次连接不应等待");
        long first = link.Start(0);
        Test(link.Owns(first), "未识别当前连接");
        Test(link.Stop(first, 0), "首次断开失败");
        Test(!link.Owns(first), "断开后仍接受旧回调");
        Test(link.WaitBeforeOpen(0) == 1500, "刚断开时应等待 1500 毫秒");
        Test(!link.Stop(first, 900), "重复断开不应生效");
        Test(link.WaitBeforeOpen(1499) == 1, "重复断开延长了等待");
        Test(link.WaitBeforeOpen(1500) == 0, "等待到期仍阻止打开");
        Test(link.WaitBeforeOpen(4000) == 0, "等待时间不能为负数");
        long next = link.Start(4000);
        Test(next != first && link.Owns(next) && !link.Owns(first), "重连未替换旧连接");
        Test(!link.Stop(first, 4010) && link.Owns(next), "旧连接回调关闭了新连接");
        Test(!link.ConfirmLoss(next, true, false, 4100), "一次关闭通知就判定掉线");
        Test(!link.ConfirmLoss(first, false, false, 5600), "旧连接恢复回调被接受");
        Test(!link.ConfirmLoss(next, true, false, 6599), "关闭不足 2500 毫秒");
        Test(link.ConfirmLoss(next, true, false, 6600), "持续关闭被旧回调打断");
        Test(link.Owns(next) && link.Stop(next, 6600), "确认掉线不应自行断开");

        // 两种异常各自计时，恢复其中一种不应清掉另一种的起点。
        link = new LinkGuard();
        long id = link.Start(0);
        Test(!link.ConfirmLoss(id, false, true, 0), "一次枚举缺失就判定掉线");
        Test(!link.ConfirmLoss(id, true, true, 1000), "短暂同时缺失和关闭");
        Test(!link.ConfirmLoss(id, false, true, 3400), "通道已恢复但仍提前掉线");
        Test(!link.ConfirmLoss(id, false, true, 3999), "缺失不足 4000 毫秒");
        Test(link.ConfirmLoss(id, false, true, 4000), "枚举连续缺失 4000 毫秒未确认");

        link = new LinkGuard();
        id = link.Start(0);
        Test(!link.ConfirmLoss(id, true, true, 0), "初始异常尚未持续");
        Test(!link.ConfirmLoss(id, false, false, 2400), "恢复后仍判定掉线");
        Test(!link.ConfirmLoss(id, true, true, 4100), "上次异常的时间被累计");
        Test(!link.ConfirmLoss(id, true, false, 6500), "枚举恢复时不应立即掉线");
        Test(link.ConfirmLoss(id, true, false, 6600), "枚举恢复清掉了持续关闭计时");
        long replacement = link.Start(6700);
        Test(!link.ConfirmLoss(id, true, true, 6800), "过期连接仍可报告掉线");
        Test(!link.ConfirmLoss(replacement, true, true, 11000), "新连接继承了旧连接计时");

        link = new LinkGuard();
        id = link.Start(0);
        Test(!link.RecentSignal(0), "尚未采样却显示有声音");
        link.Sample(true, 0);
        Test(link.RecentSignal(0), "未立即显示首次声音");
        link.Sample(false, 2000);
        link.Sample(null, 3200);
        Test(link.RecentSignal(3499), "静音或无读数提前清除了声音");
        Test(!link.RecentSignal(3500), "静音或无读数延长了声音显示");
        link.Sample(true, 4000);
        link.Sample(true, 6000);
        Test(link.RecentSignal(8000), "新的非零读数没有刷新时间");
        link.ClearSignal();
        Test(!link.RecentSignal(8000) && link.Owns(id), "清除信号不应影响连接");
        link.Sample(true, 8100);
        long last = link.Start(8200);
        Test(!link.RecentSignal(8200), "新连接继承了旧声音");
        link.Sample(true, 8300);
        Test(link.Stop(last, 8400) && !link.RecentSignal(8400), "断开后仍显示有声音");
        link.Start(9000);
        var audible = new VolumeState(100, false);
        Test(link.Status(false, false, audible, true, 9000) == "已连接 · 等待播放", "无通道应提示等待");
        Test(link.Status(false, true, audible, true, 9000) == "已连接 · 通道就绪", "音量百分比不代表正在播放");
        link.Sample(true, 9000);
        Test(link.Status(false, true, audible, true, 9100) == "正在接收音频", "播放信号未显示");
        Test(link.Status(true, true, audible, true, 9200) == "正在确认连接", "连接异常应优先于旧峰值");
        Test(link.Status(false, false, audible, true, 9300) == "已连接 · 等待播放", "会话消失后仍显示播放");
        Test(link.Status(false, true, new(42, true), true, 9400) == "已连接 · 已静音", "静音状态被峰值覆盖");
        Test(link.Status(false, true, new(0, false), true, 9500) == "已连接 · 音量为零", "零音量未提示");
        Test(link.Status(false, true, audible, false, 9600) == "已连接 · 通道就绪", "隐藏后托盘不应固定显示播放");
        Test(link.Status(false, true, audible, true, 12500) == "已连接 · 通道就绪", "停止后播放指示未熄灭");
        id = link.Start(13000);
        Test(!link.ConfirmLoss(id, true, true, 13000), "第一次关闭通知应暂缓");
        Test(!link.ConfirmLoss(id, false, true, 15000), "读取异常应等待");
        Test(link.ConfirmLoss(id, true, true, 17000), "交替发生关闭和读取异常不能无限等待");
        return count;
    }
}
