using Injector.Core.Formats;

namespace Injector.Core.Gba;

/// <summary>What to change in a GBA Virtual Console template.</summary>
public sealed class GbaOptions
{
    /// <summary>20-bit unique part of the title ID (the 3DS tells titles apart by it).</summary>
    public required uint UniqueId { get; init; }

    /// <summary>Save hardware; <c>null</c> uses what <see cref="GbaRomInfo.Read"/> detects.</summary>
    public GbaSave? Save { get; init; }

    /// <summary>Replacement SMDH (HOME Menu icon and names); <c>null</c> keeps the template's.</summary>
    public byte[]? Smdh { get; init; }

    /// <summary>Replacement banner (CBMD); <c>null</c> keeps the template's.</summary>
    public byte[]? Banner { get; init; }

    /// <summary>Four character product code; <c>null</c> uses the ROM's game code.</summary>
    public string? ProductCode { get; init; }

    /// <summary>Title version as written in the TMD (major 6 bits, minor 6, micro 4); <c>null</c> keeps the template's.</summary>
    public ushort? Version { get; init; }
}

/// <summary>Injects a GBA ROM into a Virtual Console GBA template CIA, as New Super Ultimate Injector does.</summary>
public static class GbaInjector
{
    /// <summary>Bytes after the ROM in the template's <c>.code</c>: header fields, colour table and patch data.</summary>
    public const int FooterSize = 864;

    /// <summary>Builds the CIA.</summary>
    /// <param name="templateCia">A GBA Virtual Console CIA with decrypted content, supplied by the user.</param>
    /// <param name="rom">The ROM image.</param>
    /// <param name="o">What to change.</param>
    /// <exception cref="InjectorException">The template or the ROM cannot be used.</exception>
    public static byte[] Inject(byte[] templateCia, byte[] rom, GbaOptions o)
    {
        var info = GbaRomInfo.Read(rom);
        var cia = Cia.Parse(templateCia);
        var ncch = Ncch.Parse(cia.Content);
        var code = ncch.ExeFs.Get(".code");
        if (code.Length < FooterSize + (1 << 20) || Bin.U32(code, code.Length - FooterSize + 4) + (long)FooterSize != code.Length)
            throw new InjectorException(
                "The template is not a GBA Virtual Console CIA (its code is not a ROM followed by the 864 byte footer).");

        var romSize = GbaRomInfo.PaddedSize(rom.Length);
        var save = o.Save ?? info.Save;
        ncch.ExeFs.Set(".code", BuildCode(code, rom, romSize, save));
        if (o.Smdh is { } smdh) ncch.ExeFs.Set("icon", smdh);
        if (o.Banner is { } banner) ncch.ExeFs.Set("banner", banner);

        var tid = TitleIds.Make(ncch.ProgramId, o.UniqueId);
        TitleIds.PatchExHeader(ncch.ExHeader, tid);
        if (save is GbaSave.Flash1MMacronixRtc or GbaSave.Flash1MMacronix or GbaSave.Flash1MSanyoRtc or GbaSave.Flash1MSanyo)
        {
            ncch.ExHeader[0x1C1] = 4;  // the 1 Mbit flash needs the larger save data
            ncch.ExHeader[0x1C2] = 4;
        }
        ncch.ProgramId = ncch.PartitionId = tid;
        ncch.ProductCode = "AGB-P-" + (o.ProductCode ?? SafeCode(info.GameCode));

        cia.Content = ncch.Build();
        cia.Seal(tid, TitleIds.SaveDataSize(ncch.ExHeader), o.Version);
        if (o.Smdh is { } s) cia.SetSmdh(s);
        return cia.Build();
    }

    /// <summary>The new <c>.code</c>: the ROM padded to <paramref name="romSize"/>, then the template's footer with its size and save type.</summary>
    public static byte[] BuildCode(byte[] templateCode, byte[] rom, int romSize, GbaSave save)
    {
        var footer = templateCode[^FooterSize..];
        Bin.Put32(footer, 4, (uint)romSize);
        footer[8] = (byte)save;
        Bin.Put32(footer, 824, (uint)romSize);
        Bin.Put32(footer, 836, (uint)romSize);
        footer[858] = (byte)(romSize >> 16);
        footer[859] = (byte)(romSize >> 24);
        var code = new byte[romSize + FooterSize];
        rom.CopyTo(code, 0);
        footer.CopyTo(code, romSize);
        return code;
    }

    private static string SafeCode(string code) =>
        code.Length == 4 && code.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'Z') ? code : "XXXX";
}
