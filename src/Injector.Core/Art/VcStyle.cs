using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// The look of a Virtual Console title: the 3D banner and icon frame of the user's own GBA Virtual Console template, with the
/// pictures swapped for the game's. Needs that template, because the model belongs to Nintendo and is not shipped with the app.
/// </summary>
public static class VcStyle
{
    private static readonly SKColor Green = new(52, 158, 78);

    /// <summary>True when the template's banner model has the textures this style replaces.</summary>
    public static bool Supports(Banner template)
    {
        try
        {
            var t = new Cgfx(template.Cgfx).Textures();
            return t.TryGetValue("COMMON1", out var a) && a is { Width: 128, Height: 128, Format: PicaFormat.Rgba8, Mips: > 0 }
                && t.TryGetValue("COMMON2", out var b) && b is { Width: 256, Height: 64, Format: PicaFormat.La8 };
        }
        catch (InjectorException) { return false; }
    }

    /// <summary>The banner: the template's model with the game's framed picture and name plate.</summary>
    /// <param name="template">The template's banner.</param>
    /// <param name="shot">The 4:3 picture (title screen or box art).</param>
    /// <param name="title">Name for the plate.</param>
    /// <param name="year">Release year for the plate, or <c>null</c> to omit it.</param>
    /// <param name="greenFrame">Recolour the model's frame from purple to green.</param>
    public static Banner Build(Banner template, SKBitmap shot, string title, string? year, bool greenFrame)
    {
        var model = new Cgfx((byte[])template.Cgfx.Clone());
        var tex = model.Textures();
        if (greenFrame && tex.TryGetValue("COMMON3", out var frame) && frame.Format == PicaFormat.Etc1)
            model.Replace(frame, Greened(model.Data.AsSpan(frame.Offset, frame.Size).ToArray()));

        var c1 = tex["COMMON1"];
        using var framed = Framed(shot);
        var levels = new List<byte[]>();
        for (var level = 0; level < c1.Mips; level++)
        {
            using var scaled = level == 0 ? framed.Copy() : Images.Resize(framed, c1.Width >> level, c1.Height >> level);
            levels.Add(Pica.Encode(scaled, c1.Format));
        }
        model.Replace(c1, Bin.Concat(levels.ToArray()));

        var c2 = tex["COMMON2"];
        using var plate = Plate(model.Data, c2, title, year);
        model.Replace(c2, Pica.Encode(plate, c2.Format));
        return new Banner(model.Data, template.Sound);
    }

    /// <summary>The banner's two pictures stacked (framed picture over the name plate), for the app's preview.</summary>
    public static SKBitmap Preview(Banner banner)
    {
        var model = new Cgfx(banner.Cgfx);
        var t = model.Textures();
        var o = new SKBitmap(256, 192, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(new SKColor(40, 44, 58));
        using var pic = Pica.Decode(model.Data, t["COMMON1"].Offset, 128, 128, t["COMMON1"].Format);
        using var plate = Pica.Decode(model.Data, t["COMMON2"].Offset, 256, 64, t["COMMON2"].Format);
        c.DrawBitmap(pic, 64, 0);
        c.DrawBitmap(plate, 0, 128);
        return o;
    }

    /// <summary>The 48x48 icon: the template's frame with the picture on its black square.</summary>
    public static SKBitmap Icon(byte[] templateSmdh, SKBitmap shot)
    {
        var frame = Smdh.ReadIcon(templateSmdh);
        using var c = new SKCanvas(frame);
        using var black = new SKPaint { Color = SKColors.Black };
        c.DrawRect(4, 4, 40, 40, black);
        using var pic = Images.Cover(shot, 40, 30);
        c.DrawBitmap(pic, 4, 9);
        return frame;
    }

    /// <summary>Moves the colour channels of ETC1 blocks (R, G, B become G, B, R): the model's purple frame turns green exactly, with no re-encoding.</summary>
    public static byte[] Greened(byte[] etc1)
    {
        var o = (byte[])etc1.Clone();
        for (var i = 0; i + 7 < o.Length; i += 8) { o[i + 7] = etc1[i + 6]; o[i + 6] = etc1[i + 5]; o[i + 5] = etc1[i + 7]; }
        return o;
    }

    private static SKBitmap Framed(SKBitmap shot)
    {
        const int k = 4;
        using var big = new SKBitmap(128 * k, 128 * k, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var c = new SKCanvas(big))
        {
            c.Clear(SKColors.Transparent);
            using var fill = new SKPaint { Color = Green, IsAntialias = true };
            c.DrawRoundRect(new SKRect(2 * k, 16 * k, 126 * k, 111 * k), 6 * k, 6 * k, fill);
            using var inner = Images.Resize(shot, 116 * k, 87 * k);
            using var clip = new SKPath();
            clip.AddRoundRect(new SKRect(6 * k, 20 * k, 122 * k, 107 * k), 2 * k, 2 * k);
            c.ClipPath(clip, antialias: true);
            c.DrawBitmap(inner, 6 * k, 20 * k);
        }
        return Images.Resize(big, 128, 128);
    }

    private static SKBitmap Plate(byte[] cgfx, CgfxTexture t, string title, string? year)
    {
        var img = Pica.Decode(cgfx, t.Offset, t.Width, t.Height, t.Format);
        const int x0 = 96, x1 = 251;
        var gradient = Enumerable.Range(0, 64).Select(y => img.GetPixel(250, y)).ToArray();
        using var c = new SKCanvas(img);
        for (var y = 5; y < 59; y++)
        {
            using var p = new SKPaint { Color = gradient[y] };
            c.DrawRect(x0 - 2, y, x1 - (x0 - 2) + 1, 1, p);
        }
        using var face = Styles.Face();
        var ink = new SKColor(32, 32, 32);
        List<string> lines = [title];
        float size = 16;
        for (; size >= 10; size--)
        {
            using var f = new SKFont(face, size);
            lines = Styles.Wrap(title, f, x1 - x0);
            if (lines.Count <= 2 && lines.All(l => f.MeasureText(l) <= x1 - x0)) break;
        }
        const float cx = (x0 + x1) / 2f;
        var top = lines.Count == 2 ? 13 : 21;
        using var paint = new SKPaint { Color = ink, IsAntialias = true };
        using var font = new SKFont(face, size);
        for (var i = 0; i < lines.Count && i < 2; i++) DrawMiddle(c, lines[i], cx, top + i * 17, font, paint);
        if (!string.IsNullOrWhiteSpace(year))
        {
            using var small = new SKFont(face, 14);
            DrawMiddle(c, $"Released: {year}", cx, 51, small, paint);
        }
        return img;
    }

    private static void DrawMiddle(SKCanvas c, string text, float x, float yCenter, SKFont font, SKPaint paint)
    {
        font.GetFontMetrics(out var m);
        c.DrawText(text, x, yCenter - (m.Ascent + m.Descent) / 2f, SKTextAlign.Center, font, paint);
    }
}
