namespace Otium.Engine;

/// <summary>
/// The keys for player 1, on ares's virtual gamepad (VirtualPad1). ares maps each console's buttons from that pad; the
/// NES's A is the pad's South and its B the pad's West (desktop-ui/emulator/famicom.cpp).
/// </summary>
public sealed record AresKeyboardLayout(IReadOnlyDictionary<string, string> Pad, string QuitKey)
{
    /// <summary>
    /// Arrows for the pad; X and Z for the two main buttons (the NES's A and B); S and A for the other two; Q and W for
    /// the shoulders; Return for Start and Right Shift for Select; Escape leaves the game.
    /// Roda's choice for now, not Erlend's: say so if another is wanted.
    /// </summary>
    public static AresKeyboardLayout Default { get; } = new(
        new Dictionary<string, string>
        {
            ["Pad Up"] = "Up", ["Pad Down"] = "Down", ["Pad Left"] = "Left", ["Pad Right"] = "Right",
            ["A (South)"] = "X", ["X (West)"] = "Z", ["B (East)"] = "S", ["Y (North)"] = "A",
            ["L-Bumper"] = "Q", ["R-Bumper"] = "W",
            ["Start"] = "Return", ["Select"] = "RightShift",
        },
        "Escape");

    /// <summary>ares's settings path for one of the pad's inputs: "Pad Up" is "VirtualPad1/Pad.Up".</summary>
    public static string PadSetting(string input) =>
        "VirtualPad1/" + input.Replace(" ", ".").Replace("(", ".").Replace(")", "");
}

/// <summary>What Roda sets in ares's settings file before each start. Everything else stays as ares or the person left it.</summary>
public sealed record AresSetup
{
    /// <summary>The keys. Null leaves the bindings in the file as they are.</summary>
    public AresKeyboardLayout? Keys { get; init; } = AresKeyboardLayout.Default;

    /// <summary>Where saves go (2770A: the Roda folder). Null leaves ares's own place.</summary>
    public string? SavesFolder { get; init; }

    /// <summary>System files the person pointed at, found by checksum.</summary>
    public IReadOnlyList<FoundSystemFile> SystemFiles { get; init; } = [];

    /// <summary>
    /// False when the PC has no sound device. ares holds a game to the console's speed by waiting on the sound; with
    /// nothing to wait on, the NES test ran close to four times too fast (the trial of 12 Dec 2026). Without sound,
    /// Roda turns the sound off and has ares wait on the screen instead (Video/Blocking).
    /// </summary>
    public bool HasSound { get; init; } = true;

    /// <summary>Puts this setup into the file.</summary>
    public void ApplyTo(AresSettingsFile file)
    {
        if (Keys is not null)
        {
            foreach (var (input, key) in Keys.Pad)
                file.Set(AresKeyboardLayout.PadSetting(input), AresKeys.Binding(key) + ";;");
            file.Set("Hotkey/QuitEmulator", AresKeys.Binding(Keys.QuitKey) + ";;");
        }
        if (SavesFolder is not null) file.Set("Paths/Saves", AresPath(SavesFolder, folder: true));
        foreach (var found in SystemFiles)
            file.Set(found.Console.SystemFileSetting(found.File), AresPath(found.Path, folder: false));
        if (!HasSound)
        {
            file.Set("Audio/Driver", "None");
            file.Set("Video/Blocking", "true");
        }
        // The person never sees ares's file dialog; a game that cannot start is said so by Roda.
        file.Set("General/NoFilePrompt", "true");
    }

    /// <summary>A path as ares writes one: forward slashes, and a folder ends with one.</summary>
    internal static string AresPath(string path, bool folder)
    {
        string full = Path.GetFullPath(path).Replace('\\', '/');
        return folder && !full.EndsWith('/') ? full + "/" : full;
    }
}
