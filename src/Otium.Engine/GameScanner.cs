using System.IO.Enumeration;
using System.Text;

namespace Otium.Engine;

/// <summary>
/// Finds the console games in the library's folders (Roda's step E1): which console each file is for, and its proper
/// name from its checksum. What it learns is kept in the library, so a file is read again only when it changes.
/// </summary>
public static class GameScanner
{
    /// <summary>
    /// Discs larger than this are named from their file name, not their checksum: reading a DVD image of several
    /// gigabytes for a name would keep the disc busy for minutes. CD images (up to about 900 MB) and every cartridge are
    /// checked.
    /// </summary>
    public const long LargestChecked = 1L << 30;

    /// <summary>File types that may be a game whose console only the bytes, or the person, can say.</summary>
    static readonly HashSet<string> DiscTypes = new(StringComparer.OrdinalIgnoreCase) { "iso", "bin", "img", "cue", "chd", "rvz", "wia", "gcz", "cso", "zso" };

    /// <summary>
    /// Every game in the library's folders, sorted by console and name. Updates <see cref="GameLibrary.Known"/>.
    /// <paramref name="scummVm"/>, when ScummVM is on the PC, names the ScummVM games in a folder and the folders below
    /// it (<see cref="ScummVm.Detect"/>); their folders are then games, not places to look for files (3340A).
    /// A file that cannot be read is told to <paramref name="skipped"/> and left out.
    /// </summary>
    public static IReadOnlyList<GameEntry> Scan(GameLibrary library, CancellationToken cancellation = default,
        Func<string, IReadOnlyList<ScummVmGame>>? scummVm = null, Action<string>? skipped = null)
    {
        var found = new List<GameEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var away = new List<string>();
        foreach (string folder in library.Folders)
        {
            if (!Directory.Exists(folder)) { away.Add(folder); continue; }
            var scummVmGames = (scummVm?.Invoke(folder) ?? [])
                .ToLookup(g => Path.TrimEndingDirectorySeparator(g.Folder), StringComparer.OrdinalIgnoreCase);
            Walk(folder, library, found, seen, scummVmGames, skipped, cancellation);
        }
        // what was learnt about files that are gone is forgotten; a folder that is away may be on an unplugged drive
        foreach (string gone in library.Known.Keys.Where(k => !seen.Contains(k) && !away.Any(f => GameLibrary.IsInside(k, f))).ToList()) library.Known.Remove(gone);
        return found.OrderBy(g => g.System is null ? int.MaxValue : IndexOf(g.System))
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static int IndexOf(GameSystem system)
    {
        for (int i = 0; i < GameSystems.All.Count; i++) if (GameSystems.All[i] == system) return i;
        return int.MaxValue;
    }

    static void Walk(string folder, GameLibrary library, List<GameEntry> found, HashSet<string> seen,
        ILookup<string, ScummVmGame> scummVmGames, Action<string>? skipped, CancellationToken cancellation)
    {
        // a DOS game in the library's own folder is that whole folder only when no other games are below it
        string top = Path.TrimEndingDirectorySeparator(folder);
        GameEntry? topDosGame = null;
        int first = found.Count, firstBelow = first;
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            cancellation.ThrowIfCancellationRequested();
            string current = Path.TrimEndingDirectorySeparator(pending.Pop());

            if (scummVmGames.Contains(current))
            {
                seen.Add(current);
                long size = FolderSize(current);
                foreach (var game in scummVmGames[current])
                    found.Add(WithLastPlayed(new GameEntry(current, GameSystems.ScummVm, game.Name, size, null) { ScummVm = game }, library));
                continue;
            }

            if (FolderGame(current) is { } folderGame)
            {
                seen.Add(current);
                found.Add(WithLastPlayed(folderGame, library));
                continue;
            }

            string[] files, folders;
            try
            {
                files = Directory.GetFiles(current);
                folders = Directory.GetDirectories(current);
            }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }

            // a DOS game is the whole folder (3670A); its files are not games of their own
            if (DosBox.Find(current, files, library) is { } dosGame)
            {
                seen.Add(current);
                foreach (string file in files) seen.Add(file);
                if (current != top)
                {
                    found.Add(WithLastPlayed(dosGame, library));
                    continue;
                }
                topDosGame = dosGame;
            }

            var tracks = TracksOfSheets(files);
            foreach (string file in files)
            {
                cancellation.ThrowIfCancellationRequested();
                if (tracks.Contains(file)) continue;
                GameEntry? game;
                try { game = DosBox.Floppy(file, library) ?? Read(file, library); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    skipped?.Invoke($"{file} was left out: {e.Message}");
                    continue;
                }
                if (game is null) continue;
                seen.Add(file);
                found.Add(WithLastPlayed(game, library));
            }
            if (current == top) firstBelow = found.Count;
            foreach (string sub in folders)
            {
                try
                {
                    var attributes = File.GetAttributes(sub);
                    if ((attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue;
                }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                pending.Push(sub);
            }
        }

        if (topDosGame is null) return;
        if (found.Skip(firstBelow).Any(g => g.System is not null))
            topDosGame = topDosGame with { Size = topDosGame.Dos!.Program is string program && File.Exists(program) ? new FileInfo(program).Length : 0 };
        else
            found.RemoveRange(first, found.Count - first);
        found.Add(WithLastPlayed(topDosGame, library));
    }

    static GameEntry WithLastPlayed(GameEntry game, GameLibrary library) =>
        library.LastPlayed.TryGetValue(game.Path, out var when) ? game with { LastPlayed = when } : game;

    /// <summary>The files a ".cue" sheet in the folder names: its tracks, which are part of that game, not games.</summary>
    static HashSet<string> TracksOfSheets(string[] files)
    {
        var tracks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string cue in files.Where(f => f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                tracks.UnionWith(CueSheet.Files(cue));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        // a ".gdi" names its tracks one per line: "1 0 4 2352 track01.bin 0"
        foreach (string gdi in files.Where(f => f.EndsWith(".gdi", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                foreach (string line in File.ReadLines(gdi).Skip(1))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 5) tracks.Add(Path.Combine(Path.GetDirectoryName(gdi)!, parts[4].Trim('"')));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return tracks;
    }

    /// <summary>A game file: its console and name, from what was learnt before when the file is unchanged.</summary>
    static GameEntry? Read(string file, GameLibrary library)
    {
        string extension = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        if (extension.Length == 0) return null;
        bool disc = DiscTypes.Contains(extension);
        if (!disc && !GameSystems.All.Any(s => s.Extensions.Contains(extension))) return null;

        var info = new FileInfo(file);
        long written = info.LastWriteTimeUtc.Ticks;

        if (!library.Known.TryGetValue(file, out var known) || known.Size != info.Length || known.Written != written)
        {
            known = Learn(file, info.Length);
            known.Written = written;
            library.Known[file] = known;
        }

        var system = library.Named.TryGetValue(file, out var named) ? GameSystems.WithId(named) : GameSystems.WithId(known.System);
        // a ".bin" that is neither a Mega Drive game nor a disc Roda can read is some other file
        if (system is null && extension == "bin") return null;
        string? listed = system is not null && known.Crc is uint crc ? GameNames.Lookup(system, crc) : null;
        return new GameEntry(file, system, listed ?? known.Name ?? Path.GetFileNameWithoutExtension(file), info.Length, null)
        {
            Crc = known.Crc,
            NamedFromList = listed is not null,
        };
    }

    static GameLibrary.KnownFile Learn(string file, long size)
    {
        var known = new GameLibrary.KnownFile { Size = size };
        GameSystem? system = null;
        try
        {
            string extension = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
            if (AresConsoles.ForFile(file) is { } ares && extension != "bin") system = GameSystems.ForAres(ares);
            system ??= GameSystems.All.FirstOrDefault(s => s.Ares is null && s.Extensions.Contains(extension));
            system ??= DiscProbe.Probe(file);
            if (system is null && extension == "bin" && AresConsoles.ForFile(file) is { } megaDrive) system = GameSystems.ForAres(megaDrive);
            if (system is null && extension is "cso" or "zso") system = GameSystems.FromFolderNames(file) ?? GameSystems.Psp;
            system ??= DiscTypes.Contains(extension) ? GameSystems.FromFolderNames(file) : null;

            string checkedFile = extension == "cue" && DiscProbe.FirstTrack(file) is { } track ? track.File : file;
            bool compressed = extension is "chd" or "rvz" or "wia" or "gcz" or "cso" or "zso" or "wbfs" or "wux";
            if (system is not null && !compressed && File.Exists(checkedFile) && new FileInfo(checkedFile).Length <= LargestChecked)
            {
                foreach (uint crc in GameNames.Checksums(checkedFile))
                {
                    known.Crc ??= crc;
                    if (GameNames.Lookup(system, crc) is not null) { known.Crc = crc; break; }
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (IndexOutOfRangeException) { }
        known.System = system?.Id;
        return known;
    }

    /// <summary>
    /// A folder that is one game: a PlayStation 3 game (PS3_GAME\PARAM.SFO) or a PlayStation 4 game (eboot.bin and
    /// sce_sys\param.sfo). Named from its PARAM.SFO's TITLE. Null for any other folder.
    /// </summary>
    internal static GameEntry? FolderGame(string folder)
    {
        string ps3 = Path.Combine(folder, "PS3_GAME", "PARAM.SFO");
        string ps4 = Path.Combine(folder, "sce_sys", "param.sfo");
        GameSystem system;
        string sfo;
        if (File.Exists(ps3)) { system = GameSystems.PlayStation3; sfo = ps3; }
        else if (File.Exists(ps4) && File.Exists(Path.Combine(folder, "eboot.bin"))) { system = GameSystems.PlayStation4; sfo = ps4; }
        else return null;
        string name = ParamSfoTitle(sfo) ?? Path.GetFileName(folder);
        return new GameEntry(folder, system, name, FolderSize(folder), null);
    }

    /// <summary>Folder links are not followed: one that points back up would never end.</summary>
    internal static long FolderSize(string folder)
    {
        try
        {
            return new FileSystemEnumerable<long>(folder, (ref FileSystemEntry e) => e.Length,
                new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory,
                ShouldRecursePredicate = (ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0,
            }.Sum();
        }
        catch (IOException) { return 0; }
        catch (UnauthorizedAccessException) { return 0; }
    }

    /// <summary>The TITLE in a PARAM.SFO: a small table of keys and values, "\0PSF" at its start.</summary>
    internal static string? ParamSfoTitle(string file)
    {
        try
        {
            byte[] data = File.ReadAllBytes(file);
            if (data.Length < 20 || data[0] != 0 || data[1] != 'P' || data[2] != 'S' || data[3] != 'F') return null;
            int keys = BitConverter.ToInt32(data, 8), values = BitConverter.ToInt32(data, 12), count = BitConverter.ToInt32(data, 16);
            for (int i = 0; i < count; i++)
            {
                int entry = 20 + i * 16;
                if (entry + 16 > data.Length) return null;
                int keyAt = keys + BitConverter.ToUInt16(data, entry);
                int length = BitConverter.ToInt32(data, entry + 4);
                int valueAt = values + BitConverter.ToInt32(data, entry + 12);
                if (keyAt < 0 || keyAt >= data.Length) return null;
                int keyEnd = Array.IndexOf(data, (byte)0, keyAt);
                if (keyEnd < 0) return null;
                if (Encoding.ASCII.GetString(data, keyAt, keyEnd - keyAt) != "TITLE") continue;
                if (valueAt < 0 || length < 0 || (long)valueAt + length > data.Length) return null;
                string title = Encoding.UTF8.GetString(data, valueAt, length).TrimEnd('\0').Replace('\n', ' ').Trim();
                return title.Length > 0 ? title : null;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        return null;
    }
}
