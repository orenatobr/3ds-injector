using Injector.Core.Formats;
using Injector.Core.N64;

namespace Injector.Core.Gba;

/// <summary>
/// The app's own base for a GBA Virtual Console title, used when the user gives no template: the container (certificates, ticket,
/// TMD, ExeFS logo) of the makerom-built ctr64 template, with the two small pieces that make a title run on the 3DS GBA hardware
/// mode: its extended header (an ordinary application header: process name, save size, service list and kernel flags) and the
/// 864 byte footer after the ROM (settings and the colour table). Those are plain functional data, written down from the structure
/// of an existing Virtual Console CIA; no banner, sound, logo or other art of anyone's is in it.
/// </summary>
public static class GbaBase
{
    /// <summary>Builds the base CIA: a Virtual Console GBA title with an empty 1 MiB ROM, the footer, and the app's own art slots.</summary>
    public static byte[] Build()
    {
        var cia = Cia.Parse(N64Injector.BuiltInTemplate());
        var ncch = Ncch.Parse(cia.Content);
        var exh = Resource("gba-exheader.bin");
        Array.Copy(exh, 0, ncch.ExHeader, 0, 0x400);            // system control info and access control info
        Array.Copy(exh, 0x400, ncch.ExHeader, 0x600, 0x200);    // the limits of the access descriptor; its signature and key stay as makerom made them
        // the footer as recorded carries the size of the ROM it was taken from; set it for the empty 1 MiB ROM of the base
        var raw = new byte[(1 << 20) + GbaInjector.FooterSize];
        Resource("gba-footer.bin").CopyTo(raw, 1 << 20);
        ncch.ExeFs.Set(".code", GbaInjector.BuildCode(raw, [], 1 << 20, GbaSave.Sram));
        ncch.RomFs = RomFsBuilder.Build([]);
        ncch.Header[0x110] = (byte)'0';
        ncch.Header[0x111] = (byte)'1';
        cia.Content = ncch.Build();
        cia.Meta = new byte[cia.Meta.Length];
        Bin.Put32(cia.Meta, 0x300, 0x202);                       // core version; the dependency list stays empty
        cia.Seal(cia.TitleId, TitleIds.SaveDataSize(ncch.ExHeader), 0);
        return cia.Build();
    }

    private static byte[] Resource(string name) => Art.Banner.Resource(name);
}
