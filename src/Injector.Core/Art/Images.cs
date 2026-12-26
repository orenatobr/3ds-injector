using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>Picture loading and the few drawing operations the art needs.</summary>
public static class Images
{
    private const long MaxPixels = 25_000_000;
    private static readonly SKSamplingOptions Smooth = new(SKCubicResampler.Mitchell);

    /// <summary>Decodes PNG, JPEG, BMP, GIF or WebP data.</summary>
    /// <exception cref="InjectorException">The data is not a picture.</exception>
    public static SKBitmap Decode(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data))
            ?? throw new InjectorException("That file is not a picture the app can read (use PNG or JPEG).");
        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
            throw new InjectorException("That picture is too large (more than 25 million pixels). Use a smaller one.");
        using var src = SKBitmap.Decode(codec) ?? throw new InjectorException("That picture could not be decoded.");
        return src.Copy(SKColorType.Rgba8888);
    }

    /// <summary>Scales <paramref name="src"/> to exactly w x h.</summary>
    public static SKBitmap Resize(SKBitmap src, int w, int h) =>
        src.Resize(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul), Smooth) ?? throw new InjectorException("Could not scale the picture.");

    /// <summary>Scales <paramref name="src"/> to fit inside w x h keeping its proportions, centred on a <paramref name="back"/> colour.</summary>
    public static SKBitmap Fit(SKBitmap src, int w, int h, SKColor back)
    {
        var s = Math.Min((double)w / src.Width, (double)h / src.Height);
        int fw = Math.Max(1, (int)Math.Round(src.Width * s)), fh = Math.Max(1, (int)Math.Round(src.Height * s));
        using var scaled = Resize(src, fw, fh);
        var o = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(back);
        c.DrawBitmap(scaled, (w - fw) / 2f, (h - fh) / 2f);
        return o;
    }

    /// <summary>Crops <paramref name="src"/> to the w:h picture inside it, then scales it to w x h.</summary>
    /// <param name="src">The picture.</param>
    /// <param name="w">Width of the result.</param>
    /// <param name="h">Height of the result.</param>
    /// <param name="focusY">Where a crop of a taller picture sits: 0 at the top, 0.5 centred (the default), 1 at the bottom.</param>
    public static SKBitmap Cover(SKBitmap src, int w, int h, double focusY = 0.5)
    {
        var want = (double)w / h;
        int cw = src.Width, ch = src.Height;
        if ((double)cw / ch > want) cw = (int)Math.Round(ch * want); else ch = (int)Math.Round(cw / want);
        var left = (src.Width - cw) / 2;
        var top = (int)((src.Height - ch) * Math.Clamp(focusY, 0, 1));   // truncates, so the centred crop is the one it always was
        var crop = new SKRectI(left, top, left + cw, top + ch);
        using var part = new SKBitmap(cw, ch, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        src.ExtractSubset(part, crop);
        return Resize(part, w, h);
    }

    /// <summary>Encodes as PNG.</summary>
    public static byte[] Png(SKBitmap bmp)
    {
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
