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

public class VcStyleRefTests
{
    [RefFact]
    public void Vc_art_with_the_real_gba_template_gives_a_valid_banner_icon_and_cia()
    {
        using var d = new TempDir();
        var raw = File.ReadAllBytes(Ref.Path_("gbaref/castlevania.cia"));
        var code = Ncch.Parse(Cia.Parse(raw).Content).ExeFs.Get(".code");
        var rom = code[..(int)Bin.U32(code, code.Length - 864 + 4)];
        var tpl = d.File("t.cia", raw);
        Assert.True(Injection.InspectGbaTemplate(tpl).SupportsVcArt);
        var r = Injection.RunGba(new GbaRequest { RomPath = d.File("c.gba", rom), TemplatePath = tpl, OutputPath = d.File("o.cia"), Title = "Castlevania: Aria of Sorrow", Year = "2003", GreenFrame = true });
        Assert.Empty(r.Notes);
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        Verify.Ncch(cia.Content);
        var n = Ncch.Parse(cia.Content);
        var banner = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.True(VcStyle.Supports(banner));
        Assert.Equal(Banner.Parse(Ncch.Parse(Cia.Parse(raw).Content).ExeFs.Get("banner")).Sound, banner.Sound);
        var t = new Cgfx(banner.Cgfx).Textures();
        Assert.Equal(PicaFormat.Etc1, t["COMMON3"].Format);
        // the n64 flavour with the same template as the banner source
        var n64 = Injection.RunN64(new N64Request { RomPath = d.File("g.z64", Fixtures.N64Rom(0x9000)), OutputPath = d.File("n.cia"), Title = "Game", Style = ArtStyle.VirtualConsole, VcTemplatePath = tpl });
        Assert.Empty(n64.Notes);
    }
}
