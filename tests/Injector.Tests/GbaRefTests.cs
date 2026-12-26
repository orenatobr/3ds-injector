using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Xunit;

namespace Injector.Tests;

public class GbaRefTests
{
    private static (byte[] Raw, byte[] Rom, Cia Cia, Ncch Ncch) Castlevania()
    {
        var raw = File.ReadAllBytes(Ref.Path_("gbaref/castlevania.cia"));
        var cia = Cia.Parse(raw);
        var ncch = Ncch.Parse(cia.Content);
        var code = ncch.ExeFs.Get(".code");
        var size = (int)Bin.U32(code, code.Length - GbaInjector.FooterSize + 4);
        return (raw, code[..size], cia, ncch);
    }

    [RefFact]
    public void Reinjecting_the_template_rom_reproduces_the_template_exactly()
    {
        var (raw, rom, _, ncch) = Castlevania();
        var info = GbaRomInfo.Read(rom);
        Assert.Equal(GbaSave.Sram, info.Save);
        var built = GbaInjector.Inject(raw, rom, new GbaOptions { UniqueId = TitleIds.Unique(ncch.ProgramId), ProductCode = "KNBI" });
        Assert.Equal(raw.Length, built.Length);
        var a = Cia.Parse(raw); var b = Cia.Parse(built);
        Assert.Equal(a.Tmd, b.Tmd);
        Assert.Equal(a.Ticket, b.Ticket);
        Assert.Equal(a.Meta, b.Meta);
        var na = Ncch.Parse(a.Content); var nb = Ncch.Parse(b.Content);
        Assert.Equal(na.ExHeader, nb.ExHeader);
        Assert.Equal(na.ExeFs.Get(".code"), nb.ExeFs.Get(".code"));
        Assert.Equal(na.Header, nb.Header);
        Assert.Equal(raw, built);
    }
}

public class GbaBaseRefTests
{
    [RefFact]
    public void The_apps_own_base_rebuilds_the_real_title_code_and_headers()
    {
        var raw = File.ReadAllBytes(Ref.Path_("gbaref/castlevania.cia"));
        var real = Cia.Parse(raw);
        var rn = Ncch.Parse(real.Content);
        var code = rn.ExeFs.Get(".code");
        var rom = code[..(int)Bin.U32(code, code.Length - 864 + 4)];
        var built = Cia.Parse(GbaInjector.Inject(GbaBase.Build(), rom,
            new GbaOptions { UniqueId = TitleIds.Unique(rn.ProgramId), ProductCode = "KNBI", Smdh = rn.ExeFs.Get("icon"), Banner = rn.ExeFs.Get("banner") }));
        var bn = Ncch.Parse(built.Content);
        Verify.Ncch(built.Content);
        Assert.Equal(code, bn.ExeFs.Get(".code"));                                                   // the ROM and the footer, byte for byte
        Assert.Equal(rn.ExHeader[..0x400], bn.ExHeader[..0x400]);                                    // system and access control info
        Assert.Equal(rn.ExHeader[0x600..0x800], bn.ExHeader[0x600..0x800]);                          // limits of the access descriptor
        Assert.Equal(rn.ProgramId, bn.ProgramId);
        Assert.Equal(rn.PartitionId, bn.PartitionId);
        Assert.Equal(rn.ProductCode, bn.ProductCode);
        Assert.Equal(rn.Header[0x110..0x114], bn.Header[0x110..0x114]);                              // maker code and version
        Assert.Equal(rn.Header[0x188..0x190], bn.Header[0x188..0x190]);                              // NCCH flags
        Assert.Equal(real.TitleId, built.TitleId);
        Assert.Equal(real.Tmd[(0x140 + 0x4C)..(0x140 + 0xA0)], built.Tmd[(0x140 + 0x4C)..(0x140 + 0xA0)]);  // title id, type, group, save size, version, content count
        Assert.Equal(real.Meta[0x300..0x304], built.Meta[0x300..0x304]);                             // core version
        Assert.Equal(real.Meta[..0x300], built.Meta[..0x300]);                                       // empty dependency list
    }
}
