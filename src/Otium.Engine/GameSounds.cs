using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using NVorbis;

namespace Otium.Engine;

/// <summary>One piece of music or one sound effect in a game's own files.</summary>
/// <param name="Id">What <see cref="GameSounds.Prepare"/> finds it by; the same every time for the same game.</param>
/// <param name="Music">Music, or a sound effect.</param>
/// <param name="Seconds">How long it is; null when only playing it tells.</param>
/// <param name="Number">The game's own number for it, where that is all it has.</param>
/// <param name="Name">The game's own name for it, where it has one.</param>
/// <param name="Midi">Notes for a synthesiser, not a recording: it needs FluidSynth and a SoundFont.</param>
public sealed record GameSound(string Id, bool Music, double? Seconds, int? Number, string? Name, bool Midi);

/// <summary>
/// The music and sound effects of a ScummVM game, listed from the game's own files with nothing unpacked, and one of
/// them made into a file Windows plays when it is asked for. Reads LucasArts' SCUMM version 5 and 6 games and The 7th
/// Guest. The formats are facts read from ScummVM's source; none of its code is in here. The game's folder is only read.
/// </summary>
public static partial class GameSounds
{
    /// <summary>The games do not say which of their notes are music; a shorter piece is taken for an effect.</summary>
    const double ShortestMusic = 20;

    [GeneratedRegex(@"^track0*(\d+)\.(ogg|mp3|flac|wav)$", RegexOptions.IgnoreCase)]
    private static partial Regex CdTrack();

    /// <summary>True when the folder holds a game whose sounds can be listed.</summary>
    public static bool CanRead(string folder) => ScummSounds.IndexFile(folder) is not null || GuestSounds.IsIn(folder);

    public static IReadOnlyList<GameSound> List(string folder)
    {
        // a sound whose length rounds to nothing is a placeholder
        return [.. All(folder).Where(s => s.Seconds is not 0)];
    }

    static IEnumerable<GameSound> All(string folder)
    {
        if (ScummSounds.IndexFile(folder) is not { } index) return GuestSounds.List(folder);
        var tracks = Readable(CdTracks(folder), t => new GameSound(Path.GetFileName(t.File), true, OggSeconds(t.File), t.Number, null, false));
        using var scumm = new ScummSounds(index);
        return [.. tracks, .. scumm.List(ShortestMusic)];
    }

    /// <summary>The sounds that can be read; a damaged one is left out, so it does not take the others with it.</summary>
    internal static IEnumerable<GameSound> Readable<T>(IEnumerable<T> items, Func<T, GameSound?> read)
    {
        foreach (T item in items)
        {
            GameSound? sound;
            try { sound = read(item); }
            catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidDataException or IOException or UnauthorizedAccessException) { continue; }
            if (sound is { Seconds: null or (>= 0 and < double.PositiveInfinity) }) yield return sound;
        }
    }

    /// <summary>The file to play: a recording the game keeps as a file of its own, or <paramref name="wav"/>, written now.</summary>
    /// <param name="fluidSynth">libfluidsynth-3.dll; needed for a sound that is <see cref="GameSound.Midi"/>.</param>
    public static string Prepare(string folder, string id, string wav, string? fluidSynth, string? soundFont)
    {
        object sound;
        if (ScummSounds.IndexFile(folder) is not { } index) sound = GuestSounds.Read(folder, id);
        else if (CdTracks(folder).FirstOrDefault(t => Path.GetFileName(t.File) == id).File is { } track)
        {
            if (!Path.GetExtension(track).Equals(".ogg", StringComparison.OrdinalIgnoreCase)) return track;
            WriteOgg(track, wav);
            return wav;
        }
        else
        {
            using var scumm = new ScummSounds(index);
            sound = scumm.Read(id);
        }

        if (sound is MidiSong song)
        {
            if (fluidSynth is null || soundFont is null) throw new InvalidOperationException("This music needs FluidSynth and a SoundFont.");
            Wav.Write(wav, FluidSynth.Render(fluidSynth, soundFont, song), FluidSynth.Rate, channels: 2, bits: 16);
        }
        else
        {
            var recording = (Recording)sound;
            Wav.Write(wav, recording.Samples, recording.Rate, channels: 1, bits: 8);
        }
        return wav;
    }

    /// <summary>Windows plays an Ogg file only with a codec pack, so it is decoded here.</summary>
    static void WriteOgg(string ogg, string wav)
    {
        using var reader = new VorbisReader(ogg);
        using var samples = new MemoryStream();
        float[] part = new float[reader.SampleRate * reader.Channels];
        short[] whole = new short[part.Length];
        for (int count; (count = reader.ReadSamples(part, 0, part.Length)) > 0;)
        {
            for (int i = 0; i < count; i++) whole[i] = (short)(Math.Clamp(part[i], -1, 1) * short.MaxValue);
            samples.Write(MemoryMarshal.AsBytes(whole.AsSpan(0, count)));
        }
        Wav.Write(wav, samples.GetBuffer().AsSpan(0, (int)samples.Length), reader.SampleRate, (short)reader.Channels, bits: 16);
    }

    static IEnumerable<(string File, int Number)> CdTracks(string folder) =>
        Directory.EnumerateFiles(folder).Select(f => (File: f, Match: CdTrack().Match(Path.GetFileName(f))))
            .Where(f => f.Match.Success).Select(f => (f.File, Number: int.TryParse(f.Match.Groups[1].Value, out int number) ? number : 0))
            .Where(f => f.Number > 0).OrderBy(f => f.Number);

    /// <summary>An Ogg Vorbis file's length: its last page's position over its first page's rate; null for another file.</summary>
    static double? OggSeconds(string file)
    {
        using var stream = File.OpenRead(file);
        byte[] start = new byte[64];
        stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        int vorbis = start.AsSpan().IndexOf("\u0001vorbis"u8);
        if (vorbis < 0) return null;
        int rate = BinaryPrimitives.ReadInt32LittleEndian(start.AsSpan(vorbis + 12));

        byte[] end = new byte[Math.Min(stream.Length, 1 << 17)];
        stream.Seek(-end.Length, SeekOrigin.End);
        stream.ReadExactly(end);
        int page = end.AsSpan().LastIndexOf("OggS"u8);
        return page < 0 || page + 14 > end.Length || rate <= 0 ? null
            : Math.Round(BinaryPrimitives.ReadInt64LittleEndian(end.AsSpan(page + 6)) / (double)rate, 1);
    }
}

/// <summary>A recorded sound: one channel of unsigned 8-bit samples.</summary>
sealed record Recording(byte[] Samples, int Rate)
{
    public double Seconds => Samples.Length / (double)Rate;
}

static class Wav
{
    public static void Write(string file, ReadOnlySpan<byte> samples, int rate, short channels, short bits)
    {
        using var w = new BinaryWriter(File.Create(file), Encoding.ASCII);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write(channels);
        w.Write(rate);
        w.Write(rate * channels * bits / 8);
        w.Write((short)(channels * bits / 8));
        w.Write(bits);
        w.Write("data"u8);
        w.Write(samples.Length);
        w.Write(samples);
    }
}
