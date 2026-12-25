using System.Text;

namespace Injector.Core.Formats;

/// <summary>Builds and reads RomFS images: an IVFC hash tree around a "level 3" directory and file tables.</summary>
public static class RomFsBuilder
{
    private const int BlockLog2 = 12;
    private const int Block = 1 << BlockLog2;
    private const uint None = 0xFFFFFFFF;

    /// <summary>Bytes of the image the NCCH hashes: the IVFC header and master hash, rounded to a media unit.</summary>
    public static int HashRegionSize(ReadOnlySpan<byte> romfs) => Bin.Align(0x60 + (int)Bin.U32(romfs, 8), Ncch.Mu);

    /// <summary>Number of hash buckets makerom uses for <paramref name="n"/> entries.</summary>
    public static uint Buckets(int n)
    {
        if (n < 3) return 3;
        if (n < 19) return (uint)(n | 1);
        var c = (uint)n;
        while (new uint[] { 2, 3, 5, 7, 11, 13, 17 }.Any(p => c % p == 0)) c++;
        return c;
    }

    private static uint PathHash(uint parent, string name)
    {
        var h = parent ^ 123456789u;
        foreach (var c in name) { h = (h >> 5) | (h << 27); h ^= c; }
        return h;
    }

    private sealed class Dir(string name, Dir? parent)
    {
        public string Name = name;
        public Dir? Parent = parent;
        public List<Dir> Dirs = [];
        public List<(string Name, byte[] Data)> Files = [];
        public uint Offset;
    }

    /// <summary>Builds a RomFS holding <paramref name="files"/> (paths with '/' separators, no leading slash).</summary>
    /// <exception cref="InjectorException">A path is empty or listed twice.</exception>
    public static byte[] Build(IEnumerable<(string Path, byte[] Data)> files)
    {
        var root = new Dir("", null);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (path, data) in files)
        {
            if (path.Length == 0 || !seen.Add(path)) throw new InjectorException($"Invalid or repeated RomFS path '{path}'.");
            var parts = path.Split('/');
            var d = root;
            foreach (var part in parts[..^1])
            {
                var next = d.Dirs.FirstOrDefault(x => x.Name == part);
                if (next is null) { next = new Dir(part, d); d.Dirs.Add(next); }
                d = next;
            }
            d.Files.Add((parts[^1], data));
        }

        // Pre-order walk: the files of a directory, then its subdirectories.
        var dirs = new List<Dir>();
        var order = new List<(Dir Dir, string Name, byte[] Data)>();
        void Walk(Dir d)
        {
            dirs.Add(d);
            d.Dirs.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            d.Files.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            foreach (var f in d.Files) order.Add((d, f.Name, f.Data));
            foreach (var s in d.Dirs) Walk(s);
        }
        Walk(root);

        static int NameBytes(string n) => Bin.Align(n.Length * 2, 4);
        var dirOff = 0;
        foreach (var d in dirs) { d.Offset = (uint)dirOff; dirOff += 24 + NameBytes(d.Name); }
        var fileOffs = new List<uint>();
        var fileOff = 0;
        foreach (var f in order) { fileOffs.Add((uint)fileOff); fileOff += 32 + NameBytes(f.Name); }

        uint dirBuckets = Buckets(dirs.Count), fileBuckets = Buckets(order.Count);
        var dirTable = Enumerable.Repeat(None, (int)dirBuckets).ToArray();
        var fileTable = Enumerable.Repeat(None, (int)fileBuckets).ToArray();
        var dirMeta = new byte[dirOff];
        var fileMeta = new byte[fileOff];

        foreach (var d in dirs)
        {
            var o = (int)d.Offset;
            var idx = (int)(PathHash(d.Parent?.Offset ?? 0, d.Name) % dirBuckets);
            Bin.Put32(dirMeta, o, d.Parent?.Offset ?? 0);
            var sib = d.Parent is null ? None : (d.Parent.Dirs.IndexOf(d) + 1 < d.Parent.Dirs.Count ? d.Parent.Dirs[d.Parent.Dirs.IndexOf(d) + 1].Offset : None);
            Bin.Put32(dirMeta, o + 4, sib);
            Bin.Put32(dirMeta, o + 8, d.Dirs.Count > 0 ? d.Dirs[0].Offset : None);
            Bin.Put32(dirMeta, o + 12, d.Files.Count > 0 ? fileOffs[order.FindIndex(x => x.Dir == d)] : None);
            Bin.Put32(dirMeta, o + 16, dirTable[idx]);
            dirTable[idx] = d.Offset;
            Bin.Put32(dirMeta, o + 20, (uint)(d.Name.Length * 2));
            Encoding.Unicode.GetBytes(d.Name, 0, d.Name.Length, dirMeta, o + 24);
        }

        var dataOff = new List<long>();
        long cursor = 0;
        foreach (var f in order) { cursor = Bin.Align(cursor, 0x10); dataOff.Add(cursor); cursor += f.Data.Length; }

        for (var i = 0; i < order.Count; i++)
        {
            var (d, name, data) = order[i];
            var o = (int)fileOffs[i];
            var idx = (int)(PathHash(d.Offset, name) % fileBuckets);
            var inDir = d.Files.FindIndex(x => x.Name == name);
            Bin.Put32(fileMeta, o, d.Offset);
            Bin.Put32(fileMeta, o + 4, inDir + 1 < d.Files.Count ? fileOffs[i + 1] : None);
            Bin.Put64(fileMeta, o + 8, (ulong)dataOff[i]);
            Bin.Put64(fileMeta, o + 16, (ulong)data.Length);
            Bin.Put32(fileMeta, o + 24, fileTable[idx]);
            fileTable[idx] = (uint)o;
            Bin.Put32(fileMeta, o + 28, (uint)(name.Length * 2));
            Encoding.Unicode.GetBytes(name, 0, name.Length, fileMeta, o + 32);
        }

        int dirHashAt = 0x28, dirMetaAt = dirHashAt + (int)dirBuckets * 4;
        var fileHashAt = dirMetaAt + dirMeta.Length;
        var fileMetaAt = fileHashAt + (int)fileBuckets * 4;
        var dataAt = Bin.Align(fileMetaAt + fileMeta.Length, 0x10);
        var l3 = new byte[dataAt + cursor];
        Bin.Put32(l3, 0, 0x28);
        Bin.Put32(l3, 4, (uint)dirHashAt); Bin.Put32(l3, 8, dirBuckets * 4);
        Bin.Put32(l3, 12, (uint)dirMetaAt); Bin.Put32(l3, 16, (uint)dirMeta.Length);
        Bin.Put32(l3, 20, (uint)fileHashAt); Bin.Put32(l3, 24, fileBuckets * 4);
        Bin.Put32(l3, 28, (uint)fileMetaAt); Bin.Put32(l3, 32, (uint)fileMeta.Length);
        Bin.Put32(l3, 36, (uint)dataAt);
        for (var i = 0; i < dirBuckets; i++) Bin.Put32(l3, dirHashAt + i * 4, dirTable[i]);
        dirMeta.CopyTo(l3, dirMetaAt);
        for (var i = 0; i < fileBuckets; i++) Bin.Put32(l3, fileHashAt + i * 4, fileTable[i]);
        fileMeta.CopyTo(l3, fileMetaAt);
        for (var i = 0; i < order.Count; i++) order[i].Data.CopyTo(l3, dataAt + (int)dataOff[i]);
        return Wrap(l3);
    }

    /// <summary>Hashes of every 0x1000 block of <paramref name="data"/>, the last block zero padded.</summary>
    private static byte[] BlockHashes(byte[] data)
    {
        var n = (data.Length + Block - 1) / Block;
        var o = new byte[n * 0x20];
        for (var i = 0; i < n; i++)
        {
            var chunk = Bin.Pad(data.AsSpan(i * Block, Math.Min(Block, data.Length - i * Block)), Block);
            Bin.Sha256(chunk).CopyTo(o, i * 0x20);
        }
        return o;
    }

    private static byte[] Wrap(byte[] l3)
    {
        var l2 = BlockHashes(l3);
        var l1 = BlockHashes(l2);
        var master = BlockHashes(l1);
        long l1Off = 0, l2Off = Bin.Align(l1.Length, Block), l3Off = l2Off + Bin.Align(l2.Length, Block);
        var start = Bin.Align(0x60 + master.Length, Block);
        var l3At = start;
        var l1At = l3At + Bin.Align(l3.Length, Block);
        var l2At = l1At + Bin.Align(l1.Length, Block);
        var o = new byte[l2At + Bin.Align(l2.Length, Block)];
        "IVFC"u8.CopyTo(o);
        Bin.Put32(o, 4, 0x10000);
        Bin.Put32(o, 8, (uint)master.Length);
        Bin.Put64(o, 0x0C, (ulong)l1Off); Bin.Put64(o, 0x14, (ulong)l1.Length); Bin.Put32(o, 0x1C, BlockLog2);
        Bin.Put64(o, 0x24, (ulong)l2Off); Bin.Put64(o, 0x2C, (ulong)l2.Length); Bin.Put32(o, 0x34, BlockLog2);
        Bin.Put64(o, 0x3C, (ulong)l3Off); Bin.Put64(o, 0x44, (ulong)l3.Length); Bin.Put32(o, 0x4C, BlockLog2);
        Bin.Put32(o, 0x54, 0x5C);
        master.CopyTo(o, 0x60);
        l3.CopyTo(o, l3At);
        l1.CopyTo(o, l1At);
        l2.CopyTo(o, l2At);
        return o;
    }

    /// <summary>Lists the files of a RomFS image with their contents.</summary>
    /// <exception cref="InjectorException">The image is not a RomFS.</exception>
    public static List<(string Path, byte[] Data)> Read(byte[] romfs) => Bin.Guard(() => ReadCore(romfs), "The RomFS");

    private static List<(string Path, byte[] Data)> ReadCore(byte[] romfs)
    {
        if (romfs.Length < 0x60 || !romfs.AsSpan(0, 4).SequenceEqual("IVFC"u8)) throw new InjectorException("The RomFS is not an IVFC image.");
        var l3At = Bin.Align(0x60 + (int)Bin.U32(romfs, 8), Block);
        var l3 = romfs[l3At..];
        int dirMeta = (int)Bin.U32(l3, 12), fileMeta = (int)Bin.U32(l3, 28), data = (int)Bin.U32(l3, 36);
        var result = new List<(string, byte[])>();

        string DirPath(uint off)
        {
            if (off == 0) return "";
            var o = dirMeta + (int)off;
            var name = Encoding.Unicode.GetString(l3.AsSpan(o + 24, (int)Bin.U32(l3, o + 20)));
            var parent = DirPath(Bin.U32(l3, o));
            return parent.Length == 0 ? name : parent + "/" + name;
        }

        void Files(uint off, string dir)
        {
            while (off != None)
            {
                var o = fileMeta + (int)off;
                var name = Encoding.Unicode.GetString(l3.AsSpan(o + 32, (int)Bin.U32(l3, o + 28)));
                var size = (int)Bin.U64(l3, o + 16);
                var at = data + (int)Bin.U64(l3, o + 8);
                result.Add((dir.Length == 0 ? name : dir + "/" + name, l3[at..(at + size)]));
                off = Bin.U32(l3, o + 4);
            }
        }

        void Walk(uint off)
        {
            var o = dirMeta + (int)off;
            Files(Bin.U32(l3, o + 12), DirPath(off));
            for (var c = Bin.U32(l3, o + 8); c != None; c = Bin.U32(l3, dirMeta + (int)c + 4)) Walk(c);
        }
        Walk(0);
        return result;
    }
}
