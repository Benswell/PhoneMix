using PhoneMix;
using System.Reflection;

internal static class AssistantChecks
{
    internal static int Run()
    {
        int passed = 0;
        void Verify(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("连接助手 " + name);
            passed++;
        }
        AssistantContext ready = new(8, 2, 0, false, false, false, false, false, false);
        Verify(ready.Allows(new("select", 8, 1)), "选择第二台手机");
        Verify(!ready.Allows(new("select", 7, 1)), "过期的设备列表");
        Verify(!ready.Allows(new("select", 8, 2)), "越界设备");
        Verify(!ready.Allows(new("connect", 8, 1)), "不能连接未选中的手机");
        Verify(ready.Allows(new("connect", 8, 0)), "可以连接当前选择");
        Verify(!ready.Allows(new("disconnect", 8)), "无连接时不能断开");
        Verify(!(ready with { Scanning = true }).Allows(new("refresh", 8)), "阻止连续扫描");
        Verify(!(ready with { Scanning = true }).Allows(new("connect", 8, 0)), "列表未稳定时禁止连接");
        Verify(!ready.Allows(new("shell", 8)), "无效操作");
        var pending = ready with { Busy = true };
        Verify(pending.Allows(new("cancel", 8)), "允许取消正在连接的手机");
        Verify(!pending.Allows(new("select", 8, 1)), "不能在连接过程中切换手机");
        var online = pending with { Ready = true, Live = true };
        Verify(online.Allows(new("disconnect", 8)), "可以断开已连接音频");
        Verify(!online.Allows(new("cancel", 8)), "过期取消不得变为断开");
        Verify(!online.Allows(new("level", 8, value: 12)), "未识别通道时禁用音量");
        Verify((online with { CanAdjust = true }).Allows(new("level", 8, value: 52)), "允许有效音量滑块");
        Verify(!(online with { Choosing = true }).Allows(new("disconnect", 8)), "选择通道期间不更换连接");
        var playing = online with { CanAdjust = true };
        Verify(playing.Allows(new("level", 8, value: 0)), "最低音量有效");
        Verify(playing.Allows(new("level", 8, value: 100)), "最高音量有效");
        Verify(!playing.Allows(new("level", 8, value: 101)), "拒绝音量越界");
        Verify(!playing.Allows(new("level", 8)), "拒绝缺少音量值");
        Verify(!playing.Allows(new("level", 7, value: 55)), "拒绝旧通道操作");
        Verify(!online.Allows(new("mute", 8)), "未识别通道不静音");
        Verify(playing.Allows(new("mute", 8)), "已识别通道可静音");
        Verify(!playing.Allows(new("mute", 7)), "过期静音操作");
        Verify(!(playing with { Ready = false }).Allows(new("mute", 8)), "确认连接中不静音");
        Verify(playing.Allows(new("reconnect", 8)), "同一设备可重连");
        Verify(!pending.Allows(new("reconnect", 8)), "连接过程中禁止重连");
        Verify(ready.Allows(new("auto", 8, value: 1)), "允许启用自动连接");
        Verify(ready.Allows(new("shortcut", 8, value: 0)), "允许关闭快捷键");
        Verify(!ready.Allows(new("auto", 8, value: 5)), "开关值必须有效");
        Verify(!ready.Allows(new("battery", 7, value: 1)), "过期开关操作");
        Verify(ready.Allows(new("battery", 8, value: 1)), "允许启用电量读取");
        // Cache hits must not hide changes that do not bump the command revision.
        var phone = new Phone("dev-A", "Pixel 9", Guid.Empty);
        var other = new Phone("dev-B", "Pixel 9", Guid.Empty);
        Phone[] devices = [phone, other];
        var state = new AssistantDisplay(playing, phone, "● 已连接", "播放中", "手机", "耳机",
            31, false, true, true, false, "80%", "未开启");
        var cache = new AssistantSnapshot();
        Verify(cache.UpdateDevices(devices), "首次收到设备列表");
        var json = cache.Render(state);
        Verify(!cache.UpdateDevices(devices) && !cache.UpdateDevices(devices.ToArray()), "重复事件保持指令版本");
        Verify(ReferenceEquals(json, cache.Render(state)), "重复事件复用快照");
        using (var doc = System.Text.Json.JsonDocument.Parse(json))
        {
            var root = doc.RootElement;
            Verify(root.GetProperty("current").GetString() == "[1] Pixel 9", "同名设备编号");
            Verify(root.GetProperty("status").GetString() == "已连接", "状态文本");
        }
        state = state with { Volume = 32 };
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(state)))
            Verify(doc.RootElement.GetProperty("volume").GetInt32() == 32, "音量更新");
        state = state with { Battery = "79%" };
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(state)))
            Verify(doc.RootElement.GetProperty("battery").GetString() == "79%", "电量更新");
        Verify(cache.UpdateDevices([other, phone]), "顺序变化使旧指令失效");
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(state)))
        {
            var root = doc.RootElement;
            Verify(root.GetProperty("devices")[0].GetProperty("label").GetString() == "[2] Pixel 9", "列表重排");
            Verify(root.GetProperty("current").GetString() == "[1] Pixel 9", "当前设备不跟随过期下标");
            Verify(root.GetProperty("selected").GetInt32() == 1, "重排后高亮跟随设备");
        }
        Verify(cache.UpdateDevices([other]) && cache.IndexOf(phone) == -1, "暂时离开列表");
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(state)))
            Verify(doc.RootElement.GetProperty("selected").GetInt32() == -1 &&
                doc.RootElement.GetProperty("current").GetString() == phone.Name, "保留连接名称且不误标同名手机");
        var renamed = phone with { Name = "日常手机" };
        Verify(cache.UpdateDevices([other, renamed]) && cache.IndexOf(phone) == 1, "设备恢复");
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(state)))
            Verify(doc.RootElement.GetProperty("current").GetString() == renamed.Name, "名称变化与列表同步");
        Verify(cache.IndexOf(other) == 0 && cache.IndexOf(null) == -1, "切换与取消选择");
        Verify(cache.UpdateDevices([]) && cache.IndexOf(phone) == -1, "清空设备列表");
        var empty = state with { Selected = null };
        using (var doc = System.Text.Json.JsonDocument.Parse(cache.Render(empty)))
            Verify(doc.RootElement.GetProperty("devices").GetArrayLength() == 0 &&
                doc.RootElement.GetProperty("current").GetString() == "", "清空后不显示过期名称");
        using var bar = new VolumeBar { Value = 12 };
        void Key(Keys key) => typeof(VolumeBar).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic)!
            .Invoke(bar, [new KeyEventArgs(key)]);
        Key(Keys.Shift | Keys.Up);
        Verify(bar.Value == 17, "Shift + 上");
        Key(Keys.Control | Keys.Left);
        Verify(bar.Value == 17, "避免快捷键误调");
        Key(Keys.Home);
        Key(Keys.Down);
        Verify(bar.Value == 0, "最低音量");
        Key(Keys.End);
        Key(Keys.PageUp);
        Verify(bar.Value == 100, "最高音量");
        return passed;
    }
}
