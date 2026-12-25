using System.Text;

namespace Injector.Core.Formats;

/// <summary>
/// A decrypted NCCH (the CXI of a 3DS application): header, extended header with its access descriptor, optional plain
/// and logo regions, ExeFS and RomFS. Only the pieces the injector rewrites are interpreted.
/// </summary>
public sealed class Ncch
{
    /// <summary>Media unit: every offset and size in the header counts in these.</summary>
    public const int Mu = 0x200;

    private const int ExHeaderRegion = 0x800;

    /// <summary>The 0x200 byte header (signature and fields).</summary>
    public byte[] Header { get; set; } = new byte[Mu];

    /// <summary>The 0x800 byte extended header followed by its access descriptor.</summary>
    public byte[] ExHeader { get; set; } = new byte[ExHeaderRegion];

    /// <summary>Plain region (empty when absent).</summary>
    public byte[] Plain { get; set; } = [];

    /// <summary>Logo region (empty when absent).</summary>
    public byte[] Logo { get; set; } = [];

    /// <summary>The ExeFS, parsed.</summary>
    public ExeFs ExeFs { get; set; } = new();

    /// <summary>The RomFS image (IVFC), as stored.</summary>
    public byte[] RomFs { get; set; } = [];

    /// <summary>Partition ID (0x108).</summary>
    public ulong PartitionId { get => Bin.U64(Header, 0x108); set => Bin.Put64(Header, 0x108, value); }

    /// <summary>Program ID, which for an application is its title ID (0x118).</summary>
    public ulong ProgramId { get => Bin.U64(Header, 0x118); set => Bin.Put64(Header, 0x118, value); }

    /// <summary>Product code such as <c>CTR-P-N700</c> (0x150, 16 bytes).</summary>
    public string ProductCode
    {
        get => Encoding.ASCII.GetString(Header, 0x150, 16).TrimEnd('\0');
        set
        {
            if (value.Length > 16) throw new InjectorException("The product code is longer than 16 characters.");
            Array.Clear(Header, 0x150, 16);
            Encoding.ASCII.GetBytes(value, 0, value.Length, Header, 0x150);
        }
    }

    /// <summary>Parses a decrypted NCCH.</summary>
    /// <exception cref="InjectorException">The data is not an NCCH, or its content is encrypted.</exception>
    public static Ncch Parse(byte[] d) => Bin.Guard(() => ParseCore(d), "The template's content");

    private static Ncch ParseCore(byte[] d)
    {
        if (d.Length < Mu + ExHeaderRegion || !d.AsSpan(0x100, 4).SequenceEqual("NCCH"u8))
            throw new InjectorException("The content of the template CIA is not an NCCH.");
        if ((d[0x188 + 7] & 4) == 0)
            throw new InjectorException(
                "The template's content is encrypted. Use a CIA whose content is decrypted, " +
                "for example one that FBI installed or that another injector made.");
        var n = new Ncch { Header = d[..Mu], ExHeader = d[Mu..(Mu + ExHeaderRegion)] };
        byte[] Region(int at)
        {
            long off = (long)Bin.U32(d, at) * Mu, size = (long)Bin.U32(d, at + 4) * Mu;
            if (size == 0) return [];
            if (off + size > d.Length) throw new InjectorException("The NCCH is truncated.");
            return d[(int)off..(int)(off + size)];
        }
        n.Plain = Region(0x190);
        n.Logo = Region(0x198);
        n.ExeFs = ExeFs.Parse(Region(0x1A0));
        n.RomFs = Region(0x1B0);
        return n;
    }

    /// <summary>
    /// Serialises the NCCH in makerom's order (header, extended header, plain, logo, ExeFS, RomFS on a 0x1000 boundary)
    /// and refreshes every size and hash that depends on the pieces.
    /// </summary>
    public byte[] Build()
    {
        var exefs = ExeFs.Build();
        var h = (byte[])Header.Clone();
        var at = (long)Mu + ExHeaderRegion;

        long Place(int field, byte[] part, long align)
        {
            if (part.Length == 0) { Bin.Put32(h, field, 0); Bin.Put32(h, field + 4, 0); return 0; }
            at = Bin.Align(at, align);
            var start = at;
            Bin.Put32(h, field, (uint)(start / Mu));
            Bin.Put32(h, field + 4, (uint)(Bin.Align(part.Length, Mu) / Mu));
            at += Bin.Align(part.Length, Mu);
            return start;
        }

        var plainAt = Place(0x190, Plain, Mu);
        var logoAt = Place(0x198, Logo, Mu);
        var exefsAt = Place(0x1A0, exefs, Mu);
        var romfsAt = Place(0x1B0, RomFs, 0x1000);

        Bin.Put32(h, 0x104, (uint)(at / Mu));
        Bin.Put32(h, 0x180, 0x400);
        Bin.Put32(h, 0x1A8, 1);
        Bin.Put32(h, 0x1B8, (uint)(RomFs.Length == 0 ? 0 : RomFsBuilder.HashRegionSize(RomFs) / Mu));
        (Logo.Length == 0 ? new byte[0x20] : Bin.Sha256(Logo)).CopyTo(h, 0x130);
        Bin.Sha256(ExHeader.AsSpan(0, 0x400)).CopyTo(h, 0x160);
        Bin.Sha256(exefs.AsSpan(0, Mu)).CopyTo(h, 0x1C0);
        (RomFs.Length == 0 ? new byte[0x20] : Bin.Sha256(RomFs.AsSpan(0, RomFsBuilder.HashRegionSize(RomFs)))).CopyTo(h, 0x1E0);

        var o = new byte[at];
        h.CopyTo(o, 0);
        ExHeader.CopyTo(o, Mu);
        Plain.CopyTo(o, (int)plainAt);
        Logo.CopyTo(o, (int)logoAt);
        exefs.CopyTo(o, (int)exefsAt);
        RomFs.CopyTo(o, (int)romfsAt);
        Header = h;
        return o;
    }
}
