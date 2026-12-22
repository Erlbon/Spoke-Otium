using System.Diagnostics;

namespace Otium.Engine;

/// <summary>Starts a game's program with its words kept apart: otium.exe's own standard output carries its answers to
/// Roda, and a program started without this would inherit it and write among them.</summary>
static class Quietly
{
    public static Process Start(ProcessStartInfo info)
    {
        info.RedirectStandardOutput = info.RedirectStandardError = info.RedirectStandardInput = true;
        var process = Process.Start(info)!;
        process.StandardInput.Close();
        process.BeginOutputReadLine();   // read and dropped, so the program never waits on a full pipe
        process.BeginErrorReadLine();
        return process;
    }
}
