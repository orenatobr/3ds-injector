using Injector.Core.Formats;

namespace Injector.Core.Art;

/// <summary>The LZ11 compression the 3DS uses for banner models (magic byte 0x11, 24-bit size, flag bytes).</summary>
public static class Lz11
{
    private const int Window = 0x1000;
    private const int MaxLen = 0x110; // longest match the 3-byte form encodes

    /// <summary>Decompresses a stream that starts at <paramref name="at"/>.</summary>
    /// <exception cref="InjectorException">The stream is not LZ11 or is cut short.</exception>
    public static byte[] Decompress(byte[] d, int at = 0)
    {
        if (at + 4 > d.Length || d[at] != 0x11) throw new InjectorException("The banner is not LZ11 compressed.");
        var size = d[at + 1] | d[at + 2] << 8 | d[at + 3] << 16;
        var o = new byte[size];
        int i = at + 4, n = 0;
        try
        {
            while (n < size)
            {
                var flags = d[i++];
                for (var bit = 7; bit >= 0 && n < size; bit--)
                {
                    if ((flags >> bit & 1) == 0) { o[n++] = d[i++]; continue; }
                    int len, disp, ind = d[i] >> 4;
                    if (ind == 0) { len = ((d[i] & 15) << 4 | d[i + 1] >> 4) + 0x11; disp = ((d[i + 1] & 15) << 8 | d[i + 2]) + 1; i += 3; }
                    else if (ind == 1) { len = ((d[i] & 15) << 12 | d[i + 1] << 4 | d[i + 2] >> 4) + 0x111; disp = ((d[i + 2] & 15) << 8 | d[i + 3]) + 1; i += 4; }
                    else { len = ind + 1; disp = ((d[i] & 15) << 8 | d[i + 1]) + 1; i += 2; }
                    for (var k = 0; k < len && n < size; k++, n++) o[n] = o[n - disp];
                }
            }
        }
        catch (IndexOutOfRangeException)
        {
            throw new InjectorException("The compressed banner is truncated.");
        }
        return o;
    }

    /// <summary>Compresses <paramref name="src"/> with a greedy search over a 4 KiB window.</summary>
    public static byte[] Compress(byte[] src)
    {
        var o = new List<byte> { 0x11, (byte)src.Length, (byte)(src.Length >> 8), (byte)(src.Length >> 16) };
        var head = new Dictionary<int, List<int>>();
        void Index(int p)
        {
            if (p + 3 > src.Length) return;
            var k = src[p] | src[p + 1] << 8 | src[p + 2] << 16;
            if (!head.TryGetValue(k, out var l)) head[k] = l = [];
            l.Add(p);
        }
        var pos = 0;
        while (pos < src.Length)
        {
            var flagAt = o.Count;
            o.Add(0);
            byte flags = 0;
            for (var bit = 7; bit >= 0 && pos < src.Length; bit--)
            {
                int bestLen = 0, bestPos = 0;
                if (pos + 3 <= src.Length && head.TryGetValue(src[pos] | src[pos + 1] << 8 | src[pos + 2] << 16, out var cands))
                {
                    for (int c = cands.Count - 1, tries = 0; c >= 0 && tries < 48; c--, tries++)
                    {
                        var p = cands[c];
                        if (pos - p > Window) break;
                        var len = 0;
                        while (len < MaxLen && pos + len < src.Length && src[p + len] == src[pos + len]) len++;
                        if (len > bestLen) { bestLen = len; bestPos = p; if (len == MaxLen) break; }
                    }
                }
                if (bestLen >= 3)
                {
                    flags |= (byte)(1 << bit);
                    var disp = pos - bestPos - 1;
                    if (bestLen <= 16) { o.Add((byte)((bestLen - 1) << 4 | disp >> 8)); o.Add((byte)disp); }
                    else
                    {
                        var l = bestLen - 0x11;
                        o.Add((byte)(l >> 4)); o.Add((byte)((l & 15) << 4 | disp >> 8)); o.Add((byte)disp);
                    }
                    for (var k = 0; k < bestLen; k++) Index(pos + k);
                    pos += bestLen;
                }
                else { o.Add(src[pos]); Index(pos); pos++; }
            }
            o[flagAt] = flags;
        }
        return [.. o];
    }
}
