using System.Numerics;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

/// <summary>Synthetic checks of the 3D banner pieces: texture decoding, keyframe curves, the clock and the renderer on the app's own model.</summary>
public class BannerModelTests
{
    [Fact]
    public void Etc1_block_of_zero_bits_is_the_smallest_modifier_everywhere()
    {
        // No base colour, modifier table 0 with the "+" sign: every texel is the small modifier, 2.
        var texels = Etc1.DecodeBlock(0).ToArray();
        Assert.Equal(16, texels.Length);
        Assert.All(texels, t => Assert.Equal(new SKColor(2, 2, 2), t.Color));
    }

    [Fact]
    public void Etc1_block_splits_into_two_halves_by_the_flip_bit()
    {
        // Red base 15 on the first subblock, black on the second; the flip bit clear splits the block left and right.
        var texels = Etc1.DecodeBlock(0xF000000000000000).ToDictionary(t => (t.X, t.Y), t => t.Color);
        Assert.Equal(new SKColor(255, 2, 2), texels[(0, 0)]);
        Assert.Equal(new SKColor(255, 2, 2), texels[(1, 3)]);
        Assert.Equal(new SKColor(2, 2, 2), texels[(2, 0)]);
        Assert.Equal(new SKColor(2, 2, 2), texels[(3, 3)]);
    }

    [Fact]
    public void Rgb565_and_l8_texels_decode_in_tile_order()
    {
        // One 8x8 tile: the first texel of the tile is at (0, 0); the Z order puts (1, 0) second.
        var rgb = new byte[8 * 8 * 2];
        rgb[0] = 0x00;
        rgb[1] = 0xF8; // 0xF800: pure red
        var bmp = Pica.Decode(rgb, 0, 8, 8, PicaFormat.Rgb565);
        Assert.Equal(new SKColor(255, 0, 0), bmp.GetPixel(0, 0).WithAlpha(255));

        var l8 = new byte[8 * 8];
        l8[0] = 200;
        l8[1] = 40;
        var gray = Pica.Decode(l8, 0, 8, 8, PicaFormat.L8);
        Assert.Equal(new SKColor(200, 200, 200), gray.GetPixel(0, 0).WithAlpha(255));
        Assert.Equal(new SKColor(40, 40, 40), gray.GetPixel(1, 0).WithAlpha(255));
    }

    [Fact]
    public void Hermite_curve_passes_through_its_keys_and_holds_outside_them()
    {
        // A straight ramp from 0 to 10 over ten frames: the tangents are the slope, 1 per frame.
        var curve = new CgfxCurve([new CgfxKey(0, 0, 1, 1), new CgfxKey(10, 10, 1, 1)], CgfxInterpolation.Hermite);
        Assert.Equal(0, curve.Evaluate(0), 4);
        Assert.Equal(5, curve.Evaluate(5), 4);
        Assert.Equal(10, curve.Evaluate(10), 4);
        Assert.Equal(0, curve.Evaluate(-3), 4);
        Assert.Equal(10, curve.Evaluate(99), 4);
    }

    [Fact]
    public void Linear_and_step_curves_differ_between_keys()
    {
        var keys = new[] { new CgfxKey(0, 0, 0, 0), new CgfxKey(10, 20, 0, 0) };
        Assert.Equal(10, new CgfxCurve(keys, CgfxInterpolation.Linear).Evaluate(5), 4);
        Assert.Equal(0, new CgfxCurve(keys, CgfxInterpolation.Step).Evaluate(5), 4);
        Assert.Equal(20, new CgfxCurve(keys, CgfxInterpolation.Step).Evaluate(10), 4);
    }

    [Fact]
    public void Animation_clock_runs_at_30_frames_a_second_and_loops_or_holds()
    {
        var loop = new CgfxAnimation("spin", 600, true, []);
        Assert.Equal(30, loop.FrameAt(1), 4);
        Assert.Equal(30, loop.FrameAt(21), 4); // 630 frames wrap to 30 in a 600 frame loop
        var once = new CgfxAnimation("open", 600, false, []);
        Assert.Equal(600, once.FrameAt(25), 4);
    }

    [Fact]
    public void Renderer_draws_the_app_own_banner_model()
    {
        // The app's own banner is bannertool's plain model (MIT), so it parses and renders in CI.
        using var picture = new SKBitmap(256, 128, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        picture.Erase(new SKColor(200, 60, 40));
        var banner = Banner.FromImage(picture);

        var models = new Cgfx(banner.Cgfx).Models();
        Assert.Single(models);
        var model = models[0];
        Assert.NotEmpty(model.Meshes);
        Assert.All(model.Meshes, m =>
        {
            Assert.NotEmpty(m.Shape.Positions);
            foreach (var sm in m.Shape.SubMeshes)
            {
                Assert.True(sm.Triangles.Length % 3 == 0);
                Assert.All(sm.Triangles, i => Assert.InRange(i, 0, m.Shape.Positions.Length - 1));
            }
        });
        Assert.Contains(model.Materials, mat => mat.Textures.Any(t => t.TextureName == "COMMON1"));

        using var frame = BannerRenderer.Render(banner, 0, 128, 72);
        Assert.Equal(128, frame.Width);
        Assert.Equal(72, frame.Height);
        var drawn = frame.Pixels.Count(p => p.Alpha > 0);
        Assert.True(drawn > 100, $"only {drawn} pixels drawn");
    }

    [Fact]
    public void Reader_rejects_data_that_is_not_a_cgfx()
    {
        Assert.Throws<InjectorException>(() => new Cgfx(new byte[0x40]).Models());
    }
}
