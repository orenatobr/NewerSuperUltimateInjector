# NewerSuperUltimateInjector

_Named after Asdolo's New Super Ultimate Injector, whose Virtual Console method it follows for GBA. It is an independent project with no code or files from that tool._

Turns Game Boy, Game Boy Color, Game Boy Advance, Nintendo 64 and Nintendo DS games into CIAs that install on a 3DS with custom firmware and start from the
HOME Menu like any other title. There is a macOS app (Apple silicon) and a Windows exe (x64), with the same window.

![NewerSuperUltimateInjector, Game Boy Advance mode](docs/screenshots/gba.png)

![NewerSuperUltimateInjector, Nintendo 64 mode](docs/screenshots/n64.png)

![The DS game card banner at rest and turning](docs/screenshots/ds-card.png)

- **Game Boy Advance** uses the Virtual Console method of [New Super Ultimate Injector](https://gamebrew.org/wiki/New_Super_Ultimate_Injector_3DS)
  (Asdolo): the ROM goes into a Virtual Console GBA title, so the 3DS runs it with its own GBA hardware mode.
- **Nintendo 64** makes one CIA per game that runs on [ctr64](https://github.com/gl91306/ctr64) (Mupen64Plus-Next and GLideN64
  on the 3DS). It needs a **New 3DS**: every CIA is built in ctr64's 178 MB memory mode, which an Old 3DS does not have. The
  emulator is inside the app. The title behaves like a Virtual Console one: HOME button prompt, the notice on the bottom screen,
  and the same banner, sound and icon.
- **Nintendo DS** makes one CIA per game that is a **forwarder**: a DS game runs in the console's DS mode, which cannot read
  anything inside a CIA, so the ROM stays on the SD card and the CIA tells [nds-bootstrap](https://github.com/DS-Homebrew/nds-bootstrap)
  which file to start. See [Nintendo DS](#nintendo-ds).
- **Game Boy** and **Game Boy Color** put the ROM into a Virtual Console title, as New Super Ultimate Injector does. They are
  the two modes that need a file of yours: a base CIA. See [Game Boy and Game Boy Color](#game-boy-and-game-boy-color).

**GBA, N64 and DS need no file of yours** (GBA accepts a base CIA, see the options). They can be made from the ROM alone: the app has its own base for a GBA Virtual Console title,
and draws its own banner and icon in the Virtual Console look (a framed screen and a name plate on the banner model, the icon bevel, and
its own jingle). The preview shows the banner animated as the HOME Menu will play it: the 3D model turns and, for a cartridge, spins.
The GBA base is written by the app itself and is **experimental**: see Status.

The window layout, the install scripts and the packaging follow [TeconmoonWiiVCInjector](https://github.com/orenatobr/TeconmoonWiiVCInjector).

## Install

macOS or Windows with Git Bash, in a terminal:

    curl -fsSL https://raw.githubusercontent.com/orenatobr/NewerSuperUltimateInjector/main/install.sh | bash

Windows, in PowerShell:

    irm https://raw.githubusercontent.com/orenatobr/NewerSuperUltimateInjector/main/install.ps1 | iex

Both check the SHA-256 of what they download (a check against a damaged download, not against a hostile release: the checksum sits next to the file). The release files also carry a GitHub build attestation, so you can prove that they were built by this repository's workflow: `gh attestation verify <file> --repo orenatobr/NewerSuperUltimateInjector --signer-workflow orenatobr/NewerSuperUltimateInjector/.github/workflows/ci.yml`. The installers accept only https addresses. The macOS app is ad-hoc signed, not notarized, so a zip downloaded in a browser is
blocked by Gatekeeper; the command above avoids that. You can also take the files from the
[latest release](https://github.com/orenatobr/NewerSuperUltimateInjector/releases/latest).

## Use

1. Pick **Game Boy Advance**, **Nintendo 64**, **Nintendo DS**, **Game Boy** or **Game Boy Color** at the top.
2. Choose the ROM. The app fills in the name (edit it) and a title ID. The ID is derived from the ROM, so the same game always
   gets the same one and a new CIA replaces the old title instead of adding a copy.
3. Optionally a picture for the banner and the icon, and where to save. The preview shows the result.
4. **Create CIA**. Copy the file to the console and install it with FBI.

| Option | Where | What it does |
|---|---|---|
| Save memory | GBA | Detected from the ROM (SRAM, EEPROM, Flash, clock). EEPROM games do not say if they have 8 or 64 KiB, so 8 KiB is assumed; if saving fails, choose 64 KiB. |
| Game settings | N64 | `settings.txt` of the game: filter, frame skip, button map and the rest. ctr64 also edits it from its own menu on the console. Some games can start with their own defaults, for example Pokémon Stadium 2 (frame skip off). |
| Base CIA | GBA, GB, GBC | The Virtual Console CIA of that console the emulator comes from. Optional for GBA: with one, its emulator settings are kept (and its save type, when it already holds the same game) instead of using the app's experimental base. Each mode remembers its own between runs. |
| SD card folder | DS | The folder of the card that holds the ROM, `/roms/nds` to start with. The file name must be the same on the card. |
| Year | all | Written on the banner plate ("Released: 1998"). Filled in for the games the author already had. |
| Picture | all | A title screen or box art in PNG or JPEG; without one a placeholder is drawn. **Download** looks the ROM's file name up in [libretro-thumbnails](https://github.com/libretro-thumbnails) on GitHub, only when you press it. |
| Cartridge labels folder | all | A folder of your own pictures (for example a pack of cartridge labels) named like the ROMs. When the ROM is chosen, the picture with the same name is taken for you; a picture you chose by hand is never replaced. Names are compared ignoring case, region tags and punctuation. Subfolders up to three levels deep are searched. |
| 3D cartridge banner | all | **On by default.** The banner is a cartridge (a GBA, a Game Boy, a Game Boy Color or an N64 one, or a DS game card) with the picture on its label and, under it, a plate with the console, the name and the year. It rests facing you for five seconds, then turns once around (showing the back of the cartridge), and repeats; the plate stays where it is. The preview plays exactly that. **Download** then looks for the box art first and fits it to the shape of the label: a Game Boy, Game Boy Color or GBA box loses the console's name down its side and is kept whole, with blurred sides; other boxes are cropped. The icon keeps the Virtual Console frame. Untick it for a flat banner in the Virtual Console style (purple frame for GBA, green for N64). See below. |

Two things to know about the N64 settings on the console. The settings of a `games/<ROM>.txt` file that already exists on the SD
card win over the ones inside the CIA, so a new default (for example the frame skip of Pokémon Stadium 2) does not show on a
console that already has that file: delete the file to get it. The 31 known games use a fixed ROM name inside the CIA (for example
`Super Mario 64 (USA)`; the list is `N64Catalog.RomNames` in `src/Injector.Core/N64/N64Catalog.cs`). If you made a CIA of one of
them with an earlier version from a file with another name, rename that game's save and its `games/<ROM>.txt` in
`sdmc:/3ds/ctr64/` (the `saves` and `games` folders) to the new name.

ctr64 stretches the picture of an N64 game to fill the 4:3 screen, cutting the black borders the game draws around it (up to 11% a
side). Pokémon Stadium 2 and Perfect Dark come with that crop already off: on the first run the CIA writes an empty
`games/<ROM>.nocrop` file next to the game's settings, and ctr64 then keeps only the stretch of the video rectangle. Deleting the
game's `games/<ROM>.txt` makes the CIA write both files again, so the crop stays off for these two games. The 32-bit mode of
ctr64's dynamic recompiler is off in these CIAs, so a `sdmc:/3ds/ctr64/r32.txt` file is ignored: its stubs cannot reach the 32 MB
translation cache. A long play session no longer throws away the code saved earlier: when a session fills the cache, the file
restored at the start is kept, so the next start is not slow.

### The 3D cartridge banner

The label of a real cartridge is publisher art that is not in any public collection the app can fetch (libretro-thumbnails has
box art, title screens and in-game shots, but no cartridge labels), so the picture is whatever you give it: a file you choose, a
file in your labels folder, or the box art that Download finds, fitted to the shape of the label (2:1 on a GBA cartridge, nearly square and
taller than wide on an N64 one). A picture you give is never changed, only cropped.

The cartridge is drawn by the app. The model of a cartridge in the HOME Menu belongs to Nintendo and is not used: the geometry,
the texture and the turning animation are written by this app into the plain banner model of bannertool (MIT), so nothing of
Nintendo's is in it. The proportions, the recessed label, the curved band and chevron of the GBA, the domed column and wings of the N64 and the backs were measured on photos of official cartridges. The name plate is drawn by the app too, on the same texture; it is its own part of the model, on its own bone, so it stays still while the cartridge turns. The sound is the app's own jingle.

![A GBA and an N64 cartridge at rest, turning and back](docs/screenshots/cartridge.png)

**The N64 cartridge has been seen in the HOME Menu of a New 3DS XL** (turning, with the plate still); the GBA one has not been tried on a
console yet. The model is also checked by reading it back with the app's own CGFX reader and by drawing it, but the HOME Menu is
stricter than any reader. If it misbehaves after installing, delete the title under Settings, Data Management, and install the same
game with the option unticked. The plate is always the same shape: a title that fits is one line in the middle of it, a longer one takes two lines (the year follows the title), so that the letters stay readable on the small screen.

The CIA is named `[CIA][GBA|N64|NDS] <name> (<REGION>) (Rev N).cia`: the ROM's file name without its tags, then the region (`USA`, `EUR`, `JPN`...) and the revision that the ROM's header says, so `Castlevania - Legacy of Darkness (USA).z64` gives `[CIA][N64] Castlevania - Legacy of Darkness (USA) (Rev 0).cia`. Name the ROM `Name - Subtitle` and the subtitle is in the CIA's name. The name can be edited in the window.

N64 ROMs can be `.z64`, `.v64` or `.n64`. The 31 games the author had already installed keep their old title IDs, names and
years, so reinstalling one replaces it.

## Nintendo DS

The console has to be set up for DS forwarders once, the same way [YANBF](https://github.com/YANBForwarder/YANBF) asks for it:

1. YANBF's `bootstrap.cia` installed (it is the DS-mode title the forwarder jumps to).
2. `sd:/_nds/ntr-forwarder/sdcard.nds` and nds-bootstrap on the card (from the YANBF release, or from TWiLight Menu++ and
   [NTR Forwarder](https://github.com/RocketRobz/NTR_Forwarder)). A console that already starts YANBF forwarders has all of it.

There are two kinds of DS CIA.

### With the ROM inside the CIA

The console installs the ROM as part of the title, so no `.nds` stays on the card. A DS game runs in DS mode, which cannot decrypt
the card, so the app scrambles the ROM with your console's own keystream and the console's encryption writes the plain ROM into the
installed title. The console's installer also wants a title header at the start of every part of a CIA, so one takes the place
of the ROM's first 512 bytes; on the first start the CIA writes the ROM's own bytes back (a tool that verifies the title against
the CIA will then report a difference in that file). That needs your console's keys, once:

1. In GodMode9 open `[M:] MEMORY VIRTUAL`, select `boot9.bin`, press A and copy it to `0:/gm9/out`.
2. Copy `gm9/out/boot9.bin` and `gm9/out/essential.exefs` (GodMode9 keeps it; `movable.sed` also does) to a folder on the computer.
   These files are yours and private: do not share them.
3. Choose that folder in the window, make the CIA and install it to the SD card with FBI. The `.cia` and the `.nds` can then go.

Such a CIA only works on that console, and has to be made again if the console is formatted. Saves are ordinary files,
`sd:/3ds/nds/saves/<ROM name>.sav`; a save in the `saves` folder next to where the ROM used to be is copied there on the first
start. On that first start the CIA also replaces `sd:/_nds/ntr-forwarder/sdcard.nds` with a version that knows where those saves
go, and keeps yours as `sdcard.nds.orig`, to which every other forwarder is handed. The start is slow: on a New 3DS XL with a
128 GB card it took 50 to 55 seconds, and 40 to 43 when the same game was opened again with nothing written to the card in between.
That time is black and white screens, from the restart into DS mode and from nds-bootstrap; `Loading...` shows on the top screen for
a moment only. The CIA writes to the card only what has changed: after a write from 3DS mode the DS side appears to count the card's
free space again (about 11 seconds on that card). Uninstalling the title removes the game and leaves the save.

### As a shortcut to the card

With no keys folder: put the ROM on the card (for example in `sd:/roms/nds/`), make the CIA with the same folder in the window,
and install it with FBI. The CIA holds only the path `sd:/<folder>/<file>.nds`, so renaming or moving the ROM on the card breaks
it: make the CIA again. The icon is the game's own DS icon in the Virtual Console frame, and the publisher is read from the ROM.
Region and revision in the CIA's name come from the ROM's header (`[CIA][NDS] Castlevania - Order of Ecclesia (EUR) (Rev 0).cia`).

A forwarder made by YANBF has another title ID, so both would show on the HOME Menu. To replace one, untick "Pick it from the ROM"
and type its title ID; the version of this app's CIAs is higher, so FBI installs over it.

## Game Boy and Game Boy Color

The 3DS has no Game Boy hardware mode: a Virtual Console title runs the game in Nintendo's own emulator. That emulator is not
something this app can carry, so you give it a **base CIA**: a Virtual Console title you own, as a decrypted `.cia` (GodMode9
dumps an installed one). Use a Game Boy title for the Game Boy mode and a Game Boy Color one for the Color mode: the emulator is
the same, but the settings of a title (`config.ini`, with the Game Boy's colour palette) come with it. The app replaces `rom/rom.bin`, the icon, the banner, the title ID and the product code,
and keeps everything else, including the size of the save memory and the emulator's settings (`config.ini`) of that title. To
replace a title you already have, use that title's own CIA as the base, untick "Pick it from the ROM" and type its title ID
(back up its save first, for example with Checkpoint). Do not share the CIAs: they hold Nintendo's emulator.

## Status

What was checked, and how:

- **GBA**: re-injecting the ROM of a real Virtual Console CIA into that same CIA reproduces it byte for byte (ExeFS, extended
  header, NCCH, TMD, ticket, meta). The app's own base rebuilds that same title's ROM and footer, its
  extended header, its IDs and its flags byte for byte (the test compares them with the real CIA). Other ROMs, sizes and save types
  are covered by unit tests with made-up files. **No GBA CIA from this app has been run on a console or in an emulator yet**: the 3DS
  GBA mode is not emulated by Azahar, so treat GBA as experimental until it has been tried.
- **N64**: re-injecting the ROM of a CIA that ran on a New 3DS reproduces it byte for byte. A CIA made from a different ROM was
  installed in the Azahar emulator and rendered the game. The unit tests, the self test of the engine and the headless self
  test of the window run on every build, on Linux, macOS and Windows.
- **Game Boy Color**: re-injecting the ROM of each of eight real Virtual Console CIAs into that same CIA leaves every RomFS
  file, the ExeFS and the extended header identical; only the product code differs. Unit tests and the self tests use a made-up
  base. **No CIA made by this app has been run on a console yet.**
- **Game Boy**: the same check with nine real Virtual Console CIAs, with the same result. **No CIA made by this app has been run
  on a console yet.**
- **Nintendo DS**: the CIA is checked by unit tests and the self tests. The program inside it is byte for byte the one of a YANBF
  1.6.3 forwarder on a New 3DS XL, and the extended header differs only in the name, the title ID and the signature. **No CIA made
  by this app has been run on a console yet**, and Azahar does not emulate DS mode.
- **Windows**: the exe is built and self tested on a Windows runner in CI; it has not been opened on a desktop by hand.

Not included: IPS patching, the sleep and reset button patches, the colour and ghosting modes of GBA, and the RetroArch, gpSP and mGBA
forwarders of New Super Ultimate Injector; per-game nds-bootstrap settings; nor the other systems it supports (NES, SNES, Mega Drive, and so on).

## What is inside

- `src/Injector.Core`: everything that makes a CIA, in plain C# with no native tools: NCCH, ExeFS, RomFS (the IVFC hash tree),
  CIA with ticket and TMD, SMDH, the LZ11 compression and CGFX textures of banners, the app's own banner and icon art, the GBA footer, the ctr64 and DS forwarder templates. The
  hashes are checked in the tests by a second, independent implementation.
- `src/Injector.App`: the Avalonia window.
- `ctr64/`: the ctr64 patch, the script that rebuilds the emulator, and the notes on the GPL source. See [ctr64/README.md](ctr64/README.md).
- `nds/`: the script that rebuilds the DS forwarder template from YANBF's source.
- `tools/`: scripts used to make the template and the icon, and small helpers for development.
- `packaging/`: `macos.sh` and `windows.sh` build the app and the exe.

## Build from source

You need the .NET 10 SDK.

    dotnet build                      # warnings are errors
    dotnet test                       # about 200 tests; the ones that need real CIAs skip themselves
    INJECTOR_SELFTEST=1 dotnet run --project src/Injector.App                      # engine, ends with ALL OK
    INJECTOR_UITEST=1 dotnet run --project src/Injector.App                        # window, headless, ends with ALL PASS
    bash packaging/macos.sh           # dist/NewerSuperUltimateInjector-macos-arm64.zip (on a Mac)
    bash packaging/windows.sh         # dist/NewerSuperUltimateInjector-windows-x64.exe

`INJECTOR_SCREENSHOTS=folder` makes the UI test save pictures of the window.

## Legal

Bring games you own and dumped yourself. The app contains no game, no BIOS and nothing taken from Nintendo's files. The
ROM you choose is read only and never uploaded. The only network request is the optional picture download.

## Credits

- Asdolo, for New Super Ultimate Injector, whose method this follows for GBA, Game Boy and Game Boy Color. This project shares no code or files with it.
- lifehackerhansol, for the forwarder of YANBF, and the nds-bootstrap and TWiLight Menu++ teams.
- gl91306, for ctr64, and the authors of Mupen64Plus-Next and GLideN64 beneath it.
- 3DSGuy, for makerom and the documentation of the CIA formats, and the 3dbrew wiki.
- TeconMoon and piratesephiroth, for the injector this window is modelled on.
- Steveice10 and carstene1ns, for bannertool, whose plain banner model the app's own look uses (see [NOTICE.md](NOTICE.md)).
- Avalonia and SkiaSharp.

## License

GNU General Public License version 2, see [LICENSE](LICENSE). ctr64 is under the same license; its source is in `ctr64/`.
