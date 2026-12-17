using System.Diagnostics;

namespace Otium.Engine;

/// <summary>How a game ended.</summary>
/// <param name="ExitCode">ares's exit code; 0 also when a game failed, so read <paramref name="Problems"/>.</param>
/// <param name="Problems">What ares said went wrong, if anything.</param>
/// <param name="ClosedByRoda">True when Roda closed it, false when the person left the game or ares ended.</param>
/// <param name="Killed">True when ares did not close when asked and was ended.</param>
public sealed record AresEnd(int ExitCode, IReadOnlyList<AresProblem> Problems, bool ClosedByRoda, bool Killed);

/// <summary>A game running in ares.</summary>
public sealed class AresSession
{
    readonly Process process;
    readonly List<string> output;
    readonly TaskCompletionSource<AresEnd> ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    volatile bool closedByRoda, killed;

    internal AresSession(Process process, AresConsole console, List<string> output)
    {
        this.process = process;
        this.output = output;
        Console = console;
        process.Exited += (_, _) => Finish();
        if (process.HasExited) Finish();
    }

    /// <summary>The console the game is for.</summary>
    public AresConsole Console { get; }

    /// <summary>ares's process id.</summary>
    public int ProcessId => process.Id;

    /// <summary>Completes when ares has ended.</summary>
    public Task<AresEnd> Ended => ended.Task;

    /// <summary>What ares has written so far.</summary>
    public IReadOnlyList<string> Output { get { lock (output) return [.. output]; } }

    /// <summary>
    /// ares's visible windows. When ares was started full screen in kiosk mode they were two: the picture, and ares's
    /// ordinary window with a title, hidden behind it. Roda now starts it windowed (3706A), and how many windows it shows
    /// then has not been looked at. Roda keeps them out of its window list; the game is ares's picture.
    /// </summary>
    public IReadOnlyList<IntPtr> Windows => process.HasExited ? [] : Native.VisibleWindows(process.Id);

    /// <summary>Whether the game has the keyboard.</summary>
    public bool HasFocus => !process.HasExited && Native.ProcessOf(Native.GetForegroundWindow()) == (uint)process.Id;

    /// <summary>Gives ares the keyboard. ares does not take it when another program starts it.</summary>
    public bool Focus()
    {
        if (process.HasExited) return false;
        process.Refresh();
        var window = process.MainWindowHandle;
        return window != IntPtr.Zero && Native.SetForegroundWindow(window);
    }

    /// <summary>
    /// Asks ares to close, as its own window's close button does: it unloads the game and saves its settings. ares answers
    /// only on its window with a title, so every window of it is asked. When it has not ended in time it is ended.
    /// </summary>
    public async Task<AresEnd> CloseAsync(TimeSpan wait)
    {
        closedByRoda = true;
        foreach (var window in Windows) Native.PostMessage(window, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        try { await process.WaitForExitAsync().WaitAsync(wait); }
        catch (TimeoutException)
        {
            killed = true;
            try { process.Kill(); } catch (InvalidOperationException) { }
        }
        return await Ended;
    }

    void Finish()
    {
        if (ended.Task.IsCompleted) return;
        try { process.WaitForExit(); } catch (InvalidOperationException) { }
        List<string> lines;
        lock (output) lines = [.. output];
        int code;
        try { code = process.ExitCode; } catch (InvalidOperationException) { code = -1; }
        ended.TrySetResult(new AresEnd(code, AresOutput.Read(lines), closedByRoda, killed));
    }
}
