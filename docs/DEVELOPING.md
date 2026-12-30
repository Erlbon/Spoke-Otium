# Spoke-Otium for developers

Back to the [README](../README.md).

## The parts

| Part | What it is |
|---|---|
| `Otium.Engine` | The engine, a .NET 10 library for 64-bit Windows 10 and 11 |
| `otium.exe` (`Otium.Cli`) | The program that Roda starts. You can also use it to try the engine without Roda |
| `Otium.Tests` | The tests of the engine's rules. They do not start ares |

No code of ares is in this repository, and the release does not include ares.

## How a game starts in ares

`AresLauncher.StartAsync` starts a game. It returns when the game is up or has failed. ares leaves these steps to the
program that starts it:

| Step | Why |
|---|---|
| Finds the console from the file | ares does not start a `.gb` file without the name of the console. The first bytes tell `.gb` and `.bin` files apart. This step cannot name a CD (`.cue`, `.chd`): for a CD, Roda sends the console that `scan` found |
| Looks for the console's system file | Roda can ask for a missing file before ares starts. A checksum tells which file it is. ares has no checksums for the Saturn, so its newest file is used for every region |
| Gives a game its own saves folder when it needs one | ares names a save after the file name only. A second game with the same console and file name gets `Same name 2` in the saves folder. `Same names.json` there says which game has which |
| Writes the settings file of ares | It sets the keys, Escape to leave the game, the folder for saves, and the system files. At first, ares has no keys set. All other settings stay as they are |
| Starts ares in kiosk mode, in a window | ares then shows no menus and no file dialog |
| Tries again with Direct3D when the video driver fails | On a PC with no graphics card, ares crashed with its own choice (OpenGL 3.2) |
| Gives ares the keyboard | ares does not take it when another program starts it |
| Holds the speed on a PC without sound | ares uses the sound to keep the speed. Without a sound device, a NES game ran almost four times too fast. So ares waits for the screen instead |
| Reads the output of ares, not its exit code | In kiosk mode, ares writes the error in its output, and its exit code is 0 |

`AresSession.CloseAsync` closes a game in the same way as the close button of ares. It ends ares by force only when ares
does not answer.

## How it finds games

`GameScanner` looks through the folders and finds the console of each game. `tools/Make-GameNames.ps1` makes the list of
game names from libretro-database.

`GameSounds` lists the music and sound effects of a ScummVM game from the game's own files, and makes one of them into a
WAV file.

- It reads games made with SCUMM version 5 and 6. These were tried: Monkey Island 1 (CD), Monkey Island 2, Fate of
  Atlantis, Day of the Tentacle, and Sam & Max.
- It also reads The 7th Guest.
- It does not read sounds that are only for an AdLib card or a PC speaker.
- It does not read `MONSTER.SOU`, the voice file of the talking versions. The effects in it are mixed with the voices.

## Try it without Roda

```powershell
otium play game.nes --ares <folder>\ares.exe --settings <folder>\settings.bml
otium play game.gba --ares <folder>\ares.exe --settings <folder>\settings.bml --system-file <folder>\gba_bios.bin
otium consoles
otium identify <file>
```

`otium help` lists all the options.

## How Roda uses it

Roda starts `otium.exe` and reads its JSON. It loads none of this code, so a new Otium does not need a new Roda. Roda
carries a starting copy, and its Spokes page gets newer ones from the releases of this repository.

- Each message is one line of JSON in UTF-8, with camelCase names. A field without a value is left out.
- **Add fields, but never rename or remove them.**
- Otium writes problems that do not stop the command to its error output. For example, `scan` names each file that it
  could not read.

| Command | Standard input | Answer |
|---|---|---|
| `scan --library <file> --known <file> --covers <folder> [--scummvm <exe> --scummvm-config <file>]` | - | `systems` (`id`, `name`, `covers`, `nameable`, and what starts its games: `part` and `program`, or `emulator`), `emulators` (`id`, `name`, `exeNames`, `found`), `games` (`path`, `system`, `name`, `size`, `lastPlayed`, `cover`, `coverMissing`, `scummVm`, `dos`, and `sounds`: true when the next command can list them) |
| `sounds --folder <game>` | - | `sounds` (`id`, `kind`: `music` or `effect`, `seconds`, the game's own `number` or `name`, and `midi`: true for notes, which need the two options below) |
| `sound <id> --folder <game> --to <wav> [--fluidsynth <libfluidsynth-3.dll> --soundfont <sf2>]` | - | `file`: the WAV file just written, or an MP3, FLAC or WAV track the game keeps as a file of its own (an Ogg track is decoded) |
| `covers --covers <folder>` | a list of `system` and `name`; held open while Roda waits | `fetched`, a number |
| `system-file <file> --console <ares's name>` | - | `fits`, `keepAs` (the start of the name to keep it under), `found` (`console`, `type`) |
| `run` | a request: `game` as `scan` gave it, `library`, `programs` (part id to its program), `saves`, `aresSettings`, `scummVmConfig`, `dosBoxConfig`, `dosProgram`, `fluidSynth`, `soundFont`, `mt32Roms`, `pads` as `pads` gave them. Then `close` closes the game, when `closes` was true | `event`: `started` (`processId`, `program`, `closes`) and, when the game is over, `ended`; or `notStarted`. Both ends carry `problems` (`text`, and `systemFile` when the console lacks its own file). The game goes on when Roda closes |
| `pads` | `reset` ignores what is held until it is let go; the end of input ends the command | `pads` at the start and when they change; `action`: `up`, `down`, `left`, `right`, `accept`, `back`, `leave` |

The library file belongs to Roda. Otium only reads it (`folders`, `named`, `emulators`, `systemFiles`, `lastPlayed`,
`dosPrograms`, `dosMt32`). The `--known` file belongs to Otium: it holds what a scan learnt about each file.

### The words Otium shows

Roda shows the `text` of a problem to the user as it is, when a game does not start. So write it for the user. Roda has
its own words only for a missing system file. When you change a text, also change its translation in Roda's `texts.json`.

## Build and test

```powershell
dotnet build Spoke-Otium.slnx -p:Platform=x64
dotnet test  Spoke-Otium.slnx -p:Platform=x64
```

On Linux or macOS, add `-p:EnableWindowsTargeting=true` to compile. Some tests need Windows to run.

### Make a release

GitHub makes the releases (`.github/workflows/release.yml`).

1. In a pull request, change the version in `Directory.Build.props`.
2. In the same pull request, write the release notes in `docs/release-notes/<version>.md`.
3. Merge the pull request when its check passes.

After the merge, GitHub runs the tests again on Windows, checks the packed program (`tests/Start-Packed.ps1`), and
publishes the release. If a step fails, it publishes nothing. A version that already has a tag is not published again.

`pack.ps1` makes the release files: the zip, a small zip whose name ends in `-net10`, `part.json` and `SHA256SUMS`. The small
one has no .NET in it: it runs on the .NET that Roda's Spokes share. The script downloads SDL3, which reads the controllers.
