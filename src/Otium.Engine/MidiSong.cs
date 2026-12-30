using System.Buffers.Binary;

namespace Otium.Engine;

/// <summary>One of a game's pieces of music as notes any General MIDI synthesiser plays.</summary>
sealed class MidiSong
{
    readonly record struct Event(int Tick, int Order, byte[] Bytes);

    const byte NoteOff = 0x80, NoteOn = 0x90, Controller = 0xB0, ProgramChange = 0xC0, Pressure = 0xD0, Message = 0xF0, Meta = 0xFF;
    const byte Tempo = 0x51, EndOfTrack = 0x2F, PercussionChannel = 9;
    const int DefaultTempo = 500_000;

    /// <summary>No piece in these games comes near it; a damaged or made-up file could be any size.</summary>
    const int LargestTrack = 1 << 20;

    readonly List<Event> _events = [];
    readonly int _ticksPerQuarter;
    int _end;

    MidiSong(int ticksPerQuarter) => _ticksPerQuarter = ticksPerQuarter;

    void Add(int tick, params byte[] bytes) => _events.Add(new(tick, _events.Count, bytes));

    IEnumerable<Event> InOrder => _events.OrderBy(e => e.Tick).ThenBy(e => e.Order);

    public double Seconds
    {
        get
        {
            double seconds = 0;
            int tick = 0, tempo = DefaultTempo;
            foreach (var e in InOrder.Where(e => e.Bytes[0] == Meta))
            {
                seconds += Length(e.Tick - tick, tempo);
                tick = e.Tick;
                tempo = e.Bytes[3] << 16 | e.Bytes[4] << 8 | e.Bytes[5];
            }
            return _events.Count == 0 ? 0 : seconds + Length(_end - tick, tempo);
        }
    }

    double Length(int ticks, int tempo) => (double)ticks * tempo / _ticksPerQuarter / 1_000_000;

    /// <summary>The piece as a standard MIDI file with one track.</summary>
    public byte[] ToFile()
    {
        var track = new List<byte>();
        int tick = 0;
        foreach (var e in InOrder)
        {
            AddNumber(track, e.Tick - tick);
            track.AddRange(e.Bytes);
            tick = e.Tick;
        }
        AddNumber(track, _end - tick);
        track.AddRange([Meta, EndOfTrack, 0]);

        byte[] file = new byte[22 + track.Count];
        "MThd"u8.CopyTo(file);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(4), 6);
        BinaryPrimitives.WriteInt16BigEndian(file.AsSpan(10), 1);
        BinaryPrimitives.WriteInt16BigEndian(file.AsSpan(12), (short)_ticksPerQuarter);
        "MTrk"u8.CopyTo(file.AsSpan(14));
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(18), track.Count);
        track.CopyTo(file, 22);
        return file;
    }

    /// <summary>MIDI's own way of writing a number: seven bits a byte, the high bit set on all but the last.</summary>
    static void AddNumber(List<byte> bytes, int value)
    {
        for (int shift = 21; shift > 0; shift -= 7)
            if (value >> shift != 0) bytes.Add((byte)(value >> shift & 0x7F | 0x80));
        bytes.Add((byte)(value & 0x7F));
    }

    ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        readonly ReadOnlySpan<byte> _bytes = bytes;
        int _at;

        public readonly bool More => _at < _bytes.Length;
        public readonly byte Peek => _bytes[_at];
        public byte Next() => _bytes[_at++];

        public ReadOnlySpan<byte> Take(int count)
        {
            var taken = _bytes.Slice(_at, count);
            _at += count;
            return taken;
        }

        public int Number()
        {
            int value = 0;
            byte b;
            do
            {
                b = Next();
                value = value << 7 | b & 0x7F;
            }
            while ((b & 0x80) != 0);
            return value;
        }
    }

    /// <summary>
    /// The first track of the MIDI file in a SCUMM sound. The later games set up their instruments with plain program
    /// changes, the older ones with a message of iMUSE's own (F0 .. 7D 00): the channel, then a part's settings as pairs of
    /// half bytes. iMUSE's other messages (jumps, hooks, markers) steer the music while the game runs; here it plays
    /// straight through. Null when there is no MIDI file in it.
    /// </summary>
    public static MidiSong? FromScumm(ReadOnlySpan<byte> sound, bool mt32)
    {
        int start = sound.IndexOf("MThd"u8);
        if (start < 0 || !sound[(start + 14)..].StartsWith("MTrk"u8)) return null;
        short ticksPerQuarter = BinaryPrimitives.ReadInt16BigEndian(sound[(start + 12)..]);
        if (ticksPerQuarter <= 0) return null;
        var song = new MidiSong(ticksPerQuarter);
        int size = BinaryPrimitives.ReadInt32BigEndian(sound[(start + 18)..]);
        var track = sound[(start + 22)..];
        if (Math.Min(size, track.Length) > LargestTrack) return null;
        var reader = new Reader(track[..Math.Min(size, track.Length)]);
        bool[] percussion = new bool[16];
        byte Program(int program) => mt32 ? Mt32ToGeneralMidi[program & 0x7F] : (byte)(program & 0x7F);

        int tick = 0;
        byte status = 0;
        while (reader.More)
        {
            tick += reader.Number();
            if ((reader.Peek & 0x80) != 0) status = reader.Next();
            if (status == Meta)
            {
                byte type = reader.Next();
                var data = reader.Take(reader.Number());
                if (type == Tempo) song.Add(tick, [Meta, Tempo, 3, .. data]);
                if (type == EndOfTrack) break;
            }
            else if (status >= Message)
            {
                var part = reader.Take(reader.Number());
                if (part.Length < 19 || part[0] != 0x7D || part[1] != 0) continue;
                byte channel = (byte)(part[2] & 0x0F);
                percussion[channel] = (Setting(part, 4) & 0x80) != 0;
                if (percussion[channel]) continue;
                song.Add(tick, (byte)(ProgramChange | channel), Program(Setting(part, 7)));
                song.Add(tick, (byte)(Controller | channel), 7, (byte)(Setting(part, 2) & 0x7F));
                song.Add(tick, (byte)(Controller | channel), 10, (byte)Math.Clamp((sbyte)Setting(part, 3) + 64, 0, 127));
            }
            else
            {
                byte kind = (byte)(status & 0xF0), channel = (byte)(status & 0x0F), first = reader.Next();
                byte to = (byte)(kind | (percussion[channel] ? PercussionChannel : channel));
                if (kind == ProgramChange) song.Add(tick, to, Program(first));
                else if (kind == Pressure) song.Add(tick, to, first);
                else song.Add(tick, to, first, reader.Next());
            }
        }
        song._end = tick;
        return song;
    }

    static int Setting(ReadOnlySpan<byte> part, int index) => (part[3 + 2 * index] & 0x0F) << 4 | part[4 + 2 * index] & 0x0F;

    /// <summary>The first piece in an XMIDI file: 120 ticks a second, a delay is a row of bytes below 0x80 added up, and a
    /// note carries its length instead of having an end of its own.</summary>
    public static MidiSong FromXmi(ReadOnlySpan<byte> file)
    {
        var song = new MidiSong(60);   // at the default tempo, 120 ticks a second
        int start = file.IndexOf("EVNT"u8) + 8;
        int size = BinaryPrimitives.ReadInt32BigEndian(file[(start - 4)..]);
        if (size > LargestTrack) throw new InvalidDataException("The piece is too long.");
        var reader = new Reader(file.Slice(start, size));
        int tick = 0;
        while (reader.More)
        {
            if (reader.Peek < 0x80) { tick += reader.Next(); continue; }
            byte status = reader.Next(), kind = (byte)(status & 0xF0);
            if (status == Meta)
            {
                byte type = reader.Next();
                reader.Take(reader.Number());
                if (type == EndOfTrack) break;
            }
            else if (kind == Message) reader.Take(reader.Number());
            else if (kind is ProgramChange or Pressure) song.Add(tick, status, reader.Next());
            else if (kind == NoteOn)
            {
                byte note = reader.Next(), force = reader.Next();
                int off = tick + reader.Number();
                song.Add(tick, status, note, force);
                song.Add(off, (byte)(NoteOff | status & 0x0F), note, 0);
                song._end = Math.Max(song._end, off);
            }
            else song.Add(tick, status, reader.Next(), reader.Next());
        }
        song._end = Math.Max(song._end, tick);
        return song;
    }

    /// <summary>For each of the MT-32's 128 factory sounds, the General MIDI sound nearest to it.</summary>
    static ReadOnlySpan<byte> Mt32ToGeneralMidi =>
    [
        0, 1, 0, 4, 5, 4, 5, 3,                   // pianos
        16, 17, 18, 16, 19, 19, 20, 21,           // organs, accordion
        6, 6, 6, 7, 7, 7, 8, 8,                   // harpsichords, clavinets, celestas
        62, 63, 62, 63, 38, 39, 38, 39,           // synth brass, synth bass
        88, 89, 52, 98, 97, 99, 14, 85,           // fantasy, harmo pan, chorale, glasses, soundtrack, atmosphere, warm bell, funny vox
        112, 96, 68, 102, 81, 87, 112, 80,        // echo bell, ice rain, oboe 2001, echo pan, doctor solo, schooldaze, bell singer, square wave
        48, 48, 49, 45, 40, 40, 42, 42,           // string sections, pizzicato, violins, cellos
        43, 46, 46, 24, 25, 27, 28, 104,          // contrabass, harps, guitars, sitar
        32, 32, 33, 34, 36, 37, 35, 35,           // basses
        73, 73, 72, 72, 74, 75, 64, 65,           // flutes, piccolos, recorder, pan pipes, saxophones
        66, 67, 71, 71, 68, 69, 70, 22,           // saxophones, clarinets, oboe, English horn, bassoon, harmonica
        56, 59, 57, 57, 60, 60, 58, 61,           // trumpets, trombones, French horns, tuba, brass section
        61, 11, 11, 12, 14, 9, 14, 13,            // brass section, vibraphones, synth mallet, wind bell, glockenspiel, tubular bell, xylophone
        12, 107, 111, 77, 78, 78, 76, 121,        // marimba, koto, sho, shakuhachi, whistles, bottle blow, breath pipe
        47, 117, 117, 118, 118, 116, 115, 119,    // timpani, melodic tom, deep snare, electric drums, taiko, taiko rim, cymbal
        115, 112, 55, 124, 123, 0, 98, 97,        // castanets, triangle, orchestra hit, telephone, bird, one note jam, water bells, jungle tune
    ];
}
