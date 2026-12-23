# Third-party notices

Spoke-Otium's own source contains no code of other projects. It carries one list of game names, its release package
carries SDL3 and NVorbis, and it starts programs of their own.

## libretro-database (CC BY-SA 4.0)

`src/Otium.Engine/GameNames.tsv.gz` is made by `tools/Make-GameNames.ps1` from the No-Intro and Redump .dat files in
https://github.com/libretro/libretro-database, at the commit named in that script. It keeps each game's name and the
CRC32 of its file, for the consoles listed in `tools/game-name-lists.txt`. libretro-database is under the Creative Commons
Attribution-ShareAlike 4.0 licence (https://creativecommons.org/licenses/by-sa/4.0/); the names list is shared under the
same licence.

## SDL3 (zlib)

`SDL3.dll` from https://github.com/libsdl-org/SDL, release 3.4.22, unchanged, reads the controllers. The release package
carries it with its licence, `LICENSE-SDL3.txt`.

## NVorbis (MIT)

https://github.com/NVorbis/NVorbis, release 0.10.5, unchanged, decodes the Ogg music of the games. It is inside `otium.exe`.

> MIT License
>
> Copyright (c) 2020 Andrew Ward
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

## libretro-thumbnails

Box covers are not shipped. When the person says yes, Spoke-Otium fetches each game's cover from
https://github.com/libretro-thumbnails and keeps it on the PC.

## ares

A multi-system emulator, https://github.com/ares-emulator/ares, under the ISC licence, with BSD notices for some of its
parts (see ares's own `LICENSE` and its `thirdparty` folder). Spoke-Otium starts it as a separate program and does not
ship it; Roda fetches it from ares's own releases on the person's yes.

## FluidSynth

https://github.com/FluidSynth/fluidsynth, LGPL-2.1, plays a game's notes with a SoundFont. Spoke-Otium loads the copy that
comes with DOSBox Staging, when Roda names it, and does not ship it.

## ScummVM

The formats of the games' sound files are facts read from ScummVM's source (https://github.com/scummvm/scummvm, GPL-3.0).
None of its code is in here, and ScummVM itself runs as a separate program.

## The emulators for newer consoles

Dolphin, PCSX2, PPSSPP, RPCS3, Cemu, melonDS, Azahar, Flycast, xemu, Xenia and shadPS4 are neither shipped nor fetched.
Spoke-Otium finds a copy the person installed and starts it with the command line its own documentation or source gives
(named in `src/Otium.Engine/EmulatorList.cs`).

Spoke-Otium uses facts read from ares v148's source to talk to it: the consoles' names, their file types, the names and
checksums of their system files, the order of ares's keyboard keys, the paths in its settings file and the words of its
error messages. Each is named in the code where it is used.
