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
    public void Gba_job_writes_a_valid_cia_with_a_stable_id_and_reports_guesses()
    {
        using var d = new TempDir();
        var rom = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "EEPROM_V124"));
        var tpl = d.File("tpl.cia", Fixtures.GbaTemplate());
        GbaRequest Req(string name) => new() { RomPath = rom, TemplatePath = tpl, OutputPath = d.File(name), Title = "My Game", Style = ArtStyle.Simple, Picture = Png() };
        var a = Injection.RunGba(Req("out/a.cia"));
        var b = Injection.RunGba(Req("b.cia"));
        Assert.Equal(a.UniqueId, b.UniqueId);
        Assert.InRange(a.UniqueId, Injection.GbaIdFirst, Injection.GbaIdLast);
        Assert.Contains(a.Notes, n => n.Contains("EEPROM"));
        var cia = Cia.Parse(File.ReadAllBytes(a.Path));
        Verify.Ncch(cia.Content);
        Assert.Equal(TitleIds.Make(0x0004000000000000, a.UniqueId), cia.TitleId);
        Assert.Equal("My Game", Smdh.ShortName(Ncch.Parse(cia.Content).ExeFs.Get("icon")));
        Assert.False(File.Exists(a.Path + ".part"));
    }

    [Fact]
    public void Gba_vc_style_falls_back_to_simple_when_the_template_banner_is_not_the_standard_one()
    {
        using var d = new TempDir();
        var r = Injection.RunGba(new GbaRequest
        {
            RomPath = d.File("g.gba", Fixtures.GbaRom(1 << 20)), TemplatePath = d.File("t.cia", Fixtures.GbaTemplate()),
            OutputPath = d.File("o.cia"), Title = "T", Style = ArtStyle.VirtualConsole,
        });
        Assert.Contains(r.Notes, n => n.Contains("simple style"));
    }

    [Fact]
    public void Jobs_refuse_to_overwrite_inputs_and_explain_unreadable_files()
    {
        using var d = new TempDir();
        var rom = d.File("g.gba", Fixtures.GbaRom(1 << 20));
        var tpl = d.File("t.cia", Fixtures.GbaTemplate());
        Assert.Contains("overwrite", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, TemplatePath = tpl, OutputPath = tpl, Title = "T", Style = ArtStyle.Simple })).Message);
        Assert.Contains("Could not read", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = d.File("missing.gba"), TemplatePath = tpl, OutputPath = d.File("o.cia"), Title = "T" })).Message);
        Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, TemplatePath = tpl, OutputPath = d.File("o.cia"), Title = "T", Style = ArtStyle.Simple, Picture = [1, 2, 3] }));
    }

    [Fact]
    public void N64_job_builds_a_cia_in_the_n64_id_range_and_vc_style_without_a_template_falls_back()
    {
        using var d = new TempDir();
        var rom = d.File("Some Game (USA).z64", Fixtures.N64Rom(0x10000));
        var r = Injection.RunN64(new N64Request { RomPath = rom, OutputPath = d.File("n.cia"), Title = "Some Game", Style = ArtStyle.VirtualConsole, BigMemory = true });
        Assert.InRange(r.UniqueId, Injection.N64IdFirst, Injection.N64IdLast);
        Assert.Contains(r.Notes, n => n.Contains("Virtual Console style needs"));
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        var n = Ncch.Parse(cia.Content);
        Verify.Ncch(cia.Content);
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);
        Assert.Contains(RomFsBuilder.Read(n.RomFs), f => f.Path == "game/Some Game (USA).z64");
        Assert.Contains("Nintendo 64 (ctr64", System.Text.Encoding.Unicode.GetString(n.ExeFs.Get("icon"), 8 + 0x200 + 0x180, 80));
    }

    [Fact]
    public void Template_inspection_accepts_gba_templates_only()
    {
        using var d = new TempDir();
        var (desc, vc) = Injection.InspectGbaTemplate(d.File("t.cia", Fixtures.GbaTemplate()));
        Assert.Contains("AGB-P-TEST", desc);
        Assert.False(vc);
        Assert.Throws<InjectorException>(() => Injection.InspectGbaTemplate(d.File("n.cia", N64Injector.BuiltInTemplate())));
        Assert.Throws<InjectorException>(() => Injection.InspectGbaTemplate(d.File("junk.cia", [1, 2, 3])));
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
