namespace Otium.Engine;

/// <summary>Writes a text file by way of a second file, so a crash or a full disk never leaves half a file.</summary>
static class WholeFile
{
    public static void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        string temporary = file + ".new";
        File.WriteAllText(temporary, text);
        File.Move(temporary, file, overwrite: true);
    }
}
