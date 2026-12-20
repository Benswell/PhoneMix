using System;
using PhoneMix;

// 全程使用虚拟毫秒时钟和合成设备信息，不调用系统蓝牙服务。
internal static class BatteryChecks
{
    public static int Run()
    {
        int count = 0;
        void Test(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"电量检查失败，{message}");
            count++;
        }

        const long interval = 600_000;
        var schedule = new BatterySchedule();
        Test(!schedule.Paused && !schedule.TryBegin(0, out _), "未启用却开始读取");
        schedule.SetTarget("", 0);
        Test(!schedule.TryBegin(0, out _), "空标识启用了读取");
        schedule.SetTarget("phone-A", 0);
        Test(schedule.TryBegin(0, out long first), "时间起点未能立即读取");
        schedule.SetTarget("PHONE-a", 1);
        Test(!schedule.TryBegin(1, out _), "大小写变化导致重复读取");
        Test(!schedule.TryBegin(interval, out _), "长时间请求未结束时又发起请求");
        Test(schedule.Complete(first, true, interval + 10), "首个请求无法正常完成");
        Test(!schedule.Complete(first, false, interval + 20), "重复完成仍生效");
        schedule.SetTarget("Phone-A", interval + 30);
        Test(!schedule.TryBegin(2 * interval + 9, out _), "没有从完成时刻计算间隔");
        Test(schedule.TryBegin(2 * interval + 10, out long second), "间隔到期未允许读取");
        Test(!schedule.Complete(first, true, 2 * interval + 11), "旧令牌完成了后续请求");
        Test(schedule.Complete(second, false, 2 * interval + 12), "后续请求被旧回调取消");
        Test(!schedule.TryBegin(3 * interval + 11, out _), "失败后提前重试");
        Test(schedule.TryBegin(3 * interval + 12, out long third), "失败后到期无法重试");

        // A → B → A、禁用后恢复到相同设备时都必须拒绝旧请求的回调。
        long now = 3 * interval + 13;
        schedule.SetTarget("phone-B", now);
        Test(schedule.TryBegin(now, out long b), "换设备未立即允许读取");
        Test(!schedule.Complete(third, true, ++now), "接受了上个设备的结果");
        Test(!schedule.TryBegin(now, out _), "旧结果释放了当前请求");
        schedule.SetTarget("phone-A", ++now);
        Test(schedule.TryBegin(now, out long a), "切回原设备无法读取");
        Test(!schedule.Complete(third, false, ++now), "切回相同标识后接受了过期结果");
        Test(!schedule.Complete(b, false, ++now), "接受了其他设备的失败结果");
        schedule.SetTarget(null, ++now);
        Test(!schedule.TryBegin(now, out _) && !schedule.Paused, "禁用后仍在调度");
        schedule.SetTarget("phone-A", ++now);
        Test(schedule.TryBegin(now, out long current), "重新启用后未立即读取");
        Test(!schedule.Complete(a, true, ++now), "重新启用后接受了禁用前的结果");
        Test(schedule.Complete(current, true, ++now), "当前设备的有效结果被丢弃");
        schedule.SetTarget("", ++now);
        Test(!schedule.TryBegin(now + interval, out _), "空标识未取消后续读取");

        // 从大于 int.MaxValue 的时刻开始，防止毫秒时钟被截断为 32 位。
        now = (long)int.MaxValue + 100;
        schedule = new BatterySchedule();
        schedule.SetTarget("phone-A", now);
        bool Cycle(bool success)
        {
            if (!schedule.TryBegin(now, out long token)) return false;
            if (!schedule.Complete(token, success, now + 15)) return false;
            now += interval + 15;
            return true;
        }
        Test(Cycle(false) && !schedule.Paused, "第一次失败即暂停");
        Test(Cycle(false) && !schedule.Paused, "第二次失败即暂停");
        Test(Cycle(true) && !schedule.Paused, "成功读取后仍暂停");
        Test(Cycle(false) && !schedule.Paused, "成功未重置连续失败计数");
        Test(Cycle(false) && !schedule.Paused, "重置后第二次失败即暂停");
        Test(Cycle(false) && schedule.Paused, "连续三次失败未暂停");
        schedule.SetTarget("PHONE-a", now);
        Test(schedule.Paused && !schedule.TryBegin(now + 10 * interval, out _), "同设备或时间流逝解除暂停");
        now += 11 * interval;
        schedule.SetTarget(null, now);
        schedule.SetTarget("phone-A", now);
        Test(!schedule.Paused && Cycle(false) && !schedule.Paused, "重新启用未清除暂停与失败计数");
        Test(Cycle(false) && Cycle(false) && schedule.Paused, "重新启用后无法再次暂停");
        schedule.SetTarget("phone-B", now);
        Test(!schedule.Paused && Cycle(false) && !schedule.Paused, "更换设备继承了暂停或失败记录");

        var one = new Guid("11111111-1111-1111-1111-111111111111");
        var two = new Guid("22222222-2222-2222-2222-222222222222");
        var root = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
        const string unknown = "未命名的蓝牙音源";
        Test(BatteryIdentity.Select("Phone", one, []) == -1, "空列表命中设备");
        Test(BatteryIdentity.Select("Phone", one, [("Phone", two), ("New", one)]) == 1, "改名后未优先按容器匹配");
        Test(BatteryIdentity.Select("Phone", one, [("Phone", one), ("Phone", two)]) == 0, "未用唯一容器区分同名设备");
        Test(BatteryIdentity.Select("Phone", one, [("Phone", one), ("Other", one)]) == -1, "容器重复时仍按名称选择");
        Test(BatteryIdentity.Select("Phone", one, [("Other", one), ("New", one), ("Phone", two)]) == -1, "容器歧义时错误回退名称");
        Test(BatteryIdentity.Select(" Phone ", one, [("Other", Guid.Empty), ("  pHoNe  ", Guid.Empty)]) == 1, "名称匹配未处理首尾空白或大小写");
        Test(BatteryIdentity.Select("Phone", one, [("Phone", two)]) == -1, "容器明确不同时误选同名设备");
        Test(BatteryIdentity.Select("Phone", one, [("Phone", two), (" PHONE ", Guid.Empty)]) == -1, "同名设备被误选");
        Test(BatteryIdentity.Select("Phone", Guid.Empty, [("Other", Guid.Empty), ("Phone", two)]) == 1, "将空容器视为有效匹配");
        Test(BatteryIdentity.Select("Phone", root, [("Other", root), ("Phone", two)]) == 1, "将系统根容器视为有效匹配");
        Test(BatteryIdentity.Select("Phone", root, [("Other", root)]) == -1, "仅根容器相同却命中");
        Test(BatteryIdentity.Select("", Guid.Empty, [("", Guid.Empty)]) == -1, "空名称命中");
        Test(BatteryIdentity.Select("   ", one, [(" ", two)]) == -1, "纯空白名称命中");
        Test(BatteryIdentity.Select(unknown, one, [(unknown, two)]) == -1, "占位名称命中");
        Test(BatteryIdentity.Select(unknown, one, [("New", one)]) == 0, "占位名称影响唯一容器匹配");
        Test(BatteryIdentity.Select("Phone", one, [("My Phone", two), ("Phone Pro", Guid.Empty)]) == -1, "按子串误选相近名称");
        Test(BatteryIdentity.Select("Phone A", one, [("Phone  A", two)]) == -1, "折叠内部空白后错误绑定");
        var time = new DateTime(2026, 1, 1, 14, 35, 0);
        var unchanged = new BatteryResult(null, 83, 83);
        Test(!unchanged.Confirmed && unchanged.Describe(time).Contains("未确认"), "缓存未变却报告为新数据");
        Test(!new BatteryResult(null, null, 80).Confirmed, "单次缓存读数不能证明刷新");
        Test(!new BatteryResult(null, 80, null).Confirmed, "缓存消失时误判更新");
        Test(new BatteryResult(null, 80, 82).Confirmed, "充电导致的电量变化未识别");
        Test(new BatteryResult(null, 80, 79).Describe(time).Contains("系统记录"), "系统读数来源错误");
        Test(new BatteryResult(0, 1, 1).Confirmed, "有效的零电量读数被丢弃");
        Test(new BatteryResult(100, null, null).Describe(time).Contains("手机 100%"), "满电读数未显示");
        Test(!new BatteryResult(101, null, null).Confirmed, "接受越界电量");
        return count;
    }
}
