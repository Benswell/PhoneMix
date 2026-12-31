namespace PhoneMix;

internal sealed record AssistantCommand(string type, int rev, int index = -1, int value = -1);

// One revision identifies both the device order and the action the user saw.
// A late click must never connect to another phone or invert a pending operation.
internal readonly record struct AssistantContext(int Revision, int Count, int Selected,
    bool Scanning, bool Busy, bool Live, bool Ready, bool Choosing, bool CanAdjust)
{
    internal bool Allows(AssistantCommand command)
    {
        if (command.type is "close" or "classic" or "minimize" or "drag" or "pair" or "sound" or "mixer") return true;
        if (command.rev != Revision || Choosing) return false;
        return command.type switch
        {
            "refresh" => !Busy && !Scanning,
            "select" => !Busy && !Scanning && command.index >= 0 && command.index < Count,
            "connect" => !Busy && !Scanning && Selected >= 0 && Selected < Count && command.index == Selected,
            "cancel" => Busy && !Live,
            "disconnect" => Busy && Live,
            "channel" => Live && Ready,
            "reconnect" => Live && Ready && !Scanning,
            "mute" => Live && Ready && CanAdjust,
            "level" => Live && Ready && CanAdjust && command.value is >= 0 and <= 100,
            "auto" or "battery" or "shortcut" => command.value is 0 or 1,
            _ => false
        };
    }
}
