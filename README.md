# NewerSuperUltimateInjector

_Named after Asdolo's New Super Ultimate Injector, whose Virtual Console method it follows for GBA. It is an independent project with no code or files from that tool._

Turns Game Boy Advance and Nintendo 64 games into CIAs that install on a 3DS with custom firmware and start from the HOME
Menu like any other title. There is a macOS app (Apple silicon) and a Windows exe (x64), with the same window.

![NewerSuperUltimateInjector, Game Boy Advance mode](docs/screenshots/gba.png)

![NewerSuperUltimateInjector, Nintendo 64 mode](docs/screenshots/n64.png)

- **Game Boy Advance** uses the Virtual Console method of [New Super Ultimate Injector](https://gamebrew.org/wiki/New_Super_Ultimate_Injector_3DS)
  (Asdolo): the ROM goes into a Virtual Console GBA title, so the 3DS runs it with its own GBA hardware mode.
- **Nintendo 64** makes one CIA per game that runs on [ctr64](https://github.com/gl91306/ctr64) (Mupen64Plus-Next and GLideN64
  on the 3DS). It needs a **New 3DS**: every CIA is built in ctr64's 178 MB memory mode, which an Old 3DS does not have. The
  emulator is inside the app. The title behaves like a Virtual Console one: HOME button prompt, the notice on the bottom screen,
  and the same banner, sound and icon.

**Neither needs a file of yours.** Both can be made from the ROM alone: the app has its own base for a GBA Virtual Console title,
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

1. Pick **Game Boy Advance** or **Nintendo 64** at the top.
2. Choose the ROM. The app fills in the name (edit it) and a title ID. The ID is derived from the ROM, so the same game always
   gets the same one and a new CIA replaces the old title instead of adding a copy.
3. Optionally a picture for the banner and the icon, and where to save. The preview shows the result.
4. **Create CIA**. Copy the file to the console and install it with FBI.

| Option | Where | What it does |
|---|---|---|
| Save memory | GBA | Detected from the ROM (SRAM, EEPROM, Flash, clock). EEPROM games do not say if they have 8 or 64 KiB, so 8 KiB is assumed; if saving fails, choose 64 KiB. |
| Game settings | N64 | `settings.txt` of the game: filter, frame skip, button map and the rest. ctr64 also edits it from its own menu on the console. Some games can start with their own defaults, for example Pokémon Stadium 2 (frame skip off). |
| Year | both | Written on the banner plate ("Released: 1998"). Filled in for the games the author already had. |
| Picture | both | A title screen or box art in PNG or JPEG; without one a placeholder is drawn. **Download** looks the ROM's file name up in [libretro-thumbnails](https://github.com/libretro-thumbnails) on GitHub, only when you press it. |
| Cartridge labels folder | both | A folder of your own pictures (for example a pack of cartridge labels) named like the ROMs. When the ROM is chosen, the picture with the same name is taken for you; a picture you chose by hand is never replaced. Names are compared ignoring case, region tags and punctuation. Subfolders up to three levels deep are searched. |
| 3D cartridge banner | both | **On by default.** The banner is a cartridge (a GBA or an N64 one) with the picture on its label and, under it, a plate with the console, the name and the year. It rests facing you for five seconds, then turns once around (showing the back of the cartridge), and repeats; the plate stays where it is. The preview plays exactly that. **Download** then looks for the box art first and crops it to the shape of the label. The icon keeps the Virtual Console frame. Untick it for a flat banner in the Virtual Console style (purple frame for GBA, green for N64). See below. |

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
file in your labels folder, or the box art that Download finds, cropped to the shape of the label (2:1 on a GBA cartridge, nearly square and
taller than wide on an N64 one).

The cartridge is drawn by the app. The model of a cartridge in the HOME Menu belongs to Nintendo and is not used: the geometry,
the texture and the turning animation are written by this app into the plain banner model of bannertool (MIT), so nothing of
Nintendo's is in it. The name plate is drawn by the app too, on the same texture; it is its own part of the model, on its own bone, so it stays still while the cartridge turns. The sound is the app's own jingle.

![A GBA and an N64 cartridge at rest, turning and back](docs/screenshots/cartridge.png)

**It has not been tried on a console yet.** The model was checked by reading it back with the app's
own CGFX reader, which follows the layout of real banners, and by drawing it, but the HOME Menu is stricter than any reader.
If it misbehaves after installing, delete the title under Settings, Data Management, and install the same game with the option unticked.

N64 ROMs can be `.z64`, `.v64` or `.n64`. The 31 games the author had already installed keep their old title IDs, names and
years, so reinstalling one replaces it.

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
- **Windows**: the exe is built and self tested on a Windows runner in CI; it has not been opened on a desktop by hand.

Not included: IPS patching, the sleep and reset button patches, the colour and ghosting modes, and the RetroArch, gpSP and mGBA
forwarders of New Super Ultimate Injector; nor the other systems it supports (NES, SNES, Game Boy, Mega Drive, and so on).

## What is inside

- `src/Injector.Core`: everything that makes a CIA, in plain C# with no native tools: NCCH, ExeFS, RomFS (the IVFC hash tree),
  CIA with ticket and TMD, SMDH, the LZ11 compression and CGFX textures of banners, the app's own banner and icon art, the GBA footer, the ctr64 template. The
  hashes are checked in the tests by a second, independent implementation.
- `src/Injector.App`: the Avalonia window.
- `ctr64/`: the ctr64 patch, the script that rebuilds the emulator, and the notes on the GPL source. See [ctr64/README.md](ctr64/README.md).
- `tools/`: scripts used to make the template and the icon, and small helpers for development.
- `packaging/`: `macos.sh` and `windows.sh` build the app and the exe.

## Build from source

You need the .NET 10 SDK.

    dotnet build                      # warnings are errors
    dotnet test                       # 69 tests; the ones that need real CIAs skip themselves
    INJECTOR_SELFTEST=1 dotnet run --project src/Injector.App                      # engine, ends with ALL OK
    INJECTOR_UITEST=1 dotnet run --project src/Injector.App                        # window, headless, ends with ALL PASS
    bash packaging/macos.sh           # dist/NewerSuperUltimateInjector-macos-arm64.zip (on a Mac)
    bash packaging/windows.sh         # dist/NewerSuperUltimateInjector-windows-x64.exe

`INJECTOR_SCREENSHOTS=folder` makes the UI test save pictures of the window.

## Legal

Bring games you own and dumped yourself. The app contains no game, no BIOS and nothing taken from Nintendo's files. The
ROM you choose is read only and never uploaded. The only network request is the optional picture download.

## Credits

- Asdolo, for New Super Ultimate Injector, whose method this follows for GBA. This project shares no code or files with it.
- gl91306, for ctr64, and the authors of Mupen64Plus-Next and GLideN64 beneath it.
- 3DSGuy, for makerom and the documentation of the CIA formats, and the 3dbrew wiki.
- TeconMoon and piratesephiroth, for the injector this window is modelled on.
- Steveice10 and carstene1ns, for bannertool, whose plain banner model the app's own look uses (see [NOTICE.md](NOTICE.md)).
- Avalonia and SkiaSharp.

## License

GNU General Public License version 2, see [LICENSE](LICENSE). ctr64 is under the same license; its source is in `ctr64/`.
