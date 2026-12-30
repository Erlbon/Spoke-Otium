namespace Otium.Engine;

/// <summary>
/// Box pictures from libretro-thumbnails (Roda's step E1: fetched on the person's yes, never shipped; the pictures are
/// the publishers' cover art). A cover is found by the console's libretro name and the game's proper name, the one
/// <see cref="GameNames"/> gives from the checksum. They are read from the collection's own repositories on GitHub, one
/// per console ("Nintendo - Game Boy" is libretro-thumbnails/Nintendo_-_Game_Boy): on 16 Dec 2026 thumbnails.libretro.com
/// listed nothing and answered 404, while GitHub served the same pictures.
/// </summary>
public static class GameCovers
{
    const string Server = "https://raw.githubusercontent.com/libretro-thumbnails/";

    /// <summary>The characters libretro-thumbnails replaces with "_" in a file name (its README).</summary>
    static readonly char[] Replaced = ['&', '*', '/', ':', '`', '<', '>', '?', '\\', '|', '"'];

    /// <summary>The picture's address, or null for a console libretro has no pictures for.</summary>
    public static Uri? Address(GameSystem system, string name) =>
        system.Libretro is null ? null
        : new Uri(Server + Uri.EscapeDataString(system.Libretro.Replace(' ', '_')) + "/master/Named_Boxarts/" + Uri.EscapeDataString(FileName(name)) + ".png");

    /// <summary>The game's name as a libretro-thumbnails file name.</summary>
    public static string FileName(string name)
    {
        var chars = name.ToCharArray();
        for (int i = 0; i < chars.Length; i++) if (Array.IndexOf(Replaced, chars[i]) >= 0) chars[i] = '_';
        return new string(chars);
    }

    /// <summary>Where the cover is kept: one folder per console, in the folder given.</summary>
    public static string FileFor(string coversFolder, GameSystem system, string name) =>
        Path.Combine(coversFolder, system.Id, SafeFileName(FileName(name)) + ".png");

    /// <summary>A note left beside the covers for a game libretro has no cover for, so it is not asked for again.</summary>
    static string NoneFile(string coversFolder, GameSystem system, string name) =>
        Path.Combine(coversFolder, system.Id, SafeFileName(FileName(name)) + ".none");

    /// <summary>True when the cover was asked for before and libretro had none.</summary>
    public static bool TriedBefore(string coversFolder, GameSystem system, string name) => File.Exists(NoneFile(coversFolder, system, name));

    /// <summary>True when the cover is there. A small file that is no picture is a link's text, kept by Otium 0.1.0.2 and
    /// older; it is fetched again.</summary>
    public static bool IsThere(string coversFolder, GameSystem system, string name)
    {
        var file = new FileInfo(FileFor(coversFolder, system, name));
        return file.Exists && (file.Length > LongestLink || IsPicture(File.ReadAllBytes(file.FullName)));
    }

    const int LongestLink = 1024;

    static bool IsPicture(ReadOnlySpan<byte> bytes) => bytes is [0x89, (byte)'P', (byte)'N', (byte)'G', ..];

    /// <summary>
    /// Fetches the cover into <see cref="FileFor"/>. True when one was fetched; false when libretro has none (noted, so it
    /// is not asked for again). A network failure throws, and the next try asks again.
    /// </summary>
    public static async Task<bool> FetchAsync(HttpClient client, string coversFolder, GameSystem system, string name, CancellationToken cancellation = default)
    {
        var address = Address(system, name);
        if (address is null) return false;
        string file = FileFor(coversFolder, system, name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[]? cover = await ReadAsync(client, address, cancellation);
        // where two games share a cover, the collection holds a link, which GitHub gives as the other file's name
        if (cover is { Length: <= LongestLink } && !IsPicture(cover))
        {
            string other = System.Text.Encoding.UTF8.GetString(cover).Trim();
            cover = await ReadAsync(client, new Uri(address, string.Join('/', other.TrimStart('/').Split('/').Select(Uri.EscapeDataString))), cancellation);
        }
        if (cover is null || !IsPicture(cover))
        {
            await File.WriteAllTextAsync(NoneFile(coversFolder, system, name), address.ToString(), cancellation);
            return false;
        }
        string temporary = file + ".part";
        await File.WriteAllBytesAsync(temporary, cover, cancellation);
        File.Move(temporary, file, overwrite: true);
        return true;
    }

    /// <summary>What is at the address; null when there is nothing.</summary>
    static async Task<byte[]?> ReadAsync(HttpClient client, Uri address, CancellationToken cancellation)
    {
        using var response = await client.GetAsync(address, cancellation);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    static string SafeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
}
