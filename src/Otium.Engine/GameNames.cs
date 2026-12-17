using System.IO.Compression;

namespace Otium.Engine;

/// <summary>
/// A game's proper name from its file's checksum (Roda's step E1), from libretro-database's lists (CC BY-SA 4.0; the
/// credit is in THIRD-PARTY-NOTICES.md). The lists are cut down to "console, CRC32, name" by tools\Make-GameNames.ps1
/// and carried inside the engine as GameNames.tsv.gz, so naming needs no network.
/// </summary>
public static class GameNames
{
    static readonly Lazy<(Dictionary<string, Dictionary<uint, string>> Lists, HashSet<(string, long)> DosFiles)> Data = new(Load);
    static Dictionary<string, Dictionary<uint, string>> Lists => Data.Value.Lists;

    /// <summary>The proper name for this console and checksum, or null when the list has none.</summary>
    public static string? Lookup(GameSystem system, uint crc) =>
        Lists.TryGetValue(system.Id, out var list) && list.TryGetValue(crc, out var name) ? name : null;

    /// <summary>
    /// True when libretro's DOS list has a file of this name and size (3670A), so it is worth reading its checksum;
    /// a folder of Windows programs is then never read through.
    /// </summary>
    public static bool MayBeDos(string path, long size) =>
        Data.Value.DosFiles.Contains((System.IO.Path.GetFileName(path).ToUpperInvariant(), size));

    /// <summary>How many names the list holds for a console.</summary>
    public static int Count(GameSystem system) => Lists.TryGetValue(system.Id, out var list) ? list.Count : 0;

    /// <summary>
    /// The checksums a game file is looked up by: the whole file, and for a file with a copier's or an emulator's header
    /// in front (an iNES header of 16 bytes, a Super Nintendo copier header of 512), the file without it, since the
    /// lists count the game's own bytes.
    /// </summary>
    public static IReadOnlyList<uint> Checksums(string path)
    {
        using var stream = File.OpenRead(path);
        var crc = new Crc32();
        var head = new byte[512];
        int read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        int skip = 0;
        if (read >= 16 && head[0] == 'N' && head[1] == 'E' && head[2] == 'S' && head[3] == 0x1A) skip = 16;
        else if (stream.Length % 1024 == 512 && IsSnes(path)) skip = 512;

        var withoutHeader = new Crc32();
        crc.Append(head.AsSpan(0, read));
        if (skip < read) withoutHeader.Append(head.AsSpan(skip, read - skip));
        var buffer = new byte[1 << 20];
        int n;
        while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            crc.Append(buffer.AsSpan(0, n));
            withoutHeader.Append(buffer.AsSpan(0, n));
        }
        uint whole = crc.GetCurrentHashAsUInt32();
        uint bare = withoutHeader.GetCurrentHashAsUInt32();
        return skip == 0 ? [whole] : [bare, whole];
    }

    static bool IsSnes(string path) => GameSystems.Snes.Extensions.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant());

    static (Dictionary<string, Dictionary<uint, string>>, HashSet<(string, long)>) Load()
    {
        var lists = new Dictionary<string, Dictionary<uint, string>>(StringComparer.OrdinalIgnoreCase);
        var dosFiles = new HashSet<(string, long)>();
        using var resource = typeof(GameNames).Assembly.GetManifestResourceStream("Otium.Engine.GameNames.tsv.gz");
        if (resource is null) return (lists, dosFiles);
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var parts = line.Split('\t');
            if (parts.Length is not (3 or 5) || !uint.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out uint crc)) continue;
            if (!lists.TryGetValue(parts[0], out var list)) lists[parts[0]] = list = [];
            list.TryAdd(crc, parts[2]);
            if (parts.Length == 5 && long.TryParse(parts[4], out long size)) dosFiles.Add((parts[3], size));
        }
        return (lists, dosFiles);
    }
}
