using System.Text;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core;

/// <summary>
/// Made-up stand-ins for a template CIA and for ROMs. They contain nothing copyrighted, so tests and the app's built-in self
/// check can run anywhere.
/// </summary>
public static class Synthetic
{
    /// <summary>An SMDH with <paramref name="name"/> as its title.</summary>
    public static byte[] Smdh(string name = "Template")
    {
        var s = new byte[Cia.SmdhSize];
        "SMDH"u8.CopyTo(s);
        for (var lang = 0; lang < 16; lang++) Encoding.Unicode.GetBytes(name).CopyTo(s, 8 + lang * 0x200);
        return s;
    }

    /// <summary>A CIA shaped like a GBA Virtual Console one: a ROM plus the 864 byte footer in .code, and a valid generic banner.</summary>
    public static byte[] GbaTemplate(bool encrypted = false, ulong tid = 0x0004000000ABCD00)
    {
        var code = new byte[(1 << 20) + 864];
        var footer = code.AsSpan(1 << 20);
        for (var i = 0; i < footer.Length; i++) footer[i] = (byte)(i * 7 + 3);
        Bin.Put32(code, (1 << 20) + 4, 1 << 20);
        Bin.Put32(code, (1 << 20) + 824, 1 << 20);
        Bin.Put32(code, (1 << 20) + 836, 1 << 20);
        return Application(tid, [(".code", code), ("banner", VcBanner().Build()), ("icon", Smdh()), ("logo", new byte[0x2000])],
            RomFsBuilder.Build([("a.bin", new byte[100])]), encrypted, "AGB-P-TEST");
    }

    /// <summary>
    /// A banner with the three textures of the standard GBA Virtual Console model (COMMON1 128x128 RGBA8 with five mip levels,
    /// COMMON2 256x64 LA8, COMMON3 64x64 ETC1) in a hand made CGFX, plus a stereo CWAV header. It draws nothing but has the
    /// layout the app edits, so tests of the Virtual Console art need no Nintendo file.
    /// </summary>
    public static Banner VcBanner()
    {
        (string Name, int W, int H, int Fmt, int Mips, int Size)[] tex =
        [
            ("COMMON1", 128, 128, 0, 5, (128 * 128 + 64 * 64 + 32 * 32 + 16 * 16 + 8 * 8) * 4),
            ("COMMON2", 256, 64, 5, 1, 256 * 64 * 2),
            ("COMMON3", 64, 64, 12, 1, 64 * 64 / 2),
        ];
        const int dict = 0x40, names = 0x90, objs = 0xC0, objSize = 0x60, descs = objs + 3 * objSize, data = descs + 3 * 0x20;
        var d = new byte[data + tex.Sum(t => t.Size)];
        "CGFX"u8.CopyTo(d);
        "DATA"u8.CopyTo(d.AsSpan(0x14));
        Bin.Put32(d, 0x1C + 8, 3);                       // texture count
        Bin.Put32(d, 0x1C + 12, (uint)(dict - (0x1C + 12)));
        "DICT"u8.CopyTo(d.AsSpan(dict));
        var at = data;
        var nameAt = names;
        for (var i = 0; i < tex.Length; i++)
        {
            var t = tex[i];
            var entry = dict + 0x1C + i * 16;
            Encoding.ASCII.GetBytes(t.Name).CopyTo(d, nameAt);
            Bin.Put32(d, entry + 8, (uint)(nameAt - (entry + 8)));
            var obj = objs + i * objSize;
            Bin.Put32(d, entry + 12, (uint)(obj - (entry + 12)));
            "TXOB"u8.CopyTo(d.AsSpan(obj + 4));
            Bin.Put32(d, obj + 0x18, (uint)t.H);
            Bin.Put32(d, obj + 0x1C, (uint)t.W);
            Bin.Put32(d, obj + 0x28, (uint)t.Mips);
            Bin.Put32(d, obj + 0x34, (uint)t.Fmt);
            var desc = descs + i * 0x20;
            Bin.Put32(d, obj + 0x38, (uint)(desc - (obj + 0x38)));
            Bin.Put32(d, desc + 8, (uint)t.Size);
            Bin.Put32(d, desc + 12, (uint)(at - (desc + 12)));
            for (var k = 0; k < t.Size; k++) d[at + k] = (byte)(i == 1 ? 0xFF : i == 2 ? k * 7 : 0x80);
            at += t.Size;
            nameAt += 0x10;
        }
        var sound = new byte[0x200];
        "CWAV"u8.CopyTo(sound);
        sound[4] = 0xFF; sound[5] = 0xFE;
        return new Banner(d, sound);
    }

    /// <summary>Wraps ExeFS files and a RomFS in an NCCH inside a one-content CIA with placeholder certificates.</summary>
    public static byte[] Application(ulong tid, (string Name, byte[] Data)[] exefs, byte[] romfs, bool encrypted, string product)
    {
        var n = new Ncch();
        var h = new byte[0x200];
        "NCCH"u8.CopyTo(h.AsSpan(0x100));
        h[0x188 + 7] = (byte)(encrypted ? 0 : 4);
        n.Header = h;
        n.ProgramId = n.PartitionId = tid;
        n.ProductCode = product;
        n.ExHeader = new byte[0x800];
        Bin.Put64(n.ExHeader, 0x1C0, 0x30000);
        foreach (var f in exefs) n.ExeFs.Files.Add(f);
        n.RomFs = romfs;
        TitleIds.PatchExHeader(n.ExHeader, tid);
        var cia = new Cia { Certs = new byte[0x100], Ticket = Signed(0x2C4), Tmd = Signed(0xB34), Meta = new byte[0x3AC0] };
        Bin.Put16Be(cia.Tmd, 0x140 + 0x9E, 1);
        cia.Content = n.Build();
        cia.Seal(tid, 0x30000, 0x0096);
        return cia.Build();
    }

    private static byte[] Signed(int size)
    {
        var b = new byte[size];
        Bin.Put32Be(b, 0, 0x10004);
        return b;
    }

    /// <summary>A GBA ROM image with a valid-looking header and the given library strings (for save detection).</summary>
    public static byte[] GbaRom(int size, string game = "TESTROM", string code = "ABCD", params string[] libs)
    {
        var rom = new byte[size];
        Encoding.ASCII.GetBytes(game).CopyTo(rom, 0xA0);
        Encoding.ASCII.GetBytes(code).CopyTo(rom, 0xAC);
        rom[0xB2] = 0x96;
        var at = 0x400;
        foreach (var lib in libs) { Encoding.ASCII.GetBytes(lib).CopyTo(rom, at); at += 0x40; }
        return rom;
    }

    /// <summary>An N64 ROM image with the given magic (a byte order marker) and a name in the header.</summary>
    public static byte[] N64Rom(int size = 0x2000, uint magic = 0x80371240)
    {
        var rom = new byte[size];
        Bin.Put32Be(rom, 0, magic);
        Bin.Put64Be(rom, 0x10, 0x1122334455667788);
        Encoding.ASCII.GetBytes("TEST GAME").CopyTo(rom, 0x20);
        for (var i = 0x40; i < size; i++) rom[i] = (byte)(i ^ (i >> 8));
        return rom;
    }
}
