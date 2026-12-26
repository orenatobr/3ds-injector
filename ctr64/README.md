# ctr64 inside NewerSuperUltimateInjector

Every Nintendo 64 CIA that NewerSuperUltimateInjector makes carries a build of [ctr64](https://github.com/gl91306/ctr64) by gl91306, an N64
emulator for the 3DS built on Mupen64Plus-Next and GLideN64. ctr64 is licensed under the GNU GPL version 2, and so is this
project. This folder holds what the GPL asks for: the source of the build that ships and the means to rebuild it.

## What ships

`src/Injector.Core/Assets/ctr64-template.cia` is a ctr64 CIA with one change of purpose: its RomFS holds only `settings.txt`, and
it has a placeholder icon and no banner. The app fills in the RomFS (the game and its settings), the icon, the banner, the
title ID and the names for each game. The code (`.code` in the ExeFS) is ctr64 as `ctr64/build.sh` builds it from the patch in this folder, unchanged. The first template of this kind was the binary of the CIAs tested on a New 3DS XL; the current one is a rebuild with the three latest rows of the table below, and has to be tested on the console again.

- Upstream: ctr64 **v0.9.6**, with the Mupen64Plus-Next patch that upstream keeps in `ctr64/patches` (see `BASE_COMMIT` there).
- On top of that: [`ctr64-3ds-injector.patch`](ctr64-3ds-injector.patch), 20 files, described below.
- Built with devkitARM from the `devkitpro/devkitarm` Docker image (pinned by digest in `build.sh`), and packed with makerom 0.18.4 (Project_CTR, MIT).

## The patch

It is the full difference between upstream v0.9.6 (with its own core patch applied) and the tree the shipped binary was built
from. `patch -p1 < ctr64-3ds-injector.patch` in a prepared upstream tree gives that tree exactly; `build.sh` does all of it.

| Area | Files | What it does |
|---|---|---|
| Single game CIA | `ctr64/src/main.c`, `core_host.c` | When the CIA holds a ROM in its RomFS (`romfs:/game`), ctr64 opens it straight away instead of showing the file browser, and keeps that game's settings in `sdmc:/3ds/ctr64/games/<ROM name>.txt`. |
| Virtual Console screens | `ctr64/src/menu.c`, `menu.h`, `ui/ui.c`, `ui/ui.h` | In a single game CIA: the HOME button opens the "close the software?" prompt instead of suspending, and the bottom screen shows the standard notice (in the console's language) that fades out and returns on touch. |
| Black borders | `GLideN64/src/FrameBuffer.cpp`, `FrameBuffer.h`, `GraphicsDrawer.cpp`, `gDP.cpp` | Measures the picture a game really draws and stretches it to fill the 4:3 area (up to 11% a side, per frame). A game can opt out with a `.nocrop` file next to its settings, which keeps only the stretch of the video interface rectangle. |
| Frame order | `GLideN64/src/VI.cpp` | With video on the second core, a frame already drawn in the buffer on screen was shown one swap too early (trails in Banjo-Kazooie). |
| Cause register | `mupen64plus-core/src/device/r4300/cp0.c`, `cp0.h`, `mips_instructions.def`, `new_dynarec/new_dynarec.c` | The timer interrupt bit in Cause was erased when a TLB miss rewrote the whole register, which froze Conker's Bad Fur Day for about 86 seconds (one turn of the Count register). The exception code now preserves bits 8 to 15. |
| Dynarec | `new_dynarec/new_dynarec.c` | Removed jump_dirty entries are parked before being freed, because `verify_dirty` could read an entry that a stub had just freed (data abort in Conker). |
| Code cache | `new_dynarec/new_dynarec.h`, `arm/assem_arm.h` | The translation cache is 32 MB instead of 16 MB, which needs the 178 MB memory mode that the app always sets. |
| Return cache | `new_dynarec/new_dynarec.c` | The `mini_ht` return cache is cleaned of every entry of a page when that page is remapped, because kept entries returned into old code (Castlevania froze in the giant skeleton fight). |
| Donkey Kong 64 | `GLideN64/ini/GLideN64.custom.ini`, `custom/GLideN64/GLideN64.custom.ini.h` | The game's profile sets `copyToRDRAM=2`. |
| Saved code cache | `new_dynarec/new_dynarec.c` | When a session filled or wrapped the translation cache and could not save it, the file restored at start is marked valid again instead of being left unusable, so a long session no longer costs the next start its saved code. |
| 32-bit mode | `ctr64/src/platform/ctr_jit.c` | `r32.txt` is ignored: the 32-bit register mode is always off, because its stubs cannot reach a 32 MB code cache. |
| Border crop marker | `ctr64/src/main.c` | In a single game CIA, when the RomFS holds `nocrop`, the first run writes `games/<ROM>.nocrop` next to the game's settings (the app embeds it for Pokémon Stadium 2 and Perfect Dark). |

## Rebuilding

    ctr64/build.sh [out-dir]

It clones upstream, applies both patches, compiles in Docker (about 1.5 GB of downloads the first time) and runs makerom, leaving
`ctr64.elf` and `ctr64.cia`. Turn that CIA into a template with

    cp src/Injector.Core/Assets/ctr64-template.cia /tmp/old-template.cia
    dotnet run tools/make-template.cs -- out/ctr64.cia src/Injector.Core/Assets/ctr64-template.cia /tmp/old-template.cia

The third argument is the CIA whose icon the template keeps, so the build's own icon does not replace the neutral one. The tool also clears the "NotUseRomFS" bit of the extended header and sets the 178 MB mode in it, because `build.sh`'s CIA has no RomFS, unlike the tested CIAs. For the same reason it also sets the NCCH content type to executable and data and clears the "NoMountRomFS" flag, which the game CIAs need to mount their RomFS.

The shipped template is a `build.sh` build of the current patch (20 files). The devkitPro libraries that `build.sh` installs inside
the image are not pinned, so a later rebuild can differ in bytes from it. The code was started in the Azahar emulator, and it has to
be tested on a New 3DS before a release: the previous template ran on a New 3DS XL, this one is a rebuild.

## Not part of the project

ctr64 does not include games, and neither does this repository. Use ROMs you dumped yourself.
