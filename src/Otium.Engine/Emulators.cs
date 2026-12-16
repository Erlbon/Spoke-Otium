using System.Diagnostics;
using Microsoft.Win32;

namespace Otium.Engine;

/// <summary>
/// An emulator for a newer console that the person has on the PC (Roda's 2803A: found and started when the person has
/// it; fetching it as a part is a later step). Roda only starts it: its own settings, controllers and system files are
/// the emulator's business.
/// </summary>
/// <param name="Id">Short and stable: the key in the library file.</param>
/// <param name="Name">Its name, as the person knows it.</param>
/// <param name="ExeNames">Its program's file names on Windows.</param>
/// <param name="Arguments">The command line that starts one game at once, in full screen, without the emulator's own
/// game list: given the game's path.</param>
/// <param name="Folders">Folders it is often installed in, relative to Program Files, the user's local programs folder
/// and the root of each fixed drive.</param>
/// <param name="UninstallName">The start of its DisplayName in Windows' list of installed programs, or null when its
/// installer writes none.</param>
public sealed record Emulator(
    string Id,
    string Name,
    IReadOnlyList<string> ExeNames,
    Func<string, IReadOnlyList<string>> Arguments,
    IReadOnlyList<string> Folders,
    string? UninstallName);

public static class Emulators
{
    /// <summary>Every emulator Roda knows, each named in <see cref="GameSystem.Emulator"/>.</summary>
    public static IReadOnlyList<Emulator> All { get; } = EmulatorList.All;

    /// <summary>An emulator by its id, or null.</summary>
    public static Emulator? WithId(string? id) =>
        All.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Where the emulator's program is: the one the person pointed at if it is still there, else where Windows' list of
    /// installed programs, its App Paths, the usual folders or the winget and Scoop folders have it. Null when not found.
    /// </summary>
    public static string? Find(Emulator emulator, GameLibrary library)
    {
        if (library.Emulators.TryGetValue(emulator.Id, out var pointed) && File.Exists(pointed)) return pointed;
        return Candidates(emulator).FirstOrDefault(File.Exists);
    }

    /// <summary>Starts the game in the emulator. The process is the emulator's.</summary>
    public static Process Start(Emulator emulator, string exe, string game)
    {
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        foreach (string argument in emulator.Arguments(game)) info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new InvalidOperationException($"{emulator.Name} did not start.");
    }

    static IEnumerable<string> Candidates(Emulator emulator)
    {
        foreach (string exe in emulator.ExeNames)
        {
            if (AppPath(exe) is { } registered) yield return registered;
        }
        foreach (string folder in InstalledFolders(emulator))
            foreach (string exe in emulator.ExeNames) yield return Path.Combine(folder, exe);
        foreach (string root in Roots())
            foreach (string folder in emulator.Folders)
                foreach (string exe in emulator.ExeNames) yield return Path.Combine(root, folder, exe);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (string exe in emulator.ExeNames)
        {
            yield return Path.Combine(local, "Microsoft", "WinGet", "Links", exe);
            string scoop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "scoop", "shims", exe);
            yield return scoop;
        }
        foreach (string packages in WingetPackages(emulator)) yield return packages;
    }

    /// <summary>Program Files, the user's local programs, and the root of each fixed drive.</summary>
    static IEnumerable<string> Roots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
        foreach (var drive in DriveInfo.GetDrives())
        {
            bool ready;
            try { ready = drive.DriveType == DriveType.Fixed && drive.IsReady; }
            catch (IOException) { ready = false; }
            if (ready) yield return drive.RootDirectory.FullName;
        }
    }

    /// <summary>The folders Windows' list of installed programs gives for the emulator: its InstallLocation, and the
    /// folder of its DisplayIcon.</summary>
    static IEnumerable<string> InstalledFolders(Emulator emulator)
    {
        if (emulator.UninstallName is null) yield break;
        var found = new List<string>();
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
            foreach (string path in new[] { @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                using var key = hive.OpenSubKey(path);
                if (key is null) continue;
                foreach (string name in key.GetSubKeyNames())
                {
                    using var program = key.OpenSubKey(name);
                    if (program?.GetValue("DisplayName") is not string display
                        || !display.StartsWith(emulator.UninstallName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (program.GetValue("InstallLocation") is string location && location.Length > 0) found.Add(location.Trim('"'));
                    if (program.GetValue("DisplayIcon") is string icon && icon.Length > 0)
                    {
                        string iconFile = icon.Split(',')[0].Trim('"');
                        if (Path.GetDirectoryName(iconFile) is { Length: > 0 } iconFolder) found.Add(iconFolder);
                    }
                }
            }
        foreach (string folder in found) yield return folder;
    }

    /// <summary>A program registered under App Paths by its file name, or null.</summary>
    static string? AppPath(string exe)
    {
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var key = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exe);
            if (key?.GetValue(null) is string path && path.Length > 0) return path.Trim('"');
        }
        return null;
    }

    /// <summary>Programs winget unpacked from a zip, in its Packages folder (one folder per package and source).</summary>
    static IEnumerable<string> WingetPackages(Emulator emulator)
    {
        string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Packages");
        if (!Directory.Exists(packages)) yield break;
        string[] folders;
        try { folders = Directory.GetDirectories(packages); }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (string folder in folders)
            foreach (string exe in emulator.ExeNames)
            {
                string[] hits;
                try { hits = Directory.GetFiles(folder, exe, new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }); }
                catch (IOException) { continue; }
                foreach (string hit in hits) yield return hit;
            }
    }
}
