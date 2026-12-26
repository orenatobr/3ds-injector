using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

/// <summary>The app's own 3D cartridge banner: its model, its animation, its picture and the way it is chosen.</summary>
public class CartridgeTests
{
    private static SKBitmap Label(params SKColor[] quadrants)
    {
        // 300x200 (3:2): top left, top right, bottom left, bottom right.
        var bmp = new SKBitmap(300, 200, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(bmp);
        for (var i = 0; i < 4; i++)
        {
            using var p = new SKPaint { Color = quadrants[i] };
            c.DrawRect(new SKRect(i % 2 * 150, i / 2 * 100, i % 2 * 150 + 150, i / 2 * 100 + 100), p);
        }
        return bmp;
    }

    /// <summary>The app's own jingle, as the plain banner carries it.</summary>
    private static byte[] Jingle()
    {
        using var p = new SKBitmap(8, 8);
        return Banner.FromImage(p).Sound;
    }

    private static SKBitmap Colors() => Label(new SKColor(230, 30, 30), new SKColor(30, 200, 30), new SKColor(30, 60, 230), new SKColor(240, 220, 20));

    public static TheoryData<CartridgeKind> Kinds => new() { CartridgeKind.Gba, CartridgeKind.N64 };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Model_reads_back_with_a_cartridge_and_a_turning_animation(CartridgeKind kind)
    {
        using var label = Colors();
        var model = Assert.Single(new Cgfx(CartridgeBanner.BuildModel(kind, label)).Models());

        var bone = Assert.Single(model.Bones);
        Assert.Equal(0, bone.Billboard); // the plain model's bone turns to face the camera, a cartridge must not
        var mesh = Assert.Single(model.Meshes);
        Assert.InRange(mesh.Shape.Positions.Length, 24, 255); // byte indices
        Assert.All(mesh.Shape.SubMeshes, sm =>
        {
            Assert.Equal(0, sm.Triangles.Length % 3);
            Assert.All(sm.Triangles, i => Assert.InRange(i, 0, mesh.Shape.Positions.Length - 1));
        });
        var z = mesh.Shape.Positions.Select(p => p.Z).ToArray();
        Assert.True(z.Max() - z.Min() > 2.5f, "a cartridge has a thickness");
        Assert.All(mesh.Shape.TexCoords[0]!, uv => { Assert.InRange(uv.X, 0, 1); Assert.InRange(uv.Y, 0, 1); });

        var anim = Assert.Single(model.Animations);
        Assert.True(anim.Loop);
        Assert.Equal(300, anim.FrameCount);
        var track = Assert.Single(anim.Tracks);
        Assert.Equal("banner", track.Target);
        Assert.Equal(CgfxChannel.RotationY, track.Channel);
        Assert.Equal(0, track.Curve.Evaluate(0), 3);
        Assert.Equal(0, track.Curve.Evaluate(100), 3); // still at rest after three seconds
        Assert.Equal(Math.PI, track.Curve.Evaluate(180), 2); // half way through the turn
        Assert.Equal(2 * Math.PI, track.Curve.Evaluate(240), 2);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void File_sizes_and_sections_are_consistent(CartridgeKind kind)
    {
        using var label = Colors();
        var d = CartridgeBanner.BuildModel(kind, label);
        Assert.Equal((uint)d.Length, Bin.U32(d, 0xC));
        var imag = 0x14 + (int)Bin.U32(d, 0x18);
        Assert.Equal("IMAG", System.Text.Encoding.ASCII.GetString(d, imag, 4));
        Assert.Equal((uint)(d.Length - imag), Bin.U32(d, imag + 4));
        var tex = Assert.Single(new Cgfx(d).Textures());
        Assert.Equal("COMMON1", tex.Key);
        Assert.Equal((256, 128, PicaFormat.Rgba4), (tex.Value.Width, tex.Value.Height, tex.Value.Format));
        Assert.Equal(0, tex.Value.Offset % 0x80); // the texels keep the alignment of the original
        Assert.Equal(d.Length, tex.Value.Offset + tex.Value.Size);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_label_is_upright_and_the_cartridge_rests_then_turns_around_and_back(CartridgeKind kind)
    {
        using var label = Colors();
        var banner = CartridgeBanner.Build(kind, label);
        using var scene = BannerScene.Load(banner);
        Assert.Equal(10, scene.Duration, 1);

        SKColor At(SKBitmap f, int dx, int dy) => f.GetPixel(f.Width / 2 + dx, f.Height / 2 + dy);
        static bool Near(SKColor c, SKColor want) => Math.Abs(c.Red - want.Red) + Math.Abs(c.Green - want.Green) + Math.Abs(c.Blue - want.Blue) < 150;

        foreach (var t in new[] { 0.0, 3.0, 9.99 })
        {
            using var f = scene.Render(t, 320, 180);
            Assert.True(Near(At(f, -25, -15), new SKColor(230, 30, 30)), $"top left red at {t}s, was {At(f, -25, -15)}");
            Assert.True(Near(At(f, 25, -15), new SKColor(30, 200, 30)), $"top right green at {t}s, was {At(f, 25, -15)}");
            Assert.True(Near(At(f, -25, 15), new SKColor(30, 60, 230)), $"bottom left blue at {t}s, was {At(f, -25, 15)}");
            Assert.True(Near(At(f, 25, 15), new SKColor(240, 220, 20)), $"bottom right yellow at {t}s, was {At(f, 25, 15)}");
        }

        using var back = scene.Render(6.0, 320, 180); // half way through the turn: the plain back is facing the camera
        var c = At(back, 0, 0);
        Assert.True(Math.Abs(c.Red - c.Green) < 12 && Math.Abs(c.Green - c.Blue) < 12, $"the back is grey, was {c}");
    }

    [Fact]
    public void The_N64_cartridge_has_the_shape_of_a_game_pak()
    {
        // Measured on a photo of a real cartridge: 1.5 times as wide as tall, a domed centre column higher than the wings,
        // and a label that is taller than it is wide.
        Assert.True(CartridgeBanner.LabelWidthOf(CartridgeKind.N64) < CartridgeBanner.LabelHeight);
        Assert.True(CartridgeBanner.LabelWidthOf(CartridgeKind.Gba) > CartridgeBanner.LabelHeight);

        using var label = Colors();
        using var scene = BannerScene.Load(CartridgeBanner.Build(CartridgeKind.N64, label));
        using var f = scene.Render(0, 640, 480);
        int left = f.Width, right = -1, top = f.Height, bottom = -1;
        for (var y = 0; y < f.Height; y++)
            for (var x = 0; x < f.Width; x++)
                if (f.GetPixel(x, y).Alpha > 200) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        double width = right - left + 1, height = bottom - top + 1;
        Assert.InRange(width / height, 1.4, 1.65);

        int FirstOpaque(int x) { for (var y = 0; y < f.Height; y++) if (f.GetPixel(x, y).Alpha > 200) return y; return -1; }
        var centre = FirstOpaque((left + right) / 2);
        var wingEdge = FirstOpaque(left + (int)(width * 0.03));
        Assert.True(wingEdge - centre > height * 0.12, $"the outer corner of a wing is lower than the middle of the top ({wingEdge} vs {centre})");
    }

    [Fact]
    public void Banner_round_trips_and_builds_the_same_bytes_every_time()
    {
        using var label = Colors();
        var a = CartridgeBanner.Build(CartridgeKind.N64, label).Build();
        var b = CartridgeBanner.Build(CartridgeKind.N64, label).Build();
        Assert.Equal(a, b);
        var parsed = Banner.Parse(a);
        Assert.Equal(CartridgeBanner.BuildModel(CartridgeKind.N64, label), parsed.Cgfx);
        Assert.Equal(Jingle(), parsed.Sound);
    }

    [Fact]
    public void A_template_sound_replaces_the_jingle()
    {
        using var label = Colors();
        var banner = CartridgeBanner.Build(CartridgeKind.Gba, label, [1, 2, 3]);
        Assert.Equal(new byte[] { 1, 2, 3 }, banner.Sound);
    }

    [Fact]
    public void An_N64_job_with_the_cartridge_option_writes_a_cartridge_banner()
    {
        using var d = new TempDir();
        using var shot = Colors();
        var r = Injection.RunN64(new N64Request
        {
            RomPath = d.File("G (USA).z64", Fixtures.N64Rom(0x10000)), OutputPath = d.File("n.cia"), Title = "My Game", Picture = Images.Png(shot), Cartridge = true,
        });
        var banner = Banner.Parse(Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content).ExeFs.Get("banner"));
        var model = Assert.Single(new Cgfx(banner.Cgfx).Models());
        Assert.Single(model.Animations);
        Assert.Equal(Jingle(), banner.Sound);
    }

    [Fact]
    public void A_GBA_job_with_a_template_and_the_cartridge_option_keeps_the_templates_sound()
    {
        using var d = new TempDir();
        using var shot = Colors();
        var r = Injection.RunGba(new GbaRequest
        {
            RomPath = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "SRAM_V113")), TemplatePath = d.File("tpl.cia", Fixtures.GbaTemplate()),
            OutputPath = d.File("o.cia"), Title = "My Game", Picture = Images.Png(shot), Cartridge = true,
        });
        var banner = Banner.Parse(Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content).ExeFs.Get("banner"));
        Assert.Equal(Synthetic.VcBanner().Sound, banner.Sound);
        Assert.Single(Assert.Single(new Cgfx(banner.Cgfx).Models()).Animations);
    }

    [Fact]
    public void Cover_crops_a_tall_picture_from_the_chosen_height()
    {
        using var tall = new SKBitmap(100, 300, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(tall))
        {
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            c.DrawRect(new SKRect(0, 0, 100, 100), red);
            c.DrawRect(new SKRect(0, 200, 100, 300), blue);
        }
        using var top = Images.Cover(tall, 60, 40, 0);
        using var bottom = Images.Cover(tall, 60, 40, 1);
        using var middle = Images.Cover(tall, 60, 40);
        Assert.Equal(255, top.GetPixel(30, 20).Red);
        Assert.Equal(255, bottom.GetPixel(30, 20).Blue);
        Assert.Equal(0, middle.GetPixel(30, 20).Red);
    }
}

public class LabelFolderTests
{
    private static string Touch(TempDir d, string relative)
    {
        var path = d.File(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    [Fact]
    public void An_identical_name_wins_over_a_loose_one()
    {
        using var d = new TempDir();
        Touch(d, "Super Mario 64 (Europe).png");
        var exact = Touch(d, "Super Mario 64 (USA).png");
        Assert.Equal(exact, Labels.Find(d.Path, "Super Mario 64 (USA)"));
    }

    [Fact]
    public void Case_tags_and_punctuation_do_not_matter()
    {
        using var d = new TempDir();
        var f = Touch(d, "n64/the legend of zelda - ocarina of time (rev a).jpg");
        Assert.Equal(f, Labels.Find(d.Path, "The Legend of Zelda_ Ocarina of Time (USA)"));
    }

    [Fact]
    public void A_name_that_contains_the_other_is_found_and_unrelated_ones_are_not()
    {
        using var d = new TempDir();
        var f = Touch(d, "Wario Land 4 (USA, Europe).png");
        Touch(d, "Kirby.png");
        Touch(d, "notes.txt");
        Assert.Equal(f, Labels.Find(d.Path, "Wario Land 4"));
        Assert.Null(Labels.Find(d.Path, "Metroid Fusion"));
        Assert.Null(Labels.Find(Path.Combine(d.Path, "missing"), "Wario Land 4"));
    }

    [Fact]
    public void Short_names_are_not_matched_loosely()
    {
        using var d = new TempDir();
        Touch(d, "Super Mario Bros Deluxe.png");
        Assert.Null(Labels.Find(d.Path, "Mario"));
    }

    [Fact]
    public void Cover_art_is_looked_up_first_for_a_cartridge_label()
    {
        var plain = Covers.Urls(GameSystem.Gba, "Game");
        var cover = Covers.Urls(GameSystem.Gba, "Game", cover: true);
        Assert.Contains("Named_Titles", plain[0]);
        Assert.Contains("Named_Boxarts", cover[0]);
        Assert.Equal(plain.Order().ToList(), cover.Order().ToList());
    }
}
