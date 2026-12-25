# Third party notices

NewerSuperUltimateInjector is free software under the GNU GPL version 2 (see [LICENSE](LICENSE)). It includes or uses the following.

## In the app

- **ctr64** (`src/Injector.Core/Assets/ctr64-template.cia`): [ctr64](https://github.com/gl91306/ctr64) 0.9.6 by gl91306, GPL-2.0, with
  Mupen64Plus-Next (GPL-2.0) and GLideN64 (GPL-2.0) inside it. The source and the patch that were built are in [ctr64/](ctr64/).
- [Avalonia](https://avaloniaui.net/) (MIT) and [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT), with their dependencies.

## Used to build, not shipped

- **makerom** from [Project_CTR](https://github.com/3DSGuy/Project_CTR) (MIT), to pack ctr64 into the CIA the template comes from.
- devkitPro / devkitARM and libctru, to compile ctr64.

## Not included

Nothing from Nintendo: no game, no BIOS, no firmware, no Virtual Console file. The GBA template that the app asks for is
chosen by the user and stays on their computer.
