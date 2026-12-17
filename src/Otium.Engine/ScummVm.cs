using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Otium.Engine;

/// <summary>One game ScummVM's own detection found.</summary>
/// <param name="GameId">ScummVM's qualified game id, "engine:game" ("scumm:monkey"), which starts it.</param>
/// <param name="Name">ScummVM's description of it.</param>
/// <param name="Folder">The folder its files are in.</param>
public sealed record ScummVmGame(string GameId, string Name, string Folder);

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

    /// <summary>The command line that starts one game at once in full screen, with its saves in
    /// <paramref name="saves"/>.</summary>
    public static IReadOnlyList<string> Arguments(ScummVmGame game, string saves, string config) =>
        ["--config=" + config, "--fullscreen", "--savepath=" + saves, "--path=" + game.Folder, game.GameId];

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
