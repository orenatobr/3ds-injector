using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Injector.Core.Formats;

/// <summary>Raised for any input the injector cannot use; the message is meant for the user.</summary>
public sealed class InjectorException(string message) : Exception(message);

/// <summary>Little-endian reads and writes plus alignment and hashing helpers shared by the 3DS formats.</summary>
public static class Bin
{
    /// <summary>
    /// Runs a parser and turns the exceptions that damaged data provokes (a length that points outside the buffer, a number that
    /// overflows) into an <see cref="InjectorException"/> that says what was damaged.
    /// </summary>
    public static T Guard<T>(Func<T> parse, string what)
    {
        try { return parse(); }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or OverflowException or InvalidOperationException)
        {
            throw new InjectorException($"{what} is damaged or not the kind of file it should be.");
        }
    }

    /// <summary>Reads a little-endian <see cref="uint"/>.</summary>
    public static uint U32(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt32LittleEndian(s[o..]);

    /// <summary>Reads a little-endian <see cref="ushort"/>.</summary>
    public static ushort U16(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt16LittleEndian(s[o..]);

    /// <summary>Reads a little-endian <see cref="ulong"/>.</summary>
    public static ulong U64(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt64LittleEndian(s[o..]);

    /// <summary>Writes a little-endian <see cref="uint"/>.</summary>
    public static void Put32(Span<byte> s, int o, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(s[o..], v);

    /// <summary>Writes a little-endian <see cref="ushort"/>.</summary>
    public static void Put16(Span<byte> s, int o, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(s[o..], v);

    /// <summary>Writes a little-endian <see cref="ulong"/>.</summary>
    public static void Put64(Span<byte> s, int o, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(s[o..], v);

    /// <summary>Reads a big-endian <see cref="uint"/> (CIA signature types and TMD fields are big-endian).</summary>
    public static uint U32Be(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt32BigEndian(s[o..]);

    /// <summary>Reads a big-endian <see cref="ushort"/>.</summary>
    public static ushort U16Be(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt16BigEndian(s[o..]);

    /// <summary>Reads a big-endian <see cref="ulong"/>.</summary>
    public static ulong U64Be(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt64BigEndian(s[o..]);

    /// <summary>Writes a big-endian <see cref="uint"/>.</summary>
    public static void Put32Be(Span<byte> s, int o, uint v) => BinaryPrimitives.WriteUInt32BigEndian(s[o..], v);

    /// <summary>Writes a big-endian <see cref="ushort"/>.</summary>
    public static void Put16Be(Span<byte> s, int o, ushort v) => BinaryPrimitives.WriteUInt16BigEndian(s[o..], v);

    /// <summary>Writes a big-endian <see cref="ulong"/>.</summary>
    public static void Put64Be(Span<byte> s, int o, ulong v) => BinaryPrimitives.WriteUInt64BigEndian(s[o..], v);

    /// <summary>Rounds <paramref name="n"/> up to a multiple of <paramref name="a"/> (a power of two).</summary>
    public static long Align(long n, long a) => (n + a - 1) & ~(a - 1);

    /// <summary>Rounds <paramref name="n"/> up to a multiple of <paramref name="a"/> (a power of two).</summary>
    public static int Align(int n, int a) => (n + a - 1) & ~(a - 1);

    /// <summary>SHA-256 of a span.</summary>
    public static byte[] Sha256(ReadOnlySpan<byte> data) => SHA256.HashData(data);

    /// <summary>Returns a copy of <paramref name="data"/> zero-padded to <paramref name="length"/> bytes.</summary>
    public static byte[] Pad(ReadOnlySpan<byte> data, int length)
    {
        var o = new byte[length];
        data[..Math.Min(data.Length, length)].CopyTo(o);
        return o;
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    /// <summary>CRC-32 (the zip/PNG one).</summary>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFF;
    }

    /// <summary>Concatenates byte arrays.</summary>
    public static byte[] Concat(params ReadOnlySpan<byte[]> parts)
    {
        var o = new byte[parts.ToArray().Sum(p => p.Length)];
        var at = 0;
        foreach (var p in parts) { p.CopyTo(o, at); at += p.Length; }
        return o;
    }
}
