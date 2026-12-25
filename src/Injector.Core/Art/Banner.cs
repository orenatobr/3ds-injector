using System.Reflection;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// The banner of a 3DS title (CBMD): a compressed CGFX 3D model that the HOME Menu shows when the title is selected,
/// and a BCWAV sound that plays with it.
/// </summary>
public sealed class Banner(byte[] cgfx, byte[] sound)
{
    private const int HeaderSize = 0x88, SoundField = 0x84;

    /// <summary>The model, uncompressed.</summary>
    public byte[] Cgfx { get; } = cgfx;

    /// <summary>The BCWAV sound (must be stereo to play on the HOME Menu).</summary>
    public byte[] Sound { get; } = sound;

    /// <summary>Reads a banner file (<c>banner.bnr</c> of an ExeFS).</summary>
    /// <exception cref="InjectorException">The data is not a banner.</exception>
    public static Banner Parse(byte[] bnr) => Bin.Guard(() => ParseCore(bnr), "The template's banner");

    private static Banner ParseCore(byte[] bnr)
    {
        if (bnr.Length < HeaderSize || !bnr.AsSpan(0, 4).SequenceEqual("CBMD"u8)) throw new InjectorException("The template's banner is not a CBMD file.");
        var common = (int)Bin.U32(bnr, 8);
        var cwav = (int)Bin.U32(bnr, SoundField);
        return new Banner(Lz11.Decompress(bnr, common), bnr[cwav..]);
    }

    /// <summary>Like <see cref="Parse"/>, but returns <c>null</c> for data that is not a banner.</summary>
    public static Banner? TryParse(byte[] bnr)
    {
        try { return Parse(bnr); }
        catch (InjectorException) { return null; }
    }

    /// <summary>Serialises the banner: header, LZ11 model, sound on a 0x20 boundary.</summary>
    public byte[] Build()
    {
        var model = Lz11.Compress(Cgfx);
        var soundAt = Bin.Align(HeaderSize + model.Length, 0x20);
        var o = new byte[soundAt + Sound.Length];
        "CBMD"u8.CopyTo(o);
        Bin.Put32(o, 8, HeaderSize);
        Bin.Put32(o, SoundField, (uint)soundAt);
        model.CopyTo(o, HeaderSize);
        Sound.CopyTo(o, soundAt);
        return o;
    }

    /// <summary>The generic banner: a flat picture on a plain model, with the default jingle. Contains nothing from Nintendo.</summary>
    /// <param name="picture">Any picture; it is fitted into 256x128 on a dark background.</param>
    public static Banner Simple(SKBitmap picture)
    {
        var model = new Cgfx(Resource("banner-model.cgfx"));
        var tex = model.Textures()["COMMON1"];
        using var fitted = Images.Fit(picture, tex.Width, tex.Height, new SKColor(16, 16, 28));
        model.Replace(tex, Pica.Encode(fitted, tex.Format));
        return new Banner(model.Data, Resource("jingle.bcwav"));
    }

    /// <summary>The embedded default jingle (BCWAV, stereo).</summary>
    public static byte[] DefaultSound() => Resource("jingle.bcwav");

    internal static byte[] Resource(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InjectorException($"Missing embedded resource {name}.");
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }
}
