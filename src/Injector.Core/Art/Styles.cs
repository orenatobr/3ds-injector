using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>Draws the HOME Menu icon and the banner picture in the app's own style (nothing here comes from Nintendo).</summary>
public static class Styles
{
    private static readonly SKColor Ink = new(16, 16, 28);
    private static readonly SKColor[] Stripe = [new(0, 150, 70), new(20, 80, 200), new(220, 40, 40), new(245, 190, 0)];

    /// <summary>A bold sans typeface; falls back to whatever the system has.</summary>
    public static SKTypeface Face(bool condensed = false) =>
        SKTypeface.FromFamilyName("Arial", new SKFontStyle(SKFontStyleWeight.Bold, condensed ? SKFontStyleWidth.Condensed : SKFontStyleWidth.Normal, SKFontStyleSlant.Upright))
        ?? SKTypeface.Default;

    /// <summary>
    /// 48x48 icon in the shape every Virtual Console title has on the HOME Menu (GBA and N64 alike): a two-tone bevel, a black
    /// square and the game's 4:3 picture on it. Drawn here from plain colours; it uses nothing of Nintendo's art.
    /// </summary>
    public static SKBitmap Icon(SKBitmap picture)
    {
        var o = new SKBitmap(48, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(SKColors.Black);
        void Band(int x, int y, int w, int h, byte r, byte g, byte b)
        {
            using var p = new SKPaint { Color = new SKColor(r, g, b) };
            c.DrawRect(x, y, w, h, p);
        }
        // left and right sides, then the top and bottom bands over the full width
        Band(0, 0, 2, 48, 180, 174, 180); Band(2, 0, 2, 48, 139, 141, 139);
        Band(44, 0, 2, 48, 139, 141, 139); Band(46, 0, 2, 48, 180, 174, 180);
        Band(0, 0, 48, 2, 255, 250, 255); Band(0, 2, 48, 2, 98, 101, 98);
        Band(0, 44, 48, 2, 190, 187, 197); Band(0, 46, 48, 2, 100, 101, 98);
        Band(4, 4, 40, 40, 0, 0, 0);
        using var pic = Images.Cover(picture, 40, 30);
        c.DrawBitmap(pic, 4, 9);
        return o;
    }

    /// <summary>256x128 banner picture: the game's picture between two halves of the system tag, a stripe and the title.</summary>
    public static SKBitmap BannerPicture(SKBitmap picture, string title, string tag)
    {
        var o = new SKBitmap(256, 128, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(Ink);
        using var fitted = Images.Fit(picture, 170, 80, Ink);
        c.DrawBitmap(fitted, (256 - fitted.Width) / 2f, 3 + (80 - fitted.Height) / 2f);
        using var face = Face();
        using (var tagFont = new SKFont(face, 22))
        {
            for (var i = 0; i < tag.Length; i++)
            {
                using var p = new SKPaint { Color = Stripe[(i + 1) % 4], IsAntialias = true };
                var y = 17 + 26 * i + 8;
                c.DrawText(tag[i].ToString(), 34, y, SKTextAlign.Center, tagFont, p);
                c.DrawText(tag[i].ToString(), 222, y, SKTextAlign.Center, tagFont, p);
            }
        }
        DrawStripe(c, 86, 256, 4);
        var text = title.Replace(" - ", ": ");
        for (var size = 19f; size >= 9; size--)
        {
            using var f = new SKFont(face, size);
            var lines = Wrap(text, f, 240);
            if (lines.Count > 2 && size > 9) continue;
            using var p = new SKPaint { Color = SKColors.White, IsAntialias = true };
            var top = 94 + (lines.Count == 1 ? 12 : 0);
            for (var i = 0; i < lines.Count && i < 2; i++)
                c.DrawText(lines[i], 128, top + 14 + i * (size + 3), SKTextAlign.Center, f, p);
            break;
        }
        return o;
    }

    private static void DrawStripe(SKCanvas c, int y, int width, int height)
    {
        for (var i = 0; i < Stripe.Length; i++)
        {
            using var p = new SKPaint { Color = Stripe[i] };
            c.DrawRect(i * width / 4f, y, (i + 1) * width / 4f - i * width / 4f, height, p);
        }
    }

    /// <summary>Greedy word wrap by measured width.</summary>
    public static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string> { "" };
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = (lines[^1] + " " + word).Trim();
            if (lines[^1].Length > 0 && font.MeasureText(candidate) > width) lines.Add(word); else lines[^1] = candidate;
        }
        return lines;
    }
}
