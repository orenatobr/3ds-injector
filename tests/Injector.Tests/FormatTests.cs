using Injector.Core;
using System.Text;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

public class FormatTests
{
    [Fact]
    public void RomFs_roundtrips_nested_directories_and_unicode_and_passes_the_hash_check()
    {
        var files = new List<(string, byte[])>
        {
            ("b.txt", Encoding.UTF8.GetBytes("two")), ("a.txt", [1]), ("dir/x.bin", new byte[5000]), ("dir/sub/ü.dat", new byte[17]),
            ("dir/sub/deep/z", new byte[3]), ("other/f1", new byte[9000]),
        };
        for (var i = 0; i < 25; i++) files.Add(($"many/file{i:D2}.bin", Encoding.ASCII.GetBytes($"payload {i}")));
        var image = RomFsBuilder.Build(files);
        Verify.Ivfc(image);
        var back = RomFsBuilder.Read(image).OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        var want = files.OrderBy(f => f.Item1, StringComparer.Ordinal).ToList();
        Assert.Equal(want.Select(f => f.Item1), back.Select(f => f.Path));
        for (var i = 0; i < want.Count; i++) Assert.Equal(want[i].Item2, back[i].Data);
    }

    [Fact]
    public void RomFs_rejects_repeated_paths_and_non_romfs_data()
    {
        Assert.Throws<InjectorException>(() => RomFsBuilder.Build([("a", [1]), ("a", [2])]));
        Assert.Throws<InjectorException>(() => RomFsBuilder.Read(new byte[0x100]));
    }

    [Theory]
    [InlineData(0, 3)] [InlineData(2, 3)] [InlineData(3, 3)] [InlineData(4, 5)] [InlineData(18, 19)] [InlineData(19, 19)] [InlineData(20, 23)] [InlineData(34, 37)]
    public void Hash_table_sizes_follow_makerom(int entries, int buckets) => Assert.Equal((uint)buckets, RomFsBuilder.Buckets(entries));

    [Fact]
    public void ExeFs_roundtrips_and_stores_each_files_hash_in_reverse_order()
    {
        var fs = new ExeFs();
        fs.Files.Add((".code", new byte[700]));
        fs.Files.Add(("icon", [9, 9, 9]));
        var raw = fs.Build();
        Assert.Equal(0x200 + 0x400 + 0x200, raw.Length);
        var back = ExeFs.Parse(raw);
        Assert.Equal(fs.Files.Select(f => f.Name), back.Files.Select(f => f.Name));
        Assert.Equal(Fixtures.Sha([9, 9, 9]), raw[(0x200 - 0x40)..(0x200 - 0x20)]);
        var bad = new byte[0x201];
        ".code"u8.CopyTo(bad);
        Bin.Put32(bad, 12, 0xFF);
        Assert.Throws<InjectorException>(() => ExeFs.Parse(bad));
    }

    [Fact]
    public void Ncch_build_is_internally_consistent_and_rejects_encrypted_content()
    {
        var cia = Cia.Parse(Fixtures.GbaTemplate());
        Verify.Ncch(cia.Content);
        Verify.Tmd(Fixtures.GbaTemplate(), cia.Tmd, cia.Content);
        var enc = Cia.Parse(Fixtures.GbaTemplate(encrypted: true));
        var e = Assert.Throws<InjectorException>(() => Ncch.Parse(enc.Content));
        Assert.Contains("encrypted", e.Message);
        Assert.Throws<InjectorException>(() => Ncch.Parse(new byte[0x900]));
    }

    [Fact]
    public void Cia_parse_rejects_garbage_truncation_and_multi_content()
    {
        Assert.Throws<InjectorException>(() => Cia.Parse(new byte[100]));
        var good = Fixtures.GbaTemplate();
        Assert.Throws<InjectorException>(() => Cia.Parse(good[..(good.Length / 2)]));
        var multi = (byte[])good.Clone();
        var c = Cia.Parse(multi);
        Bin.Put16Be(c.Tmd, 0x140 + 0x9E, 2);
        Assert.Throws<InjectorException>(() => Cia.Parse(c.Build()));
    }

    [Fact]
    public void Cia_seal_rewrites_title_id_in_ticket_and_tmd()
    {
        var c = Cia.Parse(Fixtures.GbaTemplate());
        c.Seal(0x0004000000123400, 0x1234, 0x0102);
        var again = Cia.Parse(c.Build());
        Assert.Equal(0x0004000000123400UL, again.TitleId);
        Assert.Equal(0x0004000000123400UL, Bin.U64Be(again.Ticket, Cia.BodyStart(again.Ticket) + 0x9C));
        Assert.Equal((ushort)0x0102, Bin.U16Be(again.Tmd, Cia.BodyStart(again.Tmd) + 0x9C));
        Assert.Equal(0x1234u, Bin.U32(again.Tmd, Cia.BodyStart(again.Tmd) + 0x5A));
    }

    [Fact]
    public void Title_ids_keep_the_high_word_and_reject_more_than_20_bits()
    {
        Assert.Equal(0x0004000000F77100UL, TitleIds.Make(0x0004000012345600, 0xF771));
        Assert.Equal(0xF771u, TitleIds.Unique(0x0004000000F77100));
        Assert.Throws<InjectorException>(() => TitleIds.Make(0, 0x100000));
    }

    [Fact]
    public void Lz11_roundtrips_empty_repetitive_and_random_data()
    {
        var rnd = new Random(7);
        var random = new byte[50_000]; rnd.NextBytes(random);
        var runs = Enumerable.Range(0, 80_000).Select(i => (byte)(i / 300)).ToArray();
        var mixed = random.Take(3000).Concat(runs.Take(20_000)).Concat(random.Skip(3000).Take(3000)).ToArray();
        foreach (var data in new[] { Array.Empty<byte>(), [1], [1, 2, 3], runs, random, mixed })
            Assert.Equal(data, Lz11.Decompress(Lz11.Compress(data)));
        Assert.True(Lz11.Compress(runs).Length < runs.Length / 20);
        Assert.Throws<InjectorException>(() => Lz11.Decompress([0x10, 1, 0, 0, 5]));
        Assert.Throws<InjectorException>(() => Lz11.Decompress([0x11, 100, 0, 0, 0xFF]));
    }

    [Theory]
    [InlineData(PicaFormat.Rgba8)] [InlineData(PicaFormat.La8)] [InlineData(PicaFormat.Rgba4)]
    public void Pica_texture_encoding_roundtrips(PicaFormat fmt)
    {
        using var bmp = new SKBitmap(32, 16, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var px = new SKColor[32 * 16];
        for (var i = 0; i < px.Length; i++) px[i] = fmt == PicaFormat.La8 ? new SKColor((byte)(i % 256), (byte)(i % 256), (byte)(i % 256), (byte)(255 - i % 200)) : new SKColor((byte)(i * 17 % 256), (byte)(i * 5 % 256), (byte)(255 - i % 256), (byte)(i % 3 == 0 ? 255 : 170));
        bmp.Pixels = px;
        var raw = Pica.Encode(bmp, fmt);
        using var back = Pica.Decode(raw, 0, 32, 16, fmt);
        var tol = fmt == PicaFormat.Rgba4 ? 9 : 1;
        for (var i = 0; i < px.Length; i++)
        {
            Assert.InRange(Math.Abs(back.Pixels[i].Red - px[i].Red), 0, tol);
            Assert.InRange(Math.Abs(back.Pixels[i].Alpha - px[i].Alpha), 0, tol);
        }
    }

    [Fact]
    public void Banner_roundtrips_through_the_cbmd_container_and_the_synthetic_model_is_editable()
    {
        var b = Synthetic.VcBanner();
        var raw = b.Build();
        var back = Banner.Parse(raw);
        Assert.Equal(b.Cgfx, back.Cgfx);
        Assert.Equal(b.Sound, back.Sound);
        Assert.Equal("CWAV", Encoding.ASCII.GetString(back.Sound, 0, 4));
        var tex = new Cgfx(back.Cgfx).Textures();
        Assert.Equal(["COMMON1", "COMMON2", "COMMON3"], tex.Keys.Order().ToArray());
        Assert.Equal((128, 128, PicaFormat.Rgba8, 5), (tex["COMMON1"].Width, tex["COMMON1"].Height, tex["COMMON1"].Format, tex["COMMON1"].Mips));
        Assert.True(VcStyle.Supports(back));
        Assert.Throws<InjectorException>(() => Banner.Parse(new byte[200]));
        Assert.Null(Banner.TryParse(new byte[200]));
    }

    [Fact]
    public void Vc_banner_swaps_the_pictures_and_keeps_the_template_sound_and_size()
    {
        var tpl = Synthetic.VcBanner();
        using var shot = new SKBitmap(320, 240);
        using (var c = new SKCanvas(shot)) c.Clear(SKColors.Red);
        var built = VcStyle.Build(tpl, shot, "A Title", "1999", greenFrame: true);
        Assert.Equal(tpl.Sound, built.Sound);
        Assert.Equal(tpl.Cgfx.Length, built.Cgfx.Length);
        var t = new Cgfx(built.Cgfx).Textures();
        using var pic = Pica.Decode(built.Cgfx, t["COMMON1"].Offset, 128, 128, PicaFormat.Rgba8);
        Assert.Equal(255, pic.GetPixel(64, 64).Red);         // the framed picture is in the middle
        Assert.Equal(0, pic.GetPixel(2, 2).Alpha);            // and the corner is transparent
        using var preview = VcStyle.Preview(built);
        Assert.Equal((256, 192), (preview.Width, preview.Height));
        Assert.NotEqual(tpl.Cgfx, built.Cgfx);
    }

    [Fact]
    public void Smdh_sets_names_in_every_language_and_the_icon_and_rejects_bad_input()
    {
        using var icon = new SKBitmap(48, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(icon)) c.Clear(new SKColor(255, 0, 0));
        var s = Smdh.Build(Fixtures.Smdh(), "Short", "A long name", "Publisher", icon);
        Assert.Equal(Cia.SmdhSize, s.Length);
        Assert.Equal("Short", Encoding.Unicode.GetString(s, 8 + 0x200 * 11, 10).TrimEnd('\0'));
        Assert.Equal("Publisher", Encoding.Unicode.GetString(s, 8 + 0x200 * 3 + 0x180, 18).TrimEnd('\0'));
        using var back = Smdh.ReadIcon(s);
        Assert.InRange(back.GetPixel(10, 10).Red, 240, 255);
        Assert.Throws<InjectorException>(() => Smdh.Build([1, 2, 3], "a", "b", "c", null));
        using var wrong = new SKBitmap(10, 10);
        Assert.Throws<InjectorException>(() => Smdh.Build(Fixtures.Smdh(), "a", "b", "c", wrong));
        Assert.Equal(63, Encoding.Unicode.GetString(Smdh.Build(Fixtures.Smdh(), new string('x', 200), "b", "c", null), 8, 0x80).TrimEnd('\0').Length);
    }

    [Fact]
    public void The_apps_own_icon_and_banner_have_the_sizes_the_console_wants_and_the_bevel()
    {
        using var pic = new SKBitmap(320, 240);
        using (var c = new SKCanvas(pic)) c.Clear(SKColors.Lime);
        using var icon = Styles.Icon(pic);
        Assert.Equal((48, 48), (icon.Width, icon.Height));
        Assert.Equal(new SKColor(255, 250, 255), icon.GetPixel(0, 0));
        Assert.InRange(icon.GetPixel(24, 24).Green, 240, 255);
        using var banner = Styles.Banner(pic, "A Very Long Title That Has To Shrink To Fit The Plate", "1999", "N64", green: true);
        Assert.Equal((256, 128), (banner.Width, banner.Height));
        Assert.InRange(banner.GetPixel(128, 50).Green, 240, 255);                     // the picture in its frame
        Assert.Equal(new SKColor(52, 158, 78), banner.GetPixel(66 + 2, 40));          // the green frame
        using var gba = Styles.Banner(pic, "T", null, "GBA", green: false);
        Assert.Equal(new SKColor(122, 92, 180), gba.GetPixel(66 + 2, 40));            // purple for GBA
        var flat = Banner.FromImage(banner);
        Assert.True(Lz11.Decompress(flat.Build(), 0x88).Length > 0);
    }

    [Fact]
    public void Vc_icon_puts_the_picture_on_the_black_square_of_the_template_frame()
    {
        using var frame = new SKBitmap(48, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(frame)) c.Clear(new SKColor(180, 174, 180));
        var smdh = Smdh.Build(Fixtures.Smdh(), "a", "b", "c", frame);
        using var shot = new SKBitmap(320, 240);
        using (var c = new SKCanvas(shot)) c.Clear(SKColors.Lime);
        using var icon = VcStyle.Icon(smdh, shot);
        Assert.Equal((48, 48), (icon.Width, icon.Height));
        Assert.InRange(icon.GetPixel(24, 24).Green, 240, 255);   // the picture
        Assert.Equal(new SKColor(0, 0, 0), icon.GetPixel(24, 6)); // black above it
        Assert.InRange(icon.GetPixel(1, 24).Red, 170, 190);       // the template's frame
    }

    [Fact]
    public void Images_decode_reports_a_clear_error_for_garbage()
    {
        Assert.Throws<InjectorException>(() => Images.Decode([1, 2, 3, 4]));
        using var src = new SKBitmap(400, 100);
        using var fitted = Images.Fit(src, 100, 100, SKColors.Black);
        Assert.Equal((100, 100), (fitted.Width, fitted.Height));
        using var cover = Images.Cover(src, 40, 30);
        Assert.Equal((40, 30), (cover.Width, cover.Height));
    }
}
