using System.Text;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>The SMDH of a 3DS title: its names in 16 languages, settings and the 24x24 and 48x48 icons.</summary>
public static class Smdh
{
    /// <summary>Total size.</summary>
    public const int Size = Cia.SmdhSize;

    private const int Titles = 0x08, TitleSize = 0x200, SmallIcon = 0x2040, LargeIcon = 0x24C0;

    /// <summary>Returns a copy of <paramref name="template"/> with new names (in every language) and, optionally, a new icon.</summary>
    /// <param name="template">An SMDH to start from: it keeps its ratings, region lock and flags.</param>
    /// <param name="shortName">Name under the icon in the HOME Menu (up to 64 characters).</param>
    /// <param name="longName">Name shown on the title's banner screen (up to 128 characters).</param>
    /// <param name="publisher">Publisher line (up to 64 characters).</param>
    /// <param name="icon">A 48x48 picture, or <c>null</c> to keep the template's icon.</param>
    public static byte[] Build(byte[] template, string shortName, string longName, string publisher, SKBitmap? icon)
    {
        if (template.Length != Size || !template.AsSpan(0, 4).SequenceEqual("SMDH"u8))
            throw new InjectorException("The template's icon is not an SMDH.");
        var o = (byte[])template.Clone();
        for (var lang = 0; lang < 16; lang++)
        {
            var at = Titles + lang * TitleSize;
            Array.Clear(o, at, TitleSize);
            Utf16(shortName, 0x40).CopyTo(o, at);
            Utf16(longName, 0x80).CopyTo(o, at + 0x80);
            Utf16(publisher, 0x40).CopyTo(o, at + 0x180);
        }
        if (icon is not null)
        {
            if (icon.Width != 48 || icon.Height != 48) throw new InjectorException("The icon must be 48x48.");
            using var small = icon.Resize(new SKImageInfo(24, 24, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKCubicResampler.Mitchell));
            Rgb565(small).CopyTo(o, SmallIcon);
            Rgb565(icon).CopyTo(o, LargeIcon);
        }
        return o;
    }

    /// <summary>Decodes the 48x48 icon of an SMDH.</summary>
    public static SKBitmap ReadIcon(byte[] smdh)
    {
        var bmp = new SKBitmap(48, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var px = new SKColor[48 * 48];
        var i = LargeIcon;
        foreach (var (x, y) in Pica.Order(48, 48))
        {
            var v = smdh[i] | smdh[i + 1] << 8;
            i += 2;
            px[y * 48 + x] = new SKColor((byte)((v >> 11) * 255 / 31), (byte)((v >> 5 & 63) * 255 / 63), (byte)((v & 31) * 255 / 31));
        }
        bmp.Pixels = px;
        return bmp;
    }

    /// <summary>The short name of the first language, for display.</summary>
    public static string ShortName(byte[] smdh) => Encoding.Unicode.GetString(smdh, Titles + TitleSize + 0, 0x80).TrimEnd('\0');

    private static byte[] Utf16(string s, int maxChars)
    {
        var t = s.Length > maxChars - 1 ? s[..(maxChars - 1)] : s;
        return Encoding.Unicode.GetBytes(t);
    }

    private static byte[] Rgb565(SKBitmap bmp)
    {
        var (w, h) = (bmp.Width, bmp.Height);
        var px = bmp.Pixels;
        var o = new byte[w * h * 2];
        var i = 0;
        foreach (var (x, y) in Pica.Order(w, h))
        {
            var c = px[y * w + x];
            var v = (c.Red >> 3) << 11 | (c.Green >> 2) << 5 | c.Blue >> 3;
            o[i++] = (byte)v;
            o[i++] = (byte)(v >> 8);
        }
        return o;
    }
}
