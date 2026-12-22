using System.Text.Json;
using System.Text.Json.Serialization;

namespace Otium.Engine;

/// <summary>One console game in the library.</summary>
/// <param name="Path">The game file, or for a PlayStation 3 or 4 game its folder.</param>
/// <param name="System">The console, or null when Roda cannot tell and the person has not said.</param>
/// <param name="Name">Its proper name from the checksum list, else its file name.</param>
/// <param name="Size">Bytes on disk.</param>
/// <param name="LastPlayed">When it was last started from Roda, or null.</param>
public sealed record GameEntry(string Path, GameSystem? System, string Name, long Size, DateTime? LastPlayed)
{
    /// <summary>The checksum it was named from, or null when it was not checked (a large disc, a folder game).</summary>
    public uint? Crc { get; init; }

    /// <summary>True when the name came from the checksum list, not the file name.</summary>
    public bool NamedFromList { get; init; }

    /// <summary>The game as ScummVM's detection named it, for a game ScummVM starts (3340A); null for any other.</summary>
    public ScummVmGame? ScummVm { get; init; }

    /// <summary>The DOS game, for a game DOSBox Staging starts (3670A); null for any other.</summary>
    public DosGame? Dos { get; init; }
}

/// <summary>
/// What the Games room keeps about console games, in one JSON file in the Roda folder: the folders the person chose
/// (Roda's 2801A), what Roda learnt about each file so it is read only once, the consoles the person named for files
/// Roda could not tell, the emulators and system files the person pointed at, the answer about covers, and when each game
/// was last played.
/// </summary>
public sealed class GameLibrary
{
    /// <summary>The folders searched for games (2801A: asked once, more can be added).</summary>
    [JsonPropertyName("folders")] public List<string> Folders { get; set; } = [];

    /// <summary>The console the person named for a file Roda could not tell: path to console id.</summary>
    [JsonPropertyName("named")] public Dictionary<string, string> Named { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Emulators the person pointed at, where Roda did not find them: emulator id to its program.</summary>
    [JsonPropertyName("emulators")] public Dictionary<string, string> Emulators { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The consoles' own system files the person pointed at, kept in the Roda folder (2804A).</summary>
    [JsonPropertyName("systemFiles")] public List<string> SystemFiles { get; set; } = [];

    /// <summary>The answer about fetching covers: null not asked yet, true yes, false no (E1: fetched on a yes).</summary>
    [JsonPropertyName("covers")] public bool? Covers { get; set; }

    /// <summary>When each game was last started from Roda.</summary>
    [JsonPropertyName("lastPlayed")] public Dictionary<string, DateTime> LastPlayed { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The program the person chose to start a DOS game (3671A): its folder to the program.</summary>
    [JsonPropertyName("dosPrograms")] public Dictionary<string, string> DosPrograms { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The DOS games the person switched to MT-32 music (3672A), by folder or floppy image.</summary>
    [JsonPropertyName("dosMt32")] public HashSet<string> DosMt32 { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What was learnt about each file, kept while its size and time are unchanged.</summary>
    [JsonPropertyName("known")] public Dictionary<string, KnownFile> Known { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public sealed class KnownFile
    {
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("written")] public long Written { get; set; }
        [JsonPropertyName("system")] public string? System { get; set; }
        [JsonPropertyName("crc")] public uint? Crc { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The library in this file; an empty one when the file is missing.</summary>
    public static GameLibrary Load(string file)
    {
        if (!File.Exists(file)) return new GameLibrary();
        var library = JsonSerializer.Deserialize<GameLibrary>(File.ReadAllText(file), Json) ?? new GameLibrary();
        // the dictionaries read from JSON compare names exactly; paths on Windows do not
        library.Named = new(library.Named, StringComparer.OrdinalIgnoreCase);
        library.Emulators = new(library.Emulators, StringComparer.OrdinalIgnoreCase);
        library.LastPlayed = new(library.LastPlayed, StringComparer.OrdinalIgnoreCase);
        library.DosPrograms = new(library.DosPrograms, StringComparer.OrdinalIgnoreCase);
        library.DosMt32 = new(library.DosMt32, StringComparer.OrdinalIgnoreCase);
        library.Known = new(library.Known, StringComparer.OrdinalIgnoreCase);
        return library;
    }

    /// <summary>Takes what was learnt about the files from a file of its own; when that is missing or damaged, what the
    /// library itself had is kept (Roda wrote it there before 22 Dec 2026), and the rest is learnt again.</summary>
    public void LoadKnown(string file)
    {
        if (!File.Exists(file)) return;
        try { Known = new(JsonSerializer.Deserialize<Dictionary<string, KnownFile>>(File.ReadAllText(file), Json) ?? [], StringComparer.OrdinalIgnoreCase); }
        catch (JsonException) { }
    }

    /// <summary>Writes what was learnt to its own file, so Roda alone writes the library.</summary>
    public void SaveKnown(string file) => Write(file, Known);

    /// <summary>Writes the library, by way of a second file, so a crash never leaves half a file.</summary>
    public void Save(string file) => Write(file, this);

    static void Write<T>(string file, T content)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file))!);
        string temporary = file + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(content, Json));
        File.Move(temporary, file, overwrite: true);
    }

    /// <summary>Adds a folder unless it, or a folder it is in, is there already; folders inside it are dropped.</summary>
    public bool AddFolder(string folder)
    {
        string full = Normalise(folder);
        if (Folders.Any(f => IsInside(full, Normalise(f)))) return false;
        Folders.RemoveAll(f => IsInside(Normalise(f), full));
        Folders.Add(full);
        return true;
    }

    static string Normalise(string folder) => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder));

    static bool IsInside(string path, string folder) =>
        string.Equals(path, folder, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(System.IO.Path.EndsInDirectorySeparator(folder) ? folder : folder + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
