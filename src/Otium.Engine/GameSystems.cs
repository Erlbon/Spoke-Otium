namespace Otium.Engine;

/// <summary>
/// A console as the Games room shows it: one shelf each (Roda's 2805B). Either ares starts its games (<see cref="Ares"/>),
/// or an emulator the person has on the PC does (<see cref="Emulator"/>, Roda's 2803A).
/// </summary>
/// <param name="Id">Short and stable: the key in the library file.</param>
/// <param name="Name">The shelf's name.</param>
/// <param name="Libretro">The system's name in libretro's lists of games and covers, or null where they have none.</param>
/// <param name="Extensions">File types that belong to this console alone, without the dot. Disc images (".iso", ".cue",
/// ".bin", ".chd") are told apart by <see cref="DiscProbe"/>.</param>
public sealed record GameSystem(string Id, string Name, string? Libretro, IReadOnlyList<string> Extensions)
{
    /// <summary>The ares console, when ares starts these games.</summary>
    public AresConsole? Ares { get; init; }

    /// <summary>The emulator's id in <see cref="Emulators"/>, when another program starts these games.</summary>
    public string? Emulator { get; init; }
}

/// <summary>Every console the Games room knows, in the order of its shelves.</summary>
public static class GameSystems
{
    static GameSystem WithAres(string id, string name, string? libretro, AresConsole ares) =>
        new(id, name, libretro, ares.Extensions) { Ares = ares };

    static GameSystem WithEmulator(string id, string name, string? libretro, string emulator, params string[] extensions) =>
        new(id, name, libretro, extensions) { Emulator = emulator };

    public static readonly GameSystem Nes = WithAres("nes", "NES", "Nintendo - Nintendo Entertainment System", AresConsoles.Famicom);
    public static readonly GameSystem Snes = WithAres("snes", "Super Nintendo", "Nintendo - Super Nintendo Entertainment System", AresConsoles.SuperFamicom);
    public static readonly GameSystem N64 = WithAres("n64", "Nintendo 64", "Nintendo - Nintendo 64", AresConsoles.Nintendo64);
    public static readonly GameSystem GameBoy = WithAres("gb", "Game Boy", "Nintendo - Game Boy", AresConsoles.GameBoy);
    public static readonly GameSystem GameBoyColor = WithAres("gbc", "Game Boy Color", "Nintendo - Game Boy Color", AresConsoles.GameBoyColor);
    public static readonly GameSystem GameBoyAdvance = WithAres("gba", "Game Boy Advance", "Nintendo - Game Boy Advance", AresConsoles.GameBoyAdvance);
    public static readonly GameSystem Sg1000 = WithAres("sg1000", "SG-1000", "Sega - SG-1000", AresConsoles.SG1000);
    public static readonly GameSystem MasterSystem = WithAres("sms", "Master System", "Sega - Master System - Mark III", AresConsoles.MasterSystem);
    public static readonly GameSystem GameGear = WithAres("gg", "Game Gear", "Sega - Game Gear", AresConsoles.GameGear);
    public static readonly GameSystem MegaDrive = WithAres("md", "Mega Drive", "Sega - Mega Drive - Genesis", AresConsoles.MegaDrive);
    public static readonly GameSystem Mega32X = WithAres("32x", "32X", "Sega - 32X", AresConsoles.Mega32X);
    public static readonly GameSystem MegaCD = WithAres("megacd", "Mega CD", "Sega - Mega-CD - Sega CD", AresConsoles.MegaCD);
    public static readonly GameSystem Saturn = WithAres("saturn", "Saturn", "Sega - Saturn", AresConsoles.Saturn);
    public static readonly GameSystem PlayStation = WithAres("ps1", "PlayStation", "Sony - PlayStation", AresConsoles.PlayStation);
    public static readonly GameSystem PCEngine = WithAres("pce", "PC Engine", "NEC - PC Engine - TurboGrafx 16", AresConsoles.PCEngine);
    public static readonly GameSystem NeoGeoPocket = WithAres("ngp", "Neo Geo Pocket", "SNK - Neo Geo Pocket", AresConsoles.NeoGeoPocket);
    public static readonly GameSystem NeoGeoPocketColor = WithAres("ngpc", "Neo Geo Pocket Color", "SNK - Neo Geo Pocket Color", AresConsoles.NeoGeoPocketColor);
    public static readonly GameSystem WonderSwan = WithAres("ws", "WonderSwan", "Bandai - WonderSwan", AresConsoles.WonderSwan);
    public static readonly GameSystem WonderSwanColor = WithAres("wsc", "WonderSwan Color", "Bandai - WonderSwan Color", AresConsoles.WonderSwanColor);
    public static readonly GameSystem Atari2600 = WithAres("a2600", "Atari 2600", "Atari - 2600", AresConsoles.Atari2600);
    public static readonly GameSystem ColecoVision = WithAres("coleco", "ColecoVision", "Coleco - ColecoVision", AresConsoles.ColecoVision);

    public static readonly GameSystem NintendoDS = WithEmulator("nds", "Nintendo DS", "Nintendo - Nintendo DS", "melonds", "nds", "dsi");
    public static readonly GameSystem Nintendo3DS = WithEmulator("3ds", "Nintendo 3DS", "Nintendo - Nintendo 3DS", "azahar", "3ds", "cci", "cxi", "cia", "3dsx");
    public static readonly GameSystem GameCube = WithEmulator("gc", "GameCube", "Nintendo - GameCube", "dolphin", "gcm", "tgc");
    public static readonly GameSystem Wii = WithEmulator("wii", "Wii", "Nintendo - Wii", "dolphin", "wbfs");
    public static readonly GameSystem WiiU = WithEmulator("wiiu", "Wii U", "Nintendo - Wii U", "cemu", "wud", "wux", "wua", "wuhb", "rpx");
    public static readonly GameSystem PlayStation2 = WithEmulator("ps2", "PlayStation 2", "Sony - PlayStation 2", "pcsx2");
    public static readonly GameSystem Psp = WithEmulator("psp", "PSP", "Sony - PlayStation Portable", "ppsspp", "pbp");
    public static readonly GameSystem PlayStation3 = WithEmulator("ps3", "PlayStation 3", "Sony - PlayStation 3", "rpcs3");
    public static readonly GameSystem PlayStation4 = WithEmulator("ps4", "PlayStation 4", "Sony - PlayStation 4", "shadps4");
    public static readonly GameSystem Dreamcast = WithEmulator("dc", "Dreamcast", "Sega - Dreamcast", "flycast", "gdi", "cdi");
    public static readonly GameSystem Xbox = WithEmulator("xbox", "Xbox", "Microsoft - Xbox", "xemu", "xiso");
    public static readonly GameSystem Xbox360 = WithEmulator("x360", "Xbox 360", "Microsoft - Xbox 360", "xenia", "xex");

    /// <summary>The games ScummVM starts (3340A): folders its own detection names, not files of a console. Never offered
    /// as the console of a file: only ScummVM's detection puts a game here.</summary>
    public static readonly GameSystem ScummVm = new("scummvm", "ScummVM", null, []);

    /// <summary>DOS games (3670A), started in DOSBox Staging: folders, or floppy images on their own, found by
    /// <see cref="DosBox.Find"/>, never offered as the console of a file.</summary>
    public static readonly GameSystem Dos = new("dos", "DOS", "DOS", []);

    /// <summary>Every console, in shelf order: ares's first, then the newer ones, then ScummVM's games, then DOS games.</summary>
    public static IReadOnlyList<GameSystem> All { get; } =
    [
        Nes, Snes, N64, GameBoy, GameBoyColor, GameBoyAdvance, Sg1000, MasterSystem, GameGear, MegaDrive, Mega32X, MegaCD,
        Saturn, PlayStation, PCEngine, NeoGeoPocket, NeoGeoPocketColor, WonderSwan, WonderSwanColor, Atari2600, ColecoVision,
        NintendoDS, Nintendo3DS, GameCube, Wii, WiiU, PlayStation2, Psp, PlayStation3, PlayStation4, Dreamcast, Xbox, Xbox360, ScummVm, Dos,
    ];

    /// <summary>A console by its id, or null.</summary>
    public static GameSystem? WithId(string? id) =>
        All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The console whose games ares starts as this ares console.</summary>
    public static GameSystem? ForAres(AresConsole console) => All.FirstOrDefault(s => s.Ares == console);

    /// <summary>
    /// A console from the names of the folders a game sits in ("PS2", "PlayStation 2", "Dreamcast"...), for files whose
    /// own bytes do not say, such as ".chd". The innermost folder that names one wins; null when none does.
    /// </summary>
    public static GameSystem? FromFolderNames(string path)
    {
        string? folder = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(folder))
        {
            string name = Normalise(Path.GetFileName(folder));
            foreach (var (words, system) in FolderWords)
                if (words.Contains(name)) return system;
            folder = Path.GetDirectoryName(folder);
        }
        return null;
    }

    static string Normalise(string name) =>
        new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    static readonly (string[] Words, GameSystem System)[] FolderWords =
    [
        (["ps1", "psx", "playstation", "playstation1", "sonyplaystation"], PlayStation),
        (["ps2", "playstation2", "sonyplaystation2"], PlayStation2),
        (["ps3", "playstation3"], PlayStation3),
        (["ps4", "playstation4"], PlayStation4),
        (["psp", "playstationportable"], Psp),
        (["saturn", "segasaturn"], Saturn),
        (["megacd", "segacd", "segamegacd"], MegaCD),
        (["dreamcast", "segadreamcast", "dc"], Dreamcast),
        (["gamecube", "gc", "ngc", "nintendogamecube"], GameCube),
        (["wii", "nintendowii"], Wii),
        (["wiiu", "nintendowiiu"], WiiU),
        (["xbox", "microsoftxbox"], Xbox),
        (["xbox360", "x360"], Xbox360),
        (["pcengine", "pce", "turbografx", "turbografx16", "tg16"], PCEngine),
        (["nes", "famicom"], Nes),
        (["snes", "superfamicom", "supernintendo"], Snes),
        (["megadrive", "genesis", "segagenesis"], MegaDrive),
        (["n64", "nintendo64"], N64),
    ];
}
