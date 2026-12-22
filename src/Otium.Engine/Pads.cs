using System.Runtime.InteropServices;
using System.Text;

namespace Otium.Engine;

/// <summary>
/// A pad on the PC as ares knows it: SDL's GUID for it and its slot among pads with the same GUID (ares v148,
/// ruby/input/joypad/sdl.cpp), with SDL's mapping from the standard buttons to the pad's own numbers.
/// </summary>
public sealed record ConnectedPad(string Guid, int Slot, string Name, string? Mapping)
{
    /// <summary>The pad as an ares binding starts: "GUID/slot".</summary>
    public string AresDevice => $"{Guid}/{Slot}";
}

/// <summary>What a pad asks the library to do.</summary>
public enum PadAction { Up, Down, Left, Right, Accept, Back, Leave }

/// <summary>One reading of the pads together: the buttons held (SDL's numbers as bits) and the left stick.</summary>
public readonly record struct PadState(int Buttons, short LeftX, short LeftY)
{
    public const int South = 0, East = 1, Select = 4, Guide = 5, Start = 6, DpadUp = 11, DpadDown = 12, DpadLeft = 13,
        DpadRight = 14;   // SDL_GamepadButton

    /// <summary>Not an SDL button: one pad holding Select and Start together, the other way to leave a game (3332A).</summary>
    public const int SelectAndStart = 15;

    public bool Held(int button) => (Buttons & (1 << button)) != 0;
}

/// <summary>
/// Turns readings into actions as a keyboard's keys behave: a button acts once when pressed; a direction (D-pad or
/// left stick) acts when pressed and then repeats while held. What is held when reading starts, or after
/// <see cref="Reset"/>, is ignored until let go, so the press that ended a game does nothing in the library.
/// </summary>
public sealed class PadActions
{
    public const int RepeatDelayMs = 400, RepeatIntervalMs = 110;
    const int StickThreshold = 16000;   // most of the way over, so a stick resting slightly off centre moves nothing

    int _held;
    PadAction? _direction;
    bool _blocked;
    long _since, _lastRepeat;

    public void Reset(PadState state, long nowMs)
    {
        _held = state.Buttons;
        _direction = DirectionOf(state);
        _blocked = _direction is not null;
        _since = _lastRepeat = nowMs;
    }

    public List<PadAction> Update(PadState state, long nowMs)
    {
        var actions = new List<PadAction>();
        int pressed = state.Buttons & ~_held;
        _held = state.Buttons;
        if ((pressed & (1 << PadState.South)) != 0) actions.Add(PadAction.Accept);
        if ((pressed & (1 << PadState.East)) != 0) actions.Add(PadAction.Back);
        if ((pressed & (1 << PadState.Guide | 1 << PadState.SelectAndStart)) != 0) actions.Add(PadAction.Leave);

        PadAction? direction = DirectionOf(state);
        if (direction != _direction)
        {
            _direction = direction;
            _blocked = false;
            _since = _lastRepeat = nowMs;
            if (direction is { } d) actions.Add(d);
        }
        else if (direction is { } d && !_blocked && nowMs - _since >= RepeatDelayMs && nowMs - _lastRepeat >= RepeatIntervalMs)
        {
            _lastRepeat = nowMs;
            actions.Add(d);
        }
        return actions;
    }

    static PadAction? DirectionOf(PadState s)
    {
        if (s.Held(PadState.DpadUp) || s.LeftY < -StickThreshold) return PadAction.Up;
        if (s.Held(PadState.DpadDown) || s.LeftY > StickThreshold) return PadAction.Down;
        if (s.Held(PadState.DpadLeft) || s.LeftX < -StickThreshold) return PadAction.Left;
        if (s.Held(PadState.DpadRight) || s.LeftX > StickThreshold) return PadAction.Right;
        return null;
    }
}

/// <summary>
/// Reads the pads through SDL3 on a thread of its own: SDL wants its events pumped on the thread that started it,
/// and never on a window's thread it does not own. Tells what it reads on that thread.
/// </summary>
public sealed class PadReader : IDisposable
{
    // With no pad open there is nothing to read fast: only look for a pad being plugged in.
    const int TickMs = 16, ListEveryMs = 1000, NoPadTickMs = 250;

    readonly Thread _thread;
    readonly Action<IReadOnlyList<ConnectedPad>> _listed;
    readonly Action<PadAction> _acted;
    volatile bool _stop, _reset;

    /// <summary>Starts reading. Throws DllNotFoundException when SDL3.dll is not beside the program.</summary>
    /// <param name="listed">Told the pads on the PC at the start and when they change, for the bindings written into
    /// ares's settings before a game starts.</param>
    /// <param name="acted">Told each action from any pad.</param>
    public PadReader(Action<IReadOnlyList<ConnectedPad>> listed, Action<PadAction> acted)
    {
        _listed = listed;
        _acted = acted;
        NativeLibrary.Load("SDL3", typeof(PadReader).Assembly, DllImportSearchPath.AssemblyDirectory);
        _thread = new Thread(Run) { IsBackground = true, Name = "Otium pads" };
        _thread.Start();
    }

    /// <summary>Forget what is held now: it acts only once let go and pressed again.</summary>
    public void Reset() => _reset = true;

    void Run()
    {
        Sdl.SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");   // Roda's windows rarely have the focus
        if (!Sdl.Init(Sdl.InitGamepad)) return;
        var open = new Dictionary<uint, IntPtr>();
        var actions = new PadActions();
        bool started = false;
        IReadOnlyList<ConnectedPad>? connected = null;
        try
        {
            long nextList = 0;
            while (!_stop)
            {
                Sdl.PumpEvents();
                Sdl.UpdateGamepads();
                long now = Environment.TickCount64;
                if (now >= nextList)
                {
                    var pads = List(open);
                    if (connected is null || !connected.SequenceEqual(pads)) _listed(connected = pads);
                    nextList = now + (open.Count > 0 ? ListEveryMs : NoPadTickMs);
                }
                PadState state = Read(open);
                if (!started || _reset)
                {
                    actions.Reset(state, now);
                    started = true;
                    _reset = false;
                }
                else foreach (PadAction a in actions.Update(state, now)) _acted(a);
                Thread.Sleep(open.Count > 0 ? TickMs : NoPadTickMs);
            }
        }
        finally
        {
            foreach (IntPtr g in open.Values) Sdl.CloseGamepad(g);
            Sdl.QuitSubSystem(Sdl.InitGamepad);
        }
    }

    /// <summary>Lists every joystick as ares numbers them, and keeps the gamepads among them open.</summary>
    static IReadOnlyList<ConnectedPad> List(Dictionary<uint, IntPtr> open)
    {
        var pads = new List<ConnectedPad>();
        var seen = new HashSet<uint>();
        IntPtr ids = Sdl.GetJoysticks(out int count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                uint id = (uint)Marshal.ReadInt32(ids, i * 4);
                seen.Add(id);
                if (Sdl.IsGamepad(id) && !open.ContainsKey(id))
                {
                    IntPtr g = Sdl.OpenGamepad(id);
                    if (g != IntPtr.Zero) open[id] = g;
                }
                var buffer = new byte[64];
                Sdl.GuidToString(Sdl.GetJoystickGuidForId(id), buffer, buffer.Length);
                string guid = Encoding.ASCII.GetString(buffer).TrimEnd('\0');
                IntPtr mapping = Sdl.GetGamepadMappingForId(id);
                string? map = mapping == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(mapping);
                if (mapping != IntPtr.Zero) Sdl.Free(mapping);
                string name = Marshal.PtrToStringUTF8(Sdl.GetJoystickNameForId(id)) ?? "Joypad";
                pads.Add(Pad(pads, guid, name, map));
            }
        }
        finally { if (ids != IntPtr.Zero) Sdl.Free(ids); }
        foreach (uint gone in open.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            Sdl.CloseGamepad(open[gone]);
            open.Remove(gone);
        }
        return pads;
    }

    /// <summary>ares's identity for a pad: the GUID, or VID/PID when SDL gives none, and its slot among equals.</summary>
    internal static ConnectedPad Pad(IReadOnlyList<ConnectedPad> before, string guid, string name, string? mapping)
    {
        if (guid == new string('0', 32)) guid = "";
        int slot = before.Count(p => p.Guid == guid);
        return new ConnectedPad(guid, slot, name, mapping);
    }

    static PadState Read(Dictionary<uint, IntPtr> open)
    {
        int buttons = 0;
        short x = 0, y = 0;
        foreach (IntPtr g in open.Values)
        {
            int own = 0;
            for (int b = 0; b <= PadState.DpadRight; b++)
                if (Sdl.GetGamepadButton(g, b)) own |= 1 << b;
            const int both = 1 << PadState.Select | 1 << PadState.Start;
            if ((own & both) == both) own |= 1 << PadState.SelectAndStart;
            buttons |= own;
            short gx = Sdl.GetGamepadAxis(g, 0), gy = Sdl.GetGamepadAxis(g, 1);
            if (Math.Abs((int)gx) > Math.Abs((int)x)) x = gx;
            if (Math.Abs((int)gy) > Math.Abs((int)y)) y = gy;
        }
        return new PadState(buttons, x, y);
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(1000);
    }
}
