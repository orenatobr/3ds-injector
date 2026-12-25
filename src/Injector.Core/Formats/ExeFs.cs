using System.Text;

namespace Injector.Core.Formats;

/// <summary>An ExeFS: up to ten named files behind a 0x200 byte header that also carries their SHA-256.</summary>
public sealed class ExeFs
{
    /// <summary>Size of the header and of the alignment of every file.</summary>
    public const int Block = 0x200;

    /// <summary>The files, in the order they are stored.</summary>
    public List<(string Name, byte[] Data)> Files { get; } = [];

    /// <summary>Parses an ExeFS image.</summary>
    /// <exception cref="InjectorException">The image is shorter than its own header says.</exception>
    public static ExeFs Parse(byte[] d) => Bin.Guard(() => ParseCore(d), "The ExeFS");

    private static ExeFs ParseCore(byte[] d)
    {
        var fs = new ExeFs();
        for (var i = 0; i < 10; i++)
        {
            var e = i * 16;
            var name = Encoding.ASCII.GetString(d, e, 8).TrimEnd('\0');
            var off = (int)Bin.U32(d, e + 8);
            var size = (int)Bin.U32(d, e + 12);
            if (size == 0 || name.Length == 0) continue;
            if (Block + (long)off + size > d.Length) throw new InjectorException("The ExeFS is truncated.");
            fs.Files.Add((name, d[(Block + off)..(Block + off + size)]));
        }
        return fs;
    }

    /// <summary>Returns the file called <paramref name="name"/>.</summary>
    /// <exception cref="InjectorException">There is no such file.</exception>
    public byte[] Get(string name) => Files.FirstOrDefault(f => f.Name == name).Data
        ?? throw new InjectorException($"The template has no '{name}' in its ExeFS.");

    /// <summary>Replaces the file called <paramref name="name"/>, or adds it.</summary>
    public void Set(string name, byte[] data)
    {
        var i = Files.FindIndex(f => f.Name == name);
        if (i >= 0) Files[i] = (name, data); else Files.Add((name, data));
    }

    /// <summary>Serialises the ExeFS: header, then each file padded to <see cref="Block"/>.</summary>
    public byte[] Build()
    {
        if (Files.Count > 10) throw new InjectorException("An ExeFS holds at most ten files.");
        var size = Block + Files.Sum(f => Bin.Align(f.Data.Length, Block));
        var o = new byte[size];
        var at = 0;
        for (var i = 0; i < Files.Count; i++)
        {
            var (name, data) = Files[i];
            Encoding.ASCII.GetBytes(name, 0, name.Length, o, i * 16);
            Bin.Put32(o, i * 16 + 8, (uint)at);
            Bin.Put32(o, i * 16 + 12, (uint)data.Length);
            data.CopyTo(o, Block + at);
            Bin.Sha256(data).CopyTo(o, Block - 0x20 - i * 0x20);
            at += Bin.Align(data.Length, Block);
        }
        return o;
    }
}
