using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("injector-test-").FullName;
    public string File(string name, byte[]? data = null)
    {
        var p = System.IO.Path.Combine(Path, name);
        if (data is not null) System.IO.File.WriteAllBytes(p, data);
        return p;
    }
    public void Dispose() => Directory.Delete(Path, true);
}

public class InjectionTests
{
    private static byte[] Png()
    {
        using var b = new SKBitmap(64, 48);
        using (var c = new SKCanvas(b)) c.Clear(SKColors.Orange);
        return Images.Png(b);
    }

    [Fact]
    public void Gba_job_writes_a_valid_cia_with_a_stable_id_the_vc_banner_and_reports_guesses()
    {
        using var d = new TempDir();
        var rom = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "EEPROM_V124"));
        var tpl = d.File("tpl.cia", Fixtures.GbaTemplate());
        GbaRequest Req(string name) => new() { RomPath = rom, TemplatePath = tpl, OutputPath = d.File(name), Title = "My Game", Picture = Png(), Year = "2001" };
        var a = Injection.RunGba(Req("out/a.cia"));
        var b = Injection.RunGba(Req("b.cia"));
        Assert.Equal(a.UniqueId, b.UniqueId);
        Assert.InRange(a.UniqueId, Injection.GbaIdFirst, Injection.GbaIdLast);
        Assert.Contains(a.Notes, n => n.Contains("EEPROM"));
        var cia = Cia.Parse(File.ReadAllBytes(a.Path));
        Verify.Ncch(cia.Content);
        var n = Ncch.Parse(cia.Content);
        Assert.Equal(TitleIds.Make(0x0004000000000000, a.UniqueId), cia.TitleId);
        Assert.Equal("My Game", Smdh.ShortName(n.ExeFs.Get("icon")));
        var banner = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal(Synthetic.VcBanner().Sound, banner.Sound);
        Assert.NotEqual(Synthetic.VcBanner().Cgfx, banner.Cgfx);
        Assert.False(File.Exists(a.Path + ".part"));
    }

    [Fact]
    public void A_template_without_the_standard_banner_is_refused_with_a_message()
    {
        using var d = new TempDir();
        var plain = Synthetic.Application(0x0004000000ABCD00, [(".code", Ncch.Parse(Cia.Parse(Fixtures.GbaTemplate()).Content).ExeFs.Get(".code")), ("banner", new byte[300]), ("icon", Fixtures.Smdh())],
            RomFsBuilder.Build([("a", [1])]), false, "AGB-P-TEST");
        var e = Assert.Throws<InjectorException>(() => Injection.RunGba(new GbaRequest
        {
            RomPath = d.File("g.gba", Fixtures.GbaRom(1 << 20)), TemplatePath = d.File("t.cia", plain), OutputPath = d.File("o.cia"), Title = "T",
        }));
        Assert.Contains("standard GBA Virtual Console", e.Message);
    }

    [Fact]
    public void Jobs_refuse_to_overwrite_inputs_and_explain_unreadable_files()
    {
        using var d = new TempDir();
        var rom = d.File("g.gba", Fixtures.GbaRom(1 << 20));
        var tpl = d.File("t.cia", Fixtures.GbaTemplate());
        Assert.Contains("overwrite", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, TemplatePath = tpl, OutputPath = tpl, Title = "T" })).Message);
        Assert.Contains("Could not read", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = d.File("missing.gba"), TemplatePath = tpl, OutputPath = d.File("o.cia"), Title = "T" })).Message);
        Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, TemplatePath = tpl, OutputPath = d.File("o.cia"), Title = "T", Picture = [1, 2, 3] }));
    }

    [Fact]
    public void N64_job_builds_a_cia_in_the_n64_id_range_with_the_template_banner_and_green_frame()
    {
        using var d = new TempDir();
        var rom = d.File("Some Game (USA).z64", Fixtures.N64Rom(0x10000));
        var r = Injection.RunN64(new N64Request { RomPath = rom, TemplatePath = d.File("t.cia", Fixtures.GbaTemplate()), OutputPath = d.File("n.cia"), Title = "Some Game", BigMemory = true });
        Assert.InRange(r.UniqueId, Injection.N64IdFirst, Injection.N64IdLast);
        Assert.Empty(r.Notes);
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        var n = Ncch.Parse(cia.Content);
        Verify.Ncch(cia.Content);
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);
        Assert.Contains(RomFsBuilder.Read(n.RomFs), f => f.Path == "game/Some Game (USA).z64");
        Assert.Contains("Nintendo 64 (ctr64", System.Text.Encoding.Unicode.GetString(n.ExeFs.Get("icon"), 8 + 0x200 + 0x180, 80));
        var b = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal(Synthetic.VcBanner().Sound, b.Sound);
        var t = new Cgfx(b.Cgfx).Textures()["COMMON3"];            // the frame of the model turned green: its bytes moved
        Assert.NotEqual(Synthetic.VcBanner().Cgfx[t.Offset..(t.Offset + t.Size)], b.Cgfx[t.Offset..(t.Offset + t.Size)]);
    }

    [Fact]
    public void N64_job_without_a_template_draws_the_apps_own_look_with_its_own_sound()
    {
        using var d = new TempDir();
        var r = Injection.RunN64(new N64Request { RomPath = d.File("G (USA).z64", Fixtures.N64Rom(0x10000)), OutputPath = d.File("n.cia"), Title = "My Game", Year = "1999", Picture = Png() });
        var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
        var b = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal("CWAV", System.Text.Encoding.ASCII.GetString(b.Sound, 0, 4));
        Assert.NotEqual(Synthetic.VcBanner().Sound, b.Sound);                       // the app's jingle, not a template's
        Assert.False(VcStyle.Supports(b));                                          // a flat picture on the plain model
        Assert.Equal("My Game", Smdh.ShortName(n.ExeFs.Get("icon")));
        Verify.Ncch(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
    }

    [Fact]
    public void Gba_job_without_a_template_uses_the_apps_own_base_and_look()
    {
        using var d = new TempDir();
        var r = Injection.RunGba(new GbaRequest { RomPath = d.File("g.gba", Fixtures.GbaRom(2 << 20, "OWN", "QRST", "SRAM_V113")), OutputPath = d.File("g.cia"), Title = "Own Base", Picture = Png() });
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        Verify.Ncch(cia.Content);
        Verify.Tmd(File.ReadAllBytes(r.Path), cia.Tmd, cia.Content);
        var n = Ncch.Parse(cia.Content);
        var code = n.ExeFs.Get(".code");
        Assert.Equal((2 << 20) + 864, code.Length);
        Assert.Equal((byte)GbaSave.Sram, code[code.Length - 864 + 8]);
        Assert.Equal("AGB-P-QRST", n.ProductCode);
        Assert.Equal(TitleIds.Make(0x0004000000000000, r.UniqueId), cia.TitleId);
        Assert.False(VcStyle.Supports(Banner.Parse(n.ExeFs.Get("banner"))));    // the own look, not a template's model
        Assert.Equal(0x30000u, TitleIds.SaveDataSize(n.ExHeader));
    }

    [Fact]
    public void Template_inspection_accepts_vc_templates_only()
    {
        using var d = new TempDir();
        Assert.Contains("AGB-P-TEST", Injection.InspectTemplate(d.File("t.cia", Fixtures.GbaTemplate())));
        Assert.Throws<InjectorException>(() => Injection.InspectTemplate(d.File("n.cia", N64Injector.BuiltInTemplate())));
        Assert.Throws<InjectorException>(() => Injection.InspectTemplate(d.File("junk.cia", [1, 2, 3])));
    }

    [Fact]
    public void Suggested_ids_are_stable_and_inside_the_range()
    {
        var rom = Fixtures.N64Rom();
        Assert.Equal(Injection.SuggestId(rom, 10, 20), Injection.SuggestId((byte[])rom.Clone(), 10, 20));
        Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(Injection.SuggestId(BitConverter.GetBytes(i), 100, 107), 100u, 107u));
    }

    [Fact]
    public void Vc_style_greening_moves_the_three_colour_bytes_of_every_etc1_block()
    {
        var raw = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        var g = VcStyle.Greened(raw);
        Assert.Equal(raw[..5], g[..5]);
        Assert.Equal((raw[6], raw[5], raw[7]), (g[7], g[6], g[5]));
        Assert.Equal((raw[14], raw[13], raw[15]), (g[15], g[14], g[13]));
    }
}

public class CatalogTests
{
    [Fact]
    public void Known_games_keep_their_ids_and_every_id_is_unique_and_in_the_ctr64_block()
    {
        Assert.Equal(31, N64Catalog.Known.Count);
        Assert.Equal(31, N64Catalog.Known.Values.Select(v => v.UniqueId).Distinct().Count());
        Assert.All(N64Catalog.Known.Values, v => Assert.InRange(v.UniqueId, 0xF7700u, 0xF771Eu));
        var rom = Fixtures.N64Rom();
        Bin.Put64Be(rom, 0x10, 0x635A2BFF8B022326);
        Assert.Equal(0xF7700u, Injection.SuggestN64Id(rom));
        Assert.Equal("Super Mario 64", N64Catalog.Known[0x635A2BFF8B022326].Title);
        Assert.InRange(Injection.SuggestN64Id(Fixtures.N64Rom()), Injection.N64IdFirst, Injection.N64IdLast);
    }
}

public class CoverTests
{
    [Fact]
    public void Urls_follow_the_libretro_layout_and_escape_names()
    {
        var urls = Covers.Urls(GameSystem.N64, "Banjo-Kazooie (USA) (Rev 1)");
        Assert.Equal("https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Nintendo_64/master/Named_Titles/Banjo-Kazooie%20%28USA%29%20%28Rev%201%29.png", urls[0]);
        Assert.Contains(urls, u => u.EndsWith("Named_Titles/Banjo-Kazooie%20%28USA%29.png"));
        Assert.Equal(6, urls.Count);
        Assert.Contains("Game_Boy_Advance", Covers.Urls(GameSystem.Gba, "X (USA)")[0]);
        Assert.Equal("Tom_Jerry_ x", Covers.Safe("Tom/Jerry: x"));
        Assert.Equal("a_b_c", Covers.Safe("a&b*c"));
    }

    [Fact]
    public async Task Download_takes_the_first_png_and_skips_misses_and_errors()
    {
        var calls = new List<string>();
        var handler = new Stub(u =>
        {
            calls.Add(u);
            if (u.Contains("Named_Titles")) return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            if (u.Contains("Named_Snaps") && calls.Count == 3) throw new HttpRequestException("boom");
            return new HttpResponseMessage { Content = new ByteArrayContent([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1]) };
        });
        var data = await Covers.TryDownloadAsync(new HttpClient(handler), GameSystem.Gba, "Game (USA)");
        Assert.NotNull(data);
        Assert.Contains("Named_Snaps", calls[^1]);
        var none = await Covers.TryDownloadAsync(new HttpClient(new Stub(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound))), GameSystem.Gba, "Nope");
        Assert.Null(none);
    }

    private sealed class Stub(Func<string, HttpResponseMessage> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(f(request.RequestUri!.ToString()));
    }
}

public class TemplateFinderTests
{
    [Fact]
    public void Finds_a_vc_template_under_a_gba_path_and_skips_others()
    {
        using var d = new TempDir();
        Directory.CreateDirectory(Path.Combine(d.Path, "Games", "GBA VC"));
        Directory.CreateDirectory(Path.Combine(d.Path, "Other"));
        var good = Path.Combine(d.Path, "Games", "GBA VC", "[CIA][GBA] Some Game.cia");
        File.WriteAllBytes(good, Fixtures.GbaTemplate());
        File.WriteAllBytes(Path.Combine(d.Path, "Other", "n64 game.cia"), N64Injector.BuiltInTemplate());     // not under a gba path
        File.WriteAllBytes(Path.Combine(d.Path, "Games", "GBA VC", "junk.cia"), new byte[2 << 20]);             // under it, but not a CIA
        Assert.Equal(good, TemplateFinder.Find([d.Path]));
        // a well formed template that is not a GBA title (no AGB- product code) is passed over
        File.Delete(good);
        File.WriteAllBytes(Path.Combine(d.Path, "Games", "GBA VC", "other.cia"), Synthetic.Application(0x0004000000ABCD00,
            [(".code", Ncch.Parse(Cia.Parse(Fixtures.GbaTemplate()).Content).ExeFs.Get(".code")), ("banner", Synthetic.VcBanner().Build()), ("icon", Fixtures.Smdh())],
            RomFsBuilder.Build([("a", [1])]), false, "CTR-P-ABCD"));
        Assert.Null(TemplateFinder.Find([d.Path]));
    }

    [Fact]
    public void Returns_null_when_nothing_fits_and_ignores_missing_folders()
    {
        using var d = new TempDir();
        File.WriteAllBytes(Path.Combine(d.Path, "gba.cia"), new byte[100]);   // too small
        Assert.Null(TemplateFinder.Find([d.Path, Path.Combine(d.Path, "nope")]));
        Assert.Null(TemplateFinder.Find([]));
        Assert.NotEmpty(TemplateFinder.DefaultRoots());
    }
}
