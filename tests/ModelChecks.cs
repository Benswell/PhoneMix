using PhoneMix;

// 合成的设备名和 Windows 通道名。此测试不访问蓝牙硬件，不能代替手机实测。
internal static class ModelChecks
{
    public static int Run()
    {
        int count = 0;
        void Test(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException($"设备名称测试失败：{message}");
            count++;
        }

        (string Phone, string Channel)[] accepted =
        [
            ("Alex’s iPhone", "Microphone (Alex's iPhone A2DP SNK)"),
            ("iPhone 15 Pro Max", "麦克风（ｉＰｈｏｎｅ １５ Ｐｒｏ Ｍａｘ Ａ２ＤＰ ＳＮＫ）"),
            ("iPhone SE (2)", "Line (iPhone SE (2) A2DP Sink)"),
            ("Galaxy S24 Ultra", "마이크 (Galaxy S24 Ultra A2DP_SNK)"),
            ("Galaxy Z Flip6", "Mikrofon [A2DP-Sink - Galaxy Z Flip6]"),
            ("Pixel 9 Pro", "マイク「Pixel 9 Pro — A2DP Sink」"),
            ("Pixel 8a", "A2DP SNK: Pixel 8a"),
            ("Xiaomi 14 Ultra", "MICRÓFONO (A2DP SNK：Xiaomi 14 Ultra)"),
            ("Redmi Note 13 Pro+ 5G", "线路【REDMI Note 13 Pro+ 5G - A2DP SNK】"),
            ("POCO X6 Pro", "POCO X6 Pro [A2DP Sink]"),
            ("HUAWEI Mate 60 Pro", "麦克风（HUAWEI Mate\u00A060  Pro A2DP SNK）"),
            ("华为 Pura 70", "线路输入 (A2DP SINK - 华为 Pura 70)"),
            ("HONOR Magic6 Pro", "Microfone (HONOR Magic6 Pro A2DP SNK)"),
            ("OPPO Find N5", "A2DP SNK (OPPO Find N5)"),
            ("vivo X100 Pro", "vivo X100 Pro-A2DP SNK"),
            ("iQOO 12", "麥克風（iQOO 12 A2DP SNK）"),
            ("OnePlus 12", "Линейный вход (OnePlus 12 A2DP SNK)"),
            ("realme GT 6", "A2DPSink [realme GT 6]"),
            ("Nothing Phone (2)", "Line (Nothing Phone (2) A2DP SNK)"),
            ("moto g54 5G", "Line-In (moto g54 5G A2DP SNK)"),
            ("Xperia 1 VI", "ライン入力 (Xperia 1 VI A2DP SNK)"),
            ("小米‑13", "麦克风 (小米-13 A2DP SNK)"),
            ("小雨的手机 🎧", "Microphone (\u2066小雨\u200B的手机 🎧\u2069 A2DP SNK)"),
            ("هاتف علي", "\u200FMicrophone (هاتف علي\u200E A2DP SNK)"),
            ("René's phone", "Line (Rene\u0301ʼs phone A2DP Sink)"),
            ("客厅手机 A2DP SNK", "Line (客厅手机 A2DP Sink)")
        ];
        foreach (var (name, label) in accepted)
        {
            var phone = new Phone("source", name, Guid.Empty);
            var channel = new AudioTarget("speaker", "instance", label, "Headset", Guid.Empty, 0);
            Test(AudioPicker.MatchesName(label, name), name);
            Test(AudioPicker.CanChoose(channel) && AudioPicker.Auto(phone, [channel], false) == channel,
                "自动选择 " + name);
        }

        (string Phone, string Channel)[] rejected =
        [
            ("iPhone", "Microphone (Alex’s iPhone A2DP SNK)"),
            ("iPhone", "Microphone (iPhone (2) A2DP SNK)"),
            ("iPhone (2)", "Microphone (iPhone (3) A2DP SNK)"),
            ("Pixel 9", "A2DP SNK - Pixel 9 Pro"),
            ("Pixel 9 Pro", "Line (Pixel 9 Pro XL A2DP SNK)"),
            ("Galaxy S24", "Galaxy S24+ A2DP SNK"),
            ("Redmi Note 13 Pro+", "Redmi Note 13 Pro A2DP SNK"),
            ("Nothing Phone (2)", "Line (Nothing Phone (2a) A2DP SNK)"),
            ("2", "Line (Nothing Phone (2) A2DP SNK)"),
            ("OPPO Find X7", "OPPO Find X7 (Hands-Free AG Audio)"),
            ("OnePlus 12", "Headset (OnePlus 12 HFP)"),
            ("Xiaomi 14", "Microphone (Xiaomi 14 A2DP Source)"),
            ("Xiaomi 14", "Microphone (Xiaomi 14 A2DP SNK) (2)"),
            ("Pixel", "Pixel A2DP SNK2"),
            ("Pixel", "Pixel A2DP SNK Test"),
            ("Pixel", "Pixel A2DP SNK A2DP SINK"),
            ("Pixel", "Pixel"),
            ("", "A2DP SNK"),
            ("\u200b", "A2DP Sink"),
            ("Phone", "Phone\u0000 A2DP SNK"),
            ("\ud800", "\ud800 A2DP SNK"),
            (new string('x', 1025), new string('x', 1025) + " A2DP SNK")
        ];
        foreach (var (name, label) in rejected)
            Test(!AudioPicker.MatchesName(label, name), "误匹配 " + name);

        var first = new Phone("source-1", "Amy’s Pixel", Guid.NewGuid());
        var second = new Phone("source-2", "AMY'S\u200b PIXEL", Guid.NewGuid());
        bool duplicate = AudioPicker.NameKey(first.Name) == AudioPicker.NameKey(second.Name);
        Test(duplicate, "等价名称");
        var stream = new AudioTarget("out", "session", "Line (Amy's Pixel A2DP SNK)", "USB", Guid.NewGuid(), 0);
        var input = stream with { EndpointId = "in", SessionId = null, Container = first.Container };
        Test(AudioPicker.Auto(first, [stream], duplicate) == null, "同名播放会话");
        Test(AudioPicker.Auto(first, [input], duplicate) == input, "同名但有专用容器");
        Test(AudioPicker.Auto(second, [input], false) == null, "不同容器");
        Test(AudioPicker.Auto(first, [stream, stream with { SessionId = "other" }], false) == null, "相同分数");
        var root = new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
        Test(AudioPicker.Auto(first with { Container = root }, [input with { Container = root }], true) == null,
            "共享根容器不消除同名歧义");
        Test(AudioPicker.Auto(first with { Container = root },
            [input with { Container = root, Name = "Line (Other A2DP SNK)" }], false) == null, "共享根容器不同名称");
        Test(!AudioPicker.CanChoose(input with { Name = "麦克风" }), "普通麦克风");
        Test(!AudioPicker.CanChoose(stream with { Name = "Microphone (Realtek)" }), "普通音频播放流");
        Test(!AudioPicker.CanChoose(stream with { Name = "Game" }), "游戏会话");
        Test(AudioPicker.Auto(first, [stream with { Name = "Microphone" }], false) == null,
            "未标记的麦克风会话只能手动选择");
        return count;
    }
}
