using Otium.Engine;

namespace Otium.Cli;

static class Program
{
    const string Help = """
        otium play <game> --ares <ares.exe> --settings <settings.bml> [options]
            Starts the game in ares, in a window, and waits until it ends. Escape leaves the game.
            --console <name>       the console, when the file does not say (see: otium consoles)
            --system-file <file>   a console's own system file; you can give more than one
            --saves <folder>       where saves go
            --no-sound             start without sound, as on a PC with no sound device
            --close-after <s>      close the game after this many seconds
            --keep-keys            leave the key bindings in the settings file as they are
        otium consoles             the consoles, their file types and whether they need a system file
        otium console <game>       which console a game file is for
        otium identify <file>      which console's system file a file is, by its checksum
        otium scan | covers | system-file | run | pads | sounds | sound
            what Roda asks for, in JSON (see docs/DEVELOPING.md)
        Exit codes: 0 the game ran, 1 it did not start, 2 wrong command.
        """;

    static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "-h" or "--help") { Console.WriteLine(Help); return args.Length == 0 ? 2 : 0; }
        try
        {
            return args[0] switch
            {
                "play" => await Play(args[1..]),
                "consoles" => Consoles(),
                "console" when args.Length == 2 => OneConsole(args[1]),
                "identify" when args.Length == 2 => Identify(args[1]),
                "scan" => RodaCommands.Scan(args[1..]),
                "covers" => await RodaCommands.Covers(args[1..]),
                "system-file" => RodaCommands.SystemFile(args[1..]),
                "run" => await RodaCommands.Run(),
                "pads" => RodaCommands.Pads(),
                "sounds" => RodaCommands.Sounds(args[1..]),
                "sound" => RodaCommands.OneSound(args[1..]),
                _ => Wrong($"Not a command: {string.Join(' ', args)}"),
            };
        }
        catch (ArgumentException e) { return Wrong(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or IndexOutOfRangeException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    static int Wrong(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("otium help lists the commands.");
        return 2;
    }

    static int Consoles()
    {
        foreach (var c in AresConsoles.All)
        {
            string types = c.Extensions.Count == 0 ? "(named only)" : string.Join(", ", c.Extensions.Select(e => "." + e));
            string needs = c.NeedsSystemFile ? "  needs a system file" : "";
            Console.WriteLine($"{c.Name,-22} {types}{needs}");
        }
        return 0;
    }

    static int OneConsole(string game)
    {
        var console = AresConsoles.ForFile(game);
        Console.WriteLine(console?.Name ?? "not known");
        return console is null ? 1 : 0;
    }

    static int Identify(string file)
    {
        var found = AresConsoles.IdentifySystemFile(file);
        Console.WriteLine(found is null ? "not a system file that ares knows" : $"{found.Console.Name}, {found.File.Type} ({found.File.Region})");
        return found is null ? 1 : 0;
    }

    static async Task<int> Play(string[] args)
    {
        if (args.Length == 0) return Wrong("play needs a game file.");
        string game = args[0];
        string? ares = null, settings = null, saves = null;
        AresConsole? console = null;
        var systemFiles = new List<string>();
        bool? sound = null;
        bool keepKeys = false;
        double? closeAfter = null;
        for (int i = 1; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value.");
            switch (args[i])
            {
                case "--ares": ares = Next(); break;
                case "--settings": settings = Next(); break;
                case "--saves": saves = Next(); break;
                case "--console":
                    string name = Next();
                    console = AresConsoles.Named(name) ?? throw new ArgumentException($"ares has no console called '{name}'.");
                    break;
                case "--system-file": systemFiles.Add(Next()); break;
                case "--no-sound": sound = false; break;
                case "--keep-keys": keepKeys = true; break;
                case "--close-after":
                    closeAfter = double.TryParse(Next(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) && value > 0
                        ? value : throw new ArgumentException("--close-after needs a number of seconds above 0.");
                    break;
                default: throw new ArgumentException($"Not an option: {args[i]}");
            }
        }
        if (ares is null || settings is null) return Wrong("play needs --ares and --settings.");

        var start = new AresStart(ares, game, settings)
        {
            Console = console,
            SystemFilePaths = systemFiles,
            SavesFolder = saves,
            HasSound = sound,
            Keys = keepKeys ? null : AresKeyboardLayout.Default,
        };
        var started = System.Diagnostics.Stopwatch.StartNew();
        var result = await AresLauncher.StartAsync(start);
        if (!result.Started)
        {
            foreach (var problem in result.Problems) Console.WriteLine($"not started: {problem.Text}");
            return 1;
        }
        var session = result.Session!;
        Console.WriteLine($"started: {session.Console.Name} in {started.Elapsed.TotalSeconds:0.0} s, focus {(session.HasFocus ? "on the game" : "elsewhere")}");
        foreach (var w in session.Windows) Console.WriteLine($"  window 0x{w:X}");

        AresEnd end;
        if (closeAfter is double seconds)
        {
            var done = await Task.WhenAny(session.Ended, Task.Delay(TimeSpan.FromSeconds(seconds)));
            end = done == session.Ended ? await session.Ended : await session.CloseAsync(TimeSpan.FromSeconds(6));
        }
        else end = await session.Ended;

        string how = end.Killed ? "ended by force" : end.ClosedByRoda ? "closed" : "left by the player";
        Console.WriteLine($"ended: {how}, exit code {end.ExitCode}");
        foreach (var problem in end.Problems) Console.WriteLine($"  {problem.Text}");
        return 0;
    }
}
