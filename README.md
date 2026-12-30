# Spoke-Otium

Spoke-Otium starts your console games for the Games room in [Roda](https://github.com/Erlbon/Roda). It also finds the
games on your PC and gives them their names.

*Otium* is Latin for "leisure": the time that is your own.

You do not start Otium yourself. Roda includes it and starts it.

## Which games it starts

| Games | What starts them |
|---|---|
| NES, Super Nintendo, Nintendo 64, Game Boy, Game Boy Color, Game Boy Advance | ares |
| SG-1000, Master System, Game Gear, Mega Drive, 32X, Mega CD, Saturn | ares |
| PlayStation, PC Engine, Neo Geo Pocket, WonderSwan, Atari 2600, ColecoVision | ares |
| Nintendo DS and 3DS, GameCube, Wii, Wii U, PlayStation 2, 3 and 4, PSP, Dreamcast, Xbox, Xbox 360 | An emulator that you install yourself, for example Dolphin or PCSX2 |
| Adventure games that ScummVM knows | ScummVM |
| DOS games | DOSBox Staging |

These programs are not part of Otium. Roda downloads [ares](https://ares-emu.net), ScummVM and DOSBox Staging from their
makers when you say yes.

## What you need

- **Your own games.** No games are included. In the Games room, choose the folder that has your games.
- **System files for some consoles.** These consoles need a file from the console itself: Game Boy Advance, Mega CD,
  PlayStation, Saturn, Neo Geo Pocket, Neo Geo Pocket Color and ColecoVision. Roda asks you for the file when you start
  a game.

## The keys in ares

| Key | Button |
|---|---|
| Arrow keys | Direction |
| **X** and **Z** | The two main buttons (A and B on the NES) |
| **S** and **A** | The other two buttons |
| **Q** and **W** | The shoulder buttons |
| **Enter** | Start |
| **Right Shift** | Select |
| **Esc** | Leave the game |

You can also use a controller. Games open in a window, not in full screen.

## How it finds your games

Otium looks through the folders you choose. It finds the console from the file type, from the disc image, or from the name
of the folder. If it cannot find the console, Roda asks you.

The names come from a list of 86,259 games. Roda downloads the box covers only when you say yes.
Otium then asks GitHub for each cover by the name of the game. For a game that is not in the list, that is the name of
your file.

Otium can also list the music and sound effects of some ScummVM games, and save one as a sound file.

## For developers

The build, the releases, the command line, and the messages between Roda and Otium are in
[docs/DEVELOPING.md](docs/DEVELOPING.md).

## Licence

Apache License 2.0, see [LICENSE](LICENSE). The list of game names is made from
[libretro-database](https://github.com/libretro/libretro-database) (CC BY-SA 4.0). For this and the other parts, see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
