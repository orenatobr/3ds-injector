using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// ETC1 texture decoding as the 3DS stores it: 8x8 tiles of four 4x4 blocks (top-left, top-right, bottom-left, bottom-right),
/// each block a little-endian 64-bit word.
/// </summary>
public static class Etc1
{
    private static readonly int[,] Modifiers =
    {
        { 2, 8 }, { 5, 17 }, { 9, 29 }, { 13, 42 }, { 18, 60 }, { 24, 80 }, { 33, 106 }, { 47, 183 },
    };

    /// <summary>Decodes an ETC1 texture of w x h texels (the first mip level) starting at <paramref name="offset"/>.</summary>
    public static SKBitmap Decode(byte[] d, int offset, int w, int h)
    {
        Pica.CheckTexture(d, offset, w, h, PicaFormat.Etc1);
        var bmp = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var px = new SKColor[w * h];
        var n = 0;
        for (var ty = 0; ty < h; ty += 8)
            for (var tx = 0; tx < w; tx += 8)
                for (var b = 0; b < 4; b++, n++)
                {
                    var block = BitConverter.ToUInt64(d, offset + 8 * n);
                    var bx = tx + (b & 1) * 4;
                    var by = ty + (b >> 1) * 4;
                    foreach (var (x, y, c) in DecodeBlock(block))
                        if (bx + x < w && by + y < h) px[(by + y) * w + bx + x] = c;
                }
        bmp.Pixels = px;
        return bmp;
    }

    /// <summary>Decodes one ETC1 block into its 16 texels, as (x, y, colour) with x and y inside the block.</summary>
    public static IEnumerable<(int X, int Y, SKColor Color)> DecodeBlock(ulong v)
    {
        var diff = (v >> 33 & 1) != 0;
        var flip = (v >> 32 & 1) != 0;
        int[][] cols;
        if (diff)
        {
            var baseCol = new[] { (int)(v >> 59 & 31), (int)(v >> 51 & 31), (int)(v >> 43 & 31) };
            var delta = new[] { (int)((v >> 56 & 7) ^ 4) - 4, (int)((v >> 48 & 7) ^ 4) - 4, (int)((v >> 40 & 7) ^ 4) - 4 };
            cols =
            [
                baseCol.Select(Expand5).ToArray(),
                baseCol.Select((c, i) => Expand5(Math.Clamp(c + delta[i], 0, 31))).ToArray(),
            ];
        }
        else
        {
            cols =
            [
                [(int)(v >> 60 & 15) * 17, (int)(v >> 52 & 15) * 17, (int)(v >> 44 & 15) * 17],
                [(int)(v >> 56 & 15) * 17, (int)(v >> 48 & 15) * 17, (int)(v >> 40 & 15) * 17],
            ];
        }
        var tables = new[] { (int)(v >> 37 & 7), (int)(v >> 34 & 7) };
        for (var x = 0; x < 4; x++)
            for (var y = 0; y < 4; y++)
            {
                var i = x * 4 + y;
                var sub = flip ? (y >= 2 ? 1 : 0) : (x >= 2 ? 1 : 0);
                var m = Modifiers[tables[sub], (v >> i & 1) != 0 ? 1 : 0];
                if ((v >> (16 + i) & 1) != 0) m = -m;
                var c = cols[sub];
                yield return (x, y, new SKColor(Clamp8(c[0] + m), Clamp8(c[1] + m), Clamp8(c[2] + m)));
            }
    }

    private static int Expand5(int c) => c << 3 | c >> 2;

    private static byte Clamp8(int v) => (byte)Math.Clamp(v, 0, 255);
}
