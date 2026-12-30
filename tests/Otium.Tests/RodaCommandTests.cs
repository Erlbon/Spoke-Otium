using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Otium.Cli;
using Otium.Engine;

namespace Otium.Tests;

public class RodaCommandTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "otium-roda-" + Guid.NewGuid().ToString("N"));

    public RodaCommandTests() => Directory.CreateDirectory(Path.Combine(folder, "games"));

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void A_scan_leaves_the_library_to_Roda_and_keeps_what_it_learnt_in_its_own_file()
    {
        string game = Path.Combine(folder, "games", "Test.nes"), libraryFile = Path.Combine(folder, "library.json"), known = Path.Combine(folder, "known.json");
        File.WriteAllBytes(game, new byte[64]);
        var library = new GameLibrary();
        library.AddFolder(Path.Combine(folder, "games"));
        library.LastPlayed[game] = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc);
        library.Save(libraryFile);
        string before = File.ReadAllText(libraryFile);

        var answer = RodaCommands.Scan(libraryFile, known, Path.Combine(folder, "Covers"), null, null);

        var found = Assert.Single(answer.Games);
        Assert.Equal(("nes", "Test", true), (found.System, found.Name, found.CoverMissing));
        Assert.Equal(20, found.LastPlayed!.Value.Day);
        Assert.Equal("ares.exe", answer.Systems.Single(s => s.Id == "nes").Program);
        Assert.Equal(before, File.ReadAllText(libraryFile));
        Assert.Contains("Test.nes", File.ReadAllText(known));
    }

    [Fact]
    public void A_file_that_is_not_the_consoles_own_system_file_does_not_fit()
    {
        string file = Path.Combine(folder, "wrong.bin");
        File.WriteAllBytes(file, new byte[64]);

        var answer = RodaCommands.SystemFile(file, AresConsoles.GameBoyAdvance);

        Assert.False(answer.Fits);
        Assert.Null(answer.Found);
        Assert.Equal("GameBoyAdvance", answer.KeepAs);
    }

    [Fact]
    public void Any_file_fits_the_Saturn_unless_it_is_another_consoles()
    {
        string file = Path.Combine(folder, "saturn.bin");
        File.WriteAllBytes(file, new byte[64]);
        Assert.True(RodaCommands.SystemFile(file, AresConsoles.Saturn).Fits);
    }

    [Fact]
    public void A_damaged_library_is_said_in_words()
    {
        string file = Path.Combine(folder, "library.json");
        File.WriteAllText(file, "{ half");
        Assert.Contains("damaged", Assert.Throws<InvalidOperationException>(() => GameLibrary.Load(file)).Message);
    }

    /// <summary>A program that writes to standard output stands in for the emulator: its words must not reach Roda.</summary>
    [Theory]
    [InlineData("@echo words of its own\r\n", "started", "ended")]
    [InlineData("@exit 3\r\n", "notStarted")]
    public void Run_tells_how_it_went_and_nothing_the_program_said(string emulatorDoes, params string[] told)
    {
        string game = Path.Combine(folder, "games", "disc.iso"), libraryFile = Path.Combine(folder, "library.json");
        File.WriteAllText(game, "");
        string emulator = Path.Combine(folder, "pcsx2.cmd");
        File.WriteAllText(emulator, emulatorDoes);
        var library = new GameLibrary();
        library.Emulators["pcsx2"] = emulator;
        library.Save(libraryFile);
        string request = JsonSerializer.Serialize(new
        {
            game = new { path = game, system = "ps2", name = "Disc" }, library = libraryFile, programs = new { }, saves = folder,
            aresSettings = "", scummVmConfig = "", dosBoxConfig = "",
        });

        string program = typeof(RodaCommandTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "OtiumFolder").Value!;
        using var otium = Process.Start(new ProcessStartInfo(Path.Combine(program, "otium.exe"), "run")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        })!;
        otium.StandardInput.WriteLine(request);
        string[] lines = otium.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(told, lines.Select(l => JsonDocument.Parse(l).RootElement.GetProperty("event").GetString()));
    }
}
