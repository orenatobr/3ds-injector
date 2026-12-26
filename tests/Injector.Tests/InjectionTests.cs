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
    public void Gba_job_writes_a_valid_cia_with_a_stable_id_its_own_banner_and_reports_guesses()
    {
        using var d = new TempDir();
        var rom = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "EEPROM_V124"));
        GbaRequest Req(string name) => new() { RomPath = rom, OutputPath = d.File(name), Title = "My Game", Picture = Png(), Year = "2001" };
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
        Assert.Equal("CWAV", System.Text.Encoding.ASCII.GetString(banner.Sound, 0, 4));
        Assert.False(File.Exists(a.Path + ".part"));
    }

    [Fact]
    public void Jobs_refuse_to_overwrite_the_rom_and_explain_unreadable_files()
    {
        using var d = new TempDir();
        var rom = d.File("g.gba", Fixtures.GbaRom(1 << 20));
        Assert.Contains("overwrite", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, OutputPath = rom, Title = "T" })).Message);
        Assert.Contains("Could not read", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = d.File("missing.gba"), OutputPath = d.File("o.cia"), Title = "T" })).Message);
        Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, OutputPath = d.File("o.cia"), Title = "T", Picture = [1, 2, 3] }));
    }

    [Fact]
    public void N64_job_builds_a_cia_in_the_n64_id_range_and_names_the_game()
    {
        using var d = new TempDir();
        var rom = d.File("Some Game (USA).z64", Fixtures.N64Rom(0x10000));
        var r = Injection.RunN64(new N64Request { RomPath = rom, OutputPath = d.File("n.cia"), Title = "Some Game" });
        Assert.InRange(r.UniqueId, Injection.N64IdFirst, Injection.N64IdLast);
        Assert.Empty(r.Notes);
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        var n = Ncch.Parse(cia.Content);
        Verify.Ncch(cia.Content);
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);
        Assert.Contains(RomFsBuilder.Read(n.RomFs), f => f.Path == "game/Some Game (USA).z64");
        Assert.Contains("Nintendo 64 (ctr64", System.Text.Encoding.Unicode.GetString(n.ExeFs.Get("icon"), 8 + 0x200 + 0x180, 80));
    }

    [Fact]
    public void A_known_game_keeps_its_rom_name_whatever_the_file_is_called()
    {
        using var d = new TempDir();
        Assert.Equal("game/Super Mario 64 (USA).z64", RomFsPathOf(d, 0x635A2BFF8B022326, "renamed.z64"));
    }

    [Fact]
    public void An_unknown_game_keeps_the_name_of_its_file()
    {
        using var d = new TempDir();
        Assert.Equal("game/My Hack.z64", RomFsPathOf(d, 0x1122334455667788, "My Hack.z64"));
    }

    public static TheoryData<ulong, string> CanonicalNames()
    {
        var data = new TheoryData<ulong, string>();
        foreach (var (crc, name) in N64Catalog.RomNames) data.Add(crc, name);
        return data;
    }

    [Theory]
    [MemberData(nameof(CanonicalNames))]
    public void Every_canonical_rom_name_reaches_the_romfs_unchanged(ulong crc, string name)
    {
        using var d = new TempDir();
        Assert.Equal("game/" + name + ".z64", RomFsPathOf(d, crc, "renamed.z64"));
    }

    [Fact]
    public void Canonical_names_cover_exactly_the_known_games()
    {
        Assert.Equal(31, N64Catalog.RomNames.Count);
        Assert.Equal(N64Catalog.Known.Keys.Order(), N64Catalog.RomNames.Keys.Order());
    }

    private static string RomFsPathOf(TempDir d, ulong crc, string fileName)
    {
        var rom = Fixtures.N64Rom(0x10000);
        Bin.Put64Be(rom, 0x10, crc);
        var r = Injection.RunN64(new N64Request { RomPath = d.File(fileName, rom), OutputPath = d.File("n.cia"), Title = "T" });
        var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
        return RomFsBuilder.Read(n.RomFs).Single(f => f.Path.StartsWith("game/")).Path;
    }

    [Fact]
    public void N64_job_draws_the_apps_own_look_with_its_own_sound()
    {
        using var d = new TempDir();
        var r = Injection.RunN64(new N64Request { RomPath = d.File("G (USA).z64", Fixtures.N64Rom(0x10000)), OutputPath = d.File("n.cia"), Title = "My Game", Year = "1999", Picture = Png() });
        var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
        var b = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal("CWAV", System.Text.Encoding.ASCII.GetString(b.Sound, 0, 4));
        Assert.Equal("My Game", Smdh.ShortName(n.ExeFs.Get("icon")));
        Verify.Ncch(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
    }

    [Fact]
    public void Gba_job_uses_the_apps_own_base_and_look()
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
        Assert.Equal(0x30000u, TitleIds.SaveDataSize(n.ExHeader));
    }

    [Fact]
    public void Suggested_ids_are_stable_and_inside_the_range()
    {
        var rom = Fixtures.N64Rom();
        Assert.Equal(Injection.SuggestId(rom, 10, 20), Injection.SuggestId((byte[])rom.Clone(), 10, 20));
        Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(Injection.SuggestId(BitConverter.GetBytes(i), 100, 107), 100u, 107u));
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
