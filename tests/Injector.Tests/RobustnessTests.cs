using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using Xunit;

namespace Injector.Tests;

/// <summary>Damaged or hostile input must end in an <see cref="InjectorException"/> with a message, never a crash.</summary>
public class RobustnessTests
{
    private static void Attempt(Action a)
    {
        try { a(); }
        catch (InjectorException) { }
    }

    [Fact]
    public void Mutated_and_truncated_templates_only_ever_raise_injector_exceptions()
    {
        var rnd = new Random(1234);
        var gba = Fixtures.GbaTemplate();
        var n64 = N64Injector.BuiltInTemplate();
        var rom = Fixtures.GbaRom(1 << 20);
        var n64Rom = Fixtures.N64Rom(0x4000);
        for (var i = 0; i < 400; i++)
        {
            var src = i % 2 == 0 ? gba : n64;
            var m = (byte[])src.Clone();
            // flip bytes in the headers and structures at the start, and a few anywhere
            for (var k = 0; k < 1 + i % 5; k++) m[rnd.Next(i % 3 == 0 ? m.Length : 0x3000)] = (byte)rnd.Next(256);
            if (i % 7 == 0) m = m[..rnd.Next(m.Length)];
            Attempt(() => GbaInjector.Inject(m, rom, new GbaOptions { UniqueId = 5 }));
            Attempt(() => N64Injector.Inject(m, n64Rom, new N64Options { UniqueId = 5, Title = "t", RomName = "r" }));
        }
    }

    [Fact]
    public void Mutated_roms_pictures_and_banners_only_ever_raise_injector_exceptions()
    {
        var rnd = new Random(99);
        for (var i = 0; i < 200; i++)
        {
            var g = Fixtures.GbaRom(1 << 20); g[rnd.Next(0xC0)] = (byte)rnd.Next(256);
            Attempt(() => GbaRomInfo.Read(g[..rnd.Next(g.Length)]));
            var n = Fixtures.N64Rom(); n[rnd.Next(0x40)] = (byte)rnd.Next(256);
            Attempt(() => N64RomInfo.ToBigEndian(n[..rnd.Next(n.Length)]));
            var junk = new byte[rnd.Next(1, 300)]; rnd.NextBytes(junk);
            Attempt(() => Images.Decode(junk));
            Attempt(() => Banner.Parse(junk));
            Attempt(() => Smdh.Build(junk, "a", "b", "c", null));
            Attempt(() => RomFsBuilder.Read(junk));
            Attempt(() => ExeFs.Parse(junk));
            Attempt(() => new Cgfx(junk).Textures());
        }
        var banner = Synthetic.VcBanner().Build();
        for (var i = 0; i < 300; i++)
        {
            var m = (byte[])banner.Clone();
            for (var k = 0; k < 1 + i % 4; k++) m[rnd.Next(i % 2 == 0 ? 0x200 : m.Length)] = (byte)rnd.Next(256);
            Attempt(() => { var b = Banner.Parse(m); VcStyle.Supports(b); new Cgfx(b.Cgfx).Textures(); });
        }
    }

    [Fact]
    public void Pictures_too_large_or_cut_short_are_refused_with_a_message()
    {
        using var big = new SkiaSharp.SKBitmap(5001, 5001, SkiaSharp.SKColorType.Gray8, SkiaSharp.SKAlphaType.Opaque);
        Assert.Contains("too large", Assert.Throws<InjectorException>(() => Images.Decode(Images.Png(big))).Message);
        using var ok = new SkiaSharp.SKBitmap(32, 32);
        var png = Images.Png(ok);
        Assert.Throws<InjectorException>(() => Images.Decode(png[..(png.Length / 2)]));
    }
}

public class BannerModelRobustnessTests
{
    [Fact]
    public void Mutated_banner_models_only_ever_raise_injector_exceptions_when_loaded_and_rendered()
    {
        var rnd = new Random(2026);
        var banner = Banner.FromImage(new SkiaSharp.SKBitmap(64, 32));   // a valid model: the plain plane of bannertool
        var clean = banner.Cgfx;
        var loaded = 0;
        for (var i = 0; i < 400; i++)
        {
            var m = (byte[])clean.Clone();
            for (var k = 0; k < 1 + i % 6; k++) m[rnd.Next(i % 2 == 0 ? Math.Min(m.Length, 0x1800) : m.Length)] = (byte)rnd.Next(256);
            try
            {
                using var scene = BannerScene.Load(new Banner(m, banner.Sound));
                using var frame = scene.Render(rnd.NextDouble() * 8, 64, 36);
                loaded++;
            }
            catch (InjectorException) { }
        }
        Assert.True(loaded > 0);   // some mutations are harmless: the test really renders
    }

    [Fact]
    public void Mutated_cartridge_models_only_ever_raise_injector_exceptions_when_loaded_and_rendered()
    {
        var rnd = new Random(77);
        using var label = new SkiaSharp.SKBitmap(96, 64);
        var banner = CartridgeBanner.Build(CartridgeKind.Gba, label);
        var loaded = 0;
        for (var i = 0; i < 400; i++)
        {
            var m = (byte[])banner.Cgfx.Clone();
            // the data section (objects, animation) is where a mutation matters most, the rest is raw vertices and texels
            for (var k = 0; k < 1 + i % 6; k++) m[rnd.Next(i % 2 == 0 ? 0x1700 : m.Length)] = (byte)rnd.Next(256);
            try
            {
                using var scene = BannerScene.Load(new Banner(m, banner.Sound));
                using var frame = scene.Render(rnd.NextDouble() * 10, 64, 36);
                loaded++;
            }
            catch (InjectorException) { }
        }
        Assert.True(loaded > 0);
    }

    [Fact]
    public void Textures_of_impossible_sizes_or_past_the_data_are_refused_before_any_allocation()
    {
        var data = new byte[1024];
        Assert.Throws<InjectorException>(() => Pica.Decode(data, 0, 65536, 65536, PicaFormat.Rgba8));
        Assert.Throws<InjectorException>(() => Pica.Decode(data, 0, 12, 8, PicaFormat.Rgba8));
        Assert.Throws<InjectorException>(() => Pica.Decode(data, 900, 16, 16, PicaFormat.Rgba8));
        Assert.Throws<InjectorException>(() => Etc1.Decode(data, 0, 2048, 2048));
        using var ok = Pica.Decode(data, 0, 16, 16, PicaFormat.L8);
        Assert.Equal(16, ok.Width);
    }
}

public class BannerBudgetTests
{
    [Fact]
    public void A_model_that_lists_too_many_textures_is_refused()
    {
        var banner = Banner.FromImage(new SkiaSharp.SKBitmap(64, 32));
        var d = (byte[])banner.Cgfx.Clone();
        BitConverter.GetBytes(100000u).CopyTo(d, 0x1C + 8);   // texture count of the CGFX header
        Assert.Throws<InjectorException>(() => new Cgfx(d).Textures());
    }
}
