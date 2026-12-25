using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using SkiaSharp;

namespace Injector.Core;

/// <summary>How the HOME Menu icon and banner are drawn.</summary>
public enum ArtStyle
{
    /// <summary>The app's own flat design; needs nothing from the user.</summary>
    Simple,
    /// <summary>The 3D Virtual Console look, taken from the user's GBA Virtual Console template.</summary>
    VirtualConsole,
}

/// <summary>Everything needed to make a GBA Virtual Console CIA.</summary>
public sealed class GbaRequest
{
    /// <summary>Path of the <c>.gba</c> ROM.</summary>
    public required string RomPath { get; init; }
    /// <summary>Path of the user's GBA Virtual Console template CIA.</summary>
    public required string TemplatePath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Save hardware; <c>null</c> detects it.</summary>
    public GbaSave? Save { get; init; }
    /// <summary>Icon and banner style.</summary>
    public ArtStyle Style { get; init; } = ArtStyle.VirtualConsole;
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate (VC style).</summary>
    public string? Year { get; init; }
    /// <summary>Recolour the VC frame green instead of the template's purple.</summary>
    public bool GreenFrame { get; init; }
    /// <summary>Publisher line of the SMDH.</summary>
    public string Publisher { get; init; } = "Game Boy Advance";
}

/// <summary>Everything needed to make an N64 (ctr64) CIA.</summary>
public sealed class N64Request
{
    /// <summary>Path of the ROM (.z64, .v64 or .n64).</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Use the 178 MB application memory mode.</summary>
    public bool BigMemory { get; init; }
    /// <summary>Per-game settings; <c>null</c> uses the recommended ones.</summary>
    public string? Settings { get; init; }
    /// <summary>Icon and banner style.</summary>
    public ArtStyle Style { get; init; } = ArtStyle.Simple;
    /// <summary>Optional GBA Virtual Console template, needed only for <see cref="ArtStyle.VirtualConsole"/>.</summary>
    public string? VcTemplatePath { get; init; }
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate (VC style).</summary>
    public string? Year { get; init; }
    /// <summary>Recolour the VC frame green.</summary>
    public bool GreenFrame { get; init; } = true;
    /// <summary>Short label for the icon (Simple style); <c>null</c> derives it from the title.</summary>
    public string? Label { get; init; }
}

/// <summary>What a finished job reports.</summary>
/// <param name="Path">The CIA that was written.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="UniqueId">The title ID's unique part that was used.</param>
/// <param name="Notes">Things the user should know (guesses the app made).</param>
public sealed record InjectionResult(string Path, long Bytes, uint UniqueId, IReadOnlyList<string> Notes);

/// <summary>The jobs the UI runs: read the files, draw the art, inject, write the CIA.</summary>
public static class Injection
{
    /// <summary>Version of ctr64 inside the built-in template.</summary>
    public const string Ctr64Version = "0.9.6";

    /// <summary>First and last unique ID the app hands out for GBA titles.</summary>
    public const uint GbaIdFirst = 0x90000, GbaIdLast = 0xEFFFF;

    /// <summary>First and last unique ID the app hands out for N64 titles (ctr64 CIAs live around 0xF77xx).</summary>
    public const uint N64IdFirst = 0xF7800, N64IdLast = 0xF7FFF;

    /// <summary>
    /// A stable unique ID for a ROM: the same ROM always gets the same one, so installing it again updates the title
    /// in place instead of adding a copy to the HOME Menu.
    /// </summary>
    public static uint SuggestId(byte[] rom, uint first, uint last) => first + Bin.Crc32(rom) % (last - first + 1);

    /// <summary>Checks a GBA template and tells what the UI needs to know about it.</summary>
    /// <returns>A short description, and whether the VC art style works with it.</returns>
    /// <exception cref="InjectorException">The file is not a usable template.</exception>
    public static (string Description, bool SupportsVcArt) InspectGbaTemplate(string path)
    {
        var cia = Cia.Parse(ReadFile(path));
        var n = Ncch.Parse(cia.Content);
        var code = n.ExeFs.Get(".code");
        if (code.Length < GbaInjector.FooterSize + (1 << 20) || Bin.U32(code, code.Length - GbaInjector.FooterSize + 4) + (long)GbaInjector.FooterSize != code.Length)
            throw new InjectorException("That CIA is not a GBA Virtual Console title (its code is not a ROM followed by the 864 byte footer).");
        var vc = Banner.TryParse(n.ExeFs.Get("banner")) is { } b && VcStyle.Supports(b);
        return ($"{Smdh.ShortName(n.ExeFs.Get("icon"))} ({n.ProductCode})", vc);
    }

    /// <summary>Makes a GBA Virtual Console CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunGba(GbaRequest r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var info = GbaRomInfo.Read(rom);
        log?.Report("Reading the template");
        var templateBytes = ReadFile(r.TemplatePath);
        var tNcch = Ncch.Parse(Cia.Parse(templateBytes).Content);
        var notes = new List<string>();
        if (info.SaveSizeIsGuess && r.Save is null) notes.Add("This game uses EEPROM and the file does not say whether it is 8 or 64 KiB. 8 KiB was assumed: if saving fails, choose EEPROM 64 KiB.");

        log?.Report("Drawing the icon and banner");
        var tBanner = Banner.TryParse(tNcch.ExeFs.Get("banner"));
        var tSmdh = tNcch.ExeFs.Get("icon");
        using var shot = Picture(r.Picture, "GBA");
        var style = r.Style;
        if (style == ArtStyle.VirtualConsole && (tBanner is null || !VcStyle.Supports(tBanner)))
        {
            style = ArtStyle.Simple;
            notes.Add("The template's banner is not the standard GBA Virtual Console one, so the simple style was used.");
        }
        byte[] smdh, banner;
        if (style == ArtStyle.VirtualConsole)
        {
            using var icon = VcStyle.Icon(tSmdh, shot);
            smdh = Smdh.Build(tSmdh, r.Title, r.Title, r.Publisher, icon);
            banner = VcStyle.Build(tBanner!, shot, r.Title, r.Year, r.GreenFrame).Build();
        }
        else
        {
            using var icon = Styles.Icon(shot, Styles.ShortLabel(r.Title));
            smdh = Smdh.Build(tSmdh, r.Title, r.Title, r.Publisher, icon);
            banner = Banner.Simple(Styles.BannerPicture(shot, r.Title, "GBA")).Build();
        }

        var id = r.UniqueId ?? SuggestId(rom, GbaIdFirst, GbaIdLast);
        log?.Report("Building the CIA");
        var cia = GbaInjector.Inject(templateBytes, rom, new GbaOptions { UniqueId = id, Save = r.Save, Smdh = smdh, Banner = banner });
        return Write(r.OutputPath, r.RomPath, r.TemplatePath, cia, id, notes, log);
    }

    /// <summary>Makes an N64 CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunN64(N64Request r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var z64 = N64RomInfo.ToBigEndian(rom);
        var notes = new List<string>();
        var tSmdh = Ncch.Parse(Cia.Parse(N64Injector.BuiltInTemplate()).Content).ExeFs.Get("icon");

        log?.Report("Drawing the icon and banner");
        using var shot = Picture(r.Picture, "N64");
        var style = r.Style;
        Banner? vcBanner = null;
        byte[]? vcIconSmdh = null;
        if (style == ArtStyle.VirtualConsole)
        {
            try
            {
                if (r.VcTemplatePath is null) throw new InjectorException("no template");
                var n = Ncch.Parse(Cia.Parse(ReadFile(r.VcTemplatePath)).Content);
                vcBanner = Banner.TryParse(n.ExeFs.Get("banner"));
                vcIconSmdh = n.ExeFs.Get("icon");
                if (vcBanner is null || !VcStyle.Supports(vcBanner)) throw new InjectorException("unsupported");
            }
            catch (InjectorException)
            {
                style = ArtStyle.Simple;
                notes.Add("The Virtual Console style needs a GBA Virtual Console template, which was missing or not usable; the simple style was used.");
            }
        }
        byte[] smdh, banner;
        var publisher = $"Nintendo 64 (ctr64 {Ctr64Version})";
        if (style == ArtStyle.VirtualConsole)
        {
            using var icon = VcStyle.Icon(vcIconSmdh!, shot);
            smdh = Smdh.Build(tSmdh, r.Title, r.Title, publisher, icon);
            banner = VcStyle.Build(vcBanner!, shot, r.Title, r.Year, r.GreenFrame).Build();
        }
        else
        {
            using var icon = Styles.Icon(shot, r.Label ?? Styles.ShortLabel(r.Title));
            smdh = Smdh.Build(tSmdh, r.Title, r.Title, publisher, icon);
            banner = Banner.Simple(Styles.BannerPicture(shot, r.Title, "N64")).Build();
        }

        var id = r.UniqueId ?? SuggestId(z64, N64IdFirst, N64IdLast);
        log?.Report("Building the CIA");
        var cia = N64Injector.Inject(rom, new N64Options
        {
            UniqueId = id, Title = r.Title, RomName = Path.GetFileNameWithoutExtension(r.RomPath),
            BigMemory = r.BigMemory, Settings = r.Settings, Smdh = smdh, Banner = banner,
        });
        return Write(r.OutputPath, r.RomPath, null, cia, id, notes, log);
    }

    private static SKBitmap Picture(byte[]? data, string tag)
    {
        if (data is not null) return Images.Decode(data);
        var bmp = new SKBitmap(320, 240, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(bmp);
        c.Clear(new SKColor(24, 28, 44));
        using var p = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var f = new SKFont(Styles.Face(), 96);
        c.DrawText(tag, 160, 140, SKTextAlign.Center, f, p);
        return bmp;
    }

    private static byte[] ReadFile(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InjectorException($"Could not read {path}: {e.Message}");
        }
    }

    private static InjectionResult Write(string output, string rom, string? template, byte[] cia, uint id, List<string> notes, IProgress<string>? log)
    {
        var full = Path.GetFullPath(output);
        foreach (var input in new[] { rom, template }.Where(p => p is not null))
            if (string.Equals(full, Path.GetFullPath(input!), StringComparison.OrdinalIgnoreCase))
                throw new InjectorException("The output file would overwrite an input file; choose another name.");
        log?.Report($"Writing {Path.GetFileName(full)}");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            var tmp = full + ".part";
            File.WriteAllBytes(tmp, cia);
            File.Move(tmp, full, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InjectorException($"Could not write {full}: {e.Message}");
        }
        return new InjectionResult(full, cia.Length, id, notes);
    }
}
