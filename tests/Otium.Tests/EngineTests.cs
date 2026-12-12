using Otium.Engine;

namespace Otium.Tests;

public class KeyTests
{
    [Fact]
    public void Ares_has_one_hundred_and_two_keys() => Assert.Equal(102, AresKeys.All.Count);

    // The bindings seen to work in the trial of 12 Dec 2026 (Roda's roadmap, section 3ao).
    [Theory]
    [InlineData("Escape", 0)]
    [InlineData("E", 39)]
    [InlineData("X", 58)]
    [InlineData("Z", 60)]
    [InlineData("Up", 86)]
    [InlineData("Down", 87)]
    [InlineData("Left", 88)]
    [InlineData("Right", 89)]
    [InlineData("Return", 91)]
    [InlineData("Menu", 101)]
    public void A_key_is_its_place_in_ares_list(string key, int index) => Assert.Equal(index, AresKeys.IndexOf(key));

    [Fact]
    public void A_binding_names_the_keyboard_its_group_and_the_key() => Assert.Equal("0x1/0/86", AresKeys.Binding("Up"));

    [Fact]
    public void A_key_ares_lacks_is_refused() => Assert.Throws<ArgumentException>(() => AresKeys.IndexOf("Pause"));
}

public class SettingsFileTests
{
    const string FromAres = """
        Video
          Driver: OpenGL 3.2
          Blocking: false
        Paths
          Home
          Saves
        VirtualPad1
          Pad.Up: ;;
          A..South: ;;

        """;

    [Fact]
    public void Reads_values_and_empty_nodes()
    {
        var file = AresSettingsFile.Parse(FromAres);
        Assert.Equal("OpenGL 3.2", file.Get("Video/Driver"));
        Assert.Equal("", file.Get("Paths/Home"));
        Assert.Equal(";;", file.Get("VirtualPad1/Pad.Up"));
        Assert.Null(file.Get("Audio/Driver"));
    }

    [Fact]
    public void Writes_what_it_read_unchanged() =>
        Assert.Equal(FromAres.Replace("\r\n", "\n"), AresSettingsFile.Parse(FromAres).ToString());

    [Fact]
    public void Setting_a_value_changes_only_that_line()
    {
        var file = AresSettingsFile.Parse(FromAres);
        file.Set("Video/Driver", "Direct3D 9.0");
        string text = file.ToString();
        Assert.Contains("  Driver: Direct3D 9.0\n", text);
        Assert.Contains("  Blocking: false\n", text);
        Assert.DoesNotContain("OpenGL", text);
    }

    [Fact]
    public void Setting_a_new_path_makes_its_nodes_with_two_spaces_a_level()
    {
        var file = new AresSettingsFile();
        file.Set("GameBoyAdvance/Firmware/BIOS.World", "C:/Games/gba_bios.bin");
        Assert.Equal("GameBoyAdvance\n  Firmware\n    BIOS.World: C:/Games/gba_bios.bin\n", file.ToString());
    }

    [Fact]
    public void A_value_with_a_colon_keeps_it()
    {
        var file = AresSettingsFile.Parse("Paths\n  Saves: C:/Saves/\n");
        Assert.Equal("C:/Saves/", file.Get("Paths/Saves"));
    }

    [Fact]
    public void A_wrong_path_is_refused() =>
        Assert.Throws<ArgumentException>(() => new AresSettingsFile().Set("Video//Driver", "x"));

    [Fact]
    public void Saving_makes_the_folder_ares_needs()
    {
        string folder = Path.Combine(Path.GetTempPath(), "otium-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(folder, "ares", "settings.bml");
            var file = new AresSettingsFile();
            file.Set("Video/Driver", "Direct3D 9.0");
            file.Save(path);
            Assert.Equal("Direct3D 9.0", AresSettingsFile.Load(path).Get("Video/Driver"));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}

public class SetupTests
{
    [Fact]
    public void The_default_keys_are_written_as_ares_writes_them()
    {
        var file = new AresSettingsFile();
        new AresSetup().ApplyTo(file);
        Assert.Equal("0x1/0/86;;", file.Get("VirtualPad1/Pad.Up"));
        Assert.Equal("0x1/0/89;;", file.Get("VirtualPad1/Pad.Right"));
        Assert.Equal("0x1/0/58;;", file.Get("VirtualPad1/A..South"));
        Assert.Equal("0x1/0/60;;", file.Get("VirtualPad1/X..West"));
        Assert.Equal("0x1/0/91;;", file.Get("VirtualPad1/Start"));
        Assert.Equal("0x1/0/0;;", file.Get("Hotkey/QuitEmulator"));
        Assert.Equal("true", file.Get("General/NoFilePrompt"));
    }

    [Fact]
    public void Pad_inputs_are_named_as_in_ares_settings()
    {
        Assert.Equal("VirtualPad1/A..South", AresKeyboardLayout.PadSetting("A (South)"));
        Assert.Equal("VirtualPad1/L-Stick..Click", AresKeyboardLayout.PadSetting("L-Stick (Click)"));
        Assert.Equal("VirtualPad1/Pad.Up", AresKeyboardLayout.PadSetting("Pad Up"));
    }

    [Fact]
    public void Without_sound_ares_waits_on_the_screen()
    {
        var file = new AresSettingsFile();
        new AresSetup { HasSound = false }.ApplyTo(file);
        Assert.Equal("None", file.Get("Audio/Driver"));
        Assert.Equal("true", file.Get("Video/Blocking"));
    }

    [Fact]
    public void With_sound_the_sound_settings_are_left_alone()
    {
        var file = new AresSettingsFile();
        new AresSetup().ApplyTo(file);
        Assert.Null(file.Get("Audio/Driver"));
        Assert.Null(file.Get("Video/Blocking"));
    }

    [Fact]
    public void No_keys_leaves_the_bindings_alone()
    {
        var file = AresSettingsFile.Parse("VirtualPad1\n  Pad.Up: 0x1/0/57;;\n");
        new AresSetup { Keys = null }.ApplyTo(file);
        Assert.Equal("0x1/0/57;;", file.Get("VirtualPad1/Pad.Up"));
    }

    [Fact]
    public void A_saves_folder_ends_with_a_forward_slash()
    {
        var file = new AresSettingsFile();
        new AresSetup { SavesFolder = @"C:\Games\Saves" }.ApplyTo(file);
        Assert.Equal("C:/Games/Saves/", file.Get("Paths/Saves"));
    }

    [Fact]
    public void A_system_file_goes_where_ares_looks_for_it()
    {
        var file = new AresSettingsFile();
        var bios = AresConsoles.GameBoyAdvance.SystemFiles[0];
        new AresSetup { SystemFiles = [new FoundSystemFile(AresConsoles.GameBoyAdvance, bios, @"C:\Bios\gba.bin")] }.ApplyTo(file);
        Assert.Equal("C:/Bios/gba.bin", file.Get("GameBoyAdvance/Firmware/BIOS.World"));
    }
}

public class ConsoleTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "otium-test-" + Guid.NewGuid().ToString("N"));

    public ConsoleTests() => Directory.CreateDirectory(folder);
    public void Dispose() => Directory.Delete(folder, true);

    string Game(string name, int size = 0x200, Action<byte[]>? fill = null)
    {
        var bytes = new byte[size];
        fill?.Invoke(bytes);
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Theory]
    [InlineData("game.nes", "Famicom")]
    [InlineData("GAME.SFC", "Super Famicom")]
    [InlineData("game.gba", "Game Boy Advance")]
    [InlineData("game.gbc", "Game Boy Color")]
    [InlineData("game.z64", "Nintendo 64")]
    [InlineData("game.sms", "Master System")]
    [InlineData("game.pce", "PC Engine")]
    public void A_file_type_names_its_console(string file, string console) =>
        Assert.Equal(console, AresConsoles.ForFile(Game(file))?.Name);

    [Fact]
    public void A_gb_file_is_Game_Boy_unless_it_says_Color() =>
        Assert.Equal("Game Boy", AresConsoles.ForFile(Game("mono.gb"))?.Name);

    [Fact]
    public void A_gb_file_that_says_Color_is_Game_Boy_Color() =>
        Assert.Equal("Game Boy Color", AresConsoles.ForFile(Game("color.gb", fill: b => b[0x143] = 0x80))?.Name);

    [Fact]
    public void A_bin_with_SEGA_at_0x100_is_Mega_Drive() =>
        Assert.Equal("Mega Drive", AresConsoles.ForFile(Game("game.bin", fill: b => "SEGA"u8.CopyTo(b.AsSpan(0x100))))?.Name);

    [Fact]
    public void Any_other_bin_is_not_known() => Assert.Null(AresConsoles.ForFile(Game("other.bin")));

    [Theory]
    [InlineData("disc.cue")]
    [InlineData("disc.chd")]
    [InlineData("readme.txt")]
    public void A_CD_or_another_file_is_not_known(string file) => Assert.Null(AresConsoles.ForFile(Game(file)));

    [Fact]
    public void Consoles_are_found_by_ares_name() =>
        Assert.Same(AresConsoles.PlayStation, AresConsoles.Named("playstation"));

    [Fact]
    public void Settings_names_lose_their_spaces() =>
        Assert.Equal("GameBoyAdvance/Firmware/BIOS.World",
            AresConsoles.GameBoyAdvance.SystemFileSetting(AresConsoles.GameBoyAdvance.SystemFiles[0]));

    [Fact]
    public void A_file_that_is_no_system_file_is_not_identified() =>
        Assert.Null(AresConsoles.IdentifySystemFile(Game("some.bin")));

    [Fact]
    public void Every_console_name_and_file_type_is_used_once()
    {
        Assert.Equal(AresConsoles.All.Count, AresConsoles.All.Select(c => c.Name).Distinct().Count());
        var types = AresConsoles.All.SelectMany(c => c.Extensions).ToList();
        Assert.Equal(types.Count, types.Distinct().Count());
    }
}

public class OutputTests
{
    [Fact]
    public void A_missing_system_file_is_read_from_ares_words()
    {
        var problems = AresOutput.Read([
            "error: firmware is missing or invalid.",
            "Game Boy Advance - BIOS (World) is required to play this game.",
        ]);
        var missing = Assert.IsType<SystemFileMissing>(Assert.Single(problems));
        Assert.Equal(("Game Boy Advance", "BIOS", "World"), (missing.Console, missing.Type, missing.Region));
    }

    [Fact]
    public void An_unclear_console_is_read() =>
        Assert.Equal("gb240p.gb",
            Assert.IsType<ConsoleAmbiguous>(Assert.Single(AresOutput.Read(["error: Multiple possible game types detected for: gb240p.gb"]))).Game);

    [Fact]
    public void Driver_warnings_are_not_problems()
    {
        string[] lines = ["OpenGL Version: 1.1.0, GLSL:", "error: Failed to initialize OpenGL 3.2 video driver.",
            "error: Failed to initialize WASAPI audio driver.", "Loaded 240pee", "Unloaded 240pee"];
        Assert.Empty(AresOutput.Read(lines));
        Assert.True(AresOutput.VideoFailed(lines));
    }

    [Fact]
    public void A_sound_warning_alone_is_no_video_failure() =>
        Assert.False(AresOutput.VideoFailed(["error: Failed to initialize WASAPI audio driver."]));

    [Fact]
    public void A_missing_path_is_read() =>
        Assert.IsType<GameMissing>(Assert.Single(AresOutput.Read(["error: path does not exist: C:/Games/x.nes"])));

    [Fact]
    public void Other_errors_are_kept_as_ares_said_them() =>
        Assert.Equal("something new", Assert.IsType<AresSaid>(Assert.Single(AresOutput.Read(["error: something new"]))).Message);
}

public class LauncherTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "otium-test-" + Guid.NewGuid().ToString("N"));

    public LauncherTests() => Directory.CreateDirectory(folder);
    public void Dispose() => Directory.Delete(folder, true);

    string File(string name)
    {
        string path = Path.Combine(folder, name);
        System.IO.File.WriteAllBytes(path, new byte[0x200]);
        return path;
    }

    [Fact]
    public void The_command_line_is_kiosk_full_screen_with_the_console_named()
    {
        var args = AresLauncher.Arguments(AresConsoles.Famicom, Path.Combine(folder, "s.bml"), Path.Combine(folder, "g.nes"));
        Assert.Equal(["--kiosk", "--fullscreen", "--system", "Famicom", "--settings-file"], args.Take(5));
        Assert.Equal(Path.Combine(folder, "g.nes"), args[^1]);
    }

    [Fact]
    public void Missing_files_are_said_before_ares_starts()
    {
        var problems = AresLauncher.Check(new AresStart(Path.Combine(folder, "ares.exe"), Path.Combine(folder, "g.nes"), "s.bml"), out _, out _);
        Assert.Contains(problems, p => p is AresMissing);
        Assert.Contains(problems, p => p is GameMissing);
    }

    [Fact]
    public void A_game_whose_console_is_not_known_is_said()
    {
        var problems = AresLauncher.Check(new AresStart(File("ares.exe"), File("disc.cue"), "s.bml"), out _, out _);
        Assert.IsType<ConsoleUnknown>(Assert.Single(problems));
    }

    [Fact]
    public void A_needed_system_file_is_asked_for_before_the_start()
    {
        var problems = AresLauncher.Check(new AresStart(File("ares.exe"), File("g.gba"), "s.bml"), out var console, out _);
        Assert.Same(AresConsoles.GameBoyAdvance, console);
        var missing = Assert.IsType<SystemFileMissing>(Assert.Single(problems));
        Assert.Equal("World", missing.Region);
    }

    [Fact]
    public void A_console_with_regions_asks_for_its_file_without_naming_one()
    {
        var start = new AresStart(File("ares.exe"), File("disc.cue"), "s.bml") { Console = AresConsoles.PlayStation };
        var missing = Assert.IsType<SystemFileMissing>(Assert.Single(AresLauncher.Check(start, out _, out _)));
        Assert.Null(missing.Region);
    }

    [Fact]
    public void A_game_that_needs_nothing_more_passes() =>
        Assert.Empty(AresLauncher.Check(new AresStart(File("ares.exe"), File("g.nes"), "s.bml"), out _, out _));
}
