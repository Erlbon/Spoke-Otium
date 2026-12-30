using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Otium.Engine;

/// <summary>
/// The sounds of a SCUMM version 5 or 6 game (Monkey Island 1 on CD and 2, Fate of Atlantis, Day of the Tentacle, Sam &amp;
/// Max): GAME.000 is the index, GAME.001 and on hold the data, every byte XORed with 0x69. Both are blocks of a
/// four-letter tag and a big-endian size.
/// </summary>
sealed class ScummSounds : IDisposable
{
    const byte Key = 0x69;
    const int Header = 8;

    readonly byte[] _directory;   // the DSOU block: a count, a room for each sound, then each sound's place in its room
    readonly Dictionary<int, (FileStream File, uint Start)> _rooms = [];
    readonly List<FileStream> _files = [];
    long _read;

    /// <summary>The game's index file; null when the folder holds no such game.</summary>
    public static string? IndexFile(string folder)
    {
        byte[] tag = new byte[4];
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.000"))
            {
                using var stream = File.OpenRead(file);
                if (stream.ReadAtLeast(tag, tag.Length, throwOnEndOfStream: false) < tag.Length) continue;
                Decode(tag);
                if (Tag(tag) == "RNAM" && File.Exists(Path.ChangeExtension(file, ".001"))) return file;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public ScummSounds(string indexFile)
    {
        byte[] index = File.ReadAllBytes(indexFile);
        Decode(index);
        _directory = Blocks(index).First(b => b.Tag == "DSOU").Body.ToArray();
        string folder = Path.GetDirectoryName(indexFile)!, name = Path.GetFileNameWithoutExtension(indexFile);
        for (int disk = 1; File.Exists(Path.Combine(folder, $"{name}.{disk:000}")); disk++)
        {
            var file = File.OpenRead(Path.Combine(folder, $"{name}.{disk:000}"));
            _files.Add(file);
            // LECF holds everything; its first block, LOFF, says where each room starts
            byte[] rooms = Block(file, Header, "LOFF");
            for (int at = 1; at + 5 <= rooms.Length; at += 5)
                _rooms.TryAdd(rooms[at], (file, BinaryPrimitives.ReadUInt32LittleEndian(rooms.AsSpan(at + 1))));
        }
    }

    public void Dispose() => _files.ForEach(f => f.Dispose());

    public IReadOnlyList<GameSound> List(double shortestMusic)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(_directory);
        long most = 4 * _files.Sum(f => f.Length);   // a damaged index can name the same bytes over and over
        return
        [
            .. GameSounds.Readable(Enumerable.Range(1, Math.Max(0, count - 1)).TakeWhile(_ => _read <= most), number =>
            {
                object? sound = Read(number);
                if (sound is null) return null;
                double seconds = sound is MidiSong song ? song.Seconds : ((Recording)sound).Seconds;
                return new GameSound(number.ToString(CultureInfo.InvariantCulture), sound is MidiSong && seconds >= shortestMusic,
                    Math.Round(seconds, 1), number, null, sound is MidiSong);
            }),
        ];
    }

    public object Read(string id) =>
        (int.TryParse(id, CultureInfo.InvariantCulture, out int number) ? Read(number) : null) ?? throw new ArgumentException($"The game has no sound '{id}'.");

    /// <summary>A sound as a recording or as notes; null when the game has none by that number, or has it only for an
    /// AdLib card, a PC speaker or as a CD track.</summary>
    object? Read(int number)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(_directory);
        if (number < 0 || number >= count || !_rooms.TryGetValue(_directory[2 + number], out var room)) return null;
        uint place = BinaryPrimitives.ReadUInt32LittleEndian(_directory.AsSpan(2 + count + 4 * number));
        byte[] body = Block(room.File, room.Start + place, "SOUN");
        _read += body.Length;
        if (body.Length < Header) return null;

        if (Tag(body) == "MIDI") return MidiSong.FromScumm(body, mt32: false);
        if (Tag(body) != "SOU ") return null;
        // the same sound for each kind of sound card
        var kinds = Blocks(body.AsMemory(Header), sizeHasHeader: false).DistinctBy(b => b.Tag).ToDictionary(b => b.Tag, b => b.Body);
        return kinds.TryGetValue("SBL ", out var recorded) ? Voice(recorded.Span)
            : kinds.TryGetValue("GMD ", out var generalMidi) ? MidiSong.FromScumm(generalMidi.Span, mt32: false)
            : kinds.TryGetValue("ROL ", out var roland) ? MidiSong.FromScumm(roland.Span, mt32: true)
            : null;
    }

    /// <summary>A block of 3 bytes, then a block with one Creative Voice block: type 1, a 3-byte size, the rate as
    /// 256 - 1000000 / rate, the packing (0), the samples.</summary>
    static Recording? Voice(ReadOnlySpan<byte> body)
    {
        const int voice = Header + 3 + Header, samples = voice + 6;
        if (body.Length <= samples || body[voice] != 1 || body[voice + 5] != 0) return null;
        int size = (body[voice + 1] | body[voice + 2] << 8 | body[voice + 3] << 16) - 2;
        return new Recording(body.Slice(samples, Math.Clamp(size, 0, body.Length - samples)).ToArray(), 1_000_000 / (256 - body[voice + 4]));
    }

    static string Tag(ReadOnlySpan<byte> block) => Encoding.Latin1.GetString(block[..4]);

    static void Decode(Span<byte> bytes)
    {
        foreach (ref byte b in bytes) b ^= Key;
    }

    /// <summary>What is in the block at this place; empty when it is another kind of block.</summary>
    static byte[] Block(FileStream file, long at, string tag)
    {
        byte[] header = new byte[Header];
        if (RandomAccess.Read(file.SafeFileHandle, header, at) < Header) return [];
        Decode(header);
        long size = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4)) - Header;
        if (Tag(header) != tag || size < 0 || at + Header + size > file.Length) return [];
        byte[] body = new byte[size];
        RandomAccess.Read(file.SafeFileHandle, body, at + Header);
        Decode(body);
        return body;
    }

    static IEnumerable<(string Tag, ReadOnlyMemory<byte> Body)> Blocks(ReadOnlyMemory<byte> bytes, bool sizeHasHeader = true)
    {
        while (bytes.Length >= Header)
        {
            long size = (long)BinaryPrimitives.ReadUInt32BigEndian(bytes.Span[4..]) - (sizeHasHeader ? Header : 0);
            if (size < 0 || size > bytes.Length - Header) yield break;
            yield return (Tag(bytes.Span), bytes.Slice(Header, (int)size));
            bytes = bytes[(Header + (int)size)..];
        }
    }
}
