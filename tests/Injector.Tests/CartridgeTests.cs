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
        var model = Assert.Single(new Cgfx(CartridgeBanner.BuildModel(kind, label, "My Game", "1999")).Models());

        Assert.All(model.Bones, bone => Assert.Equal(0, bone.Billboard)); // the plain model's bone turns to face the camera, a cartridge must not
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
        var d = CartridgeBanner.BuildModel(kind, label, "My Game", "1999");
        Assert.Equal((uint)d.Length, Bin.U32(d, 0xC));
        var imag = 0x14 + (int)Bin.U32(d, 0x18);
        Assert.Equal("IMAG", System.Text.Encoding.ASCII.GetString(d, imag, 4));
        Assert.Equal((uint)(d.Length - imag), Bin.U32(d, imag + 4));
        var tex = Assert.Single(new Cgfx(d).Textures());
        Assert.Equal("COMMON1", tex.Key);
        Assert.Equal((256, 256, PicaFormat.Rgba4), (tex.Value.Width, tex.Value.Height, tex.Value.Format));
        Assert.Equal(0, tex.Value.Offset % 0x80); // the texels keep the alignment of the original
        Assert.Equal(d.Length, tex.Value.Offset + tex.Value.Size);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_label_is_upright_and_the_cartridge_rests_then_turns_around_and_back(CartridgeKind kind)
    {
        using var label = Colors();
        var banner = CartridgeBanner.Build(kind, label, "My Game", "1999");
        using var scene = BannerScene.Load(banner);
        Assert.Equal(10, scene.Duration, 1);

        static bool Near(SKColor c, SKColor want) => Math.Abs(c.Red - want.Red) + Math.Abs(c.Green - want.Green) + Math.Abs(c.Blue - want.Blue) < 150;
        // The label is the only saturated part of the picture: its box gives the centre and the size to sample the four colours from.
        static (int X, int Y, int W, int H) LabelBox(SKBitmap f)
        {
            int l = f.Width, r = -1, t = f.Height, b = -1;
            for (var y = 0; y < f.Height; y++)
                for (var x = 0; x < f.Width; x++)
                {
                    var c = f.GetPixel(x, y);
                    if (c.Alpha > 200 && Math.Max(c.Red, Math.Max(c.Green, c.Blue)) - Math.Min(c.Red, Math.Min(c.Green, c.Blue)) > 90)
                    { l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y); }
                }
            return ((l + r) / 2, (t + b) / 2, r - l, b - t);
        }

        var (cx, cy, qw, qh) = (0, 0, 0, 0);
        foreach (var t in new[] { 0.0, 3.0, 9.99 })
        {
            using var f = scene.Render(t, 640, 360);
            var box = LabelBox(f);
            (cx, cy, qw, qh) = (box.X, box.Y, box.W / 4, box.H / 4);
            Assert.True(qw > 20 && qh > 20, $"the label is found at {t}s");
            Assert.True(Near(f.GetPixel(cx - qw, cy - qh), new SKColor(230, 30, 30)), $"top left red at {t}s, was {f.GetPixel(cx - qw, cy - qh)}");
            Assert.True(Near(f.GetPixel(cx + qw, cy - qh), new SKColor(30, 200, 30)), $"top right green at {t}s, was {f.GetPixel(cx + qw, cy - qh)}");
            Assert.True(Near(f.GetPixel(cx - qw, cy + qh), new SKColor(30, 60, 230)), $"bottom left blue at {t}s, was {f.GetPixel(cx - qw, cy + qh)}");
            Assert.True(Near(f.GetPixel(cx + qw, cy + qh), new SKColor(240, 220, 20)), $"bottom right yellow at {t}s, was {f.GetPixel(cx + qw, cy + qh)}");
        }

        using var back = scene.Render(6.0, 640, 360); // half way through the turn: the plain back is facing the camera
        var c = back.GetPixel(cx, cy);
        Assert.True(Math.Abs(c.Red - c.Green) < 12 && Math.Abs(c.Green - c.Blue) < 12, $"the back is grey, was {c}");
    }

    [Theory]
    [InlineData(CartridgeKind.Gba)]
    [InlineData(CartridgeKind.N64)]
    public void The_back_of_the_cartridge_shows_its_label_and_screws_when_it_turns(CartridgeKind kind)
    {
        using var label = Colors();
        using var scene = BannerScene.Load(CartridgeBanner.Build(kind, label, "My Game", "1999"));
        static int Dark(SKBitmap f)
        {
            // the cartridge is the upper part of the picture (the name plate is under it): count its very dark pixels
            var n = 0;
            for (var y = 0; y < f.Height * 3 / 4; y++)
                for (var x = 0; x < f.Width; x++)
                {
                    var p = f.GetPixel(x, y);
                    if (p.Alpha > 200 && p.Red < 60 && p.Green < 60 && p.Blue < 60) n++;
                }
            return n;
        }
        using var front = scene.Render(0, 640, 480);
        using var turned = scene.Render(6, 640, 480); // half way through the turn: the back is facing the camera
        var (dFront, dBack) = (Dark(front), Dark(turned));
        if (kind == CartridgeKind.N64)
        {
            // the N64 back is a big dark sticker
            Assert.True(dBack > 8000, $"the back label is dark and big, found {dBack} dark pixels");
            Assert.True(dBack > dFront * 3, $"more dark on the back ({dBack}) than on the front ({dFront})");
        }
        else Assert.True(dBack > 300, $"the GBA back shows its recess and its two screw holes, found {dBack} dark pixels"); // plastic-coloured label
    }

    [Fact]
    public void The_N64_cartridge_has_the_shape_of_a_game_pak()
    {
        // Measured on a photo of a real cartridge: 1.5 times as wide as tall, a domed centre column higher than the wings,
        // and a label that is taller than it is wide.
        Assert.True(CartridgeBanner.LabelWidthOf(CartridgeKind.N64) < CartridgeBanner.LabelHeightOf(CartridgeKind.N64));
        Assert.True(CartridgeBanner.LabelWidthOf(CartridgeKind.Gba) > CartridgeBanner.LabelHeightOf(CartridgeKind.Gba));

        using var label = Colors();
        using var scene = BannerScene.Load(CartridgeBanner.Build(CartridgeKind.N64, label, "My Game", "1999"));
        using var f = scene.Render(0, 640, 480);
        bool Row(int y) { for (var x = 0; x < f.Width; x++) if (f.GetPixel(x, y).Alpha > 200) return true; return false; }
        int left = f.Width, right = -1, top = -1, bottom = -1;
        for (var y = 0; y < f.Height; y++)
        {
            // the cartridge is the first block of rows; the plate under it is a second block after a gap
            if (!Row(y)) { if (top >= 0) break; continue; }
            if (top < 0) top = y;
            bottom = y;
            for (var x = 0; x < f.Width; x++)
                if (f.GetPixel(x, y).Alpha > 200) { left = Math.Min(left, x); right = Math.Max(right, x); }
        }
        double width = right - left + 1, height = bottom - top + 1;
        Assert.InRange(width / height, 1.4, 1.65);

        int FirstOpaque(int x) { for (var y = 0; y < f.Height; y++) if (f.GetPixel(x, y).Alpha > 200) return y; return -1; }
        var centre = FirstOpaque((left + right) / 2);
        var wingEdge = FirstOpaque(left + (int)(width * 0.03));
        Assert.True(wingEdge - centre > height * 0.12, $"the outer corner of a wing is lower than the middle of the top ({wingEdge} vs {centre})");
    }

    [Fact]
    public void The_GBA_cartridge_is_dark_grey_with_a_flange_across_the_top_and_a_two_to_one_label()
    {
        // Measured on photos of a real one: charcoal plastic, a flange wider than the body under it, a label twice as wide as tall.
        using var label = Colors();
        using var scene = BannerScene.Load(CartridgeBanner.Build(CartridgeKind.Gba, label, "My Game", "1999"));
        using var f = scene.Render(0, 640, 480);
        int top = -1, bottom = -1;
        for (var y = 0; y < f.Height; y++)
        {
            var any = Enumerable.Range(0, f.Width).Any(x => f.GetPixel(x, y).Alpha > 200);
            if (!any) { if (top >= 0) break; continue; }
            if (top < 0) top = y;
            bottom = y;
        }
        int Width(double at)
        {
            var y = top + (int)((bottom - top) * at);
            var xs = Enumerable.Range(0, f.Width).Where(x => f.GetPixel(x, y).Alpha > 200).ToList();
            return xs.Max() - xs.Min() + 1;
        }
        Assert.True(Width(0.12) > Width(0.5) * 1.02, $"the flange ({Width(0.12)}) is wider than the body ({Width(0.5)})");
        Assert.True(Width(0.5) > Width(0.9) * 1.005, $"the body ({Width(0.5)}) is wider than the foot ({Width(0.9)})");

        var plastic = f.GetPixel(f.Width / 2, top + (int)((bottom - top) * 0.1));
        Assert.True(plastic.Red < 135 && plastic.Red > 60, $"the plastic is dark grey, was {plastic}");
        Assert.Equal(2, CartridgeBanner.LabelWidthOf(CartridgeKind.Gba) / CartridgeBanner.LabelHeightOf(CartridgeKind.Gba));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_name_plate_is_its_own_sub_mesh_on_a_bone_that_is_never_animated(CartridgeKind kind)
    {
        using var label = Colors();
        var model = Assert.Single(new Cgfx(CartridgeBanner.BuildModel(kind, label, "My Game", "1999")).Models());
        Assert.Equal(["banner", "plate"], model.Bones.Select(b => b.Name).ToArray());
        var subMeshes = Assert.Single(model.Meshes).Shape.SubMeshes;
        Assert.Equal(2, subMeshes.Length);
        Assert.Equal([0], subMeshes[0].BoneIndices);                // the cartridge turns with the first bone
        Assert.Equal([1], subMeshes[1].BoneIndices);                // the plate sits on the second one
        Assert.Equal(2, subMeshes[1].Triangles.Length / 3);         // one quad
        var animation = Assert.Single(model.Animations);
        Assert.Equal(["banner"], animation.Tracks.Select(t => t.Target).Distinct().ToArray()); // nothing animates the plate's bone
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_name_plate_sits_under_the_cartridge_stays_still_and_stays_readable(CartridgeKind kind)
    {
        using var label = Colors();
        using var scene = BannerScene.Load(CartridgeBanner.Build(kind, label, "My Game", "1999"));
        using var rest = scene.Render(0, 640, 480);
        using var turned = scene.Render(6, 640, 480);   // half way through the turn

        static List<int> PlateRows(SKBitmap f)
        {
            // rows of the lowest block of opaque pixels: the plate, under the cartridge and a gap
            var rows = Enumerable.Range(0, f.Height).Where(y => Enumerable.Range(0, f.Width).Any(x => f.GetPixel(x, y).Alpha > 200)).ToList();
            var blocks = rows.Select((y, i) => (y, i)).Where(p => p.i == 0 || p.y != rows[p.i - 1] + 1).Select(p => p.y).ToList();
            Assert.Equal(2, blocks.Count);                                  // the cartridge, then the plate
            return rows.Where(y => y >= blocks[1]).ToList();
        }

        var restRows = PlateRows(rest);
        var turnedRows = PlateRows(turned);
        Assert.Equal(restRows, turnedRows);                                 // the plate does not move
        var same = 0;
        var total = 0;
        foreach (var y in restRows)
            for (var x = 0; x < rest.Width; x++)
            {
                total++;
                var (a, b) = (rest.GetPixel(x, y), turned.GetPixel(x, y));
                if (Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue) + Math.Abs(a.Alpha - b.Alpha) < 30) same++;
            }
        Assert.True(same > total * 0.99, $"the plate looks the same at rest and half way through the turn ({same} of {total} pixels)");

        var pixels = restRows.SelectMany(y => Enumerable.Range(0, rest.Width).Select(x => rest.GetPixel(x, y))).Where(c => c.Alpha > 200).ToList();
        Assert.Contains(pixels, c => c.Red > 235 && c.Green > 235 && c.Blue > 235);   // the white of the plate
        Assert.Contains(pixels, c => c.Red < 90 && c.Green < 90 && c.Blue < 90);      // the dark letters of the name
    }

    [Theory]
    // The trees of dictionaries of real banner models (reference bit, left, right of every node, the root first): the textures, the
    // materials, the animation groups and the visibility animation.
    [InlineData("COMMON1,COMMON2,COMMON3,COMMON_Env", "-1,53,49,48,78", "4,0,1,2,1", "0,2,3,3,4")]
    [InlineData("RootM,BodyM,title", "-1,38,27,37", "1,0,1,2", "0,3,2,3")]
    [InlineData("SkeletalAnimation,VisibilityAnimation,MaterialAnimation", "-1,134,150,44", "2,0,1,3", "0,3,2,1")]
    [InlineData("IsVisible,Meshes[0].IsVisible,Meshes[1].IsVisible,Meshes[2].IsVisible,IsBranchVisible", "-1,70,150,56,57,118", "2,0,5,2,3,1", "0,1,4,3,4,5")]
    [InlineData("banner", "-1,46", "1,0", "0,1")]
    public void Dictionaries_are_built_like_those_of_real_models(string names, string references, string lefts, string rights)
    {
        var entries = names.Split(',').Select(n => (n, 0, 0)).ToArray();
        var b = new byte[0xC + 16 * (entries.Length + 1)];
        CartridgeBanner.Dictionary(b, 0, entries);
        Assert.Equal("DICT", System.Text.Encoding.ASCII.GetString(b, 0, 4));
        Assert.Equal((uint)b.Length, Bin.U32(b, 4));
        Assert.Equal((uint)entries.Length, Bin.U32(b, 8));
        var nodes = Enumerable.Range(0, entries.Length + 1).Select(i => 0xC + 16 * i).ToList();
        Assert.Equal(references, string.Join(",", nodes.Select(n => (int)Bin.U32(b, n))));
        Assert.Equal(lefts, string.Join(",", nodes.Select(n => Bin.U32(b, n + 4) & 0xFFFF)));
        Assert.Equal(rights, string.Join(",", nodes.Select(n => Bin.U32(b, n + 4) >> 16)));
    }

    [Fact]
    public void A_dictionary_refuses_the_same_name_twice()
    {
        var b = new byte[0xC + 16 * 3];
        Assert.Throws<InjectorException>(() => CartridgeBanner.Dictionary(b, 0, ("a", 0, 0), ("a", 0, 0)));
    }

    [Fact]
    public void Banner_round_trips_and_builds_the_same_bytes_every_time()
    {
        using var label = Colors();
        var a = CartridgeBanner.Build(CartridgeKind.N64, label, "My Game", "1999").Build();
        var b = CartridgeBanner.Build(CartridgeKind.N64, label, "My Game", "1999").Build();
        Assert.Equal(a, b);
        var parsed = Banner.Parse(a);
        Assert.Equal(CartridgeBanner.BuildModel(CartridgeKind.N64, label, "My Game", "1999"), parsed.Cgfx);
        Assert.Equal(Jingle(), parsed.Sound);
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
    public void A_GBA_job_with_the_cartridge_option_writes_a_cartridge_banner()
    {
        using var d = new TempDir();
        using var shot = Colors();
        var r = Injection.RunGba(new GbaRequest
        {
            RomPath = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "SRAM_V113")),
            OutputPath = d.File("o.cia"), Title = "My Game", Picture = Images.Png(shot), Cartridge = true,
        });
        var banner = Banner.Parse(Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content).ExeFs.Get("banner"));
        Assert.Equal(Jingle(), banner.Sound);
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
