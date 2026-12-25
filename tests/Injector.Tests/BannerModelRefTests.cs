using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

/// <summary>
/// Structural checks of the real banners (the user's own copies, never committed). They assert counts and ranges only, never
/// the picture content.
/// </summary>
public class BannerModelRefTests
{
    [RefFact]
    public void Virtual_console_banner_has_the_standard_model()
    {
        var banner = Banner.Parse(File.ReadAllBytes(Ref.Path_("ftp/tmc_banner.bnr")));
        var cgfx = new Cgfx(banner.Cgfx);
        var models = cgfx.Models();
        Assert.Single(models);
        var model = models[0];
        Assert.Equal(3, model.Bones.Count);
        Assert.Equal(3, model.Meshes.Count);
        Assert.Equal(3, model.Materials.Count);
        AssertStructure(model);
        Assert.Contains(model.Materials, m => m.Textures.Any(t => t.TextureName == "COMMON3" && t.Mapping == CgfxMapping.UvCoordinate));
        Assert.Contains(model.Materials, m => m.Textures.Any(t => t.TextureName == "COMMON_Env" && t.Mapping == CgfxMapping.CameraSphereEnv));

        var anim = Assert.Single(model.Animations);
        Assert.Equal(600, anim.FrameCount);
        Assert.True(anim.Loop);
        Assert.NotEmpty(anim.Tracks);
    }

    [RefFact]
    public void Game_boy_cartridge_model_has_the_label_and_the_spin()
    {
        var models = new Cgfx(File.ReadAllBytes(Ref.Path_("ftp/b_9705.cgfx"))).Models();
        var model = Assert.Single(models);
        Assert.Equal(4, model.Meshes.Count);
        AssertStructure(model);
        Assert.Contains(model.Materials, m => m.Textures.Any(t => t.TextureName == "COMMON3"));
        var anim = Assert.Single(model.Animations);
        Assert.True(anim.FrameCount > 0);
        Assert.NotEmpty(anim.Tracks);
    }

    [RefFact]
    public void Gba_banner_of_a_title_renders_something()
    {
        var banner = Banner.Parse(File.ReadAllBytes(Ref.Path_("gbaref/x/banner")));
        using var frame = BannerRenderer.Render(banner, 3.5, 256, 144);
        Assert.Contains(frame.Pixels, p => p.Alpha > 0);
    }

    private static void AssertStructure(CgfxModel model)
    {
        Assert.All(model.Meshes, m =>
        {
            Assert.NotEmpty(m.Shape.Positions);
            foreach (var sm in m.Shape.SubMeshes)
                Assert.All(sm.Triangles, i => Assert.InRange(i, 0, m.Shape.Positions.Length - 1));
        });
        Assert.All(model.Meshes, m => Assert.InRange(m.MaterialIndex, 0, model.Materials.Count - 1));
    }

    [RefFact]
    public void Mutated_real_banners_only_ever_raise_injector_exceptions()
    {
        var rnd = new Random(7);
        foreach (var file in new[] { "ftp/tmc_banner.bnr", "gbaref/x/banner" })
        {
            var banner = Banner.Parse(File.ReadAllBytes(Ref.Path_(file)));
            for (var i = 0; i < 1500; i++)
            {
                var m = (byte[])banner.Cgfx.Clone();
                for (var k = 0; k < 1 + i % 5; k++) m[rnd.Next(i % 3 == 0 ? Math.Min(m.Length, 0x3000) : m.Length)] = (byte)rnd.Next(256);
                try
                {
                    using var scene = BannerScene.Load(new Banner(m, banner.Sound));
                    using var frame = scene.Render(rnd.NextDouble() * 20, 64, 36);
                }
                catch (InjectorException) { }
            }
        }
    }
}
