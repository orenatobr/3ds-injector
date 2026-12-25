using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.Gba;

/// <summary>The save hardware the 3DS Virtual Console GBA player emulates. The value is the byte stored in the footer.</summary>
public enum GbaSave : byte
{
    /// <summary>EEPROM 8 KiB.</summary>
    Eeprom8K = 0,
    /// <summary>EEPROM 8 KiB, alternative access pattern (EEPROM_V125/V126 libraries).</summary>
    Eeprom8KAlt = 1,
    /// <summary>EEPROM 64 KiB.</summary>
    Eeprom64K = 2,
    /// <summary>EEPROM 64 KiB, alternative access pattern.</summary>
    Eeprom64KAlt = 3,
    /// <summary>Flash 512 Kbit, Atmel, with RTC.</summary>
    Flash512AtmelRtc = 4,
    /// <summary>Flash 512 Kbit, Atmel.</summary>
    Flash512Atmel = 5,
    /// <summary>Flash 512 Kbit, SST, with RTC.</summary>
    Flash512SstRtc = 6,
    /// <summary>Flash 512 Kbit, SST.</summary>
    Flash512Sst = 7,
    /// <summary>Flash 512 Kbit, Panasonic, with RTC.</summary>
    Flash512PanasonicRtc = 8,
    /// <summary>Flash 512 Kbit, Panasonic.</summary>
    Flash512Panasonic = 9,
    /// <summary>Flash 1 Mbit, Macronix, with RTC.</summary>
    Flash1MMacronixRtc = 10,
    /// <summary>Flash 1 Mbit, Macronix.</summary>
    Flash1MMacronix = 11,
    /// <summary>Flash 1 Mbit, Sanyo, with RTC.</summary>
    Flash1MSanyoRtc = 12,
    /// <summary>Flash 1 Mbit, Sanyo.</summary>
    Flash1MSanyo = 13,
    /// <summary>SRAM or FRAM, 32 KiB.</summary>
    Sram = 14,
    /// <summary>No save memory.</summary>
    None = 15,
}

/// <summary>What the injector learns from a GBA ROM image.</summary>
/// <param name="Title">Internal title (header 0xA0).</param>
/// <param name="GameCode">Four character game code (header 0xAC).</param>
/// <param name="Save">Save hardware guessed from the library strings in the ROM.</param>
/// <param name="HasRtc">The ROM contains the Seiko RTC driver.</param>
/// <param name="SaveSizeIsGuess">EEPROM games do not say whether they have 8 or 64 KiB; 8 KiB was assumed.</param>
public sealed record GbaRomInfo(string Title, string GameCode, GbaSave Save, bool HasRtc, bool SaveSizeIsGuess)
{
    /// <summary>Largest ROM the console's GBA mode accepts.</summary>
    public const int MaxSize = 32 << 20;

    private static readonly byte[] Eeprom = "EEPROM_V"u8.ToArray(), SramLib = "SRAM_V"u8.ToArray(), SramF = "SRAM_F_V"u8.ToArray(),
        Flash1M = "FLASH1M_V"u8.ToArray(), Flash512 = "FLASH512_V"u8.ToArray(), Flash = "FLASH_V"u8.ToArray(), Rtc = "SIIRTC_V"u8.ToArray();

    /// <summary>Reads the header and scans the ROM for the save library.</summary>
    /// <exception cref="InjectorException">The file cannot be a GBA ROM.</exception>
    public static GbaRomInfo Read(byte[] rom)
    {
        if (rom.Length < 0xC0 || rom.Length > MaxSize || rom[0xB2] != 0x96)
            throw new InjectorException("This is not a GBA ROM (it must be at most 32 MiB and have the 0x96 header byte).");
        var title = Encoding.ASCII.GetString(rom, 0xA0, 12).TrimEnd('\0', ' ');
        var code = Encoding.ASCII.GetString(rom, 0xAC, 4);
        var rtc = Find(rom, Rtc) >= 0;
        bool guess = false;
        GbaSave save;
        int i;
        if ((i = Find(rom, Eeprom)) >= 0)
        {
            var alt = AsciiAt(rom, i, 11) is "EEPROM_V125" or "EEPROM_V126";
            save = alt ? GbaSave.Eeprom8KAlt : GbaSave.Eeprom8K;
            guess = true;
        }
        else if (Find(rom, SramLib) >= 0 || Find(rom, SramF) >= 0) save = GbaSave.Sram;
        else if (Find(rom, Flash1M) >= 0) save = rtc ? GbaSave.Flash1MMacronixRtc : GbaSave.Flash1MMacronix;
        else if ((i = Find(rom, Flash512)) >= 0)
        {
            var noAtmel = AsciiAt(rom, i, 13) is "FLASH512_V130" or "FLASH512_V131" or "FLASH512_V133";
            save = noAtmel ? (rtc ? GbaSave.Flash512SstRtc : GbaSave.Flash512Sst) : (rtc ? GbaSave.Flash512AtmelRtc : GbaSave.Flash512Atmel);
        }
        else if (Find(rom, Flash) >= 0) save = rtc ? GbaSave.Flash512AtmelRtc : GbaSave.Flash512Atmel;
        else save = GbaSave.None;
        return new GbaRomInfo(title, code, save, rtc, guess);
    }

    private static string AsciiAt(byte[] d, int at, int n) => Encoding.ASCII.GetString(d, at, Math.Min(n, d.Length - at));

    private static int Find(byte[] d, byte[] needle) => d.AsSpan().IndexOf(needle);

    /// <summary>Size of the ROM region of the injected title: next power of two, in whole MiB, at least 1 MiB.</summary>
    public static int PaddedSize(int romLength)
    {
        var p = 1 << 20;
        while (p < romLength) p <<= 1;
        return p;
    }
}
