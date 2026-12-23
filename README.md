# Spoke-Otium

The games engine for [Roda](https://github.com/Erlbon/Roda): it starts console games for Roda's Games room. *Otium* is
Latin for leisure: the time that is your own. Like every Roda Spoke, it has a repository and a licence of its own:
Apache 2.0.

It starts games with [ares](https://ares-emu.net) (ISC), a multi-system emulator that runs as a program of its own.
No code of ares is in here, and ares is not shipped: Roda fetches it from ares's own releases when the person says yes.
Roda chose ares as its one engine for now, and set RetroArch aside (Roda's roadmap, section 3ao, questions 2800-2806).
Games for newer consoles start in the emulator the person installed (2803A).

It also finds the games for the Games room's library (`GameScanner`): it looks through the folders the person chose,
works out each game's console from its file type, the marks inside a disc image or the folder's name, and names it from
a list of 86,259 games made from [libretro-database](https://github.com/libretro/libretro-database) (CC BY-SA 4.0, see
`THIRD-PARTY-NOTICES.md`; `tools/Make-GameNames.ps1` makes it again). Box covers are fetched on a yes, never shipped.

It lists the music and sound effects of a ScummVM game (`GameSounds`) from the game's own files, with nothing unpacked, and
makes the one that is asked for into a WAV file. It reads LucasArts' SCUMM version 5 and 6 games (tried with Monkey Island 1
on CD, Monkey Island 2, Fate of Atlantis, Day of the Tentacle and Sam & Max) and The 7th Guest. Not read: sounds a game has
only for an AdLib card or a PC speaker, and the recordings in the talking versions' voice file (`MONSTER.SOU`), where the
effects are mixed with the voices.

- `Otium.Engine` is a .NET 10 library (`net10.0-windows`, 64-bit Windows 10 and 11).
- `otium.exe` (`Otium.Cli`) is what Roda runs. It also starts a game from the command line, for trying the engine
  without Roda.
- `Otium.Tests` tests the engine's rules. ares is not started there.

## What it does

`AresLauncher.StartAsync` starts a game and returns once it is up or has failed. On the way it does what ares leaves to
the program that starts it (found in a trial of ares v148 on 12 Dec 2026):

| Step | Why |
|---|---|
| Finds the console from the file | ares refuses a `.gb` file without being told the console. `.gb` and `.bin` are told apart by their first bytes. A CD (`.cue`, `.chd`) is not named yet |
| Says when a console's own system file is missing, before ares starts | Roda's 2804A. A system file the person points at is found by its checksum |
| Writes ares's settings file | Keys (nothing is bound in ares from the start), Escape to leave the game, the saves folder, the system files. ares keeps its own defaults for the rest |
| Starts ares in kiosk mode in a window (never full screen, Roda's 3706A), with the console named | No menus, no file dialog, nothing of ares's own look |
| Tries again with Direct3D when ares's video driver fails | ares crashed with its own choice (OpenGL 3.2) on a PC with no graphics card, and does not fall back by itself |
| Gives ares the keyboard | ares does not take it when another program starts it |
| Holds the speed on a PC without sound | ares waits on the sound to keep a game at the console's speed. Without a sound device the NES test ran close to four times too fast; waiting on the screen instead held it at 62 pictures a second |
| Reads ares's words, not its exit code | In kiosk mode ares says what went wrong in its output, and exits with 0 either way |

`AresSession.CloseAsync` closes a game as ares's own close button does, and ends ares only when it does not answer.

## Use

```powershell
otium play game.nes --ares <folder>\ares.exe --settings <folder>\settings.bml
otium play game.gba --ares <folder>\ares.exe --settings <folder>\settings.bml --system-file <folder>\gba_bios.bin
otium consoles
otium identify <file>
```

`otium help` lists every option. The keys: arrows, X and Z (the NES's A and B), S and A, Q and W, Return for Start,
Right Shift for Select, Escape to leave.

## Tried

In a Hyper-V test machine with no graphics card and no sound device (12 Dec 2026), with the free 240p Test Suite: the
NES test started from an empty settings folder in 5.9 s (with the switch to Direct3D), took the keys, kept to 62
pictures a second, and Escape left it. The Game Boy test started as Game Boy Color, which its header allows. The Game
Boy Advance test was refused before ares started, for want of its system file. A `.cue` file was refused as not known.

Not tried: a controller, sound, saves, and any console past the Game Boy with a game.

## How Roda uses it

Roda starts `otium.exe` and reads its JSON; it loads none of this code, so a release here needs no new Roda. A copy
comes with Roda, and the Spokes page fetches newer ones (`pack.ps1` makes the files it reads). ares itself comes as a
program of its own.

### For Roda

Every message is one line of JSON in UTF-8, with camelCase names. Fields are only added, never renamed or removed, and
a field without a value is left out. What went wrong without stopping the command is said on standard error.

| Command | Standard input | Answer |
|---|---|---|
| `scan --library <file> --known <file> --covers <folder> [--scummvm <exe> --scummvm-config <file>]` | - | `systems` (`id`, `name`, `covers`, `nameable`, and what starts its games: `part` and `program`, or `emulator`), `emulators` (`id`, `name`, `exeNames`, `found`), `games` (`path`, `system`, `name`, `size`, `lastPlayed`, `cover`, `coverMissing`, `scummVm`, `dos`, and `sounds`: true when the next command can list them) |
| `sounds --folder <game>` | - | `sounds` (`id`, `kind`: `music` or `effect`, `seconds`, the game's own `number` or `name`, and `midi`: true for notes, which need the two options below) |
| `sound <id> --folder <game> --to <wav> [--fluidsynth <libfluidsynth-3.dll> --soundfont <sf2>]` | - | `file`: the WAV file just written, or an MP3, FLAC or WAV track the game keeps as a file of its own (an Ogg track is decoded) |
| `covers --covers <folder>` | a list of `system` and `name`; held open while Roda waits | `fetched`, a number |
| `system-file <file> --console <ares's name>` | - | `fits`, `keepAs` (the start of the name to keep it under), `found` (`console`, `type`) |
| `run` | a request: `game` as `scan` gave it, `library`, `programs` (part id to its program), `saves`, `aresSettings`, `scummVmConfig`, `dosBoxConfig`, `dosProgram`, `fluidSynth`, `soundFont`, `mt32Roms`, `pads` as `pads` gave them. Then `close` closes the game, when `closes` was true | `event`: `started` (`processId`, `program`, `closes`) and, when the game is over, `ended`; or `notStarted`. Both ends carry `problems` (`text`, and `systemFile` when the console lacks its own file). The game goes on when Roda closes |
| `pads` | `reset` ignores what is held until it is let go; the end of input ends the command | `pads` at the start and when they change; `action`: `up`, `down`, `left`, `right`, `accept`, `back`, `leave` |

The library file is Roda's: Otium only reads it (`folders`, `named`, `emulators`, `systemFiles`, `lastPlayed`,
`dosPrograms`, `dosMt32`). What a scan learns about each file goes in the `--known` file, which is Otium's.

## Build and test

```powershell
dotnet build Spoke-Otium.slnx -p:Platform=x64
dotnet test  Spoke-Otium.slnx -p:Platform=x64
.\pack.ps1   # the release files, in release\
```
