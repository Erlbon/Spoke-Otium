using System.Security.Cryptography;

namespace Otium.Engine;

/// <summary>A console's own system file (BIOS and the like), as ares names it.</summary>
/// <param name="Type">ares's name for it, such as "BIOS".</param>
/// <param name="Region">"World", "US", "Japan" or "Europe".</param>
/// <param name="Sha256">The checksum ares expects, or null where ares names none.</param>
public sealed record AresSystemFile(string Type, string Region, string? Sha256);

/// <summary>A console ares can run.</summary>
/// <param name="Name">ares's name for it, given on its command line after --system. The NES is "Famicom", the Super
/// Nintendo "Super Famicom", as in ares.</param>
/// <param name="Extensions">The file types Roda takes as this console's games, without the dot.</param>
/// <param name="SystemFiles">The console's own system files that ares knows.</param>
/// <param name="NeedsSystemFile">True when ares does not start a game without one of them.</param>
public sealed record AresConsole(
    string Name,
    IReadOnlyList<string> Extensions,
    IReadOnlyList<AresSystemFile> SystemFiles,
    bool NeedsSystemFile)
{
    /// <summary>The console's name as ares writes it in its settings file: without spaces or brackets.</summary>
    public string SettingsName => Name.Replace(" ", "").Replace("(", "").Replace(")", "");

    /// <summary>The settings path where ares looks for one of the console's system files.</summary>
    public string SystemFileSetting(AresSystemFile file) =>
        $"{SettingsName}/Firmware/{file.Type.Replace(' ', '-')}.{file.Region.Replace(' ', '-')}";
}

/// <summary>A system file the person pointed at, found by its checksum.</summary>
public sealed record FoundSystemFile(AresConsole Console, AresSystemFile File, string Path);

/// <summary>
/// The consoles of ares v148 that Roda offers, with their file types (ares's mia/medium/*.cpp) and system files
/// (desktop-ui/emulator/*.cpp). Left out for now: tapes and disks (MSX, ZX Spectrum, Famicom Disk System), arcade,
/// laserdiscs, and file types that many systems share (".rom", ".exe").
///
/// Which consoles need a system file is read from ares's source; only Game Boy Advance was seen to stop without one
/// (the trial of 12 Dec 2026). ares's own message stays the final word: <see cref="AresOutput"/> reads it.
/// </summary>
public static class AresConsoles
{
    static AresSystemFile Bios(string region, string? sha256 = null) => new("BIOS", region, sha256);

    public static readonly AresConsole Famicom = new("Famicom", ["nes", "fc", "unf", "unif", "unh"], [], false);
    public static readonly AresConsole SuperFamicom = new("Super Famicom", ["sfc", "smc", "swc", "fig"], [], false);
    public static readonly AresConsole GameBoy = new("Game Boy", ["gb"], [], false);
    public static readonly AresConsole GameBoyColor = new("Game Boy Color", ["gbc"], [], false);
    public static readonly AresConsole GameBoyAdvance = new("Game Boy Advance", ["gba"],
        [Bios("World", "fd2547724b505f487e6dcb29ec2ecff3af35a841a77ab2e85fd87350abd36570")], true);
    public static readonly AresConsole MasterSystem = new("Master System", ["sms", "ms"],
        [Bios("US", "477617917a12a30f9f43844909dc2de6e6a617430f5c9a36306c86414a670d50"),
         Bios("Japan", "67846e26764bd862f19179294347f7353a4166b62ac4198a5ec32933b7da486e"),
         Bios("Europe", "477617917a12a30f9f43844909dc2de6e6a617430f5c9a36306c86414a670d50")], false);
    public static readonly AresConsole GameGear = new("Game Gear", ["gg"],
        [Bios("World", "8c8a21335038285cfa03dc076100c1f0bfadf3e4ff70796f11f3dfaaab60eee2")], false);
    public static readonly AresConsole MegaDrive = new("Mega Drive", ["md", "gen", "bin"], [], false);
    public static readonly AresConsole Mega32X = new("Mega 32X", ["32x"], [], false);
    public static readonly AresConsole MegaCD = new("Mega CD", [],
        [Bios("US", "fb477cdbf94c84424c2feca4fe40656d85393fe7b7b401911b45ad2eb991258c"),
         Bios("Japan", "7133fc2dd2fe5b7d0acd53a5f10f3d00b5d31270239ad20d74ef32393e24af88"),
         Bios("Europe", "fe608a2a07676a23ab5fd5eee2f53c9e2526d69a28aa16ccd85c0ec42e6933cb")], true);
    public static readonly AresConsole Nintendo64 = new("Nintendo 64", ["z64", "n64", "v64"], [], false);
    public static readonly AresConsole PlayStation = new("PlayStation", [],
        [Bios("US", "11052b6499e466bbf0a709b1f9cb6834a9418e66680387912451e971cf8a1fef"),
         Bios("Japan", "9c0421858e217805f4abe18698afea8d5aa36ff0727eb8484944e00eb5e7eadb"),
         Bios("Europe", "1faaa18fa820a0225e488d9f086296b8e6c46df739666093987ff7d8fd352c09")], true);
    public static readonly AresConsole Saturn = new("Saturn", [], [Bios("US"), Bios("Japan"), Bios("Europe")], true);
    public static readonly AresConsole PCEngine = new("PC Engine", ["pce"], [], false);
    public static readonly AresConsole NeoGeoPocket = new("Neo Geo Pocket", ["ngp"],
        [Bios("World", "0293555b21c4fac516d25199df7809b26beeae150e1d4504a050db32264a6ad7")], true);
    public static readonly AresConsole NeoGeoPocketColor = new("Neo Geo Pocket Color", ["ngc", "ngpc"],
        [Bios("World", "8fb845a2f71514cec20728e2f0fecfade69444f8d50898b92c2259f1ba63e10d")], true);
    public static readonly AresConsole WonderSwan = new("WonderSwan", ["ws"], [], false);
    public static readonly AresConsole WonderSwanColor = new("WonderSwan Color", ["wsc"], [], false);
    public static readonly AresConsole Atari2600 = new("Atari 2600", ["a26"], [], false);
    public static readonly AresConsole ColecoVision = new("ColecoVision", ["col"],
        [Bios("World", "990bf1956f10207d8781b619eb74f89b00d921c8d45c95c334c16c8cceca09ad")], true);
    public static readonly AresConsole SG1000 = new("SG-1000", ["sg", "sg1000"], [], false);

    /// <summary>Every console Roda offers through ares.</summary>
    public static IReadOnlyList<AresConsole> All { get; } =
    [
        Famicom, SuperFamicom, GameBoy, GameBoyColor, GameBoyAdvance, MasterSystem, GameGear, MegaDrive, Mega32X, MegaCD,
        Nintendo64, PlayStation, Saturn, PCEngine, NeoGeoPocket, NeoGeoPocketColor, WonderSwan, WonderSwanColor,
        Atari2600, ColecoVision, SG1000,
    ];

    /// <summary>A console by ares's name for it, or null.</summary>
    public static AresConsole? Named(string name) =>
        All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The console a game file is for, from its file type, and from its first bytes where two consoles share a type:
    /// ".gb" (a Game Boy Color game says so at 0x143) and ".bin" (a Mega Drive game has "SEGA" at 0x100; any other
    /// ".bin" is left alone). Null when Roda cannot tell, such as for a CD's ".cue" or ".chd", which step E1 names from
    /// the disc's checksum.
    /// </summary>
    public static AresConsole? ForFile(string path)
    {
        string extension = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if (extension == "gb")
        {
            var flag = ByteAt(path, 0x143);
            return flag is byte b && (b & 0x80) != 0 ? GameBoyColor : GameBoy;
        }
        if (extension == "bin") return HasAt(path, 0x100, "SEGA"u8) ? MegaDrive : null;
        return All.FirstOrDefault(c => c.Extensions.Contains(extension));
    }

    /// <summary>A bigger file is not hashed: it is no system file, and reading it would take minutes.</summary>
    const long LargestSystemFile = 8 << 20;

    /// <summary>
    /// Finds which console's system file a file is, by its SHA-256 (2804A: checked by checksum). Null when it is no
    /// file ares names a checksum for.
    /// </summary>
    public static FoundSystemFile? IdentifySystemFile(string path)
    {
        string sha256;
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > LargestSystemFile) return null;
            sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        foreach (var console in All)
            foreach (var file in console.SystemFiles)
                if (file.Sha256 == sha256) return new FoundSystemFile(console, file, path);
        return null;
    }

    static byte? ByteAt(string path, long offset)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length <= offset) return null;
        stream.Position = offset;
        return (byte)stream.ReadByte();
    }

    static bool HasAt(string path, long offset, ReadOnlySpan<byte> expected)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length < offset + expected.Length) return false;
        stream.Position = offset;
        Span<byte> buffer = stackalloc byte[expected.Length];
        stream.ReadExactly(buffer);
        return buffer.SequenceEqual(expected);
    }
}
