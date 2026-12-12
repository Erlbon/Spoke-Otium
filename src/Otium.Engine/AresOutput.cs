using System.Text.RegularExpressions;

namespace Otium.Engine;

/// <summary>
/// Reads what ares writes to its output. In kiosk mode ares shows no dialog: it writes "error: ..." and ends, with exit
/// code 0 even when the game did not start (the trial of 12 Dec 2026). So its words, not its exit code, say what went
/// wrong. The texts are ares v148's (desktop-ui/emulator/emulator.cpp, desktop-ui/desktop-ui.cpp).
/// </summary>
public static partial class AresOutput
{
    [GeneratedRegex(@"^(?<console>.+?) - (?<type>.+?) \((?<region>[^)]+)\) is required to play this game\.?\s*$")]
    private static partial Regex RequiredRegex();

    /// <summary>The problems in ares's output, in the order ares wrote them. Warnings ares runs on are left out.</summary>
    public static IReadOnlyList<AresProblem> Read(IEnumerable<string> lines)
    {
        var problems = new List<AresProblem>();
        var list = lines.Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();
        for (int i = 0; i < list.Count; i++)
        {
            string line = list[i];
            var required = RequiredRegex().Match(line);
            if (required.Success)
            {
                problems.Add(new SystemFileMissing(required.Groups["console"].Value, required.Groups["type"].Value,
                    required.Groups["region"].Value));
                continue;
            }
            if (!line.StartsWith("error:", StringComparison.OrdinalIgnoreCase)) continue;
            string message = line["error:".Length..].Trim();

            // The line after "firmware is missing or invalid." names the file; it is read above.
            if (message.StartsWith("firmware is missing", StringComparison.OrdinalIgnoreCase)) continue;
            // ares runs on without sound, and a video driver it cannot use is handled by the launcher.
            if (message.StartsWith("Failed to initialize", StringComparison.OrdinalIgnoreCase)) continue;

            const string multiple = "Multiple possible game types detected for:";
            if (message.StartsWith(multiple, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(new ConsoleAmbiguous(message[multiple.Length..].Trim()));
                continue;
            }
            const string missingPath = "path does not exist:";
            if (message.StartsWith(missingPath, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add(new GameMissing(message[missingPath.Length..].Trim()));
                continue;
            }
            problems.Add(new AresSaid(message));
        }
        return problems;
    }

    /// <summary>True when ares said it could not use its video driver.</summary>
    public static bool VideoFailed(IEnumerable<string> lines) =>
        lines.Any(l => l.Contains("video driver", StringComparison.OrdinalIgnoreCase)
                    && l.Contains("Failed to initialize", StringComparison.OrdinalIgnoreCase));
}
