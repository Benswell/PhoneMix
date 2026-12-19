using System.Text;
using System.Text.RegularExpressions;

namespace PhoneMix;

internal static class AudioPicker
{
    private static readonly Regex Marker = new(@"(?<![\p{L}\p{N}])A2DP[ _-]*(?:SNK|SINK)(?![\p{L}\p{N}])");
    private static readonly Regex Invisible = new(@"\p{Cf}");
    private static readonly Regex Whitespace = new(@"\s+");
    private static readonly Regex Dash = new(@"[‐‑‒–—―−]");
    private static readonly Guid RootContainer = new("00000000-0000-0000-FFFF-FFFFFFFFFFFF");
    private static readonly HashSet<string> MicLabels = new(StringComparer.Ordinal)
    {
        "麦克风", "麥克風", "MICROPHONE", "MICRÓFONO", "MICROFONE", "MICROFONO", "MIKROFON",
        "MIKROFOON", "MICROFOON", "МИКРОФОН", "マイク", "마이크", "ไมโครโฟน"
    };
    private static readonly HashSet<string> LineLabels = new(StringComparer.Ordinal)
    {
        "线路", "线路输入", "線路", "線路輸入", "LINE", "LINE IN", "LINE-IN", "LIGNE", "ENTRÉE LIGNE",
        "LINE-EINGANG", "LÍNEA", "ENTRADA DE LÍNEA", "ENTRADA DE LINHA", "ЛИНЕЙНЫЙ ВХОД", "ライン入力", "라인 입력"
    };

    public static bool IsSink(string name) => Marker.IsMatch(Clean(name));
    public static bool IsOurs(AudioTarget t) => t.SessionId != null && t.Pid == Environment.ProcessId;

    private static string Clean(string text)
    {
        // 蓝牙名可能含有方向标记、全角字符或无效的 UTF-16。异常输入不参与名称绑定。
        if (string.IsNullOrWhiteSpace(text) || text.Length > 1024) return "";
        try { text = text.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { return ""; }
        text = Invisible.Replace(text, "");
        text = Whitespace.Replace(text, " ").Trim();
        if (text.Length > 1024 || text.Any(char.IsControl)) return "";
        return Dash.Replace(text, "-").Replace('’', '\'').Replace('‘', '\'').Replace('ʼ', '\'').ToUpperInvariant();
    }

    private static char Closing(char open) => open switch
    {
        '(' => ')', '[' => ']', '【' => '】', '「' => '」', _ => '\0'
    };

    // 仅拆整层括号，保留 Nothing Phone (2)、某人的手机 (2) 等机型或重名后缀。
    private static bool Wrapped(string text)
    {
        if (text.Length < 2 || Closing(text[0]) != text[^1]) return false;
        int depth = 1;
        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == text[0]) depth++;
            if (text[i] == text[^1] && --depth == 0) return false;
        }
        return depth == 1;
    }

    private static string DevicePart(string text)
    {
        // 只剥掉设备类型前缀。不能简单取最后一对括号或匹配任意子串。
        int open = text.IndexOfAny(['(', '[', '【', '「']);
        if (open > 0)
        {
            string role = text[..open].TrimEnd();
            if ((MicLabels.Contains(role) || LineLabels.Contains(role)) && Wrapped(text[open..]))
                text = text[(open + 1)..^1].Trim();
        }
        else if (Wrapped(text)) text = text[1..^1].Trim();

        var marker = Marker.Match(text);
        if (!marker.Success || marker.NextMatch().Success) return "";
        int start = marker.Index, end = marker.Index + marker.Length;
        bool enclosed = start > 0 && end < text.Length && Closing(text[start - 1]) == text[end];
        if (enclosed) { start--; end++; }
        if (start != 0 && end != text.Length) return "";
        bool prefix = start == 0;
        string model = prefix ? text[end..] : text[..start];
        if (model.Length == 0) return "";
        char separator = prefix ? model[0] : model[^1];
        model = model.Trim();
        if (model.Length == 0) return "";
        if ((prefix ? model[0] : model[^1]) is '-' or ':' or '_')
            model = (prefix ? model[1..] : model[..^1]).Trim();
        else if (!enclosed && separator != ' ' && !Wrapped(model)) return "";
        return Wrapped(model) ? model[1..^1].Trim() : model;
    }

    public static string NameKey(string name)
    {
        var text = Clean(name);
        return Marker.IsMatch(text) ? DevicePart(text) : text;
    }

    internal static bool MatchesName(string display, string phoneName)
    {
        string key = NameKey(phoneName);
        return key.Length != 0 && key == DevicePart(Clean(display));
    }

    private static bool HasDeviceId(Guid id) => id != Guid.Empty && id != RootContainer;

    public static AudioTarget? Auto(Phone phone, IEnumerable<AudioTarget> all, bool duplicateName)
    {
        var matches = all.Select(t => (Target: t, Score: Rank(t))).Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).Take(2).ToArray();
        return matches.Length == 0 || (matches.Length == 2 && matches[0].Score == matches[1].Score)
            ? null : matches[0].Target;

        int Rank(AudioTarget t)
        {
            // 本进程不创建其他音频流，也从不录音。只可能有一台正在接收的手机。
            if (IsOurs(t)) return 5;
            if (!IsSink(t.Name)) return 0;
            // 播放会话的容器属于耳机。系统根容器可被多个端点共享，不能标识某一手机。
            if (t.SessionId == null && HasDeviceId(phone.Container) && HasDeviceId(t.Container))
                return t.Container == phone.Container ? 4 : 0;
            if (duplicateName || !MatchesName(t.Name, phone.Name)) return 0;
            return t.SessionId != null ? 3 : 2;
        }
    }

    // “麦克风”可能是 Windows 给接收流的标签。仅允许手动绑定这种播放会话，
    // 绝不提供普通麦克风输入、扬声器总音量或其他应用的一般会话。
    public static bool CanChoose(AudioTarget t) => IsOurs(t) || IsSink(t.Name) ||
        t.SessionId != null && MicLabels.Contains(Clean(t.Name));

    public static string Describe(AudioTarget t) => t.SessionId == null ? $"蓝牙输入 · {t.Name}" :
        $"播放 · {(t.Name.Length > 0 ? t.Name : "PhoneMix")} → {t.DeviceName}";

    public static AudioTarget? Choose(IWin32Window owner, AudioTarget[] choices, AudioTarget? current)
    {
        if (choices.Length == 0)
        {
            MessageBox.Show(owner, "请先在手机上播放音乐，再点「选择通道」。\n\n" +
                "如果 Windows 始终没有提供独立通道，请使用手机音量键或打开混音器。", "未发现手机音频通道");
            return null;
        }
        using var dialog = new Form
        {
            Text = "选择手机音频通道", Font = SystemFonts.MessageBoxFont,
            BackColor = Theme.Surface, ForeColor = Theme.Ink,
            AutoScaleDimensions = new SizeF(96,96), AutoScaleMode = AutoScaleMode.Dpi,
            ClientSize = new Size(466, 206), FormBorderStyle = FormBorderStyle.FixedDialog,
            ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false
        };
        var list = new ComboBox
        {
            Bounds = new Rectangle(20, 82, 426, 32), DropDownStyle = ComboBoxStyle.DropDownList,
            DropDownWidth = 600, AccessibleName = "手机音频通道", FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Raised, ForeColor = Theme.Ink
        };
        foreach (var option in choices) list.Items.Add(Describe(option));
        list.SelectedIndex = Array.FindIndex(choices, t => t == current);
        var yes = new Button { Bounds = new Rectangle(244, 148, 96, 34), Text = "使用通道",
            DialogResult = DialogResult.OK, Enabled = list.SelectedIndex >= 0 };
        list.SelectedIndexChanged += (_, _) => yes.Enabled = list.SelectedIndex >= 0;
        var no = new Button { Bounds = new Rectangle(350, 148, 96, 34), Text = "取消", DialogResult = DialogResult.Cancel };
        yes.FlatStyle = no.FlatStyle = FlatStyle.Flat;
        yes.FlatAppearance.BorderSize = no.FlatAppearance.BorderSize = 0;
        yes.ForeColor = Theme.Surface;
        yes.BackColor = Theme.Accent;
        no.BackColor = Theme.Raised;
        dialog.Controls.AddRange([new Label
        {
            Bounds = new Rectangle(20, 18, 426, 60),
            Text = "请选择带有手机名称或 A2DP SNK 的通道。若只有“麦克风”，先在系统混音器中暂停和播放手机音乐，确认对应项。选错会影响其他声音。"
        }, list, yes, no]);
        dialog.AcceptButton = yes;
        dialog.CancelButton = no;
        return dialog.ShowDialog(owner) == DialogResult.OK && list.SelectedIndex >= 0
            ? choices[list.SelectedIndex] : null;
    }
}
