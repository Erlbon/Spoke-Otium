using System.Buffers.Binary;
using System.Text;
using Otium.Engine;

namespace Otium.Tests;

/// <summary>Small games made here, in the formats of the real ones; no game's own data.</summary>
public class GameSoundTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "otium-sounds-" + Guid.NewGuid().ToString("N"));

    public GameSoundTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    static byte[] Big(int value) { byte[] b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, value); return b; }

    static byte[] Block(string tag, byte[] body, bool sizeHasHeader = true) => [.. Encoding.ASCII.GetBytes(tag), .. Big(body.Length + (sizeHasHeader ? 8 : 0)), .. body];

    static byte[] Inner(string tag, byte[] body) => Block(tag, body, sizeHasHeader: false);

    /// <summary>480 ticks a quarter at the default tempo: 960 ticks are one second.</summary>
    static byte[] Midi(params byte[] events) => [.. "MThd"u8, .. Big(6), 0, 2, 0, 1, 1, 0xE0, .. "MTrk"u8, .. Big(events.Length), .. events];

    /// <summary>A game with these sounds, all in room 7, whose data file says so.</summary>
    void WriteScumm(params byte[][] sounds)
    {
        const int roomStart = 8 + 8 + 6;
        var index = new List<byte> { (byte)sounds.Length, 0 };
        index.AddRange(sounds.Select(s => (byte)(s.Length == 0 ? 0 : 7)));
        var data = new List<byte>();
        foreach (byte[] sound in sounds)
        {
            index.AddRange(BitConverter.GetBytes(data.Count));
            data.AddRange(sound);
        }
        byte[] rooms = Block("LOFF", [1, 7, .. BitConverter.GetBytes(roomStart)]);
        Save("GAME.000", [.. Block("RNAM", [0]), .. Block("DSOU", [.. index])]);
        Save("GAME.001", Block("LECF", [.. rooms, .. data]));
    }

    void Save(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(folder, name), [.. bytes.Select(b => (byte)(b ^ 0x69))]);

    [Fact]
    public void A_scumm_game_lists_its_long_pieces_as_music_and_leaves_out_what_only_an_AdLib_card_plays()
    {
        byte[] longPiece = Midi(0, 0x90, 60, 100, 0x81, 0x96, 0x00, 0x80, 60, 0, 0, 0xFF, 0x2F, 0);   // 19200 ticks: 20 s
        byte[] shortPiece = Midi(0, 0x90, 60, 100, 0x87, 0x40, 0x80, 60, 0, 0, 0xFF, 0x2F, 0);        // 960 ticks: 1 s
        byte[] voice = [.. Inner("AUhd", [0, 0, 0x80]), .. Inner("AUdt", [1, 0xEA, 3, 0, 156, 0, .. Enumerable.Repeat((byte)200, 1000)])];   // 10000 a second
        WriteScumm(
            [],
            Block("SOUN", Inner("SOU ", [.. Inner("ADL ", shortPiece), .. Inner("GMD ", longPiece)])),
            Block("SOUN", Inner("MIDI", shortPiece)),
            Block("SOUN", Inner("SOU ", [.. Inner("SBL ", voice), .. Inner("ROL ", longPiece)])),
            Block("SOUN", Inner("SOU ", Inner("ADL ", longPiece))));

        Assert.True(GameSounds.CanRead(folder));
        Assert.Equal(
            [new("1", true, 20, 1, null, true), new("2", false, 1, 2, null, true), new("3", false, 0.1, 3, null, false)],
            GameSounds.List(folder));

        string wav = Path.Combine(folder, "out.wav");
        Assert.Equal(wav, GameSounds.Prepare(folder, "3", wav, null, null));
        byte[] written = File.ReadAllBytes(wav);
        Assert.Equal((44 + 1000, 10000, 200), (written.Length, BitConverter.ToInt32(written, 24), written[44]));
    }

    [Fact]
    public void A_damaged_sound_is_left_out_and_the_others_stay()
    {
        byte[] good = Midi(0, 0x90, 60, 100, 0x87, 0x40, 0x80, 60, 0, 0, 0xFF, 0x2F, 0), cutShort = Midi(0, 0x90, 60), noTicks = [.. good];
        noTicks[12] = noTicks[13] = 0;
        WriteScumm([[], .. new[] { good, cutShort, noTicks, good }.Select(m => Block("SOUN", Inner("MIDI", m)))]);
        File.WriteAllBytes(Path.Combine(folder, "track99999999999.ogg"), new byte[64]);

        Assert.Equal(["1", "4"], GameSounds.List(folder).Select(s => s.Id));
    }

    [Fact]
    public void The_older_games_own_instrument_message_becomes_a_program_volume_and_percussion_channel()
    {
        // the parts' settings as half bytes: on, priority, volume 100, pan 0, transpose, detune, bend, program 48
        static byte[] Part(byte channel, byte transpose) =>
            [0, 0xF0, 20, 0x7D, 0, channel, 0, 1, 0, 0, 6, 4, 0, 0, transpose, 0, 0, 0, 0, 0, 3, 0, 0xF7];
        byte[] song = MidiSong.FromScumm(Midi([.. Part(2, 0), .. Part(5, 8), 0, 0x92, 60, 90, 0, 0x95, 36, 90, 0, 0xFF, 0x2F, 0]), mt32: true)!.ToFile();

        Assert.Equal(
            [0, 0xC2, 48, 0, 0xB2, 7, 100, 0, 0xB2, 10, 64, 0, 0x92, 60, 90, 0, 0x99, 36, 90, 0, 0xFF, 0x2F, 0],
            song[22..]);
    }

    [Fact]
    public void The_7th_Guest_lists_its_music_and_unpacks_a_recording()
    {
        byte[] xmi = Block("EVNT", [0xC0, 5, 0x90, 60, 100, 0x81, 0x70, 0x78, 0xFF, 0x2F, 0], sizeHasHeader: false);   // a note of 240 ticks: 2 s
        // 1, 2 as they are, then five bytes copied from two back, then the end
        byte[] packed = [0b011, 1, 2, 2 << 4 | 2, 0, 0, 0];
        byte[] vdx = [0, 0, 0, 0, 0, 0, 0, 0, 0x80, 0x77, .. BitConverter.GetBytes(packed.Length), 0x0F, 4, .. packed,
            0x80, 0x67, .. BitConverter.GetBytes(22050), 0, 0, .. new byte[22050]];
        WritePair("XMI", ("gu1.xmi", xmi), ("agu1.xmi", xmi));
        WritePair("GAMWAV", ("1_e_1.vdx", vdx), ("empty.vdx", new byte[8]));

        Assert.True(GameSounds.CanRead(folder));
        Assert.Equal([("gu1.xmi", true, 2.0, "gu1"), ("1_e_1.vdx", false, 1.0, "1_e_1")],
            GameSounds.List(folder).Select(s => (s.Id, s.Music, s.Seconds!.Value, s.Name!)));

        string wav = Path.Combine(folder, "out.wav");
        GameSounds.Prepare(folder, "1_e_1.vdx", wav, null, null);
        Assert.Equal([1, 2, 1, 2, 1, 2, 1], File.ReadAllBytes(wav)[44..51]);
    }

    void WritePair(string name, params (string Name, byte[] Bytes)[] files)
    {
        var index = new List<byte>();
        var data = new List<byte>();
        foreach (var file in files)
        {
            index.AddRange(Encoding.ASCII.GetBytes(file.Name.PadRight(12, '\0')));
            index.AddRange(BitConverter.GetBytes(data.Count));
            index.AddRange(BitConverter.GetBytes(file.Bytes.Length));
            data.AddRange(file.Bytes);
        }
        File.WriteAllBytes(Path.Combine(folder, name + ".RL"), [.. index]);
        File.WriteAllBytes(Path.Combine(folder, name + ".GJD"), [.. data]);
    }
}
