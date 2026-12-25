namespace Injector.Core.Formats;

/// <summary>
/// A CIA with a single, decrypted content: certificate chain, ticket, TMD, the NCCH and the optional meta block.
/// Signatures are kept as the template had them (they no longer verify once the content changes; consoles that run
/// custom firmware with signature patches, which is what installs homebrew CIAs, accept that).
/// </summary>
public sealed class Cia
{
    private const int HeaderSize = 0x2020;
    private const int Align = 0x40;

    /// <summary>Certificate chain.</summary>
    public byte[] Certs { get; set; } = [];

    /// <summary>Ticket.</summary>
    public byte[] Ticket { get; set; } = [];

    /// <summary>Title metadata.</summary>
    public byte[] Tmd { get; set; } = [];

    /// <summary>The NCCH (content index 0).</summary>
    public byte[] Content { get; set; } = [];

    /// <summary>Meta block: dependency list, core version and the SMDH icon. Empty when the CIA has none.</summary>
    public byte[] Meta { get; set; } = [];

    /// <summary>Size of the SMDH inside the meta block.</summary>
    public const int SmdhSize = 0x36C0;

    private const int MetaIcon = 0x400;

    /// <summary>Offset of the signed body of a ticket or TMD: after the signature type, signature and padding.</summary>
    public static int BodyStart(ReadOnlySpan<byte> blob)
    {
        var sig = Bin.U32Be(blob, 0) switch
        {
            0x10000 or 0x10003 => 0x200 + 0x3C,
            0x10001 or 0x10004 => 0x100 + 0x3C,
            0x10002 or 0x10005 => 0x3C + 0x40,
            var t => throw new InjectorException($"Unknown signature type 0x{t:X} in the template."),
        };
        return 4 + sig;
    }

    /// <summary>Parses a CIA with one content.</summary>
    /// <exception cref="InjectorException">The file is not a CIA, is truncated or has several contents.</exception>
    public static Cia Parse(byte[] d) => Bin.Guard(() => ParseCore(d), "The template CIA");

    private static Cia ParseCore(byte[] d)
    {
        if (d.Length < HeaderSize || Bin.U32(d, 0) != HeaderSize) throw new InjectorException("The template is not a CIA.");
        long certSize = Bin.U32(d, 8), tikSize = Bin.U32(d, 12), tmdSize = Bin.U32(d, 16), metaSize = Bin.U32(d, 20);
        var contentSize = (long)Bin.U64(d, 24);
        long at = Bin.Align(HeaderSize, Align);
        if (at + Bin.Align(certSize, Align) + Bin.Align(tikSize, Align) + Bin.Align(tmdSize, Align) + contentSize > d.Length)
            throw new InjectorException("The template CIA is truncated.");
        byte[] Take(long size)
        {
            var r = d[(int)at..(int)(at + size)];
            at += Bin.Align(size, Align);
            return r;
        }
        var cia = new Cia { Certs = Take(certSize), Ticket = Take(tikSize), Tmd = Take(tmdSize) };
        var tmd = BodyStart(cia.Tmd);
        if (Bin.U16Be(cia.Tmd, tmd + 0x9E) != 1)
            throw new InjectorException("The template has more than one content; use a plain application CIA.");
        var chunk = Bin.U64Be(cia.Tmd, tmd + 0x9C4 + 8);
        cia.Content = Take((long)chunk);
        cia.Meta = metaSize == 0 ? [] : d[(int)at..(int)(at + metaSize)];
        return cia;
    }

    /// <summary>Title ID in the TMD.</summary>
    public ulong TitleId => Bin.U64Be(Tmd, BodyStart(Tmd) + 0x4C);

    /// <summary>Puts a new SMDH into the meta block, if the CIA has one.</summary>
    public void SetSmdh(byte[] smdh)
    {
        if (Meta.Length < MetaIcon + SmdhSize || smdh.Length != SmdhSize) return;
        smdh.CopyTo(Meta, MetaIcon);
    }

    /// <summary>
    /// Points ticket and TMD at <paramref name="titleId"/>, the current <see cref="Content"/> and the given save size and version,
    /// recomputing the hashes in the TMD.
    /// </summary>
    public void Seal(ulong titleId, uint saveDataSize, ushort? version = null)
    {
        var t = BodyStart(Ticket);
        Bin.Put64Be(Ticket, t + 0x9C, titleId);
        var m = BodyStart(Tmd);
        Bin.Put64Be(Tmd, m + 0x4C, titleId);
        Bin.Put32(Tmd, m + 0x5A, saveDataSize);  // the TMD keeps this one little-endian
        if (version is { } v) { Bin.Put16Be(Tmd, m + 0x9C, v); Bin.Put16Be(Ticket, t + 0xA6, v); }
        var chunk = m + 0x9C4;
        Bin.Put64Be(Tmd, chunk + 8, (ulong)Content.Length);
        Bin.Sha256(Content).CopyTo(Tmd, chunk + 0x10);
        var info = m + 0xC4;
        Bin.Put16Be(Tmd, info, 0);
        Bin.Put16Be(Tmd, info + 2, 1);
        Bin.Sha256(Tmd.AsSpan(chunk, 0x30)).CopyTo(Tmd, info + 4);
        Bin.Sha256(Tmd.AsSpan(info, 0x900)).CopyTo(Tmd, m + 0xA4);
    }

    /// <summary>Serialises the CIA.</summary>
    public byte[] Build()
    {
        var content = Bin.Pad(Content, (int)Bin.Align(Content.Length, Align));
        var o = new List<byte>();
        var head = new byte[HeaderSize];
        Bin.Put32(head, 0, HeaderSize);
        Bin.Put32(head, 8, (uint)Certs.Length);
        Bin.Put32(head, 12, (uint)Ticket.Length);
        Bin.Put32(head, 16, (uint)Tmd.Length);
        Bin.Put32(head, 20, (uint)Meta.Length);
        Bin.Put64(head, 24, (ulong)Content.Length);
        head[0x20] = 0x80;
        foreach (var part in new[] { Bin.Pad(head, (int)Bin.Align(HeaderSize, Align)), Pad(Certs), Pad(Ticket), Pad(Tmd), content, Pad(Meta) })
            o.AddRange(part);
        return [.. o];

        static byte[] Pad(byte[] b) => Bin.Pad(b, (int)Bin.Align(b.Length, Align));
    }
}
