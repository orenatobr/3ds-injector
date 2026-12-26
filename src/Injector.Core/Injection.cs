using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using SkiaSharp;

namespace Injector.Core;

/// <summary>Everything needed to make a GBA Virtual Console CIA.</summary>
public sealed class GbaRequest
{
    /// <summary>Path of the <c>.gba</c> ROM.</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Save hardware; <c>null</c> detects it.</summary>
    public GbaSave? Save { get; init; }
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>Recolour the frame of the banner green instead of purple.</summary>
    public bool GreenFrame { get; init; }
    /// <summary>Publisher line of the SMDH.</summary>
    public string Publisher { get; init; } = "Game Boy Advance";
    /// <summary>Experimental: the banner is the app's own 3D cartridge with the picture on its label, instead of the Virtual Console card.</summary>
    public bool Cartridge { get; init; }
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
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>Recolour the frame of the banner model green (the N64 colour).</summary>
    public bool GreenFrame { get; init; } = true;
    /// <summary>Experimental: the banner is the app's own 3D cartridge with the picture on its label, instead of the Virtual Console card.</summary>
    public bool Cartridge { get; init; }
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

    /// <summary>
    /// The unique ID for an N64 ROM: the one a game the author already installed has (so the new CIA replaces it), otherwise
    /// a stable one from the ROM's contents.
    /// </summary>
    public static uint SuggestN64Id(byte[] bigEndianRom) =>
        N64Catalog.Known.TryGetValue(N64RomInfo.Read(bigEndianRom).Crc, out var k) ? k.UniqueId : SuggestId(bigEndianRom, N64IdFirst, N64IdLast);

    /// <summary>What the art needs; the same inputs drive the preview and the real build.</summary>
    public sealed class ArtInputs
    {
        /// <summary>Which console the title is for.</summary>
        public required GameSystem System { get; init; }
        /// <summary>Game name.</summary>
        public required string Title { get; init; }
        /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
        public byte[]? Picture { get; init; }
        /// <summary>Release year for the plate.</summary>
        public string? Year { get; init; }
        /// <summary>Recolour the frame green.</summary>
        public bool GreenFrame { get; init; }
        /// <summary>Publisher line.</summary>
        public string? Publisher { get; init; }
        /// <summary>Experimental: draw the app's own 3D cartridge banner (the picture goes on its label).</summary>
        public bool Cartridge { get; init; }
    }

    /// <summary>The finished art.</summary>
    /// <param name="Smdh">The SMDH bytes (icon and names).</param>
    /// <param name="Banner">The banner bytes.</param>
    /// <param name="Icon">48x48 icon, for preview.</param>
    /// <param name="BannerPreview">The banner's pictures, for preview.</param>
    public sealed record ArtSet(byte[] Smdh, byte[] Banner, SKBitmap Icon, SKBitmap BannerPreview) : IDisposable
    {
        /// <summary>Frees the bitmaps.</summary>
        public void Dispose() { Icon.Dispose(); BannerPreview.Dispose(); }
    }

    /// <summary>Draws the icon and the banner with the app's own look (or its own 3D cartridge when asked).</summary>
    /// <exception cref="InjectorException">The picture cannot be used.</exception>
    public static ArtSet MakeArt(ArtInputs a)
    {
        var gba = a.System == GameSystem.Gba;
        var baseSmdh = Ncch.Parse(Cia.Parse(N64Injector.BuiltInTemplate()).Content).ExeFs.Get("icon");
        var tag = gba ? "GBA" : "N64";
        using var shot = Picture(a.Picture, tag);
        var publisher = a.Publisher ?? (gba ? "Game Boy Advance" : $"Nintendo 64 (ctr64 {Ctr64Version})");
        var icon = Styles.Icon(shot);
        if (a.Cartridge)
        {
            var banner = CartridgeBanner.Build(gba ? CartridgeKind.Gba : CartridgeKind.N64, shot);
            return new ArtSet(Smdh.Build(baseSmdh, a.Title, a.Title, publisher, icon), banner.Build(), icon, CartridgeFrame(banner));
        }
        var flat = Styles.Banner(shot, a.Title, a.Year, tag, a.GreenFrame);
        return new ArtSet(Smdh.Build(baseSmdh, a.Title, a.Title, publisher, icon), Banner.FromImage(flat).Build(), icon, flat);
    }

    /// <summary>A still of the cartridge at rest (the preview when the app cannot play the animation).</summary>
    private static SKBitmap CartridgeFrame(Banner banner)
    {
        using var scene = BannerScene.Load(banner);
        return scene.Render(0, 256, 144);
    }

    /// <summary>Makes a GBA Virtual Console CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunGba(GbaRequest r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var info = GbaRomInfo.Read(rom);
        log?.Report("Building the app's own GBA base");
        var baseCia = GbaBase.Build();
        var notes = new List<string>();
        if (info.SaveSizeIsGuess && r.Save is null) notes.Add("This game uses EEPROM and the file does not say whether it is 8 or 64 KiB. 8 KiB was assumed: if saving fails, choose EEPROM 64 KiB.");

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = GameSystem.Gba, Title = r.Title, Picture = r.Picture, Year = r.Year, GreenFrame = r.GreenFrame, Publisher = r.Publisher, Cartridge = r.Cartridge,
        });

        var id = r.UniqueId ?? SuggestId(rom, GbaIdFirst, GbaIdLast);
        log?.Report("Building the CIA");
        var cia = GbaInjector.Inject(baseCia, rom, new GbaOptions { UniqueId = id, Save = r.Save, Smdh = art.Smdh, Banner = art.Banner });
        return Write(r.OutputPath, r.RomPath, cia, id, notes, log);
    }

    /// <summary>Makes an N64 CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunN64(N64Request r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var z64 = N64RomInfo.ToBigEndian(rom);

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = GameSystem.N64, Title = r.Title, Picture = r.Picture, Year = r.Year, GreenFrame = r.GreenFrame, Cartridge = r.Cartridge,
        });

        var id = r.UniqueId ?? SuggestN64Id(z64);
        log?.Report("Building the CIA");
        var cia = N64Injector.Inject(rom, new N64Options
        {
            UniqueId = id, Title = r.Title, RomName = Path.GetFileNameWithoutExtension(r.RomPath),
            BigMemory = r.BigMemory, Settings = r.Settings, Smdh = art.Smdh, Banner = art.Banner,
        });
        return Write(r.OutputPath, r.RomPath, cia, id, [], log);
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

    private static InjectionResult Write(string output, string rom, byte[] cia, uint id, List<string> notes, IProgress<string>? log)
    {
        var full = Path.GetFullPath(output);
        if (string.Equals(full, Path.GetFullPath(rom), StringComparison.OrdinalIgnoreCase))
            throw new InjectorException("The output file would overwrite the ROM; choose another name.");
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
