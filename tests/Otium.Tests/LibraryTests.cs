using System.Text;
using Otium.Engine;

namespace Otium.Tests;

public class LibraryTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "otium-test-" + Guid.NewGuid().ToString("N"));

    public LibraryTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    string Write(string name, byte[] bytes)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    static byte[] At(int size, params (int Offset, byte[] Bytes)[] marks)
    {
        var data = new byte[size];
        foreach (var (offset, bytes) in marks) bytes.CopyTo(data, offset);
        return data;
    }

    /// <summary>A small ISO 9660 image of 2048-byte sectors with a system name and a SYSTEM.CNF in its root.</summary>
    static byte[] Iso(string systemName, string? systemCnf)
    {
        var data = new byte[2048 * 24];
        int pvd = 16 * 2048;
        data[pvd] = 1;
        Encoding.ASCII.GetBytes("CD001").CopyTo(data, pvd + 1);
        Encoding.ASCII.GetBytes(systemName.PadRight(32)).CopyTo(data, pvd + 8);
        // the root directory record: at sector 20, one sector long
        BitConverter.GetBytes(20u).CopyTo(data, pvd + 156 + 2);
        BitConverter.GetBytes(2048u).CopyTo(data, pvd + 156 + 10);
        if (systemCnf is not null)
        {
            int record = 20 * 2048;
            byte[] name = Encoding.ASCII.GetBytes("SYSTEM.CNF;1");
            data[record] = (byte)(33 + name.Length + 1);
            BitConverter.GetBytes(21u).CopyTo(data, record + 2);
            BitConverter.GetBytes((uint)systemCnf.Length).CopyTo(data, record + 10);
            data[record + 32] = (byte)name.Length;
            name.CopyTo(data, record + 33);
            Encoding.ASCII.GetBytes(systemCnf).CopyTo(data, 21 * 2048);
        }
        return data;
    }

    [Fact]
    public void A_GameCube_and_a_Wii_disc_are_told_apart_by_their_magic_number()
    {
        Assert.Same(GameSystems.GameCube, DiscProbe.Probe(Write("a.iso", At(0x100, (0x1C, [0xC2, 0x33, 0x9F, 0x3D])))));
        Assert.Same(GameSystems.Wii, DiscProbe.Probe(Write("b.iso", At(0x100, (0x18, [0x5D, 0x1C, 0x9E, 0xA3])))));
    }

    [Fact]
    public void A_PlayStation_2_disc_boots_with_BOOT2_and_a_PlayStation_one_with_BOOT()
    {
        Assert.Same(GameSystems.PlayStation2, DiscProbe.Probe(Write("ps2.iso", Iso("PLAYSTATION", "BOOT2 = cdrom0:\\SLUS_200.62;1"))));
        Assert.Same(GameSystems.PlayStation, DiscProbe.Probe(Write("ps1.iso", Iso("PLAYSTATION", "BOOT = cdrom:\\SCUS_944.26;1"))));
        Assert.Same(GameSystems.Psp, DiscProbe.Probe(Write("psp.iso", Iso("PSP GAME", null))));
    }

    [Fact]
    public void A_Sega_CD_is_read_through_its_cue_sheet_in_raw_sectors()
    {
        var raw = new byte[2352 * 20];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(raw, 0);
        raw[15] = 1;
        Encoding.ASCII.GetBytes("SEGA SEGASATURN").CopyTo(raw, 16);
        Write("Game (Track 1).bin", raw);
        string cue = Write("Game.cue", Encoding.ASCII.GetBytes("FILE \"Game (Track 1).bin\" BINARY\n  TRACK 01 MODE1/2352\n    INDEX 01 00:00:00\n"));
        Assert.Same(GameSystems.Saturn, DiscProbe.Probe(cue));
    }

    [Fact]
    public void A_cue_sheets_tracks_are_part_of_its_game_not_games_of_their_own()
    {
        var raw = new byte[2352 * 20];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(raw, 0);
        raw[15] = 1;
        Encoding.ASCII.GetBytes("SEGADISCSYSTEM").CopyTo(raw, 16);
        Write("cd\\Game (Track 1).bin", raw);
        Write("cd\\Game (Track 2).bin", new byte[2352]);
        Write("cd\\Game.cue", Encoding.ASCII.GetBytes("FILE \"Game (Track 1).bin\" BINARY\n  TRACK 01 MODE1/2352\nFILE \"Game (Track 2).bin\" BINARY\n  TRACK 02 AUDIO\n"));
        var library = new GameLibrary();
        library.AddFolder(folder);

        var game = Assert.Single(GameScanner.Scan(library));
        Assert.Equal("Game", game.Name);
        Assert.Same(GameSystems.MegaCD, game.System);
    }

    static byte[] GameCubeImage() => At(0x100, (0x1C, [0xC2, 0x33, 0x9F, 0x3D]));

    [Fact]
    public void A_cue_sheet_reads_only_files_inside_its_own_folder()
    {
        string outside = Write("outside/Other.bin", GameCubeImage());
        Write("cd/sub/Inside.bin", GameCubeImage());
        string rooted = Write("cd/Rooted.cue", Encoding.ASCII.GetBytes($"FILE \"{outside}\" BINARY\n  TRACK 01 MODE1/2048\n"));
        string up = Write("cd/Up.cue", Encoding.ASCII.GetBytes("FILE \"../outside/Other.bin\" BINARY\n  TRACK 01 MODE1/2048\n"));
        string below = Write("cd/Below.cue", Encoding.ASCII.GetBytes("FILE \"sub/Inside.bin\" BINARY\n  TRACK 01 MODE1/2048\n"));

        Assert.Null(DiscProbe.Probe(rooted));
        Assert.Null(DiscProbe.Probe(up));
        Assert.Same(GameSystems.GameCube, DiscProbe.Probe(below));
    }

    [Fact]
    public void A_cue_sheet_with_unquoted_names_keeps_its_tracks_out_of_the_list_of_games()
    {
        var raw = new byte[2352 * 20];
        new byte[] { 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00 }.CopyTo(raw, 0);
        raw[15] = 1;
        Encoding.ASCII.GetBytes("SEGADISCSYSTEM").CopyTo(raw, 16);
        Write("cd/Game.bin", raw);
        Write("cd/Game.cue", Encoding.ASCII.GetBytes("FILE Game.bin BINARY\n  TRACK 01 MODE1/2352\n"));
        var library = new GameLibrary();
        library.AddFolder(folder);

        Assert.Equal("Game.cue", Path.GetFileName(Assert.Single(GameScanner.Scan(library)).Path));
    }

    [Fact]
    public void A_disc_with_a_directory_record_cut_short_is_read_without_error()
    {
        var iso = Iso("PLAYSTATION", null);
        for (int at = 0; at < 2040; at += 255) iso[20 * 2048 + at] = 255;   // empty records up to the last 8 bytes
        iso[20 * 2048 + 2040] = 5;
        Assert.Same(GameSystems.PlayStation, DiscProbe.Probe(Write("short.iso", iso)));
    }

    [Fact]
    public void A_damaged_PARAM_SFO_does_not_stop_the_scan_and_the_folder_is_named_from_its_own_name()
    {
        var sfo = ParamSfo("TITLE", "Some Game");
        BitConverter.GetBytes(100_000).CopyTo(sfo, 8);
        Write("PS3/Broken/PS3_GAME/PARAM.SFO", sfo);
        Write("PS3/Fine/PS3_GAME/PARAM.SFO", ParamSfo("TITLE", "Fine Game"));
        var library = new GameLibrary();
        library.AddFolder(folder);

        var games = GameScanner.Scan(library);
        Assert.Equal(["Broken", "Fine Game"], games.Select(g => g.Name).Order().ToArray());
    }

    [Fact]
    public void A_drive_root_and_a_folder_below_it_merge_whichever_is_added_first()
    {
        string root = Path.GetPathRoot(folder)!;
        var below = new GameLibrary();
        Assert.True(below.AddFolder(root));
        Assert.False(below.AddFolder(folder));

        var above = new GameLibrary();
        Assert.True(above.AddFolder(folder));
        Assert.True(above.AddFolder(root));
        Assert.Equal([root], above.Folders);
    }

    [Fact]
    public void Cartridges_are_found_by_file_type_and_a_file_nobody_can_place_waits_for_the_person()
    {
        Write("roms\\Some Game (USA).nes", At(64, (0, "NES\u001a"u8.ToArray())));
        Write("roms\\notes.txt", "not a game"u8.ToArray());
        string unknown = Write("roms\\Mystery.chd", new byte[64]);
        var library = new GameLibrary();
        library.AddFolder(folder);

        var games = GameScanner.Scan(library);
        Assert.Equal(2, games.Count);
        Assert.Same(GameSystems.Nes, games[0].System);
        Assert.Equal("Some Game (USA)", games[0].Name);
        Assert.Null(games[1].System);

        library.Named[unknown] = GameSystems.Dreamcast.Id;
        Assert.Same(GameSystems.Dreamcast, GameScanner.Scan(library).Single(g => g.Path == unknown).System);
    }

    [Fact]
    public void A_disc_the_bytes_do_not_place_takes_the_console_its_folder_names()
    {
        string chd = Write("PlayStation 2\\Game.chd", new byte[64]);
        var library = new GameLibrary();
        library.AddFolder(folder);
        Assert.Same(GameSystems.PlayStation2, GameScanner.Scan(library).Single(g => g.Path == chd).System);
    }

    [Fact]
    public void A_PlayStation_3_folder_is_one_game_named_from_its_PARAM_SFO()
    {
        Write("PS3\\BLUS30001\\PS3_GAME\\PARAM.SFO", ParamSfo("TITLE", "Some Game"));
        Write("PS3\\BLUS30001\\PS3_GAME\\USRDIR\\EBOOT.BIN", new byte[16]);
        var library = new GameLibrary();
        library.AddFolder(folder);

        var game = Assert.Single(GameScanner.Scan(library));
        Assert.Same(GameSystems.PlayStation3, game.System);
        Assert.Equal("Some Game", game.Name);
    }

    /// <summary>A PARAM.SFO with one key: header, key table, data table.</summary>
    static byte[] ParamSfo(string key, string value)
    {
        byte[] keyBytes = Encoding.ASCII.GetBytes(key + "\0");
        byte[] valueBytes = Encoding.UTF8.GetBytes(value + "\0");
        int keys = 20 + 16, values = keys + keyBytes.Length;
        var data = new byte[values + valueBytes.Length];
        "\0PSF"u8.ToArray().CopyTo(data, 0);
        BitConverter.GetBytes(keys).CopyTo(data, 8);
        BitConverter.GetBytes(values).CopyTo(data, 12);
        BitConverter.GetBytes(1).CopyTo(data, 16);
        BitConverter.GetBytes((ushort)0).CopyTo(data, 20);
        BitConverter.GetBytes(valueBytes.Length).CopyTo(data, 24);
        BitConverter.GetBytes(0).CopyTo(data, 32);
        keyBytes.CopyTo(data, keys);
        valueBytes.CopyTo(data, values);
        return data;
    }

    [Fact]
    public void A_folder_inside_one_already_searched_is_not_added_and_a_wider_one_takes_the_place_of_those_inside_it()
    {
        var library = new GameLibrary();
        Assert.True(library.AddFolder(Path.Combine(folder, "a", "b")));
        Assert.False(library.AddFolder(Path.Combine(folder, "a", "b", "c")));
        Assert.True(library.AddFolder(Path.Combine(folder, "a")));
        Assert.Equal([Path.Combine(folder, "a")], library.Folders);
    }

    [Fact]
    public void The_library_file_keeps_what_the_person_said()
    {
        var library = new GameLibrary { Covers = true };
        library.AddFolder(folder);
        library.Named[Path.Combine(folder, "x.chd")] = "ps1";
        string file = Path.Combine(folder, "library.json");
        library.Save(file);

        var read = GameLibrary.Load(file);
        Assert.Equal(library.Folders, read.Folders);
        Assert.True(read.Covers);
        Assert.Equal("ps1", read.Named[Path.Combine(folder, "X.CHD")]);   // paths on Windows ignore case
    }

    [Fact]
    public void A_cartridge_with_an_iNES_header_is_looked_up_without_it()
    {
        string withHeader = Write("h.nes", [.. "NES\u001a"u8.ToArray(), .. new byte[12], .. "123456789"u8.ToArray()]);
        Assert.Equal(0xCBF43926u, GameNames.Checksums(withHeader)[0]);   // the CRC32 of "123456789"
    }

    [Fact]
    public void The_names_list_built_into_the_engine_names_a_game_by_its_checksum() =>
        Assert.Equal("Super Mario World (USA)", GameNames.Lookup(GameSystems.WithId("snes")!, 0xB19ED489));

    [Fact]
    public void Every_newer_console_has_an_emulator_Roda_knows() =>
        Assert.All(GameSystems.All.Where(s => s.Ares is null && s != GameSystems.ScummVm && s != GameSystems.Dos), s => Assert.NotNull(Emulators.WithId(s.Emulator)));

    /// <summary>What ScummVM 2026.4.0's detectGames prints ("%-30s %-58s %s" under a heading), with a description
    /// longer than its column and a path with spaces.</summary>
    const string DetectOutput =
        "GameID                         Description                                                Full Path\r\n" +
        "------------------------------ ---------------------------------------------------------- ---------------------------------------------------------\r\n" +
        "scumm:monkey                   The Secret of Monkey Island (CD/DOS/English)               D:\\Games\\Monkey Island\\\r\n" +
        "sky:sky                        Beneath a Steel Sky (Floppy/DOS/English) with a description too long for its column C:\\Old games\\BASS\r\n";

    [Fact]
    public void ScummVMs_detection_names_each_game_its_id_and_its_folder()
    {
        var games = ScummVm.ParseDetect(DetectOutput);
        Assert.Equal(
            [
                new ScummVmGame("scumm:monkey", "The Secret of Monkey Island (CD/DOS/English)", @"D:\Games\Monkey Island"),
                new ScummVmGame("sky:sky", "Beneath a Steel Sky (Floppy/DOS/English) with a description too long for its column", @"C:\Old games\BASS"),
            ], games);
        Assert.Empty(ScummVm.ParseDetect("WARNING: ScummVM could not find any game in D:\\Empty\n"));
    }

    [Fact]
    public void A_folder_ScummVM_names_is_one_game_and_its_files_are_not_games_of_their_own()
    {
        string monkey = Path.GetDirectoryName(Write("DOS\\Monkey\\MONKEY.000", new byte[16]))!;
        Write("DOS\\Monkey\\CDDA.bin", new byte[2352]);
        Write("roms\\Some Game (USA).nes", At(64, (0, "NES\u001a"u8.ToArray())));
        var library = new GameLibrary();
        library.AddFolder(folder);
        string? askedAbout = null;

        var games = GameScanner.Scan(library, default, f =>
        {
            askedAbout = f;
            return [new ScummVmGame("scumm:monkey", "The Secret of Monkey Island", monkey + "\\")];
        });

        Assert.Equal(library.Folders[0], askedAbout);
        Assert.Equal(2, games.Count);
        Assert.Same(GameSystems.Nes, games[0].System);
        var game = games[1];
        Assert.Same(GameSystems.ScummVm, game.System);
        Assert.Equal(monkey, game.Path);
        Assert.Equal("The Secret of Monkey Island", game.Name);
        Assert.Equal("scumm:monkey", game.ScummVm!.GameId);
    }

    [Fact]
    public void ScummVM_starts_the_game_by_its_id_in_its_folder_with_its_saves_and_settings_in_the_Games_folder() =>
        Assert.Equal(["--config=G:\\Games\\ScummVM\\scummvm.ini", "--no-fullscreen", "--savepath=G:\\Games\\Saves\\ScummVM", "--path=D:\\Games\\Monkey Island", "scumm:monkey"],
            ScummVm.Arguments(new ScummVmGame("scumm:monkey", "The Secret of Monkey Island", @"D:\Games\Monkey Island"), @"G:\Games\Saves\ScummVM", @"G:\Games\ScummVM\scummvm.ini"));

    [Fact]
    public void ScummVM_plays_MIDI_through_FluidSynth_and_turning_it_off_takes_Rodas_lines_out_again()
    {
        const string written = "[scummvm]\r\nversioninfo=2026.4.0\r\nmusic_driver=adlib\r\n\r\n[sky]\r\ngameid=sky\r\nmusic_driver=adlib\r\n";
        string on = ScummVm.WithMusic(written, new ScummVmMusic(true, @"D:\Fonts\My.sf2", null));
        Assert.Equal("[scummvm]\r\ngm_device=fluidsynth\r\nmusic_driver=fluidsynth\r\nsoundfont=D:\\Fonts\\My.sf2\r\nversioninfo=2026.4.0\r\n\r\n[sky]\r\ngameid=sky\r\nmusic_driver=adlib\r\n", on);
        Assert.Equal("[scummvm]\r\nversioninfo=2026.4.0\r\n\r\n[sky]\r\ngameid=sky\r\nmusic_driver=adlib\r\n",
            ScummVm.WithMusic(on, new ScummVmMusic(false, null, null)));
        Assert.Equal("[scummvm]\r\ngm_device=fluidsynth\r\nmusic_driver=fluidsynth\r\n", ScummVm.WithMusic("", new ScummVmMusic(true, null, null)));
    }

    [Fact]
    public void With_MT_32_ROMs_ScummVM_picks_the_emulator_for_MT_32_games_and_FluidSynth_for_General_MIDI()
    {
        string roms = Path.Combine(folder, "MT-32 ROMs");
        Directory.CreateDirectory(roms);
        File.WriteAllText(Path.Combine(roms, "MT32_CONTROL.ROM"), "");
        Assert.False(ScummVm.HasMt32Roms(roms));
        File.WriteAllText(Path.Combine(roms, "MT32_PCM.ROM"), "");
        Assert.True(ScummVm.HasMt32Roms(roms));
        Assert.Equal(new Dictionary<string, string> { ["gm_device"] = "fluidsynth", ["mt32_device"] = "mt32", ["extrapath"] = roms },
            ScummVm.MusicSettings(new ScummVmMusic(true, null, roms)));
    }

    [Fact]
    public void Dolphin_starts_the_game_in_batch_mode_in_a_window() =>
        Assert.Equal(["-b", "-e", @"C:\g\Game.rvz", "-C", "Dolphin.Display.Fullscreen=False"], Emulators.WithId("dolphin")!.Arguments(@"C:\g\Game.rvz"));

    [Fact]
    public void No_emulator_is_asked_for_full_screen()
    {
        string[] on = ["--fullscreen", "-fullscreen", "-full-screen", "--fullscreen=true", "Dolphin.Display.Fullscreen=True", "window:fullscreen=yes"];
        foreach (var emulator in Emulators.All)
        {
            var args = emulator.Arguments(@"C:\g\Game.bin");
            Assert.DoesNotContain(args, a => on.Contains(a, StringComparer.OrdinalIgnoreCase));
            int f = args.ToList().IndexOf("-f");   // melonDS, Cemu and Azahar's switch, shadPS4's value
            if (f >= 0) Assert.Equal("false", args[f + 1]);
        }
    }

    [Fact]
    public void A_PlayStation_3_folder_boots_its_EBOOT()
    {
        string game = Path.Combine(folder, "BLUS30001");
        Directory.CreateDirectory(game);
        Assert.Equal(["--no-gui", Path.Combine(game, "PS3_GAME", "USRDIR", "EBOOT.BIN")], Emulators.WithId("rpcs3")!.Arguments(game));
    }

    [Fact]
    public void The_emulator_the_person_pointed_at_is_used_while_it_is_there()
    {
        string exe = Write("tools\\my-dolphin.exe", new byte[4]);
        var library = new GameLibrary();
        library.Emulators["dolphin"] = exe;
        Assert.Equal(exe, Emulators.Find(Emulators.WithId("dolphin")!, library));
    }

    [Fact]
    public void A_cover_is_read_from_the_consoles_libretro_thumbnails_repository() =>
        Assert.Equal("https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Game_Boy/master/Named_Boxarts/Tetris%20%28World%29%20%28Rev%201%29.png",
            GameCovers.Address(GameSystems.GameBoy, "Tetris (World) (Rev 1)")!.AbsoluteUri);

    [Fact]
    public void A_folder_in_a_DOS_folder_is_one_DOS_game_started_by_its_one_program_with_its_CD_in_drive_D()
    {
        string game = Path.GetDirectoryName(Write("DOS\\My Game\\GAME.EXE", new byte[64]))!;
        Write("DOS\\My Game\\SETUP.EXE", new byte[32]);
        Write("DOS\\My Game\\GAME.CUE", Encoding.ASCII.GetBytes("FILE \"GAME.BIN\" BINARY\n"));
        Write("DOS\\My Game\\GAME.BIN", new byte[2352]);
        Write("Windows tools\\tool.exe", new byte[64]);   // not in a DOS folder, not in libretro's list: no game
        var library = new GameLibrary();
        library.AddFolder(folder);

        var entry = Assert.Single(GameScanner.Scan(library));
        Assert.Same(GameSystems.Dos, entry.System);
        Assert.Equal("My Game", entry.Name);
        Assert.Equal(Path.Combine(game, "GAME.EXE"), entry.Dos!.Program);
        Assert.Equal([Path.Combine(game, "SETUP.EXE")], entry.Dos.Setups);
        Assert.Equal(Path.Combine(game, "GAME.CUE"), entry.Dos.CdImage);
        Assert.Equal(["--noprimaryconf", "--nolocalconf", "--set", "fullscreen=off", "--conf", "r.conf", "-c", $"mount c \"{game}\"",
            "-c", $"imgmount d \"{entry.Dos.CdImage}\" -t cdrom", "-c", "c:", "-c", "GAME.EXE", "--exit"], DosBox.Arguments(entry.Dos, entry.Dos.Program, "r.conf"));

        // a game's own dosbox.conf comes after Roda's; when it starts the game itself, it does, but not for its setup
        Write("DOS\\My Game\\dosbox.conf", Encoding.ASCII.GetBytes("[cpu]\ncpu_cycles = 3000\n[autoexec]\nmount c .\nc:\ngame\n"));
        string own = Path.Combine(game, "dosbox.conf");
        Assert.Equal(["--noprimaryconf", "--nolocalconf", "--set", "fullscreen=off", "--conf", "r.conf", "--conf", own], DosBox.Arguments(entry.Dos, entry.Dos.Program, "r.conf"));
        Assert.Contains("--noautoexec", DosBox.Arguments(entry.Dos, entry.Dos.Setups[0], "r.conf"));
    }

    [Fact]
    public void Of_several_programs_Roda_takes_the_one_named_like_the_folder_and_otherwise_asks()
    {
        string a = Write("Keen\\KEEN.EXE", new byte[4]), b = Write("Keen\\EDITOR.EXE", new byte[4]), s = Write("Keen\\INSTALL.EXE", new byte[4]);
        string keen = Path.GetDirectoryName(a)!;
        Assert.Equal(a, DosBox.Guess(keen, [a, b, s]));
        Assert.Null(DosBox.Guess(Path.Combine(folder, "Other"), [a, b, s]));
        Assert.True(GameNames.MayBeDos(@"C:\Games\Prince\PRINCE.EXE", 159968));   // in libretro's DOS list at that size
        Assert.False(GameNames.MayBeDos(@"C:\Games\Prince\PRINCE.EXE", 159969));
    }

    [Fact]
    public void A_floppy_in_a_DOS_folder_is_a_game_shown_on_drive_A_or_booted_when_it_is_not_a_DOS_disk()
    {
        byte[] dosDisk = At(368_640, (11, [0, 2, 2, 1, 0, 2]), (510, [0x55, 0xAA]));
        string disk = Write("DOS\\Pyramid.ima", dosDisk), booter = Write("DOS\\Booter.ima", new byte[368_640]);
        var library = new GameLibrary();
        library.AddFolder(folder);

        var games = GameScanner.Scan(library);
        Assert.Equal(["Booter", "Pyramid"], games.Select(g => g.Name));
        Assert.All(games, g => Assert.Same(GameSystems.Dos, g.System));
        var pyramid = games.Single(g => g.Path == disk).Dos!;
        Assert.Equal(["-c", $"imgmount a \"{disk}\" -t floppy", "-c", "a:", "-c", "dir /w"], DosBox.Arguments(pyramid, null, "r.conf").Skip(6));
        Assert.Equal([booter], DosBox.Arguments(games.Single(g => g.Path == booter).Dos!, null, "r.conf").Skip(6));
    }

    [Fact]
    public void DOS_music_goes_to_MT32_only_when_the_game_was_switched_and_the_ROMs_are_there_else_to_the_SoundFont()
    {
        Assert.Contains("mididevice = mt32", DosBox.Config(new DosMusic(@"C:\gs.sf2", @"C:\roms", Mt32: true)));
        Assert.Contains("mididevice = fluidsynth", DosBox.Config(new DosMusic(@"C:\gs.sf2", null, Mt32: true)));
        Assert.Contains("soundfont = C:\\gs.sf2", DosBox.Config(new DosMusic(@"C:\gs.sf2", null, Mt32: false)));
        Assert.Contains("mididevice = port", DosBox.Config(new DosMusic(null, null, Mt32: false)));   // no SoundFont: Windows' synth
    }

    [Fact]
    public void A_cover_name_replaces_the_characters_libretro_replaces() =>
        Assert.Equal("Sonic _ Knuckles_ The Game", GameCovers.FileName("Sonic & Knuckles: The Game"));
}
