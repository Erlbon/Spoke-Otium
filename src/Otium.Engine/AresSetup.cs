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

    /// <summary>Every input of ares's virtual gamepad, in its order (ares v148, desktop-ui/input/input.cpp).</summary>
    public static IReadOnlyList<string> PadInputs { get; } =
    [
        "Pad Up", "Pad Down", "Pad Left", "Pad Right", "Select", "Start",
        "A (South)", "B (East)", "X (West)", "Y (North)", "L-Bumper", "R-Bumper", "L-Trigger", "R-Trigger",
        "L-Stick (Click)", "R-Stick (Click)", "L-Up", "L-Down", "L-Left", "L-Right", "R-Up", "R-Down", "R-Left", "R-Right",
        "Rumble",
    ];

    /// <summary>ares's settings path for one of a player's pad inputs: "Pad Up" of player 1 is "VirtualPad1/Pad.Up".</summary>
    public static string PadSetting(string input, int player = 1) =>
        $"VirtualPad{player}/" + input.Replace(" ", ".").Replace("(", ".").Replace(")", "");
}

/// <summary>What Roda sets in ares's settings file before each start. Everything else stays as ares or the person left it.</summary>
public sealed record AresSetup
{
    /// <summary>The keys. Null leaves the bindings in the file as they are.</summary>
    public AresKeyboardLayout? Keys { get; init; } = AresKeyboardLayout.Default;

    /// <summary>
    /// The pads on the PC (3330A). The first is player 1, beside the keys; the next ones players 2 to 5 (ares has five
    /// virtual gamepads). Ignored when <see cref="Keys"/> is null, so bindings the person made stay.
    /// </summary>
    public IReadOnlyList<ConnectedPad> Pads { get; init; } = [];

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
            var bound = Pads.Select(AresPadBindings.For).Where(b => b.Count > 0).Take(5).ToList();
            var player1 = bound.Count > 0 ? bound[0] : new Dictionary<string, string>();
            foreach (string input in AresKeyboardLayout.PadInputs)
            {
                string key = Keys.Pad.TryGetValue(input, out string? k) ? AresKeys.Binding(k) : "";
                file.Set(AresKeyboardLayout.PadSetting(input, 1), $"{key};{player1.GetValueOrDefault(input, "")};");
            }
            for (int player = 2; player <= 5; player++)
            {
                var pad = player <= bound.Count ? bound[player - 1] : new Dictionary<string, string>();
                foreach (string input in AresKeyboardLayout.PadInputs)
                    file.Set(AresKeyboardLayout.PadSetting(input, player), $";{pad.GetValueOrDefault(input, "")};");
            }
            // The pad leaves through Roda, not here (3332A): an ares hotkey cannot ask for Select and Start held together.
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
        else
        {
            // Only what Roda wrote for a PC without sound is taken back, so ares uses its own defaults again.
            if (file.Get("Audio/Driver") == "None") file.Remove("Audio/Driver");
            if (file.Get("Video/Blocking") == "true") file.Remove("Video/Blocking");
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
