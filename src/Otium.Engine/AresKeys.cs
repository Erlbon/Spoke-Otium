namespace Otium.Engine;

/// <summary>
/// ares's keyboard keys. A binding in ares's settings file names a key by its place in ares's own key list
/// (ares v148, ruby/input/keyboard/rawinput.cpp, without the two lines commented out there: Pause and NumLock).
/// Counting them wrongly gives bindings that ares keeps but that point at other keys: that is what made the
/// first trial look as if keys never reached the game (Roda's roadmap, section 3ao).
/// </summary>
public static class AresKeys
{
    static readonly string[] Names =
    [
        "Escape", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
        "PrintScreen", "ScrollLock", "Tilde",
        "Num1", "Num2", "Num3", "Num4", "Num5", "Num6", "Num7", "Num8", "Num9", "Num0",
        "Dash", "Equal", "Backspace", "Insert", "Delete", "Home", "End", "PageUp", "PageDown",
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
        "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z",
        "LeftBracket", "RightBracket", "Backslash", "Semicolon", "Apostrophe", "Comma", "Period", "Slash",
        "Keypad1", "Keypad2", "Keypad3", "Keypad4", "Keypad5", "Keypad6", "Keypad7", "Keypad8", "Keypad9", "Keypad0",
        "Point", "Enter", "Add", "Subtract", "Multiply", "Divide", "CapsLock",
        "Up", "Down", "Left", "Right", "Tab", "Return", "Spacebar",
        "LeftShift", "RightShift", "LeftControl", "RightControl", "LeftAlt", "RightAlt", "LeftSuper", "RightSuper", "Menu",
    ];

    /// <summary>Every key, in ares's order.</summary>
    public static IReadOnlyList<string> All => Names;

    /// <summary>The key's place in ares's list.</summary>
    public static int IndexOf(string key)
    {
        int index = Array.IndexOf(Names, key);
        if (index < 0) throw new ArgumentException($"ares has no key called '{key}'.", nameof(key));
        return index;
    }

    /// <summary>
    /// The key as ares writes one binding: the keyboard (device 0x1), its button group (0), the key's place.
    /// </summary>
    public static string Binding(string key) => $"0x1/0/{IndexOf(key)}";
}
