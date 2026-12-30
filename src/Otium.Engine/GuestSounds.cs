using System.Buffers.Binary;
using System.Text;

namespace Otium.Engine;

/// <summary>
/// The sounds of The 7th Guest: XMI.GJD holds the music (XMIDI) and GAMWAV.GJD the recordings, each beside an .RL index of
/// 20-byte entries: a name of 12, then where the file starts and how long it is.
/// </summary>
static class GuestSounds
{
    const string Music = "XMI", Recordings = "GAMWAV";
    const int EntrySize = 20, NameSize = 12, RecordingRate = 22050;
    const int LongestRecording = RecordingRate * 60 * 60;

    public static bool IsIn(string folder) => HasPair(folder, Music) && HasPair(folder, Recordings);

    static bool HasPair(string folder, string pair) => File.Exists(Path.Combine(folder, pair + ".RL")) && File.Exists(Path.Combine(folder, pair + ".GJD"));

    public static IReadOnlyList<GameSound> List(string folder) =>
    [
        // agu* is the same music for an AdLib card, ini_* only sets up the instruments
        .. GameSounds.Readable(Entries(folder, Music).Where(e => e.Name.StartsWith("gu", StringComparison.OrdinalIgnoreCase)),
            e => Sound(e.Name, true, MidiSong.FromXmi(e.Bytes.Span).Seconds)),
        .. GameSounds.Readable(Entries(folder, Recordings), e => Sound(e.Name, false, Recorded(e.Bytes.Span).Seconds)),
    ];

    static GameSound Sound(string name, bool music, double seconds) =>
        new(name, music, Math.Round(seconds, 1), null, Path.GetFileNameWithoutExtension(name), music);

    public static object Read(string folder, string id)
    {
        foreach (var e in Entries(folder, Music)) if (e.Name == id) return MidiSong.FromXmi(e.Bytes.Span);
        foreach (var e in Entries(folder, Recordings)) if (e.Name == id) return Recorded(e.Bytes.Span);
        throw new ArgumentException($"The game has no sound '{id}'.");
    }

    static List<(string Name, Memory<byte> Bytes)> Entries(string folder, string pair)
    {
        byte[] index = File.ReadAllBytes(Path.Combine(folder, pair + ".RL")), data = File.ReadAllBytes(Path.Combine(folder, pair + ".GJD"));
        var entries = new List<(string, Memory<byte>)>();
        long left = 4L * data.Length;   // a damaged index can name the same bytes over and over
        for (int at = 0; at + EntrySize <= index.Length; at += EntrySize)
        {
            int start = BinaryPrimitives.ReadInt32LittleEndian(index.AsSpan(at + NameSize));
            int size = BinaryPrimitives.ReadInt32LittleEndian(index.AsSpan(at + NameSize + 4));
            if (start < 0 || size < 0 || (long)start + size > data.Length) continue;
            if ((left -= size) < 0) break;
            entries.Add((Encoding.Latin1.GetString(index, at, NameSize).Split('\0')[0], data.AsMemory(start, size)));
        }
        return entries;
    }

    /// <summary>A plain WAV file, or a VDX file: a header of 8, then chunks of a type, a byte, a size and two bytes on how
    /// the chunk is packed. Type 0x80 is sound; the others are pictures.</summary>
    static Recording Recorded(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith("RIFF"u8))
        {
            int data = file.IndexOf("data"u8);
            return new Recording(file[(data + 8)..].ToArray(), BinaryPrimitives.ReadInt32LittleEndian(file[24..]));
        }
        const byte soundChunk = 0x80;
        const int header = 8;
        var samples = new List<byte>();
        for (int at = header; at + header <= file.Length;)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(file[(at + 2)..]);
            var body = file.Slice(at + header, size);
            byte lengthMask = file[at + 6], lengthBits = file[at + 7];
            if (file[at] == soundChunk && lengthMask != 0) Unpack(body, lengthMask, lengthBits, samples);
            else if (file[at] == soundChunk) samples.AddRange(body);
            at += header + size;
        }
        return new Recording([.. samples], RecordingRate);
    }

    /// <summary>LZSS: a flag byte, lowest bit first, for the next eight items. 1: a byte as it is. 0: two bytes, the low
    /// bits a length less 3 and the rest how far back to copy from; both zero ends the chunk.</summary>
    static void Unpack(ReadOnlySpan<byte> packed, byte lengthMask, byte lengthBits, List<byte> output)
    {
        int start = output.Count, at = 0;
        while (at < packed.Length)
        {
            if (output.Count > LongestRecording) throw new InvalidDataException("The recording is too long.");
            int flags = packed[at++];
            for (int i = 0; i < 8 && at < packed.Length; i++, flags >>= 1)
            {
                if ((flags & 1) != 0) { output.Add(packed[at++]); continue; }
                if (at + 2 > packed.Length) return;
                int item = BinaryPrimitives.ReadUInt16LittleEndian(packed[at..]);
                at += 2;
                if (item == 0) return;
                int from = output.Count - (item >> lengthBits);
                for (int length = (item & lengthMask) + 3; length > 0; length--, from++) output.Add(from < start ? (byte)0 : output[from]);
            }
        }
    }
}
