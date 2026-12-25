using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.N64;

/// <summary>What the injector learns from an N64 ROM.</summary>
/// <param name="InternalName">The 20 character name in the header.</param>
/// <param name="Crc">CRC1 and CRC2 of the header, as one 64-bit number; identifies the dump.</param>
/// <param name="Size">Size of the ROM in bytes.</param>
public sealed record N64RomInfo(string InternalName, ulong Crc, int Size)
{
    /// <summary>Largest ROM accepted (the biggest N64 cartridge is 64 MiB).</summary>
    public const int MaxSize = 128 << 20;

    /// <summary>Converts any byte order (.z64, .v64, .n64) to big-endian (.z64), the order ctr64 expects.</summary>
    /// <exception cref="InjectorException">The file is not an N64 ROM.</exception>
    public static byte[] ToBigEndian(byte[] rom)
    {
        if (rom.Length < 0x1000 || rom.Length > MaxSize || rom.Length % 4 != 0)
            throw new InjectorException("This is not an N64 ROM (its size is wrong).");
        var magic = Bin.U32Be(rom, 0);
        switch (magic)
        {
            case 0x80371240: return rom;
            case 0x37804012: // .v64: byte-swapped pairs
                var v = (byte[])rom.Clone();
                for (var i = 0; i < v.Length; i += 2) (v[i], v[i + 1]) = (v[i + 1], v[i]);
                return v;
            case 0x40123780: // .n64: little-endian words
                var n = (byte[])rom.Clone();
                for (var i = 0; i < n.Length; i += 4) Array.Reverse(n, i, 4);
                return n;
            default: throw new InjectorException("This is not an N64 ROM (unknown header).");
        }
    }

    /// <summary>Reads the header of a big-endian ROM.</summary>
    public static N64RomInfo Read(byte[] bigEndianRom) => new(
        Encoding.ASCII.GetString(bigEndianRom, 0x20, 20).TrimEnd('\0', ' '),
        Bin.U64Be(bigEndianRom, 0x10),
        bigEndianRom.Length);
}
