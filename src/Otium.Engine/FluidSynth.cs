using System.Runtime.InteropServices;

namespace Otium.Engine;

/// <summary>FluidSynth (LGPL-2.1), from the copy that comes with DOSBox Staging: turns notes into sound with a SoundFont.</summary>
static class FluidSynth
{
    public const int Rate = 44100;
    const string Library = "libfluidsynth-3";
    const double Gain = 0.5, RingOut = 2;   // the last notes fade out after the piece has ended
    const int Failed = -1, LogLevels = 5;

    static string? _file;

    static FluidSynth() => NativeLibrary.SetDllImportResolver(typeof(FluidSynth).Assembly,
        (name, _, _) => name == Library ? NativeLibrary.Load(_file!) : 0);   // a full path, so its own libraries are found beside it

    /// <summary>The piece as interleaved 16-bit stereo.</summary>
    public static byte[] Render(string library, string soundFont, MidiSong song)
    {
        _file = library;
        byte[] midi = song.ToFile();
        // it logs to standard output, where Roda reads the answer
        for (int level = 0; level < LogLevels; level++) fluid_set_log_function(level, 0, 0);
        nint settings = new_fluid_settings();
        fluid_settings_setstr(settings, "player.timing-source", "sample");
        fluid_settings_setnum(settings, "synth.sample-rate", Rate);
        fluid_settings_setnum(settings, "synth.gain", Gain);
        nint synth = new_fluid_synth(settings), player = new_fluid_player(synth);
        try
        {
            if (fluid_synth_sfload(synth, soundFont, 1) == Failed) throw new InvalidOperationException($"FluidSynth cannot read the SoundFont {soundFont}.");
            if (fluid_player_add_mem(player, midi, midi.Length) == Failed) throw new InvalidOperationException("FluidSynth cannot read this piece.");
            fluid_player_play(player);
            int frames = (int)((song.Seconds + RingOut) * Rate);
            short[] sound = new short[frames * 2];
            fluid_synth_write_s16(synth, frames, sound, 0, 2, sound, 1, 2);
            return MemoryMarshal.AsBytes(sound.AsSpan()).ToArray();
        }
        finally
        {
            delete_fluid_player(player);
            delete_fluid_synth(synth);
            delete_fluid_settings(settings);
        }
    }

    [DllImport(Library)] static extern nint fluid_set_log_function(int level, nint function, nint data);
    [DllImport(Library)] static extern nint new_fluid_settings();
    [DllImport(Library)] static extern void delete_fluid_settings(nint settings);
    [DllImport(Library)] static extern int fluid_settings_setstr(nint settings, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Library)] static extern int fluid_settings_setnum(nint settings, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, double value);
    [DllImport(Library)] static extern nint new_fluid_synth(nint settings);
    [DllImport(Library)] static extern void delete_fluid_synth(nint synth);
    [DllImport(Library)] static extern int fluid_synth_sfload(nint synth, [MarshalAs(UnmanagedType.LPUTF8Str)] string file, int resetPresets);
    [DllImport(Library)] static extern nint new_fluid_player(nint synth);
    [DllImport(Library)] static extern void delete_fluid_player(nint player);
    [DllImport(Library)] static extern int fluid_player_add_mem(nint player, byte[] file, nint length);
    [DllImport(Library)] static extern int fluid_player_play(nint player);
    [DllImport(Library)] static extern int fluid_synth_write_s16(nint synth, int frames, [In, Out] short[] left, int leftAt, int leftStep, [In, Out] short[] right, int rightAt, int rightStep);
}
