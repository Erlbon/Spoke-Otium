namespace Otium.Engine;

/// <summary>
/// The emulators for the newer consoles (Roda's 2803A), with the command line each one defines for starting a game at
/// once in full screen. Read on 16 Dec 2026 from each project's own source (at the release tag where one is named); none
/// was tried by running it yet.
/// </summary>
static class EmulatorList
{
    static IReadOnlyList<string> Line(params string[] parts) => parts;

    /// <summary>The program a PlayStation 3 game folder boots: PS3_GAME\USRDIR\EBOOT.BIN. A disc image is given as is.</summary>
    static string Ps3Boot(string game) =>
        Directory.Exists(game) ? Path.Combine(game, "PS3_GAME", "USRDIR", "EBOOT.BIN") : game;

    public static IReadOnlyList<Emulator> All { get; } =
    [
        // Source/Core/UICommon/CommandLineParse.cpp (master): -b/--batch runs without the user interface and needs
        // --exec; -C sets a setting, Dolphin.Display.Fullscreen being MAIN_FULLSCREEN (Core/Config/MainSettings.cpp,
        // "Dolphin" the name of its Main system in Common/Config/Config.cpp)
        new("dolphin", "Dolphin", ["Dolphin.exe"],
            game => Line("-b", "-e", game, "-C", "Dolphin.Display.Fullscreen=True"),
            ["Dolphin", "Dolphin-x64", "Dolphin Emulator"], "Dolphin"),
        // pcsx2-qt/QtHost.cpp @v2.8.2: -batch exits after shutting down, -fullscreen, "--" ends the options
        new("pcsx2", "PCSX2", ["pcsx2-qt.exe"],
            game => Line("-batch", "-fullscreen", "--", game),
            ["PCSX2"], "PCSX2"),
        // Core/CmdLine.cpp @v2.0: --fullscreen, --pause-menu-exit (exit when the game ends), the file last
        new("ppsspp", "PPSSPP", ["PPSSPPWindows64.exe"],
            game => Line("--fullscreen", "--pause-menu-exit", game),
            ["PPSSPP"], "PPSSPP"),
        // rpcs3/rpcs3.cpp @v0.0.44: --no-gui, and --fullscreen, which is only allowed with it
        new("rpcs3", "RPCS3", ["rpcs3.exe"],
            game => Line("--no-gui", "--fullscreen", Ps3Boot(game)),
            ["RPCS3", "rpcs3"], null),
        // src/config/LaunchSettings.cpp @v2.6: -g the game, -f full screen
        new("cemu", "Cemu", ["Cemu.exe"],
            game => Line("-g", game, "-f"),
            ["Cemu"], null),
        // src/frontend/qt_sdl/CLI.cpp @1.1: -f full screen, the game as the first word
        new("melonds", "melonDS", ["melonDS.exe"],
            game => Line("-f", game),
            ["melonDS"], "melonDS"),
        // src/citra_qt/citra_qt.cpp @2127.1.1: -f full screen, the game last; its installer names itself "Azahar"
        new("azahar", "Azahar", ["azahar.exe"],
            game => Line("-f", game),
            ["Azahar"], "Azahar"),
        // core/cfg/cl.cpp @v2.7: -config section:key=value for this run only; window:fullscreen (sdl.cpp)
        new("flycast", "Flycast", ["flycast.exe"],
            game => Line("-config", "window:fullscreen=yes", game),
            ["Flycast", "flycast"], null),
        // ui/xemu.c and system/vl.c @v0.8.141: -dvd_path, and QEMU's -full-screen
        new("xemu", "xemu", ["xemu.exe"],
            game => Line("-full-screen", "-dvd_path", game),
            ["xemu"], null),
        // xenia_main.cc and emulator_window.cc (master and canary): --fullscreen, the .xex or .iso last
        new("xenia", "Xenia", ["xenia_canary.exe", "xenia.exe"],
            game => Line("--fullscreen=true", game),
            ["Xenia", "xenia_canary", "xenia"], null),
        // src/main.cpp @v.0.21.0: -g the game (its eboot.bin), -f true for full screen
        new("shadps4", "shadPS4", ["shadPS4.exe"],
            game => Line("-g", Path.Combine(game, "eboot.bin"), "-f", "true"),
            ["shadPS4"], null),
    ];
}
