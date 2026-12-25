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
