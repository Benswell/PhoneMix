using System.Text.Json;

namespace PhoneMix;

// Include both revision-controlled actions and display-only fields (e.g. battery, level).
internal readonly record struct AssistantDisplay(AssistantContext Context, Phone? Selected,
    string Status, string Hint, string Channel, string Output, int? Volume, bool Muted,
    bool AutoEnabled, bool BatteryEnabled, bool ShortcutEnabled, string? Battery, string Shortcut);

internal sealed class AssistantSnapshot
{
    private sealed record Row(int index, string label);
    private Phone[] roster = [];
    private Row[] rows = [];
    private AssistantDisplay? previous;
    private string? cached;

    // ReadContext calls this before both checking commands and generating a snapshot.
    // DeviceWatcher publishes new arrays of immutable phones, including unchanged lists.
    internal bool UpdateDevices(Phone[] devices)
    {
        if (ReferenceEquals(roster, devices)) return false;
        if (roster.SequenceEqual(devices))
        {
            roster = devices;
            return false;
        }
        rows = devices.Select((p, index) => new Row(index, p.Label(devices))).ToArray();
        roster = devices;
        cached = null;
        selectedId = null;
        selectedIndex = -1;
        return true;
    }

    private string? selectedId;
    private int selectedIndex = -1;

    internal int IndexOf(Phone? phone)
    {
        if (phone?.Id == selectedId) return selectedIndex;
        selectedId = phone?.Id;
        return selectedIndex = phone == null ? -1 : Array.FindIndex(roster, p => p.HasId(phone.Id));
    }

    internal string Render(AssistantDisplay display)
    {
        if (cached != null && previous == display) return cached;

        var c = display.Context;
        int selected = IndexOf(display.Selected);
        // A live phone can briefly disappear from enumeration. Keep its own name,
        // without marking a new occupant of the old index as the active device.
        string current = selected >= 0 ? rows[selected].label : display.Selected?.Name ?? "";
        cached = JsonSerializer.Serialize(new
        {
            type = "state", rev = c.Revision, selected, devices = rows,
            scanning = c.Scanning, busy = c.Busy, live = c.Live, ready = c.Ready,
            choosing = c.Choosing, canAdjust = c.CanAdjust,
            current, status = display.Status.TrimStart('●', ' '),
            hint = display.Hint, channel = display.Channel, output = display.Output,
            volume = display.Volume, muted = display.Muted,
            autoEnabled = display.AutoEnabled, batteryEnabled = display.BatteryEnabled,
            shortcutEnabled = display.ShortcutEnabled, battery = display.Battery, shortcut = display.Shortcut
        });
        previous = display;
        return cached;
    }
}
