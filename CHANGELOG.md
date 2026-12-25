# Changelog

All notable changes are listed here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the
project uses [semantic versioning](https://semver.org/).

## [Unreleased]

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
