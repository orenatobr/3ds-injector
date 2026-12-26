using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.N64;

/// <summary>What to change in the ctr64 template.</summary>
public sealed class N64Options
{
    /// <summary>20-bit unique part of the title ID.</summary>
    public required uint UniqueId { get; init; }

    /// <summary>Name of the game (used for the ExeFS name and as the default icon text).</summary>
    public required string Title { get; init; }

    /// <summary>File name of the ROM without extension; ctr64 keeps this game's settings in <c>games/&lt;name&gt;.txt</c> on the SD card.</summary>
    public required string RomName { get; init; }

    /// <summary>Use the 178 MB application memory mode (New 3DS only). Must be <c>true</c> for the shipped template, whose 32 MB code cache needs that mode; <c>false</c> only exists to reproduce CIAs of earlier versions (the reference tests).</summary>
    public bool BigMemory { get; init; }

    /// <summary>The contents of <c>settings.txt</c>; <c>null</c> uses the game's default, <see cref="N64Settings.For(ulong)"/> with the ROM's CRC.</summary>
    public string? Settings { get; init; }

    /// <summary>Replacement SMDH; <c>null</c> keeps the template's.</summary>
    public byte[]? Smdh { get; init; }

    /// <summary>Replacement banner; <c>null</c> keeps the template's.</summary>
    public byte[]? Banner { get; init; }
}

/// <summary>Injects an N64 ROM into the ctr64 single-game CIA template.</summary>
public static class N64Injector
{
    /// <summary>The ctr64 template that ships with the app (patched ctr64 0.9.6, see <c>ctr64/README.md</c>).</summary>
    public static byte[] BuiltInTemplate() => Art.Banner.Resource("ctr64-template.cia");

    /// <summary>Builds the CIA from the built-in template.</summary>
    public static byte[] Inject(byte[] rom, N64Options o) => Inject(BuiltInTemplate(), rom, o);

    /// <summary>Builds the CIA.</summary>
    /// <param name="templateCia">The ctr64 template (an application CIA whose RomFS is <c>settings.txt</c> plus <c>game/</c>).</param>
    /// <param name="rom">The ROM in any byte order.</param>
    /// <param name="o">What to change.</param>
    /// <exception cref="InjectorException">The template or the ROM cannot be used.</exception>
    public static byte[] Inject(byte[] templateCia, byte[] rom, N64Options o)
    {
        var z64 = N64RomInfo.ToBigEndian(rom);
        var cia = Cia.Parse(templateCia);
        var ncch = Ncch.Parse(cia.Content);

        var fileName = SafeName(o.RomName) + ".z64";
        var crc = N64RomInfo.Read(z64).Crc;
        var files = new List<(string, byte[])>
        {
            ("settings.txt", Encoding.UTF8.GetBytes(o.Settings ?? N64Settings.For(crc))),
            ("game/" + fileName, z64),
        };
        if (N64Catalog.NoCrop.Contains(crc)) files.Add(("nocrop", "1\n"u8.ToArray())); // the app turns this into <game>.nocrop on the SD card at first run
        ncch.RomFs = RomFsBuilder.Build(files);
        if (o.Smdh is { } smdh) ncch.ExeFs.Set("icon", smdh);
        if (o.Banner is { } banner) ncch.ExeFs.Set("banner", banner);

        var tid = TitleIds.Make(ncch.ProgramId, o.UniqueId);
        TitleIds.PatchExHeader(ncch.ExHeader, tid);
        var name = Encoding.ASCII.GetBytes(new string(o.Title.Select(c => c is >= ' ' and < (char)127 ? c : '?').ToArray()));
        Array.Clear(ncch.ExHeader, 0, 8);
        name.AsSpan(0, Math.Min(8, name.Length)).CopyTo(ncch.ExHeader);
        foreach (var flags in new[] { 0x20D, 0x60D }) // system mode ext, in the descriptor too: 1 = 124 MB, 2 = 178 MB
            ncch.ExHeader[flags] = (byte)((ncch.ExHeader[flags] & 0xF0) | (o.BigMemory ? 2 : 1));
        ncch.ProgramId = ncch.PartitionId = tid;
        ncch.ProductCode = $"CTR-P-N{o.UniqueId & 0xFFF:X3}";

        cia.Content = ncch.Build();
        cia.Seal(tid, TitleIds.SaveDataSize(ncch.ExHeader));
        if (o.Smdh is { } s) cia.SetSmdh(s);
        return cia.Build();
    }

    /// <summary>The ROM name with characters a FAT file system or the RomFS would reject replaced by underscores.</summary>
    public static string SafeName(string name)
    {
        var bad = "\\/:*?\"<>|".ToCharArray();
        var s = new string(name.Select(c => c < ' ' || bad.Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        return s.Length == 0 ? "game" : s.Length > 120 ? s[..120] : s;
    }
}
