# Third party notices

NewerSuperUltimateInjector is free software under the GNU GPL version 2 (see [LICENSE](LICENSE)). It includes or uses the following.

## In the app

- **Banner model** (`src/Injector.Core/Assets/banner-model.cgfx`): the plain banner model of [bannertool](https://github.com/carstene1ns/3ds-bannertool)
  (a maintained copy of Steveice10's tool), used for the app's own look when there is no template, and as the file skeleton of the 3D cartridge banner (the cartridge
  geometry, its texture and the turning animation are made by this app and written into it). MIT license:

  > Copyright (C) 2015-2017 Steveice10
  > Copyright (C) 2024-2026 carstene1ns
  >
  > Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation
  > files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy,
  > modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software
  > is furnished to do so, subject to the following conditions:
  >
  > The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
  >
  > THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
  > WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT
  > HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
  > OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

- **GBA base data** (`gba-exheader.bin`, `gba-footer.bin`): the extended header of an ordinary application (process name, save
  size, service list, kernel flags) and the 864 bytes after the ROM of a Virtual Console GBA title (settings and a colour table),
  written down from the structure of an existing title for compatibility with the 3DS GBA mode. They are functional data, not
  art or code. The banner, sound and logo of that title are not included.
- **Banner jingle** (`jingle.bcwav`) and the drawn icon and banner picture: made for this project (a synthesised chime and plain
  shapes), no third party material.
- **ctr64** (`src/Injector.Core/Assets/ctr64-template.cia`): [ctr64](https://github.com/gl91306/ctr64) 0.9.6 by gl91306, GPL-2.0, with
  Mupen64Plus-Next (GPL-2.0) and GLideN64 (GPL-2.0) inside it. The source and the patch that were built are in [ctr64/](ctr64/).
- [Avalonia](https://avaloniaui.net/) (MIT) and [SkiaSharp](https://github.com/mono/SkiaSharp) (MIT), with their dependencies.

## Used to build, not shipped

- **makerom** from [Project_CTR](https://github.com/3DSGuy/Project_CTR) (MIT), to pack ctr64 into the CIA the template comes from.
- devkitPro / devkitARM and libctru, to compile ctr64.

## Not included

Nothing from Nintendo: no game, no BIOS, no firmware, no Virtual Console file. The GBA template that the app asks for is
chosen by the user and stays on their computer.
