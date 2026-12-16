using System.Text;

namespace Otium.Engine;

/// <summary>
/// Tells which console a disc image is for from its own bytes: ".iso", ".bin", ".img", a ".cue" sheet's first track, and
/// the disc header that ".rvz", ".wia" and ".gcz" keep near their start. Null when the bytes do not say.
///
/// The marks: GameCube and Wii discs carry a magic number in their header (0xC2339F3D at 0x1C, 0x5D1C9EA3 at 0x18); an
/// Xbox disc has "MICROSOFT*XBOX*MEDIA" where its file system starts, an Xbox 360 disc the same further in; Sega's CDs
/// start with "SEGA SEGASATURN", "SEGADISCSYSTEM" or "SEGA SEGAKATANA"; Sony's discs are ISO 9660 with "PSP GAME" or
/// "PLAYSTATION" as the system name, and a PlayStation 2 disc's SYSTEM.CNF says "BOOT2" where a PlayStation one says
/// "BOOT".
/// </summary>
public static class DiscProbe
{
    static readonly byte[] GameCubeMagic = [0xC2, 0x33, 0x9F, 0x3D];
    static readonly byte[] WiiMagic = [0x5D, 0x1C, 0x9E, 0xA3];
    static readonly byte[] XboxMedia = "MICROSOFT*XBOX*MEDIA"u8.ToArray();
    static readonly byte[] RawSync = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];

    /// <summary>Where an Xbox disc's file system starts: a cut-down image, and a whole one.</summary>
    static readonly long[] XboxOffsets = [0x10000, 0x18310000];

    /// <summary>Where an Xbox 360 disc's file system starts (two disc layouts).</summary>
    static readonly long[] Xbox360Offsets = [0xFDA0000, 0x2090000];

    public static GameSystem? Probe(string path)
    {
        string extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        try
        {
            return extension switch
            {
                "cue" => ProbeCue(path),
                "rvz" or "wia" or "gcz" => ProbeNintendoContainer(path),
                "iso" or "bin" or "img" => ProbeImage(path, CueSector.Unknown),
                _ => null,
            };
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>The sector layout a ".cue" names for its first track.</summary>
    internal enum CueSector { Unknown, Cooked2048, Raw2352 }

    /// <summary>The first data file a ".cue" sheet names, with its sector layout; null when it names none.</summary>
    internal static (string File, CueSector Sector)? FirstTrack(string cuePath)
    {
        string? file = null;
        foreach (string raw in File.ReadLines(cuePath))
        {
            string line = raw.Trim();
            if (file is null && line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase))
            {
                int first = line.IndexOf('"'), last = line.LastIndexOf('"');
                file = first >= 0 && last > first ? line[(first + 1)..last] : line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);
                if (file is null) return null;
                file = Path.Combine(Path.GetDirectoryName(cuePath) ?? "", file);
            }
            else if (file is not null && line.StartsWith("TRACK ", StringComparison.OrdinalIgnoreCase))
            {
                var sector = line.Contains("/2352", StringComparison.Ordinal) ? CueSector.Raw2352
                    : line.Contains("/2048", StringComparison.Ordinal) ? CueSector.Cooked2048 : CueSector.Unknown;
                return (file, sector);
            }
        }
        return file is null ? null : (file, CueSector.Unknown);
    }

    static GameSystem? ProbeCue(string path)
    {
        var track = FirstTrack(path);
        return track is { } t && File.Exists(t.File) ? ProbeImage(t.File, t.Sector) : null;
    }

    static GameSystem? ProbeNintendoContainer(string path)
    {
        using var stream = File.OpenRead(path);
        var head = Read(stream, 0, 0x400);
        if (IndexOf(head, WiiMagic) >= 0) return GameSystems.Wii;
        if (IndexOf(head, GameCubeMagic) >= 0) return GameSystems.GameCube;
        return null;
    }

    static GameSystem? ProbeImage(string path, CueSector sector)
    {
        using var stream = File.OpenRead(path);
        var head = Read(stream, 0, 0x40);
        if (Matches(head, 0x1C, GameCubeMagic)) return GameSystems.GameCube;
        if (Matches(head, 0x18, WiiMagic)) return GameSystems.Wii;
        foreach (long offset in XboxOffsets)
            if (Matches(Read(stream, offset, XboxMedia.Length), 0, XboxMedia)) return GameSystems.Xbox;
        foreach (long offset in Xbox360Offsets)
            if (Matches(Read(stream, offset, XboxMedia.Length), 0, XboxMedia)) return GameSystems.Xbox360;

        var layout = Layout(head, sector);
        var first = ReadSector(stream, layout, 0, 32);
        string start = Encoding.ASCII.GetString(first);
        if (start.StartsWith("SEGA SEGASATURN", StringComparison.Ordinal)) return GameSystems.Saturn;
        if (start.StartsWith("SEGADISCSYSTEM", StringComparison.Ordinal)) return GameSystems.MegaCD;
        if (start.StartsWith("SEGA SEGAKATANA", StringComparison.Ordinal)) return GameSystems.Dreamcast;

        return ProbeIso9660(stream, layout);
    }

    /// <summary>How the image's sectors are laid out: 2048 bytes of data each, or 2352 raw bytes with the data at 16
    /// (mode 1) or 24 (mode 2).</summary>
    internal readonly record struct SectorLayout(int Size, int DataOffset);

    static SectorLayout Layout(byte[] head, CueSector sector)
    {
        bool raw = sector == CueSector.Raw2352 || (sector == CueSector.Unknown && Matches(head, 0, RawSync));
        if (!raw) return new(2048, 0);
        // byte 15 of a raw sector is its mode
        return new(2352, head.Length > 15 && head[15] == 2 ? 24 : 16);
    }

    static byte[] ReadSector(Stream stream, SectorLayout layout, long sector, int count) =>
        Read(stream, sector * layout.Size + layout.DataOffset, count);

    static GameSystem? ProbeIso9660(Stream stream, SectorLayout layout)
    {
        var pvd = ReadSector(stream, layout, 16, 2048);
        if (pvd.Length < 190 || pvd[0] != 1 || Encoding.ASCII.GetString(pvd, 1, 5) != "CD001") return null;
        string systemName = Encoding.ASCII.GetString(pvd, 8, 32).Trim();
        if (systemName.StartsWith("PSP GAME", StringComparison.Ordinal)) return GameSystems.Psp;

        uint rootSector = BitConverter.ToUInt32(pvd, 156 + 2);
        uint rootSize = BitConverter.ToUInt32(pvd, 156 + 10);
        var root = ReadDirectory(stream, layout, rootSector, rootSize);
        if (root.ContainsKey("UMD_DATA.BIN") || root.ContainsKey("PSP_GAME")) return GameSystems.Psp;
        if (root.ContainsKey("PS3_DISC.SFB")) return GameSystems.PlayStation3;
        if (root.TryGetValue("SYSTEM.CNF", out var cnf))
        {
            string text = Encoding.ASCII.GetString(ReadSector(stream, layout, cnf.Sector, (int)Math.Min(cnf.Size, 2048)));
            if (text.Contains("BOOT2", StringComparison.OrdinalIgnoreCase)) return GameSystems.PlayStation2;
            if (text.Contains("BOOT", StringComparison.OrdinalIgnoreCase)) return GameSystems.PlayStation;
        }
        if (systemName.StartsWith("PLAYSTATION", StringComparison.Ordinal)) return GameSystems.PlayStation;
        return null;
    }

    /// <summary>The names in one ISO 9660 directory (upper case, without ";1"), with where each starts and its size.</summary>
    static Dictionary<string, (uint Sector, uint Size)> ReadDirectory(Stream stream, SectorLayout layout, uint sector, uint size)
    {
        var names = new Dictionary<string, (uint, uint)>(StringComparer.OrdinalIgnoreCase);
        int sectors = (int)Math.Min((size + 2047) / 2048, 16);
        for (int s = 0; s < sectors; s++)
        {
            var data = ReadSector(stream, layout, sector + s, 2048);
            int at = 0;
            while (at < data.Length)
            {
                int length = data[at];
                if (length == 0 || at + length > data.Length) break;
                int nameLength = data[at + 32];
                if (nameLength > 0 && at + 33 + nameLength <= data.Length)
                {
                    string name = Encoding.ASCII.GetString(data, at + 33, nameLength);
                    int semicolon = name.IndexOf(';');
                    if (semicolon >= 0) name = name[..semicolon];
                    names[name.TrimEnd('.')] = (BitConverter.ToUInt32(data, at + 2), BitConverter.ToUInt32(data, at + 10));
                }
                at += length;
            }
        }
        return names;
    }

    static byte[] Read(Stream stream, long offset, int count)
    {
        if (offset < 0 || offset >= stream.Length) return [];
        stream.Position = offset;
        var buffer = new byte[(int)Math.Min(count, stream.Length - offset)];
        stream.ReadExactly(buffer);
        return buffer;
    }

    static bool Matches(byte[] data, int at, byte[] expected) =>
        data.Length >= at + expected.Length && data.AsSpan(at, expected.Length).SequenceEqual(expected);

    static int IndexOf(byte[] data, byte[] expected) => data.AsSpan().IndexOf(expected);
}
