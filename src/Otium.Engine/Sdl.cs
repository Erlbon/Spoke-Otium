using System.Runtime.InteropServices;

namespace Otium.Engine;

/// <summary>
/// The few SDL3 calls the pads need (SDL3, zlib licence; SDL3.dll comes with Roda, 3331A). Written by hand from SDL3's
/// headers (SDL_init.h, SDL_hints.h, SDL_events.h, SDL_joystick.h, SDL_gamepad.h, SDL_guid.h) instead of a binding package.
/// </summary>
static class Sdl
{
    const string Dll = "SDL3";

    public const uint InitGamepad = 0x00002000;   // SDL_INIT_GAMEPAD, which brings SDL_INIT_JOYSTICK with it

    [StructLayout(LayoutKind.Sequential)]
    public struct Guid { public ulong Low, High; }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_SetHint")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_Init")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool Init(uint flags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_QuitSubSystem")]
    public static extern void QuitSubSystem(uint flags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_PumpEvents")]
    public static extern void PumpEvents();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetJoysticks")]
    public static extern IntPtr GetJoysticks(out int count);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_free")]
    public static extern void Free(IntPtr memory);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetJoystickGUIDForID")]
    public static extern Guid GetJoystickGuidForId(uint id);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GUIDToString")]
    public static extern void GuidToString(Guid guid, byte[] buffer, int size);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetJoystickNameForID")]
    public static extern IntPtr GetJoystickNameForId(uint id);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetGamepadMappingForID")]
    public static extern IntPtr GetGamepadMappingForId(uint id);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_IsGamepad")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool IsGamepad(uint id);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_OpenGamepad")]
    public static extern IntPtr OpenGamepad(uint id);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_CloseGamepad")]
    public static extern void CloseGamepad(IntPtr gamepad);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetGamepadButton")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool GetGamepadButton(IntPtr gamepad, int button);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_GetGamepadAxis")]
    public static extern short GetGamepadAxis(IntPtr gamepad, int axis);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "SDL_UpdateGamepads")]
    public static extern void UpdateGamepads();
}
