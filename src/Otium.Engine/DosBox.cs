using System.Diagnostics;

namespace Otium.Engine;

/// <summary>One DOS game (Roda's 3670A): a folder, or a floppy image on its own.</summary>
/// <param name="Folder">The game's folder; for a floppy image, the folder it is in.</param>
/// <param name="Program">The program that starts it (3671A), or null when Roda cannot tell and the person must choose.</param>
/// <param name="Setups">The game's own setup programs (3673A), the likeliest first.</param>
/// <param name="CdImage">A CD image in its folder (3674A), put in drive D; null when there is none.</param>
/// <param name="Floppy">The floppy image, for a game that is only that (3674A); null for a folder game.</param>
public sealed record DosGame(string Folder, string? Program, IReadOnlyList<string> Setups, string? CdImage, string? Floppy);

/// <summary>How DOSBox Staging plays a DOS game's MIDI music (3672A, with the SoundFont of 3381C and the ROMs of 3382A).</summary>
/// <param name="SoundFont">The SoundFont FluidSynth plays from; null when there is none, and Windows' synth plays.</param>
/// <param name="Mt32Roms">The folder with the person's MT-32 ROM files; null when there are none.</param>
/// <param name="Mt32">True when the person switched this game to MT-32 (3672A); it needs the ROMs.</param>
public sealed record DosMusic(string? SoundFont, string? Mt32Roms, bool Mt32);

/// <summary>
/// DOS games in DOSBox Staging (Roda's 3383A, 3670A-3675A), a Spokes part of its own that Roda never ships. Its command
/// line and settings were read in DOSBox Staging 0.83.1's manual and source; it was not tried by running it yet.
/// </summary>
public static class DosBox
{
    static readonly string[] ProgramTypes = [".exe", ".com", ".bat"];
    static readonly string[] FloppyTypes = [".ima", ".img"];
    static readonly string[] CdTypes = [".cue", ".iso", ".mds"];

    /// <summary>A game's own setup programs, the likeliest first (3673A).</summary>
    static readonly string[] SetupNames = ["setup", "setsound", "sndsetup", "soundset", "sound", "install", "config"];

    /// <summary>Programs in a game's folder that are not the game (3671A): its setup, installers, DOS extenders, tools.</summary>
    static readonly HashSet<string> NotTheGame = new(StringComparer.OrdinalIgnoreCase)
    {
        "setup", "setsound", "sndsetup", "soundset", "sound", "install", "installr", "config", "configur", "uninst",
        "uninstal", "uninstall", "deinstal", "readme", "order", "register", "catalog", "dos4gw", "dos32a", "cwsdpmi",
        "univbe", "vesa", "pkunzip", "lha", "arj",
    };

    /// <summary>The largest floppy (2.88 MB); an image in a "DOS" folder up to this size is a floppy game.</summary>
    const long LargestFloppy = 2_949_120;

    /// <summary>
    /// The DOS game this folder is (3670A): it holds a program from libretro's DOS list, or it is inside a folder named
    /// "DOS" (or "DOS games"). <paramref name="files"/> are the folder's own files. Null for any other folder.
    /// </summary>
    public static GameEntry? Find(string folder, string[] files, GameLibrary library)
    {
        string? listedProgram = null, name = null;
        foreach (string file in files.Where(IsProgram).OrderBy(f => NotTheGame.Contains(Path.GetFileNameWithoutExtension(f))))
        {
            if (ListedName(file, library) is string n) { listedProgram = file; name = n; break; }
        }
        bool inDosFolder = Path.GetDirectoryName(folder) is string parent && IsDosFolder(parent);
        if (listedProgram is null && !inDosFolder) return null;

        var programs = Programs(folder);
        string? cd = CdImageIn(folder);
        if (programs.Count == 0 && cd is null) return null;
        string? chosen = library.DosPrograms.TryGetValue(folder, out var c) && File.Exists(c) ? c : null;
        string? program = chosen ?? listedProgram ?? Guess(folder, programs);
        return new GameEntry(folder, GameSystems.Dos, name ?? Path.GetFileName(folder), GameScanner.FolderSize(folder), null)
        {
            NamedFromList = name is not null,
            Dos = new DosGame(folder, program, Setups(programs), cd, null),
        };
    }

    /// <summary>
    /// A floppy image that is a game on its own (3674A): in libretro's DOS list, or in a "DOS" folder and no larger than
    /// a floppy. Null for any other file.
    /// </summary>
    public static GameEntry? Floppy(string file, GameLibrary library)
    {
        if (!FloppyTypes.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) return null;
        string folder = Path.GetDirectoryName(file)!;
        string? name = ListedName(file, library);
        if (name is null && !(IsDosFolder(folder) && new FileInfo(file).Length <= LargestFloppy)) return null;
        return new GameEntry(file, GameSystems.Dos, name ?? Path.GetFileNameWithoutExtension(file), new FileInfo(file).Length, null)
        {
            NamedFromList = name is not null,
            Dos = new DosGame(folder, null, [], null, file),
        };
    }

    /// <summary>The game's name from libretro's DOS list, read once per file and kept in the library; null when the list
    /// does not have the file.</summary>
    static string? ListedName(string file, GameLibrary library)
    {
        try
        {
            var info = new FileInfo(file);
            if (!GameNames.MayBeDos(file, info.Length)) return null;
            long written = info.LastWriteTimeUtc.Ticks;
            if (!library.Known.TryGetValue(file, out var known) || known.Size != info.Length || known.Written != written)
            {
                known = new GameLibrary.KnownFile { Size = info.Length, Written = written, System = GameSystems.Dos.Id };
                known.Crc = GameNames.Checksums(file)[0];
                known.Name = GameNames.Lookup(GameSystems.Dos, known.Crc.Value);
                library.Known[file] = known;
            }
            return known.Name;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    static bool IsProgram(string file) => ProgramTypes.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a folder named "DOS" or "DOS games", whose folders are games (3670A).</summary>
    public static bool IsDosFolder(string folder)
    {
        string name = new(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)).ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        return name is "dos" or "dosgames";
    }

    /// <summary>The programs in a game's folder; when it has none, those in its only folder (a game unpacked into a
    /// folder of its own name).</summary>
    public static IReadOnlyList<string> Programs(string folder)
    {
        try
        {
            var here = Directory.GetFiles(folder).Where(IsProgram).ToList();
            if (here.Count > 0) return here;
            var folders = Directory.GetDirectories(folder);
            return folders.Length == 1 ? Directory.GetFiles(folders[0]).Where(IsProgram).ToList() : [];
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    /// <summary>
    /// The program that starts the game when the list does not say (3671A): leaving out setups, installers and tools,
    /// the one left; or, of several, the one named like the folder. Null when Roda cannot tell.
    /// </summary>
    public static string? Guess(string folder, IReadOnlyList<string> programs)
    {
        var left = programs.Where(p => !NotTheGame.Contains(Path.GetFileNameWithoutExtension(p))).ToList();
        if (left.Count == 1) return left[0];
        string want = Letters(Path.GetFileName(folder));
        var same = left.Where(p => Letters(Path.GetFileNameWithoutExtension(p)) == want).ToList();
        return same.Count == 1 ? same[0] : null;
    }

    static string Letters(string name) => new(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>The game's own setup programs (3673A), the likeliest first.</summary>
    public static IReadOnlyList<string> Setups(IReadOnlyList<string> programs) =>
        programs.Where(p => SetupNames.Contains(Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase))
            .OrderBy(p => Array.IndexOf(SetupNames, Path.GetFileNameWithoutExtension(p).ToLowerInvariant())).ToList();

    /// <summary>A CD image in the game's folder or the folders in it (3674A): a .cue first, then .iso, then .mds.</summary>
    public static string? CdImageIn(string folder)
    {
        try
        {
            var files = Directory.GetFiles(folder).Concat(Directory.GetDirectories(folder).SelectMany(Directory.GetFiles)).ToList();
            foreach (string type in CdTypes)
                if (files.FirstOrDefault(f => string.Equals(Path.GetExtension(f), type, StringComparison.OrdinalIgnoreCase)) is string image)
                    return image;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>
    /// True when a floppy's first sector is a DOS disk's (512-byte sectors, one or two FATs, the 55 AA mark): its files
    /// are shown on drive A. A disk without it is a game that starts itself, and DOSBox boots it.
    /// </summary>
    public static bool HasDosFormat(byte[] sector) =>
        sector.Length >= 512 && (sector[11] | sector[12] << 8) == 512 && sector[13] is 1 or 2 or 4 or 8 or 16 or 32 or 64 or 128
        && (sector[14] | sector[15] << 8) >= 1 && sector[16] is 1 or 2 && sector[510] == 0x55 && sector[511] == 0xAA;

    /// <summary>
    /// Roda's settings file for DOSBox Staging (3672A): MIDI goes to its MT-32 emulator when the game was switched to MT-32
    /// and the ROMs are there, else to FluidSynth with the SoundFont, else (no SoundFont) to Windows' synth, DOSBox's own
    /// default.
    /// </summary>
    public static string Config(DosMusic music)
    {
        bool mt32 = music.Mt32 && music.Mt32Roms is not null;
        string device = mt32 ? "mt32" : music.SoundFont is not null ? "fluidsynth" : "port";
        var lines = new List<string> { "# Written by Roda before each DOS game; a game's own dosbox.conf comes after it.", "", "[midi]", "mididevice = " + device };
        if (music.SoundFont is not null) lines.AddRange(["", "[fluidsynth]", "soundfont = " + music.SoundFont]);
        if (music.Mt32Roms is not null) lines.AddRange(["", "[mt32]", "romdir = " + music.Mt32Roms]);
        return string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>
    /// DOSBox Staging's command line for the game, or for one of its programs (its setup, 3673A). Roda's settings come
    /// first, then the game's own dosbox.conf (3675A); when that file starts the game itself (its [autoexec]), it does,
    /// unless the person chose the program (<paramref name="chosen"/>). Else <see cref="StartFile"/> comes last.
    /// </summary>
    public static IReadOnlyList<string> Arguments(DosGame game, string? program, string config, bool chosen = false)
    {
        // --set comes after every config file, so a game's own dosbox.conf cannot turn full screen on (Roda's 3706A)
        var a = new List<string> { "--noprimaryconf", "--nolocalconf", "--set", "fullscreen=off", "--conf", config };
        if (game.Floppy is string floppy)
        {
            var sector = new byte[512];
            using (var stream = File.OpenRead(floppy)) stream.ReadAtLeast(sector, sector.Length, throwOnEndOfStream: false);
            if (HasDosFormat(sector)) a.AddRange(["--conf", StartFile(config)]);
            else a.Add(InBatch(floppy));
            return a;
        }
        string own = Path.Combine(game.Folder, "dosbox.conf");
        if (File.Exists(own))
        {
            a.AddRange(["--conf", own]);
            if (HasAutoexec(own) && program == game.Program && !chosen) return a;
        }
        if (program is not null) a.AddRange(["--conf", StartFile(config), "--exit"]);
        return a;
    }

    /// <summary>The settings file with the DOS commands that start the game, beside Roda's settings file. They are not
    /// given with -c, because DOSBox turns an apostrophe there into a quotation mark.</summary>
    static string StartFile(string config) => Path.ChangeExtension(config, ".start.conf");

    /// <summary>What <see cref="StartFile"/> holds. DOSBox runs in <see cref="StartFolder"/>, so no command names a
    /// folder above it, whose name DOS may not be able to write.</summary>
    public static string StartCommands(DosGame game, string? program)
    {
        var lines = new List<string> { "[dosbox]", "autoexec_section = overwrite", "", "[autoexec]" };
        if (game.Floppy is string floppy) lines.AddRange([$"imgmount a \"{InBatch(Path.GetFileName(floppy))}\" -t floppy", "a:", "dir /w"]);
        else if (program is not null)
        {
            lines.Add("mount c .");
            if (game.CdImage is string cd) lines.Add($"imgmount d \"{InBatch(Path.GetRelativePath(StartFolder(game, program), cd))}\" -t cdrom");
            // without "call", DOS does not come back from a .bat to the exit after it
            bool batch = Path.GetExtension(program).Equals(".bat", StringComparison.OrdinalIgnoreCase);
            lines.AddRange(["c:", (batch ? "call " : "") + InBatch(ShortName(program))]);
        }
        return string.Join("\r\n", lines) + "\r\n";
    }

    static string StartFolder(DosGame game, string? program) => Path.GetDirectoryName(program) ?? game.Folder;

    /// <summary>DOSBox runs the commands as a batch file, where a percent sign is written twice.</summary>
    static string InBatch(string text) => text.Replace("%", "%%");

    /// <summary>
    /// The name DOS knows a program by: its own when it has at most 8 letters, else the first letters, "~" and a number,
    /// as DOSBox Staging makes it (0.83.1, src/dos/drive_cache.cpp). The number counts the names in the folder that begin
    /// the same, in the order Windows gives them.
    /// </summary>
    public static string ShortName(string program)
    {
        string own = Path.GetFileName(program);
        if (!IsLong(own)) return own;
        var made = new List<(string Start, int Number)>();
        foreach (string entry in Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(program)!).Select(e => Path.GetFileName(e)!).Where(IsLong))
        {
            string name = entry.Replace(" ", "").ToUpperInvariant();
            if (name.LastIndexOf('.') > 0) name = name.TrimStart('.');
            string stem = name.Split('.')[0];
            int number = made.LastOrDefault(m => SameStart(stem, m.Start, m.Number)).Number + 1;
            string start = stem[..Math.Min(stem.Length, 7 - number.ToString().Length)];
            made.Add((start, number));
            if (!entry.Equals(own, StringComparison.OrdinalIgnoreCase)) continue;
            string type = name.Contains('.') ? name[name.LastIndexOf('.')..] : "";
            return $"{start}~{number}{type[..Math.Min(type.Length, 4)]}";
        }
        return own;
    }

    static bool IsLong(string name)
    {
        int dot = name.IndexOf('.');
        return name.Contains(' ') || (dot < 0 ? name.Length : dot) > 8 || (dot >= 0 && name.Length - dot > 4);
    }

    static bool SameStart(string stem, string start, int number)
    {
        int length = Math.Max(start.Length, Math.Min(stem.Length, 8) - 1 - number.ToString().Length);
        return string.CompareOrdinal(stem, 0, start, 0, length) == 0;
    }

    /// <summary>True when a dosbox.conf has DOS commands in its [autoexec] part.</summary>
    static bool HasAutoexec(string conf)
    {
        bool inside = false;
        foreach (string raw in File.ReadLines(conf))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) inside = line.Equals("[autoexec]", StringComparison.OrdinalIgnoreCase);
            else if (inside && line.Length > 0 && !line.StartsWith('#')) return true;
        }
        return false;
    }

    /// <summary>Writes Roda's settings file and starts the game, or one of its programs, in DOSBox Staging. The process
    /// is DOSBox's.</summary>
    public static Process Start(string exe, DosGame game, string? program, string config, DosMusic music, bool chosen)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        File.WriteAllText(config, Config(music));
        var arguments = Arguments(game, program, config, chosen);
        bool ownStart = !arguments.Contains(StartFile(config));
        if (!ownStart) File.WriteAllText(StartFile(config), StartCommands(game, program));
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = ownStart ? game.Folder : StartFolder(game, program) };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        return Quietly.Start(info);
    }
}
