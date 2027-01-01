# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [semantic versioning](https://semver.org/).

## [Unreleased]

## [1.17.0] - 2027-01-01

### Changed

- With the 3D cartridge, the box art that **Download** finds for a Game Boy, Game Boy Color or GBA game is fitted to the label: the
  console's name down the side of the box (and, on GBA, the seals along the bottom) is taken off, and the art is kept whole, with
  blurred sides. Your own pictures and the other consoles are cropped as before.

## [1.16.0] - 2027-01-01

### Added

- GBA mode takes an optional **base CIA**: a Game Boy Advance Virtual Console title you own. Its emulator settings are kept, and its
  save type when it already holds the same game. Without one the app's own base is used, as before. Checked by unit tests and
  the self tests.

### Changed

- The 3D GBA cartridge banner: the flat arc above the label is a moulded recess, and the back is the same grey plastic as the front.

## [1.15.1] - 2027-01-01

### Changed

- The top of the Game Boy and Game Boy Color cartridge banners is a moulded recess with round ends, no longer a flat plate.

### Fixed

- Game Boy titles had the same ID range as GBA ones, so one could replace the other on the console. They now use 0x70000 to 0x7FFFF.

## [1.15.0] - 2027-01-01

### Added

- **Game Boy mode**, like the Game Boy Color one: the ROM goes into a Game Boy Virtual Console title you give, with its own
  icon, banner and title ID. It remembers its own base CIA, whose settings (the Game Boy colour palette) are kept. Checked by unit
  tests and the self tests.
- A 3D Game Boy cartridge banner, in matte grey plastic, with the notched corner of the original.

### Fixed

- A ROM whose header checksum is wrong, as some official Virtual Console games are, is no longer refused.

## [1.14.0] - 2027-01-01

### Added

- **Game Boy Color mode**, as New Super Ultimate Injector does it: the ROM goes into `rom/rom.bin` of a Game Boy Color Virtual
  Console title, with its own icon, banner and title ID. The emulator is Nintendo's and is not in the app: it comes from a
  decrypted Virtual Console CIA you give. Save data size and everything else of that CIA are kept. Checked by unit tests and the
  self tests.
- A 3D Game Boy Color cartridge banner, in matte grey plastic.

### Fixed

- **Download** follows a game's second name in libretro-thumbnails (a link file), instead of finding nothing.
- A RomFS whose tables loop is refused instead of hanging the app.

## [1.13.0] - 2026-12-31

### Added

- **DS games inside the CIA.** With the folder of your console's `boot9.bin` and `essential.exefs` (or `movable.sed`), the CIA holds
  the ROM and the console installs it in the title: no `.nds` stays on the SD card. The ROM is scrambled with the console's keystream,
  so the console's own SD encryption leaves it in the clear where nds-bootstrap (unchanged) reads it. Such a CIA works only on that
  console. The ROM's content starts with a title header, which the console's installer (FBI) asks for, and the first start writes
  the ROM's own first 512 bytes back over it. Saves live in `sd:/3ds/nds/saves`, and an earlier one is copied there. The CIA installs a patched NTR_Forwarder as
  `sdcard.nds`, keeping yours as `sdcard.nds.orig` for every other forwarder, and it shows `Loading...` on the top screen for a
  moment before the game loads. It writes to the card only what changed, which took opening the same game again from about 52 to 40-43
  seconds on a 128 GB card. Installed with FBI and played on one New 3DS XL.

## [1.12.0] - 2026-12-30

### Added

- **Nintendo DS.** A third mode makes one CIA per DS game. A DS game runs in the console's DS mode, which cannot read inside a CIA,
  so the CIA is a forwarder (the stub of YANBF 1.6.3, MIT, built from source by `nds/build.sh`): it starts the ROM from the SD card with
  nds-bootstrap. The banner is the app's own 3D DS game card (label from your picture, contacts on the back), the icon is the ROM's
  own DS icon in the Virtual Console frame, the publisher comes from the ROM and the CIA is named `[CIA][NDS] ...`. The console needs
  YANBF's bootstrap.cia and sdcard.nds. No DS CIA of this app has been run on a console yet.

## [1.11.6] - 2026-12-30

### Changed

- **The region and the revision in the name of a CIA come from the ROM.** 1.11.5 copied the tags of the ROM's file name, so a ROM
  named `... (WLD) (Rev 0)` gave `(WLD) (Rev 0)` whatever the game was. Now the name is the ROM's file name without its tags, then
  the region the header says (`USA`, `EUR`, `JPN`, `KOR`, `CHN`; `WLD` only when the header has no region) and the revision the
  header says: `[CIA][GBA] Legend of Zelda, The - The Minish Cap (EUR) (Rev 0).cia`. It works for a ROM with any file name, in any byte
  order for N64. A fix of a mistake of 1.11.5 is in the same release: the comment of `SuggestId` was separated from its function.

## [1.11.5] - 2026-12-30

### Changed

- **The default name of a CIA follows one pattern:** `[CIA][GBA] Name - Subtitle (USA) (Rev 1).cia` or `[CIA][N64] ...`: the console
  tag, then the name of the ROM file (the No-Intro names already carry the subtitle after a dash, the region and the revision).
  It used to be the title typed in the window. The name can still be edited, and the save dialog starts with the same name.

## [1.11.4] - 2026-12-30

### Changed

- **Leaving an N64 game says so at once.** On the first exit of each game ctr64 writes the code it translated to the SD card
  (about 13 MB, 4 to 6 seconds on a New 3DS XL, measured in `timing.log` of 18 sessions); later exits reuse that file and take
  under a second. Until now the question "Close this software?" stayed on the bottom screen during those seconds and the console
  looked frozen after A. Now A (or a tap on OK) replaces it with "Closing..." in the language of the console. The GBA has no such
  step: it runs on Nintendo's own base. The screen has two buffers, so "Closing..." is drawn into both (with one, the question came back for an instant when the game was left). The template is a rebuild of ctr64 with this one change (the rest of the patch is as
  before), so it has to be tried on the console again.

## [1.11.3] - 2026-12-30

### Changed

- **The name plate of the 3D cartridge is always the same shape, and the year is always after the title.** In 1.11.2 a long title
  moved the year into the badge and a short one kept it in parentheses after the title. Now every plate is 4 times as wide as tall:
  a title that fits in one line at a good size (14 texels or more) stays in one line, in the middle of the white part of the plate
  both ways; a longer one goes in two lines, split after a colon or a dash when that costs little, with the year in parentheses at
  the end of the last line. The badge is the same grey pill with the console tag on every plate.
- **The plate is the same rectangle under a GBA and under an N64 cartridge.** It used to take its width from the cartridge, so the
  plate of a GBA started higher than the plate of an N64. Now both have the same size and the same place, and the cartridge fills
  the room above it: the N64 is about 2 percent smaller than in 1.11.2, the GBA about 4 percent larger. (The preview in the window
  fits every model to its frame, so a wider cartridge looks smaller there; the console's camera does not move.)

## [1.11.2] - 2026-12-30

### Changed

- **A long title is readable on the plate of the 3D cartridge.** A photo from a New 3DS XL showed "Castlevania: Legacy of Darkness
  (1999)" at about 5 pixels tall: the title shrank to fit one line. A title that would need letters smaller than 12 texels (about
  7 pixels on the console) now goes on a taller plate (4:1 instead of 8:1) in two lines, split after a colon or a dash when that
  reads well, with the console tag and the year in the badge. The letters grow from 8 to 19 texels for that game. Short titles
  keep the single line they had; the cartridge is a little smaller when the plate is tall. A title too long even for that gets
  narrower letters and, as a last resort, an ellipsis; none of the 31 N64 games the app knows needs it.
- The README says that the N64 cartridge has now been seen in the HOME Menu of a New 3DS XL.

## [1.11.1] - 2026-12-30

### Fixed

- **The name plate under the 3D cartridge still turned with it on a real 3DS.** A photo from a New 3DS XL running 1.11.0 showed the
  plate skewed like the cartridge, although the model keeps the plate on its own bone that no animation moves. The plate is now
  bound to that bone as a rigid part (the cartridge keeps the plain binding it had), and its bone keeps the plain model's
  turn-to-face-the-camera flag about the Y axis, so it keeps facing the front whatever the console does with the first bone's turn.
  This is a change of the model's binding, made after reading how the format binds parts to bones; it needs the 3DS to confirm it.
  The preview in the window is unchanged: it already showed the plate still.

## [1.11.0] - 2026-12-27

### Changed

- **The 3D cartridges look more like the real ones.** Both models were compared with photos of official cartridges and redrawn:
  - The label now sits in a recess, below the face of the cartridge, with walls that catch the light (the old one floated in front
    of a dark frame). The corners of both labels are cut a little, to approximate the rounded corners of the real ones.
  - The edges of the moulding are lit where they face the light and shaded where they face away, so the shell reads as rounded
    instead of cut out of a flat sheet.
  - The GBA has the curved band above the label and the chevron under it as separate dark shapes, instead of a rectangle and a
    bar. Its back is charcoal like the front, with a lighter raised column and round screw holes.
  - The N64 back has a slate grey sticker with light print (it was nearly black), round screws, the seams between the column and
    the wings, and the two notches at the bottom corners. The seams on the front are dark grey instead of black.
  As before, nothing of Nintendo's is drawn: no logo, no name and no text from the shells. The models went from 160 and 162 vertices to
  225 and 222, under the 255 the format allows with one-byte indices; identical vertices are now shared.
- The README image of the cartridges and the two window images show the new models and the version.

## [1.10.1] - 2026-12-27

### Fixed

- **Going back to GBA kept the N64 cartridge.** After switching from GBA to N64 and back, the window stayed in N64 mode: the N64
  panel, the N64 cartridge preview and the N64 build. The mode was read from the other radio button while it still looked
  checked. The button that was just checked now sets the mode. The UI self test switches N64, GBA, N64 and GBA again.

## [1.10.0] - 2026-12-26

### Breaking

- **N64 CIAs need a New 3DS.** Every N64 CIA is now built in ctr64's 178 MB memory mode, so none of them runs on an Old 3DS any
  more. The "178 MB memory mode" checkbox and `N64Request.BigMemory` are gone, and the N64 panel of the window says
  `New 3DS only.` CIAs made with an earlier version keep working on an Old 3DS; to make new N64 CIAs for it, keep using
  version 1.9.0.
- **Saves of the 31 known N64 games may need renaming.** These games now use a fixed ROM name inside the CIA (for example
  `Super Mario 64 (USA)`; the list is `N64Catalog.RomNames` in `src/Injector.Core/N64/N64Catalog.cs`). If you built a CIA of one of
  them with an earlier version from a file with another name (for example `sm64.z64`), the rebuilt CIA keeps the same title ID and
  replaces the old title, but ctr64 now looks for the save and the `games/<ROM>.txt` file under the new name. Rename the old ones
  in `sdmc:/3ds/ctr64/` (the `saves` and `games` folders) to the new name.

### Changed

- **The N64 template is ctr64 0.9.6 as tested on a New 3DS XL, rebuilt with three more changes (below).** It has a 32 MB translation (code) cache,
  which needs the 178 MB mode, plus the Castlevania fix (`mini_ht` is cleaned when remapping) and the Donkey Kong 64 pause fix
  (`copyToRDRAM=2`). The published GPL source patch (`ctr64/ctr64-3ds-injector.patch`, now 20 files) was regenerated to match. The
  template keeps its neutral icon. `tools/make-template.cs` keeps the extended header of the tested CIAs (RomFS in use, 178 MB mode).
- **Pokémon Stadium 2 starts with `frameskip=0`.** Games can have their own default settings; the window follows them until you edit
  the settings box.
- The 31 known N64 games keep a fixed ROM name inside the CIA.
- **Pokémon Stadium 2 and Perfect Dark start with the border crop off.** The CIA of these two games carries a `nocrop` file in its
  RomFS (`N64Catalog.NoCrop`), and ctr64 turns it into `games/<ROM>.nocrop` next to the game's settings the first time it runs
  (deleting the game's settings file writes the marker again).
- **ctr64 ignores `r32.txt`.** The 32-bit register mode is always off, because its stubs cannot reach a 32 MB code cache.

### Fixed

- **The saved code cache is kept after a long session.** When a session had filled or wrapped the translation cache, ctr64 could
  not save it and left the file restored at the start unmarked as good, so the next start translated everything again. The restored
  file is now marked valid again in that case.
- Renaming the ROM file of a known N64 game no longer changes the name of its save. Unknown ROMs keep their file name.

### Documentation

- The README says that N64 needs a New 3DS, that the settings of a `games/<ROM>.txt` file already on the SD card win over the
  settings of the CIA (so new defaults do not show on a console that has the file: delete it to get them), that
  `sdmc:/3ds/ctr64/r32.txt` is ignored by these CIAs, and that Pokémon Stadium 2 and Perfect Dark come with the border crop off.
- The images of the README show the new window and the version.

## [1.9.0] - 2026-12-26

### Changed

- **The GBA cartridge looks like a real one.** Redrawn from two photos (front and back) of a Game Boy Advance cartridge: charcoal
  plastic instead of light grey, a flange across the top with rounded corners, a body a little narrower under it, a foot narrower
  still, a recessed band across the flange and a notch under the label. The label is 2:1 now, as on the real cartridge (it was
  3:2), so pictures are cropped to that proportion. The back has a raised column in the middle with a screw hole above and below
  a recess for the title, the year and the console. As with the N64 one, only the layout comes from the photos: no logo, name or
  text of Nintendo's is copied.

### Fixed

- **The window no longer flickers while the banner preview plays.** Each frame of the animation used to be encoded to a PNG,
  decoded into a new bitmap and given to the image, which made the whole window lay itself out and redraw about 30 times a
  second (57 layout passes in 2 seconds, even while the banner was resting). The frames are now copied into one bitmap that stays
  in place, and a frame identical to the one on screen is not drawn (0 layout passes at rest). The UI self test checks it.
- The images of the README show the new GBA cartridge, the window and the version.

## [1.8.0] - 2026-12-26

### Added

- **The 3D cartridge has a back.** When it turns, the back shows a dark label with the title, the year and the console, a code strip
  and lines standing in for fine print; the N64 one also has its two screw holes above the label. The layout follows a photo of a
  real N64 cartridge, but nothing of Nintendo's is copied: no logo, no name, no text from the original label.

### Changed

- The texture keeps its 256x256 size: the four plain grey cells are smaller (6 rows each) and the back label takes the 40 rows
  that this frees, drawn at its real proportion and stretched when it is mapped.
- The image of the cartridge in the README shows the back.

## [1.7.1] - 2026-12-26

### Fixed

- **The name plate under the 3D cartridge no longer turns with it.** In 1.7.0 the plate was part of the same sub mesh, so it spun
  with the cartridge. It is now its own sub mesh bound to its own bone ("plate"), which the animation never moves: the cartridge
  rests, turns once around and rests again, and the plate stays where it is, facing the front. The plate is a single face now (it
  no longer has a back).

### Changed

- The model has two bones and two sub meshes; its dictionaries are written by a generic builder of the console's tree (the same
  nodes as the dictionaries of real banner models, which the tests compare).
- The images of the README show the 3D cartridge with the still plate, and the window of both modes.

## [1.7.0] - 2026-12-26

### Added

- **A name plate under the 3D cartridge** (GBA and N64): the white plate of the banner with the console tag in a grey badge and the
  name and year of the game, as in the flat banner. It is part of the model, so it turns with the cartridge, and its back shows the
  plate the right way round, so the name can be read all through the turn. The cartridge is scaled down a little to leave room for it.

### Changed

- **The 3D cartridge banner is now on by default and no longer called experimental** in the window. The flat Virtual Console style
  banner is one untick away. It has still not been tried on a console, which the README and the release notes say.
- The texture of the cartridge model is 256x256 instead of 256x128 (label, plate and plain greys). The label of a GBA cartridge got
  more pixels (240x160, 3:2) and so did the N64 one (140x160).

### Removed

- The "Green frame" option. The flat banner has the frame of its system: purple for GBA, green for N64.

## [1.6.0] - 2026-12-26

### Removed

- **The template CIA of the original New Super Ultimate Injector method.** The window no longer asks for a GBA Virtual Console CIA
  of yours, no longer searches Downloads, Documents and Desktop for one, and a build with such a file inside (`TEMPLATE=...` in
  the packaging scripts) is gone too. A GBA title is always built on the app's own base (experimental), and the banner, the icon and
  the jingle are always the app's own. The step numbers of the window are now 1 ROM, 2 picture, 3 output. The Nintendo banner model
  handling that only served the template (reading its pictures, recolouring its frame, taking its sound) was deleted with it. The
  setting that remembered the template path is ignored if an old settings file still has it.
- The N64 and GBA requests lost their `TemplatePath`, `Injection.InspectTemplate` and `TemplateFinder` are gone, and
  `CartridgeBanner.Build` no longer takes a sound (it is always the app's jingle).

### Changed

- The green frame option now says "instead of purple" (it used to say "instead of the template's own").
- The Game Boy Advance tile says the app's own base is experimental, and the screenshots in the README show the current window.
- The UI self test no longer writes to the user's own settings file: it uses a temporary data folder unless `INJECTOR_DATA` is set.

## [1.5.1] - 2026-12-26

### Fixed

- **The N64 cartridge banner looked like a television, not a Game Pak.** It is redrawn from the measurements of a photo of a real
  cartridge: 17 x 11.2 units (116 x 76.6 mm), a flat bottom, a centre column with a domed top, two side wings whose top slopes
  down to rounded corners, thin grooves between them and a small step at the bottom of each wing. The label is now nearly square
  and taller than wide, about half the width of the cartridge, so the box art is cropped to that shape (the GBA label stays 3:2).
  A test checks the proportion and the domed top.

## [1.5.0] - 2026-12-26

### Added

- **3D cartridge banner (experimental, off by default).** The banner can be a cartridge, a GBA one or an N64 one, with the game's
  picture on its label. It rests facing the front for five seconds, then turns once around, and loops. The window previews
  exactly that animation. The cartridge, its texture and its turning animation are made by the app and written into the plain
  banner model of bannertool (MIT); nothing of Nintendo's is used. With a GBA template of yours the template's sound plays,
  otherwise the app's jingle. It was checked by reading it back with the app's CGFX reader and by drawing it, and **has not been
  tried on a console**.
- **Cartridge labels folder.** Choose a folder of your own pictures named like the ROMs (for example a pack of cartridge labels);
  the picture with the ROM's name is taken when the ROM is chosen. A picture chosen by hand is never replaced.
- **Download for a cartridge label.** With the 3D cartridge option, Download looks for the box art first (instead of the title
  screen) and the picture is cropped to the 3:2 shape of the label. The public thumbnail collection has no cartridge labels, so
  box art is the closest it can fetch.

### Changed

- Long status lines in the window (the template, the picture, the labels folder) wrap instead of running under the buttons.

## [1.4.0] - 2026-12-25

### Added

- **The preview shows the real 3D banner.** The banner preview is animated: the app reads the 3D model of the banner (its skeleton,
  meshes, materials, texture environment and skeletal animation) and renders it in software at about 30 frames a second, so a Game
  Boy cartridge spins and a Virtual Console card turns as on the console. The camera and lighting of the HOME Menu are not in the
  file, so they are approximated (the model is framed automatically from the front). The app's own banner renders the same way.
- `tools/render-banner.cs`: renders a banner, a CIA or a model to PNG frames and a contact sheet.

### Security

- A damaged or hostile banner model can no longer make the app allocate a lot of memory or crash: lists, dictionaries and bone
  counts are capped and checked against the file size before anything is allocated, textures must be a multiple of 8 and at most
  1024 texels a side and lie inside the file, a face that points past its vertices is refused, and the whole file has a work
  budget (entries, vertices, buffer bytes, texture count and texels) so pointers that repeat the same data cannot multiply the cost. Such a banner raises a plain
  error and the preview falls back to the flat picture. Thousands of mutated banners are rendered in the tests.

## [1.3.0] - 2026-12-25

### Changed

- **Neither system needs a file of yours any more.** The template is optional for both. With one (a GBA Virtual Console CIA,
  found by itself or chosen) the title is built on it and gets its exact Virtual Console banner, sound and icon frame; without it the
  app uses its own look: the game's screen in a rounded frame (green for N64, purple for GBA) and a name plate with the console tag,
  the title and the year, on the plain banner model of bannertool, with the app's own jingle and the Virtual Console icon bevel.
  Nothing of it is copied from Nintendo's art.
- **Own GBA base.** Without a template a GBA title is built on the app's own base: the container of the ctr64 template with the
  extended header and the 864 byte footer of a Virtual Console GBA title as plain data. The test rebuilds a real title's ROM, footer,
  extended header, IDs and flags byte for byte with it. It has not been run on a console, so it is experimental.

### Added

- bannertool's plain banner model (MIT) and the app's jingle are embedded again, with their notice.

### Fixed

- The files of 1.2.0 showed "Version 1.1.2" in the window: the `VERSION` file was not bumped in that release. The changelog and
  README of 1.2.0 (below) were also missing from `main` until this version.

## [1.2.0] - 2026-12-25

### Added

- The app finds the GBA Virtual Console template by itself: on start, if none is saved, it looks for a usable CIA with "gba" in
  its path and the AGB- product code of a GBA title in Downloads, Documents and Desktop (a dozen candidates at most, smallest
  first) and picks the first one that passes the template check. The row says where it was found.
- Private builds can carry the template inside: `TEMPLATE=/path/to/gba-vc.cia bash packaging/macos.sh` (or `windows.sh`) embeds
  your own GBA Virtual Console CIA, and that build hides the template step. Public releases never contain it, because it has
  Nintendo's banner model, sound and code.

### Changed

- Until a template is found or chosen, its row says in amber that it is required and where to find one.

## [1.1.2] - 2026-12-25

### Changed

- Before a template is chosen, the template row says in amber that it is required and where to find one (any CIA from
  `/cias/gba` on the console), instead of the neutral "No template chosen" that was easy to read as optional.

## [1.1.1] - 2026-12-25

### Fixed

- A picture that was chosen or downloaded before the template did not show in the preview, which only said to choose the
  template. The picture now shows at once (flat, as the banner and icon sources); the real banner and icon appear when the
  template is chosen.

## [1.1.0] - 2026-12-25

### Changed

- Banner, sound and icon are always the Virtual Console ones. The flat "built in" style, which no real title has, is gone
  (code, banner model and jingle included), and with it the style choice in the window. The GBA Virtual Console template is
  now required in both modes: it provides the 3D banner, the sound and the icon frame, for N64 as well as GBA. A template whose
  banner is not the standard model is refused with a message.
- The frame of the banner model is green by default for N64 and left as the template has it for GBA.

### Removed

- The simple banner model of bannertool and the synthesised jingle, and their notice.

## [1.0.1] - 2026-12-25

### Changed

- The built-in icon style now draws the Virtual Console frame that GBA and N64 titles have on the HOME Menu (checked against CIAs
  installed on a console), instead of the stripe and label design. The style is called "Built in" in the window, and the
  3D banner choice "Virtual Console, 3D banner". With a saved GBA template that supports it, the 3D banner is chosen for you in
  both modes.
- The app now has the name of the repository, NewerSuperUltimateInjector: window title, header, About box, the macOS bundle
  (`NewerSuperUltimateInjector.app`), the Windows exe, the release files (`NewerSuperUltimateInjector-macos-arm64.zip` and
  `NewerSuperUltimateInjector-windows-x64.exe`) and the install scripts. The settings folder is named after it too, so the
  template you chose in 1.0.0 has to be chosen once more. An older copy of the app in `/Applications` is not removed by the
  install script: delete `ThreeDSInjector.app` by hand.

## [1.0.0] - 2026-12-25

First release.

### Added

- macOS app (Apple silicon) and Windows exe (x64) with the same window: two system tiles, per field checks, a live icon and
  banner preview, and a CIA written next to the ROM.
- **Game Boy Advance**: injects a ROM into a Virtual Console template CIA that you provide (the ROM padded to a power of two,
  the 864 byte footer with its size and save type, the title ID in the NCCH and the extended header, icon and banner). Save
  memory is detected from the ROM's library strings (SRAM, FRAM, EEPROM, Flash 512 Kbit and 1 Mbit, clock), with all sixteen
  save types selectable by hand. Re-injecting the ROM of a real Virtual Console CIA reproduces that CIA byte for byte.
- **Nintendo 64**: one CIA per game, running on ctr64 0.9.6 (built in, nothing to provide). `.z64`, `.v64` and `.n64` ROMs are
  accepted, the settings file of the game is editable, and the 178 MB memory mode is a checkbox (suggested for 64 MiB ROMs).
  Re-injecting the ROM of a CIA that ran on a New 3DS reproduces that CIA byte for byte.
- Icon and banner in two styles: the app's own flat design, or the 3D Virtual Console look taken from your GBA template
  (green or purple frame, name plate with the release year).
- Optional title screen download from the public libretro-thumbnails collection, only when you press the button.
- Stable title IDs: the same ROM always gets the same ID, so installing a new CIA replaces the old title. The 31 N64 games the
  author had already installed keep their IDs, names and years.
- `install.sh` and `install.ps1`, which check the SHA-256 of the download.
- Self tests inside the shipped binaries (`INJECTOR_SELFTEST=1`, `INJECTOR_UITEST=1`) and 69 unit tests; CI runs them on Linux,
  macOS and Windows.
- `ctr64/`: the patch, the rebuild script and the notes that go with the GPL source obligation.

### Security

- Damaged or hostile templates, ROMs, pictures and banners end in a clear message instead of a crash; oversized pictures and
  downloads are refused.
- The installers accept only https addresses, keep redirects on https and check the SHA-256 of what they download. Release files
  carry a GitHub build attestation.
- `ctr64/build.sh` pins the upstream commits and the Docker image.
