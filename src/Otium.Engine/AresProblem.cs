namespace Otium.Engine;

/// <summary>What kept a game from starting, or ended it. Each says what Roda should tell the person or do.</summary>
public abstract record AresProblem
{
    /// <summary>What Roda shows the person, and writes in its log. Only a missing system file has words of Roda's own.</summary>
    public abstract string Text { get; }
}

/// <summary>The game file is not there.</summary>
public sealed record GameMissing(string Path) : AresProblem
{
    public override string Text => $"The game file was not found: {Path}";
}

/// <summary>ares is not there.</summary>
public sealed record AresMissing(string Path) : AresProblem
{
    public override string Text => $"ares was not found: {Path}";
}

/// <summary>Roda cannot tell which console the game is for; the person or step E1 must say.</summary>
public sealed record ConsoleUnknown(string Path) : AresProblem
{
    public override string Text => $"Roda cannot tell which console this game is for: {System.IO.Path.GetFileName(Path)}";
}

/// <summary>
/// The console needs one of its own system files, and none was given (or ares said one is missing). 2804A: Roda says
/// so before the game starts, with a button to point at the file.
/// </summary>
public sealed record SystemFileMissing(string Console, string Type, string? Region) : AresProblem
{
    public override string Text => Region is null
        ? $"{Console} needs its {Type} file."
        : $"{Console} needs its {Type} file ({Region}).";
}

/// <summary>ares could not tell which console the game is for (it said "Multiple possible game types").</summary>
public sealed record ConsoleAmbiguous(string Game) : AresProblem
{
    public override string Text => $"ares cannot tell which console this game is for: {Game}";
}

/// <summary>ares stopped at its start (a crash, or a video driver it could not use), also after a try with Direct3D.</summary>
public sealed record AresFailed(int ExitCode, string? Message) : AresProblem
{
    public override string Text => Message is null
        ? $"ares closed before the game started. Error code: 0x{ExitCode:X8}."
        : $"ares closed before the game started. Error code: 0x{ExitCode:X8}. ares says: {Message}";
}

/// <summary>ares ran, but no window of its opened in time; it was ended.</summary>
public sealed record AresNoWindow : AresProblem
{
    public override string Text => "ares started, but its window did not open.";
}

/// <summary>Any other error line ares wrote.</summary>
public sealed record AresSaid(string Message) : AresProblem
{
    public override string Text => $"ares says: {Message}";
}
