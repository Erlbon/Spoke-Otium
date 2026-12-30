using System.Text.Json;

namespace Otium.Engine;

/// <summary>
/// ares names a save after the game's file name alone, so two games of one console with the same file name would write
/// over each other's saves. The first one played keeps the saves folder itself, where its saves already are; each next
/// one gets a folder of its own in it. Which game has which is kept in "Same names.json" there.
/// </summary>
static class SaveFolders
{
    public static string For(string saves, AresConsole console, string game)
    {
        string file = Path.Combine(saves, "Same names.json"), path = Path.GetFullPath(game);
        var all = Load(file);
        string name = $"{console.Name}/{Path.GetFileNameWithoutExtension(path)}".ToLowerInvariant();
        if (!all.TryGetValue(name, out var games)) all[name] = games = [];

        int at = games.FindIndex(g => g.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            // one that is gone was moved to here; of several, nothing says which, and the wrong one's saves would be lost
            var gone = games.Where(IsGone).ToList();
            at = gone.Count == 1 ? games.IndexOf(gone[0]) : games.Count;
            if (at == games.Count) games.Add(path);
            else games[at] = path;
            WholeFile.Write(file, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
        }
        return at == 0 ? saves : Path.Combine(saves, $"Same name {at + 1}");
    }

    static Dictionary<string, List<string>> Load(string file)
    {
        if (!File.Exists(file)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(file)) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>A game on a drive that is not plugged in is not gone.</summary>
    static bool IsGone(string game) => !File.Exists(game) && Directory.Exists(Path.GetPathRoot(game));
}
