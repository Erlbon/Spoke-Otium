namespace Otium.Engine;

/// <summary>
/// A pad's bindings for ares's virtual gamepad, from SDL's mapping for that pad (E4: "the gamepad working without
/// setup", 3330A). ares reads a pad through SDL's raw joystick numbers (ares v148, ruby/input/joypad/sdl.cpp), and
/// SDL's mapping says which raw button, hat or axis is the pad's South, Start or left stick
/// ("a:b0,start:b6,dpup:h0.1,leftx:a0,lefttrigger:a2,..."). A binding is "GUID/slot/group/input", with "/Lo" or "/Hi"
/// for one side of an axis or hat (ares v148, desktop-ui/input/input.cpp; groups from nall/hid.hpp).
/// </summary>
public static class AresPadBindings
{
    const int AxisGroup = 0, HatGroup = 1, ButtonGroup = 3;

    static readonly Dictionary<string, string> Buttons = new()
    {
        ["dpup"] = "Pad Up", ["dpdown"] = "Pad Down", ["dpleft"] = "Pad Left", ["dpright"] = "Pad Right",
        ["back"] = "Select", ["start"] = "Start",
        ["a"] = "A (South)", ["b"] = "B (East)", ["x"] = "X (West)", ["y"] = "Y (North)",
        ["leftshoulder"] = "L-Bumper", ["rightshoulder"] = "R-Bumper",
        ["lefttrigger"] = "L-Trigger", ["righttrigger"] = "R-Trigger",
        ["leftstick"] = "L-Stick (Click)", ["rightstick"] = "R-Stick (Click)",
    };

    static readonly Dictionary<string, (string Low, string High)> Sticks = new()
    {
        ["leftx"] = ("L-Left", "L-Right"), ["lefty"] = ("L-Up", "L-Down"),
        ["rightx"] = ("R-Left", "R-Right"), ["righty"] = ("R-Up", "R-Down"),
    };

    /// <summary>The virtual gamepad's input names ("A (South)") and each one's binding for this pad; empty when the
    /// pad has no mapping or no GUID.</summary>
    public static IReadOnlyDictionary<string, string> For(ConnectedPad pad)
    {
        var result = new Dictionary<string, string>();
        if (pad.Mapping is null || pad.Guid.Length == 0) return result;
        string device = pad.AresDevice;
        foreach (string element in pad.Mapping.Split(',').Skip(2))
        {
            int colon = element.IndexOf(':');
            if (colon <= 0) continue;
            string target = element[..colon], source = element[(colon + 1)..];
            char half = target[0] is '+' or '-' ? target[0] : ' ';
            if (half != ' ') target = target[1..];

            if (Buttons.TryGetValue(target, out string? input))
            {
                if (Source(device, source, trigger: target.EndsWith("trigger")) is { } b) result[input] = b;
            }
            else if (Sticks.TryGetValue(target, out var sides))
            {
                bool inverted = source.EndsWith('~');
                string raw = source.TrimEnd('~');
                if (half == ' ' && raw.StartsWith('a') && int.TryParse(raw[1..], out int axis))
                {
                    string lo = $"{device}/{AxisGroup}/{axis}/Lo", hi = $"{device}/{AxisGroup}/{axis}/Hi";
                    result[sides.Low] = inverted ? hi : lo;
                    result[sides.High] = inverted ? lo : hi;
                }
                else if (half != ' ' && Source(device, source, trigger: false) is { } b)
                    result[half == '-' ? sides.Low : sides.High] = b;
            }
        }
        if (result.Count > 0) result["Rumble"] = $"{device}/{ButtonGroup}/0";
        return result;
    }

    /// <summary>One mapping source as an ares binding: "b3" a button, "h0.4" one side of a hat, "+a1" or "-a1" one side
    /// of an axis, "a2" a trigger's axis (pressed toward its high end), "~" turning an axis the other way.</summary>
    static string? Source(string device, string source, bool trigger)
    {
        bool inverted = source.EndsWith('~');
        string s = source.TrimEnd('~');
        if (s.StartsWith('b') && int.TryParse(s[1..], out int button)) return $"{device}/{ButtonGroup}/{button}";
        if (s.StartsWith('h'))
        {
            string[] parts = s[1..].Split('.');
            if (parts.Length != 2 || !int.TryParse(parts[0], out int hat) || !int.TryParse(parts[1], out int mask)) return null;
            return mask switch
            {
                1 => $"{device}/{HatGroup}/{hat * 2 + 1}/Lo",
                4 => $"{device}/{HatGroup}/{hat * 2 + 1}/Hi",
                8 => $"{device}/{HatGroup}/{hat * 2}/Lo",
                2 => $"{device}/{HatGroup}/{hat * 2}/Hi",
                _ => null,
            };
        }
        char sign = s.Length > 0 && s[0] is '+' or '-' ? s[0] : (trigger ? '+' : ' ');
        string a = s.TrimStart('+', '-');
        if (sign == ' ' || !a.StartsWith('a') || !int.TryParse(a[1..], out int axis)) return null;
        bool high = (sign == '+') != inverted;
        return $"{device}/{AxisGroup}/{axis}/{(high ? "Hi" : "Lo")}";
    }
}
