using Injector.Core.Formats;
using Xunit;

namespace Injector.Tests;

/// <summary>Independent re-derivation of every hash an NCCH and a TMD carry, written from the specs, not from the writer.</summary>
public static class Verify
{
    public static void Ncch(byte[] n)
    {
        Assert.Equal("NCCH", System.Text.Encoding.ASCII.GetString(n, 0x100, 4));
        Assert.Equal((long)n.Length, (long)Bin.U32(n, 0x104) * 0x200);
        Assert.Equal(Fixtures.Sha(n[0x200..0x600]), n[0x160..0x180]);
        var exefsAt = (int)Bin.U32(n, 0x1A0) * 0x200;
        var exefsLen = (int)Bin.U32(n, 0x1A4) * 0x200;
        var exefs = n[exefsAt..(exefsAt + exefsLen)];
        Assert.Equal(Fixtures.Sha(exefs[..0x200]), n[0x1C0..0x1E0]);
        for (var i = 0; i < 10; i++)
        {
            var size = (int)Bin.U32(exefs, i * 16 + 12);
            if (size == 0) continue;
            var off = 0x200 + (int)Bin.U32(exefs, i * 16 + 8);
            Assert.Equal(Fixtures.Sha(exefs[off..(off + size)]), exefs[(0x200 - 0x20 - i * 0x20)..(0x200 - i * 0x20)]);
        }
        var romfsAt = (int)Bin.U32(n, 0x1B0) * 0x200;
        if (romfsAt == 0) return;
        Assert.Equal(0, romfsAt % 0x1000);
        var romfs = n[romfsAt..(romfsAt + (int)Bin.U32(n, 0x1B4) * 0x200)];
        var region = (int)Bin.U32(n, 0x1B8) * 0x200;
        Assert.Equal(Fixtures.Sha(romfs[..region]), n[0x1E0..0x200]);
        Ivfc(romfs);
    }

    /// <summary>Each level's hashes must match the next level's 4 KiB blocks, up to the master hash.</summary>
    public static void Ivfc(byte[] r)
    {
        Assert.Equal("IVFC", System.Text.Encoding.ASCII.GetString(r, 0, 4));
        var master = (int)Bin.U32(r, 8);
        long l1 = (long)Bin.U64(r, 0x14), l2 = (long)Bin.U64(r, 0x2C), l3 = (long)Bin.U64(r, 0x44);
        long Al(long v) => (v + 0xFFF) & ~0xFFFL;
        var l3At = Al(0x60 + master);
        var l1At = l3At + Al(l3);
        var l2At = l1At + Al(l1);
        Assert.Equal(l2At + Al(l2), (long)r.Length);
        Blocks(r, l3At, l3, r, l2At);
        Blocks(r, l2At, l2, r, l1At);
        Blocks(r, l1At, l1, r, 0x60);
        Assert.Equal(master, (int)((l1 + 0xFFF) / 0x1000 * 0x20));
    }

    private static void Blocks(byte[] data, long at, long len, byte[] hashes, long hashAt)
    {
        for (long b = 0, i = 0; b < len; b += 0x1000, i++)
        {
            var block = new byte[0x1000];
            Array.Copy(data, at + b, block, 0, Math.Min(0x1000, len - b));
            Assert.Equal(Fixtures.Sha(block), hashes[(int)(hashAt + i * 0x20)..(int)(hashAt + i * 0x20 + 0x20)]);
        }
    }

    public static void Tmd(byte[] cia, byte[] tmd, byte[] content)
    {
        var b = Cia.BodyStart(tmd);
        Assert.Equal((ulong)content.Length, Bin.U64Be(tmd, b + 0x9C4 + 8));
        Assert.Equal(Fixtures.Sha(content), tmd[(b + 0x9C4 + 0x10)..(b + 0x9C4 + 0x30)]);
        Assert.Equal(Fixtures.Sha(tmd[(b + 0x9C4)..(b + 0x9C4 + 0x30)]), tmd[(b + 0xC4 + 4)..(b + 0xC4 + 0x24)]);
        Assert.Equal(Fixtures.Sha(tmd[(b + 0xC4)..(b + 0xC4 + 0x900)]), tmd[(b + 0xA4)..(b + 0xC4)]);
    }
}
