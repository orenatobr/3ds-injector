using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>PICA200 texture formats a banner model uses, and their tiled layout.</summary>
public enum PicaFormat
{
    /// <summary>32 bit, stored as A, B, G, R.</summary>
    Rgba8 = 0,
    /// <summary>16 bit, 4 bits per channel.</summary>
    Rgba4 = 4,
    /// <summary>16 bit, 5 bits red, 6 green, 5 blue.</summary>
    Rgb565 = 3,
    /// <summary>Luminance and alpha, 8 bits each, stored as A, L.</summary>
    La8 = 5,
    /// <summary>Luminance, 8 bits.</summary>
    L8 = 7,
    /// <summary>4x4 ETC1 blocks.</summary>
    Etc1 = 12,
}

/// <summary>Where a texture lives inside a CGFX file.</summary>
/// <param name="Width">Width in texels.</param>
/// <param name="Height">Height in texels.</param>
/// <param name="Format">Texel format.</param>
/// <param name="Offset">Offset of the texel data in the CGFX.</param>
/// <param name="Size">Bytes of texel data, all mip levels.</param>
/// <param name="Mips">Number of mip levels.</param>
public sealed record CgfxTexture(int Width, int Height, PicaFormat Format, int Offset, int Size, int Mips);

/// <summary>Reads and patches the textures of a CGFX model (the 3D banner of a 3DS title).</summary>
public sealed class Cgfx(byte[] data)
{
    /// <summary>The file, modified in place by <see cref="Replace"/>.</summary>
    public byte[] Data { get; } = data;

    /// <summary>The models of the file with their skeleton, meshes, materials and skeletal animations.</summary>
    /// <exception cref="InjectorException">The data is not a CGFX this reader understands.</exception>
    public IReadOnlyList<CgfxModel> Models() => new CgfxReader(Data).ReadModels();

    /// <summary>Texture table by name.</summary>
    /// <exception cref="InjectorException">The data is not a CGFX this reader understands.</exception>
    /// <summary>Most textures a banner model may list (real ones have four).</summary>
    public const int MaxTextures = 64;

    public Dictionary<string, CgfxTexture> Textures() => Bin.Guard(TexturesCore, "The banner model");

    private Dictionary<string, CgfxTexture> TexturesCore()
    {
        var d = Data;
        if (d.Length < 0x30 || !d.AsSpan(0, 4).SequenceEqual("CGFX"u8) || !d.AsSpan(0x14, 4).SequenceEqual("DATA"u8))
            throw new InjectorException("The banner model is not a CGFX file.");
        var count = (int)Bin.U32(d, 0x1C + 8);
        if (count < 0 || count > MaxTextures) throw new InjectorException("The banner has too many textures.");
        var dict = 0x1C + 12 + (int)Bin.U32(d, 0x1C + 12);
        if (!d.AsSpan(dict, 4).SequenceEqual("DICT"u8)) throw new InjectorException("The CGFX has no texture dictionary.");
        var o = new Dictionary<string, CgfxTexture>();
        for (var i = 0; i < count; i++)
        {
            var e = dict + 0x1C + i * 16;
            var nameAt = e + 8 + (int)Bin.U32(d, e + 8);
            var name = System.Text.Encoding.ASCII.GetString(d, nameAt, Array.IndexOf(d, (byte)0, nameAt) - nameAt);
            var obj = e + 12 + (int)Bin.U32(d, e + 12);
            if (!d.AsSpan(obj + 4, 4).SequenceEqual("TXOB"u8)) throw new InjectorException("A CGFX texture has an unknown layout.");
            int h = (int)Bin.U32(d, obj + 0x18), w = (int)Bin.U32(d, obj + 0x1C);
            var mips = (int)Bin.U32(d, obj + 0x28);
            var fmt = (PicaFormat)Bin.U32(d, obj + 0x34);
            var img = obj + 0x38 + (int)Bin.U32(d, obj + 0x38);
            var size = (int)Bin.U32(d, img + 8);
            var at = img + 12 + (int)Bin.U32(d, img + 12);
            o[name] = new CgfxTexture(w, h, fmt, at, size, mips);
        }
        return o;
    }

    /// <summary>Overwrites the texel data of <paramref name="t"/>; the length must match.</summary>
    public void Replace(CgfxTexture t, byte[] texels)
    {
        if (texels.Length != t.Size) throw new InjectorException("The new texture does not have the size of the one it replaces.");
        texels.CopyTo(Data, t.Offset);
    }
}

/// <summary>Tiling and texel encoding for PICA200 textures.</summary>
public static class Pica
{
    private static readonly int[] ZOrder = Enumerable.Range(0, 64)
        .OrderBy(p => Enumerable.Range(0, 3).Sum(b => (((p % 8) >> b) & 1) << (2 * b) | (((p / 8) >> b) & 1) << (2 * b + 1))).ToArray();

    /// <summary>Pixel position of each texel in storage order: 8x8 tiles left to right, top to bottom, Z order inside.</summary>
    public static IEnumerable<(int X, int Y)> Order(int w, int h)
    {
        for (var ty = 0; ty < h; ty += 8)
            for (var tx = 0; tx < w; tx += 8)
                foreach (var p in ZOrder) yield return (tx + p % 8, ty + p / 8);
    }

    /// <summary>Encodes a bitmap of exactly w x h as tiled texels.</summary>
    public static byte[] Encode(SKBitmap bmp, PicaFormat fmt)
    {
        var (w, h) = (bmp.Width, bmp.Height);
        var px = bmp.Pixels;
        var bpp = fmt switch { PicaFormat.Rgba8 => 4, PicaFormat.Rgba4 or PicaFormat.La8 => 2, _ => throw new InjectorException("Unsupported texture format.") };
        var o = new byte[w * h * bpp];
        var i = 0;
        foreach (var (x, y) in Order(w, h))
        {
            var c = px[y * w + x];
            switch (fmt)
            {
                case PicaFormat.Rgba8: o[i++] = c.Alpha; o[i++] = c.Blue; o[i++] = c.Green; o[i++] = c.Red; break;
                case PicaFormat.La8:
                    o[i++] = c.Alpha; o[i++] = (byte)((c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000); break;
                default:
                    var v = (Q4(c.Red) << 12) | (Q4(c.Green) << 8) | (Q4(c.Blue) << 4) | Q4(c.Alpha);
                    o[i++] = (byte)v; o[i++] = (byte)(v >> 8); break;
            }
        }
        return o;

        static int Q4(byte v) => (v * 15 + 127) / 255;
    }

    /// <summary>The PICA200 limit for a texture side.</summary>
    public const int MaxSide = 1024;

    /// <summary>Refuses a texture whose size is impossible or whose texels would run past the data, before any memory is allocated for it.</summary>
    /// <exception cref="InjectorException">The size or the place of the texture is wrong.</exception>
    public static void CheckTexture(byte[] d, int offset, int w, int h, PicaFormat fmt)
    {
        if (w < 8 || h < 8 || w > MaxSide || h > MaxSide || w % 8 != 0 || h % 8 != 0)
            throw new InjectorException("The banner has a texture of an impossible size.");
        var bytes = fmt switch { PicaFormat.Etc1 => w * h / 2, PicaFormat.Rgba8 => w * h * 4, PicaFormat.L8 => w * h, _ => w * h * 2 };
        if (offset < 0 || (long)offset + bytes > d.Length) throw new InjectorException("A texture of the banner runs past its data.");
    }

    /// <summary>Decodes tiled texels (the first mip level) to a bitmap.</summary>
    public static SKBitmap Decode(byte[] d, int offset, int w, int h, PicaFormat fmt)
    {
        CheckTexture(d, offset, w, h, fmt);
        if (fmt == PicaFormat.Etc1) return Etc1.Decode(d, offset, w, h);
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var px = new SKColor[w * h];
        var i = offset;
        foreach (var (x, y) in Order(w, h))
        {
            switch (fmt)
            {
                case PicaFormat.Rgba8: px[y * w + x] = new SKColor(d[i + 3], d[i + 2], d[i + 1], d[i]); i += 4; break;
                case PicaFormat.La8: px[y * w + x] = new SKColor(d[i + 1], d[i + 1], d[i + 1], d[i]); i += 2; break;
                case PicaFormat.L8: px[y * w + x] = new SKColor(d[i], d[i], d[i]); i += 1; break;
                case PicaFormat.Rgb565:
                    int c = d[i] | d[i + 1] << 8;
                    px[y * w + x] = new SKColor((byte)((c >> 11 & 31) * 255 / 31), (byte)((c >> 5 & 63) * 255 / 63), (byte)((c & 31) * 255 / 31)); i += 2; break;
                case PicaFormat.Rgba4:
                    int v = d[i] | d[i + 1] << 8;
                    px[y * w + x] = new SKColor((byte)((v >> 12) * 17), (byte)((v >> 8 & 15) * 17), (byte)((v >> 4 & 15) * 17), (byte)((v & 15) * 17)); i += 2; break;
                default: throw new InjectorException("Unsupported texture format.");
            }
        }
        bmp.Pixels = px;
        return bmp;
    }
}
