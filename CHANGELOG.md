# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [semantic versioning](https://semver.org/).

## [Unreleased]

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
