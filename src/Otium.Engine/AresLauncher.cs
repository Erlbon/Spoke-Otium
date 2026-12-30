using System.Diagnostics;

namespace Otium.Engine;

/// <summary>What Roda asks for: a game, and where ares and its settings are.</summary>
/// <param name="AresExe">ares.exe. Its folder must be one ares may write to: it keeps a small file of window places
/// beside itself.</param>
/// <param name="Game">The game file.</param>
/// <param name="SettingsFile">ares's settings file, kept by Roda (its folder is made when missing).</param>
public sealed record AresStart(string AresExe, string Game, string SettingsFile)
{
    /// <summary>The console. Null: found from the game file.</summary>
    public AresConsole? Console { get; init; }

    /// <summary>System files the person pointed at; each is found by its checksum. One without a known checksum is for
    /// a console whose files ares names none for (the Saturn).</summary>
    public IReadOnlyList<string> SystemFilePaths { get; init; } = [];

    /// <summary>Where saves go; see <see cref="SaveFolders"/>. Null leaves ares's own place.</summary>
    public string? SavesFolder { get; init; }

    /// <summary>The keys. Null leaves the bindings in the settings file as they are.</summary>
    public AresKeyboardLayout? Keys { get; init; } = AresKeyboardLayout.Default;

    /// <summary>The pads on the PC, bound beside the keys (3330A); see <see cref="AresSetup.Pads"/>.</summary>
    public IReadOnlyList<ConnectedPad> Pads { get; init; } = [];

    /// <summary>Whether the PC has a sound device. Null: Windows is asked.</summary>
    public bool? HasSound { get; init; }

    /// <summary>How long ares may take to show its window.</summary>
    public TimeSpan WindowWait { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>How long after its window appears ares must still be running to count as started.</summary>
    public TimeSpan StartGrace { get; init; } = TimeSpan.FromSeconds(3);
}

/// <summary>A started game, or why it did not start.</summary>
public sealed record AresStartResult(AresSession? Session, IReadOnlyList<AresProblem> Problems)
{
    public bool Started => Session is not null;
}

/// <summary>
/// Starts a console game with ares, as the trial of 12 Dec 2026 showed Roda must (Roda's roadmap, section 3ao, step E4):
/// it writes ares's settings, names the console, starts ares in kiosk mode in a window, retries with Direct3D when
/// ares's own video driver fails, gives ares the focus, and reads ares's words to say what went wrong.
/// </summary>
public static class AresLauncher
{
    /// <summary>The video driver that ran where ares's own choice (OpenGL 3.2) crashed: a PC with no graphics card.</summary>
    public const string FallbackVideoDriver = "Direct3D 9.0";

    /// <summary>What can be known before ares starts: the files, the console, and a needed system file (2804A).</summary>
    public static IReadOnlyList<AresProblem> Check(AresStart start, out AresConsole? console, out IReadOnlyList<FoundSystemFile> systemFiles)
    {
        var problems = new List<AresProblem>();
        console = null;
        systemFiles = [];
        if (!File.Exists(start.AresExe)) problems.Add(new AresMissing(start.AresExe));
        if (!File.Exists(start.Game))
        {
            problems.Add(new GameMissing(start.Game));
            return problems;
        }

        console = start.Console ?? AresConsoles.ForFile(start.Game);
        if (console is null)
        {
            problems.Add(new ConsoleUnknown(start.Game));
            return problems;
        }

        var given = start.SystemFilePaths.Where(File.Exists).Select(p => (Path: p, Found: AresConsoles.IdentifySystemFile(p))).ToList();
        var forThis = console;
        bool checkable = console.SystemFiles.Any(f => f.Sha256 is not null);
        // nothing tells such a file's region, so the newest one is used for every region
        string? newest = checkable ? null : given.LastOrDefault(g => g.Found is null).Path;
        systemFiles =
        [
            .. given.Select(g => g.Found).OfType<FoundSystemFile>(),
            .. newest is null ? [] : console.SystemFiles.Select(f => new FoundSystemFile(forThis, f, newest)),
        ];
        if (console.NeedsSystemFile && checkable && !systemFiles.Any(f => f.Console == forThis))
        {
            var regions = console.SystemFiles.Select(f => f.Region).Distinct().ToList();
            problems.Add(new SystemFileMissing(console.Name, console.SystemFiles[0].Type, regions.Count == 1 ? regions[0] : null));
        }
        return problems;
    }

    /// <summary>ares's command line: kiosk mode (no menus, no file dialog), windowed (never full screen, Roda's 3706A), the console named.</summary>
    public static IReadOnlyList<string> Arguments(AresConsole console, string settingsFile, string game) =>
        ["--kiosk", "--system", console.Name, "--settings-file", Path.GetFullPath(settingsFile), Path.GetFullPath(game)];

    /// <summary>Whether Windows has a device to play sound on.</summary>
    public static bool WindowsHasSound()
    {
        try { return Native.waveOutGetNumDevs() > 0; }
        catch (DllNotFoundException) { return false; }
    }

    /// <summary>Checks, writes the settings, starts ares, and returns once the game is up or has failed.</summary>
    public static async Task<AresStartResult> StartAsync(AresStart start, CancellationToken cancellation = default)
    {
        var problems = Check(start, out var console, out var systemFiles);
        if (problems.Count > 0 || console is null) return new(null, problems);

        var settings = AresSettingsFile.Load(start.SettingsFile);
        new AresSetup
        {
            Keys = start.Keys,
            Pads = start.Pads,
            SavesFolder = start.SavesFolder is null ? null : SaveFolders.For(start.SavesFolder, console, start.Game),
            SystemFiles = systemFiles,
            HasSound = start.HasSound ?? WindowsHasSound(),
        }.ApplyTo(settings);
        settings.Save(start.SettingsFile);

        var first = await TryStartAsync(start, console, cancellation);
        if (first.Session is not null || !first.Crashed) return first.Result;

        // ares does not fall back by itself when its video driver fails (the trial: OpenGL 3.2 with no graphics card).
        if (settings.Get("Video/Driver") == FallbackVideoDriver) return first.Result;
        string? chosen = settings.Get("Video/Driver");
        settings.Set("Video/Driver", FallbackVideoDriver);
        settings.Save(start.SettingsFile);
        Attempt? second = null;
        try
        {
            second = await TryStartAsync(start, console, cancellation);
            return second.Result;
        }
        finally
        {
            // a retry that did not start the game must not change the driver for every game after it
            if (second?.Session is null)
            {
                if (chosen is null) settings.Remove("Video/Driver"); else settings.Set("Video/Driver", chosen);
                settings.Save(start.SettingsFile);
            }
        }
    }

    sealed record Attempt(AresSession? Session, bool Crashed, AresStartResult Result);

    static async Task<Attempt> TryStartAsync(AresStart start, AresConsole console, CancellationToken cancellation)
    {
        var info = new ProcessStartInfo(Path.GetFullPath(start.AresExe))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(start.AresExe))!,
        };
        foreach (var argument in Arguments(console, start.SettingsFile, start.Game)) info.ArgumentList.Add(argument);

        var output = new List<string>();
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.Add(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.Add(e.Data); };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var watch = Stopwatch.StartNew();
        IntPtr window = IntPtr.Zero;
        try
        {
            while (!process.HasExited && watch.Elapsed < start.WindowWait)
            {
                process.Refresh();
                window = process.MainWindowHandle;
                if (window != IntPtr.Zero) break;
                await Task.Delay(100, cancellation);
            }
            if (window != IntPtr.Zero)
            {
                Native.SetForegroundWindow(window);
                // A crash at once after the window shows is a failed start too.
                try { await process.WaitForExitAsync(cancellation).WaitAsync(start.StartGrace, cancellation); }
                catch (TimeoutException) { }
            }
        }
        catch (OperationCanceledException)
        {
            // no session exists yet to close the game
            if (!process.HasExited) process.Kill();
            process.Dispose();
            throw;
        }

        if (process.HasExited)
        {
            process.WaitForExit(); // the last output lines
            List<string> lines;
            lock (output) lines = [.. output];
            int code = process.ExitCode;
            var said = AresOutput.Read(lines);
            bool crashed = code != 0 || AresOutput.VideoFailed(lines);
            if (window != IntPtr.Zero && !crashed && said.Count == 0)
            {
                var left = new AresSession(process, console, output);
                return new(left, false, new(left, []));   // the person left the game already
            }
            IReadOnlyList<AresProblem> problems = said.Count > 0
                ? said
                : [new AresFailed(code, lines.LastOrDefault(l => l.StartsWith("error:", StringComparison.OrdinalIgnoreCase)))];
            return new(null, crashed && said.Count == 0, new(null, problems));
        }
        if (window == IntPtr.Zero)
        {
            process.Kill();
            return new(null, false, new(null, [new AresNoWindow()]));
        }

        var session = new AresSession(process, console, output);
        session.Focus();
        return new(session, false, new(session, []));
    }
}
