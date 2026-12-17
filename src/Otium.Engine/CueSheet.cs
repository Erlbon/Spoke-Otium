namespace Otium.Engine;

/// <summary>Reads the file names in a ".cue" sheet. A sheet comes with downloaded games, so a name that leaves the sheet's own folder is ignored.</summary>
static class CueSheet
{
    /// <summary>The name on a "FILE" line, quoted or not; null when the line is not a FILE line or names nothing.</summary>
    public static string? FileName(string line)
    {
        line = line.Trim();
        if (!line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase)) return null;
        int first = line.IndexOf('"'), last = line.LastIndexOf('"');
        return first >= 0 && last > first ? line[(first + 1)..last] : line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);
    }

    /// <summary>The named file's full path; null when it is outside the sheet's folder (a rooted or network name, or "..").</summary>
    public static string? Resolve(string cuePath, string name)
    {
        try
        {
            string folder = Path.GetFullPath(Path.GetDirectoryName(cuePath) ?? "");
            if (!Path.EndsInDirectorySeparator(folder)) folder += Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(folder, name));
            return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch (ArgumentException) { return null; }
    }

    /// <summary>Every file the sheet names, inside its folder.</summary>
    public static IEnumerable<string> Files(string cuePath) =>
        File.ReadLines(cuePath).Select(FileName).OfType<string>().Select(n => Resolve(cuePath, n)).OfType<string>();
}
