using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// The app's own Virtual Console look, drawn from plain shapes and colours: an icon with the bevel frame and a banner picture with a
/// framed screen and a name plate. Used when no template is at hand; it resembles the real thing without copying any of its art.
/// </summary>
public static class Styles
{
    private static readonly SKColor Green = new(52, 158, 78), Purple = new(122, 92, 180);

    /// <summary>48x48 icon: a bevel, a black square and the game's 4:3 picture on it.</summary>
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
        Band(0, 0, 2, 48, 180, 174, 180); Band(2, 0, 2, 48, 139, 141, 139);
        Band(44, 0, 2, 48, 139, 141, 139); Band(46, 0, 2, 48, 180, 174, 180);
        Band(0, 0, 48, 2, 255, 250, 255); Band(0, 2, 48, 2, 98, 101, 98);
        Band(0, 44, 48, 2, 190, 187, 197); Band(0, 46, 48, 2, 100, 101, 98);
        Band(4, 4, 40, 40, 0, 0, 0);
        using var pic = Images.Cover(picture, 40, 30);
        c.DrawBitmap(pic, 4, 9);
        return o;
    }

    /// <summary>
    /// 256x128 banner picture: the game's screen in a rounded frame, and under it a plate with the console tag on the left and the
    /// title and release year on the right.
    /// </summary>
    /// <param name="picture">The game's picture.</param>
    /// <param name="title">Name for the plate.</param>
    /// <param name="year">Release year, or <c>null</c>.</param>
    /// <param name="tag">Console tag for the badge, such as "N64".</param>
    /// <param name="green">Green frame (N64) instead of purple (GBA).</param>
    public static SKBitmap Banner(SKBitmap picture, string title, string? year, string tag, bool green)
    {
        var o = new SKBitmap(256, 128, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(new SKColor(225, 228, 233));
        using (var frame = new SKPaint { Color = green ? Green : Purple, IsAntialias = true })
            c.DrawRoundRect(new SKRect(66, 3, 190, 97), 7, 7, frame);
        using (var pic = Images.Cover(picture, 116, 87))
        using (var clip = new SKPath())
        {
            clip.AddRoundRect(new SKRect(70, 7, 186, 94), 3, 3);
            c.Save();
            c.ClipPath(clip, antialias: true);
            c.DrawBitmap(pic, 70, 7);
            c.Restore();
        }

        DrawPlate(c, new SKRect(6, 101, 250, 125), title, year, tag, 6);
        return o;
    }

    /// <summary>
    /// Draws the name plate into <paramref name="area"/>: a white rounded plate with the console tag in a grey badge on the left and
    /// the title and release year on the right. Everything is laid out relative to the height of the area (24 pixels in the banner).
    /// </summary>
    /// <param name="c">Where to draw.</param>
    /// <param name="area">The plate.</param>
    /// <param name="title">Name for the plate.</param>
    /// <param name="year">Release year, or <c>null</c>.</param>
    /// <param name="tag">Console tag for the badge, such as "N64".</param>
    /// <param name="corner">Corner radius of the plate in pixels.</param>
    public static void DrawPlate(SKCanvas c, SKRect area, string title, string? year, string tag, float corner)
    {
        var s = area.Height / 24f;
        using var face = Face();
        using (var plate = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var edge = new SKPaint { Color = new SKColor(170, 174, 182), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f * s })
        {
            c.DrawRoundRect(area, corner, corner, plate);
            c.DrawRoundRect(area, corner, corner, edge);
        }
        var badge = new SKRect(area.Left + 4 * s, area.Top + 4 * s, area.Left + 50 * s, area.Bottom - 4 * s);
        using (var grey = new SKPaint { Color = new SKColor(140, 144, 152), IsAntialias = true })
            c.DrawRoundRect(badge, 4 * s, 4 * s, grey);
        var baseline = area.Top + 16 * s;
        using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var tagFont = new SKFont(face, 12 * s))
            c.DrawText(tag, badge.MidX, baseline, SKTextAlign.Center, tagFont, white);

        using var ink = new SKPaint { Color = new SKColor(32, 32, 32), IsAntialias = true };
        var line = string.IsNullOrWhiteSpace(year) ? title : $"{title}  ({year})";
        var room = area.Right - badge.Right - 14 * s;
        for (var size = 12; size >= 7; size--)
        {
            using var f = new SKFont(face, size * s);
            if (f.MeasureText(line) > room && size > 7) continue;
            c.DrawText(line, (badge.Right + area.Right) / 2, baseline, SKTextAlign.Center, f, ink);
            break;
        }
    }

    /// <summary>A bold sans typeface; falls back to whatever the system has.</summary>
    public static SKTypeface Face() =>
        SKTypeface.FromFamilyName("Arial", new SKFontStyle(SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright))
        ?? SKTypeface.Default;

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
