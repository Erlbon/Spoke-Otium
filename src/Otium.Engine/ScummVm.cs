using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Otium.Engine;

/// <summary>One game ScummVM's own detection found.</summary>
/// <param name="GameId">ScummVM's qualified game id, "engine:game" ("scumm:monkey"), which starts it.</param>
/// <param name="Name">ScummVM's description of it.</param>
/// <param name="Folder">The folder its files are in.</param>
public sealed record ScummVmGame(string GameId, string Name, string Folder);

/// <summary>How ScummVM plays a game's MIDI music (Roda's 3380A-3382A).</summary>
/// <param name="FluidSynth">True: General MIDI music goes through the FluidSynth built into ScummVM. False: ScummVM's own
/// choice, which on Windows is Windows' own synth.</param>
/// <param name="SoundFont">A SoundFont file of the person's own for FluidSynth; null for the one inside ScummVM.</param>
/// <param name="Mt32Roms">The folder with the person's MT-32 (or CM-32L) ROM files; null when there are none.</param>
public sealed record ScummVmMusic(bool FluidSynth, string? SoundFont, string? Mt32Roms);

/// <summary>
/// ScummVM (Roda's 3340A): a Spokes part of its own, like ares, which Roda never ships. Its games are folders of files,
/// so ScummVM's own detection names them, and Roda starts them with it. The command line was read in ScummVM 2026.4.0's
/// base/commandLine.cpp; it was not tried by running ScummVM yet.
/// </summary>
public static class ScummVm
{
    /// <summary>The longest a detection may take before Roda gives up on it.</summary>
    public static readonly TimeSpan DetectTimeout = TimeSpan.FromMinutes(2);

    // detectGames: a heading, a dashed line, then one "%-30s %-58s %s" row per game: id, description, full path
    static readonly Regex Row = new(@"^(\S+:\S+)\s+(.*?)\s+([A-Za-z]:\\.*|\\\\.*)$", RegexOptions.CultureInvariant);

    /// <summary>The games in the output of <c>scummvm --detect</c>; empty when it found none.</summary>
    public static IReadOnlyList<ScummVmGame> ParseDetect(string output)
    {
        var games = new List<ScummVmGame>();
        bool table = false;
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (!table)
            {
                table = line.StartsWith("-----", StringComparison.Ordinal);
                continue;
            }
            var m = Row.Match(line);
            if (m.Success) games.Add(new(m.Groups[1].Value, m.Groups[2].Value.Trim(), Path.TrimEndingDirectorySeparator(m.Groups[3].Value.Trim())));
        }
        return games;
    }

    /// <summary>Asks ScummVM which games are in a folder and the folders below it. Its settings file is
    /// <paramref name="config"/>, so it writes nothing of its own elsewhere.</summary>
    public static IReadOnlyList<ScummVmGame> Detect(string exe, string folder, string config)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        foreach (string argument in new[] { "--config=" + config, "--detect", "--recursive", "--path=" + folder }) info.ArgumentList.Add(argument);
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("ScummVM did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(DetectTimeout))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"ScummVM took longer than {DetectTimeout.TotalMinutes:0} minutes to look through {folder}.");
        }
        return ParseDetect(output.Result);
    }

    /// <summary>The command line that starts one game at once in a window (ScummVM's --no-fullscreen forces it, Roda's
    /// 3706A), with its saves in <paramref name="saves"/>.</summary>
    public static IReadOnlyList<string> Arguments(ScummVmGame game, string saves, string config) =>
        ["--config=" + config, "--no-fullscreen", "--savepath=" + saves, "--path=" + game.Folder, game.GameId];

    /// <summary>True when the folder holds a pair of ROM files ScummVM's MT-32 emulator can use: the MT-32's or the CM-32L's
    /// control and PCM ROMs (the names ScummVM's audio documentation gives).</summary>
    public static bool HasMt32Roms(string folder) =>
        (File.Exists(Path.Combine(folder, "MT32_CONTROL.ROM")) && File.Exists(Path.Combine(folder, "MT32_PCM.ROM")))
        || (File.Exists(Path.Combine(folder, "CM32L_CONTROL.ROM")) && File.Exists(Path.Combine(folder, "CM32L_PCM.ROM")));

    // The [scummvm] keys Roda owns for the music; ScummVM's own defaults hold for any key left out (base/commandLine.cpp).
    static readonly string[] MusicKeys = ["music_driver", "gm_device", "mt32_device", "soundfont", "extrapath"];

    /// <summary>The music lines for ScummVM's settings file. With FluidSynth and no MT-32 ROMs every game that has MIDI
    /// music plays it through FluidSynth, MT-32 music turned into General MIDI by ScummVM. With the ROMs the device is
    /// left to ScummVM, so a game written for the MT-32 gets the emulator and a General MIDI game gets FluidSynth.</summary>
    public static IReadOnlyDictionary<string, string> MusicSettings(ScummVmMusic music)
    {
        var keys = new Dictionary<string, string>();
        if (music.FluidSynth)
        {
            keys["gm_device"] = "fluidsynth";
            if (music.Mt32Roms is null) keys["music_driver"] = "fluidsynth";
            if (music.SoundFont is not null) keys["soundfont"] = music.SoundFont;
        }
        if (music.Mt32Roms is not null)
        {
            keys["mt32_device"] = "mt32";
            keys["extrapath"] = music.Mt32Roms;
        }
        return keys;
    }

    /// <summary>The settings file's text with Roda's music keys in its [scummvm] part set to <paramref name="music"/>
    /// and the ones it does not use taken out; every other line stays as ScummVM wrote it.</summary>
    public static string WithMusic(string ini, ScummVmMusic music)
    {
        var wanted = MusicSettings(music);
        var lines = new List<string>(ini.Replace("\r\n", "\n").Split('\n'));
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        int start = lines.FindIndex(l => l.Trim().Equals("[scummvm]", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            lines.InsertRange(0, lines.Count == 0 ? ["[scummvm]"] : ["[scummvm]", ""]);
            start = 0;
        }
        int end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        for (int i = end - 1; i > start; i--)
        {
            int eq = lines[i].IndexOf('=');
            if (eq > 0 && MusicKeys.Contains(lines[i][..eq].Trim(), StringComparer.OrdinalIgnoreCase)) { lines.RemoveAt(i); end--; }
        }
        lines.InsertRange(start + 1, wanted.Select(k => k.Key + "=" + k.Value));
        return string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>Writes the music lines into ScummVM's settings file, making the file when it is not there yet.</summary>
    public static void WriteMusic(string config, ScummVmMusic music)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        string before = File.Exists(config) ? File.ReadAllText(config) : "";
        string after = WithMusic(before, music);
        if (after != before) File.WriteAllText(config, after);
    }

    /// <summary>Starts the game in ScummVM. The process is ScummVM's.</summary>
    public static Process Start(string exe, ScummVmGame game, string saves, string config)
    {
        Directory.CreateDirectory(saves);
        Directory.CreateDirectory(Path.GetDirectoryName(config)!);
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        foreach (string argument in Arguments(game, saves, config)) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new InvalidOperationException("ScummVM did not start.");
    }
}
