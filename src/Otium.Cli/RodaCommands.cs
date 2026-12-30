using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Otium.Engine;

namespace Otium.Cli;

/// <summary>What Roda asks otium.exe for: JSON on standard output, one line per message. docs/DEVELOPING.md names
/// every field; fields are only added.</summary>
public static class RodaCommands
{
    public sealed record SystemInfo(string Id, string Name, bool Covers, bool Nameable, string? Part, string? Program, string? Emulator);
    public sealed record EmulatorInfo(string Id, string Name, IReadOnlyList<string> ExeNames, string? Found);
    public sealed record Game(string Path, string? System, string Name, long Size, DateTime? LastPlayed, string? Cover, bool CoverMissing, ScummVmGame? ScummVm, DosGame? Dos, bool Sounds = false);
    public sealed record ScanAnswer(IReadOnlyList<SystemInfo> Systems, IReadOnlyList<EmulatorInfo> Emulators, IReadOnlyList<Game> Games);
    public sealed record Sound(string Id, string Kind, double? Seconds, int? Number, string? Name, bool Midi);
    public sealed record CoverAsked(string System, string Name);
    public sealed record SystemFileAnswer(bool Fits, string KeepAs, SystemFileFound? Found);
    public sealed record SystemFileFound(string Console, string Type);
    public sealed record Problem(string Text, SystemFileFound? SystemFile = null);
    public sealed record RunEvent(string Event, int? ProcessId = null, string? Program = null, bool? Closes = null, IReadOnlyList<Problem>? Problems = null);

    public sealed record RunRequest(Game Game, string Library, IReadOnlyDictionary<string, string> Programs, string Saves,
        string AresSettings, string ScummVmConfig, string DosBoxConfig, string? DosProgram, bool FluidSynth, string? SoundFont,
        string? Mt32Roms, IReadOnlyList<ConnectedPad>? Pads);

    const string AresPart = "ares", ScummVmPart = "scummvm", DosBoxPart = "dosbox-staging";

    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    static StreamWriter Output() => new(Console.OpenStandardOutput(), Utf8) { AutoFlush = true };
    static StreamReader Input() => new(Console.OpenStandardInput(), Utf8);

    static void Say(TextWriter output, object message) => output.WriteLine(JsonSerializer.Serialize(message, Json));

    static T Request<T>(TextReader input)
    {
        string line = input.ReadLine() ?? throw new ArgumentException("The request is read from standard input.");
        try { return JsonSerializer.Deserialize<T>(line, Json) ?? throw new ArgumentException("The request is empty."); }
        catch (JsonException e) { throw new ArgumentException($"The request could not be read: {e.Message}"); }
    }

    static Dictionary<string, string> Options(string[] args)
    {
        var options = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 == args.Length) throw new ArgumentException($"{args[i]} needs a value.");
            options[args[i][2..]] = args[i + 1];
        }
        return options;
    }

    static string Needed(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out string? value) ? value : throw new ArgumentException($"--{name} is needed.");

    public static int Scan(string[] args)
    {
        var o = Options(args);
        using var output = Output();
        Say(output, Scan(Needed(o, "library"), Needed(o, "known"), Needed(o, "covers"), o.GetValueOrDefault("scummvm"), o.GetValueOrDefault("scummvm-config")));
        return 0;
    }

    public static ScanAnswer Scan(string libraryFile, string knownFile, string covers, string? scummVm, string? scummVmConfig)
    {
        var library = GameLibrary.Load(libraryFile);
        library.LoadKnown(knownFile);
        Func<string, IReadOnlyList<ScummVmGame>>? detect = scummVm is null || scummVmConfig is null ? null : folder =>
        {
            try { return ScummVm.Detect(scummVm, folder, scummVmConfig); }
            catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
            {
                Console.Error.WriteLine($"ScummVM could not look through {folder}: {e.Message}");
                return [];
            }
        };
        var games = GameScanner.Scan(library, default, detect, Console.Error.WriteLine);
        try { library.SaveKnown(knownFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"What was learnt could not be kept: {e.Message}"); }

        return new ScanAnswer(
            [.. GameSystems.All.Select(Info)],
            [.. Emulators.All.Select(e => new EmulatorInfo(e.Id, e.Name, e.ExeNames, Emulators.Find(e, library)))],
            [.. games.Select(g => new Game(g.Path, g.System?.Id, g.Name, g.Size, g.LastPlayed,
                g.System is null ? null : GameCovers.FileFor(covers, g.System, g.Name),
                g.System?.Libretro is not null && CoverMissing(covers, g.System, g.Name), g.ScummVm, g.Dos,
                g.ScummVm is not null && GameSounds.CanRead(g.Path)))]);
    }

    public static int Sounds(string[] args)
    {
        string folder = Needed(Options(args), "folder");
        using var output = Output();
        Say(output, new { sounds = GameSounds.List(folder).Select(s => new Sound(s.Id, s.Music ? "music" : "effect", s.Seconds, s.Number, s.Name, s.Midi)) });
        return 0;
    }

    public static int OneSound(string[] args)
    {
        if (args.Length == 0) throw new ArgumentException("sound needs the id of a sound.");
        var o = Options(args[1..]);
        using var output = Output();
        Say(output, new { file = GameSounds.Prepare(Needed(o, "folder"), args[0], Needed(o, "to"), o.GetValueOrDefault("fluidsynth"), o.GetValueOrDefault("soundfont")) });
        return 0;
    }

    static SystemInfo Info(GameSystem s)
    {
        var (part, program) = s.Ares is not null ? (AresPart, "ares.exe")
            : s == GameSystems.ScummVm ? (ScummVmPart, "scummvm.exe")
            : s == GameSystems.Dos ? (DosBoxPart, "dosbox.exe")
            : ((string?)null, (string?)null);
        return new(s.Id, s.Name, s.Libretro is not null, s != GameSystems.ScummVm && s != GameSystems.Dos, part, program, s.Emulator);
    }

    static bool CoverMissing(string covers, GameSystem system, string name) =>
        !GameCovers.IsThere(covers, system, name) && !GameCovers.TriedBefore(covers, system, name);

    public static async Task<int> Covers(string[] args)
    {
        string covers = Needed(Options(args), "covers");
        using var output = Output();
        var input = Input();
        var asked = Request<List<CoverAsked>>(input);
        EndWithRoda(input);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        int fetched = 0;
        foreach (var (id, name) in asked)
        {
            if (GameSystems.WithId(id) is not { } system || !CoverMissing(covers, system, name)) continue;
            try { if (await GameCovers.FetchAsync(client, covers, system, name)) fetched++; }
            catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException) { Console.Error.WriteLine($"Cover for {name}: {e.Message}"); }
        }
        Say(output, new { fetched });
        return 0;
    }

    /// <summary>Roda holds standard input open while it waits; when Roda is gone, so is the reason to go on.</summary>
    static void EndWithRoda(TextReader input) => Task.Run(() =>
    {
        while (input.ReadLine() is not null) { }
        Environment.Exit(0);
    });

    public static int SystemFile(string[] args)
    {
        if (args.Length == 0) throw new ArgumentException("system-file needs a file.");
        string name = Needed(Options(args[1..]), "console");
        using var output = Output();
        Say(output, SystemFile(args[0], AresConsoles.Named(name) ?? throw new ArgumentException($"ares has no console called '{name}'.")));
        return 0;
    }

    /// <summary>A file fits when its checksum is one ares names for the console. For a console ares names no checksum for,
    /// any file fits that is not another console's.</summary>
    public static SystemFileAnswer SystemFile(string file, AresConsole console)
    {
        var found = AresConsoles.IdentifySystemFile(file);
        bool checkable = console.SystemFiles.Any(f => f.Sha256 is not null);
        return new(checkable ? found?.Console == console : found is null, console.SettingsName, found is null ? null : new(found.Console.Name, found.File.Type));
    }

    public static async Task<int> Run()
    {
        using var output = Output();
        var input = Input();
        var request = Request<RunRequest>(input);
        void Tell(RunEvent e)
        {
            try { Say(output, e); }
            catch (IOException) { }   // Roda closed while the game ran; the game goes on
        }

        // standard input is not read again before the game is up: a program that starts while its parent waits on a pipe
        // it inherits can hang on that pipe
        try
        {
            var system = GameSystems.WithId(request.Game.System) ?? throw new InvalidOperationException("Roda cannot tell which console this game is for.");
            if (system.Ares is null)
            {
                var (process, program, name) = Start(request, system);
                if (await FailsAtOnce(process))
                {
                    Tell(new("notStarted", Problems: [new($"{name} closed before the game started. Error code: 0x{process.ExitCode:X8}.")]));
                    return 1;
                }
                Tell(new("started", process.Id, program, false));
                await process.WaitForExitAsync();
                Tell(new("ended", Problems: []));
                return 0;
            }

            string ares = Program(request, AresPart);
            var result = await AresLauncher.StartAsync(new AresStart(ares, request.Game.Path, request.AresSettings)
            {
                Console = system.Ares,
                SystemFilePaths = GameLibrary.Load(request.Library).SystemFiles,
                SavesFolder = request.Saves,
                Pads = request.Pads ?? [],
            });
            if (result.Session is not { } session)
            {
                Tell(new("notStarted", Problems: [.. result.Problems.Select(Told)]));
                return 1;
            }
            Tell(new("started", session.ProcessId, ares, true));
            _ = Task.Run(async () =>
            {
                while (input.ReadLine() is { } line)
                    if (line == "close") await session.CloseAsync(TimeSpan.FromSeconds(5));
            });
            var end = await session.Ended;
            Tell(new("ended", Problems: [.. end.Problems.Select(Told)]));
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Tell(new("notStarted", Problems: [new(e.Message)]));
            return 1;
        }
    }

    /// <summary>True when the program ends with an error before it shows a window. One that shows none is taken to run
    /// after three seconds.</summary>
    static async Task<bool> FailsAtOnce(System.Diagnostics.Process process)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!process.HasExited && watch.Elapsed < TimeSpan.FromSeconds(3))
        {
            process.Refresh();
            if (process.MainWindowHandle != IntPtr.Zero) return false;
            await Task.Delay(100);
        }
        return process.HasExited && process.ExitCode != 0;
    }

    static Problem Told(AresProblem p) => new(p.Text, p is SystemFileMissing m ? new(m.Console, m.Type) : null);

    static string Program(RunRequest request, string part) =>
        request.Programs.TryGetValue(part, out string? exe) ? exe : throw new InvalidOperationException($"{PartName(part)} is not on this PC.");

    /// <summary>A part's name as the person knows it.</summary>
    static string PartName(string part) => part switch
    {
        ScummVmPart => "ScummVM",
        DosBoxPart => "DOSBox Staging",
        _ => part,
    };

    static (System.Diagnostics.Process Process, string Program, string Name) Start(RunRequest request, GameSystem system)
    {
        var library = GameLibrary.Load(request.Library);
        if (request.Game.ScummVm is { } scummVmGame)
        {
            string exe = Program(request, ScummVmPart);
            try { ScummVm.WriteMusic(request.ScummVmConfig, new(request.FluidSynth, request.SoundFont, request.Mt32Roms)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"ScummVM plays with the music its settings file had: {e.Message}");
            }
            return (ScummVm.Start(exe, scummVmGame, Path.Combine(request.Saves, "ScummVM"), request.ScummVmConfig), exe, PartName(ScummVmPart));
        }
        if (request.Game.Dos is { } dos)
        {
            string exe = Program(request, DosBoxPart);
            var music = new DosMusic(request.FluidSynth ? request.SoundFont : null, request.Mt32Roms, library.DosMt32.Contains(request.Game.Path));
            string? program = request.DosProgram ?? dos.Program;
            bool chosen = program is not null && library.DosPrograms.GetValueOrDefault(dos.Folder) == program;
            return (DosBox.Start(exe, dos, program, request.DosBoxConfig, music, chosen), exe, PartName(DosBoxPart));
        }
        var emulator = Emulators.WithId(system.Emulator) ?? throw new InvalidOperationException($"Roda has no program that starts {system.Name} games.");
        string found = Emulators.Find(emulator, library) ?? throw new InvalidOperationException($"{emulator.Name} is not on this PC.");
        return (Emulators.Start(emulator, found, request.Game.Path), found, emulator.Name);
    }

    public static int Pads()
    {
        using var output = Output();
        var input = Input();
        void Tell(object message)
        {
            try { lock (output) Say(output, message); }
            catch (IOException) { }   // Roda closed; standard input ends too, and with it this program
        }
        PadReader reader;
        try { reader = new PadReader(pads => Tell(new { pads }), action => Tell(new { action = action.ToString().ToLowerInvariant() })); }
        catch (DllNotFoundException e)
        {
            Console.Error.WriteLine($"No pads without SDL3.dll beside otium.exe: {e.Message}");
            return 1;
        }
        using (reader)
            while (input.ReadLine() is { } line)
                if (line == "reset") reader.Reset();
        return 0;
    }
}
