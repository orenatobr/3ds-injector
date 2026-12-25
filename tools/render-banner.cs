#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Dev helper: renders the 3D banner of a title (CBMD .bnr, CIA, or a bare CGFX model) to PNG frames and a contact sheet.
//   dotnet run tools/render-banner.cs -- <banner.bnr|game.cia|model.cgfx> <outdir> [t0,t1,...] [WxH]
// Times are in seconds (default 0,1,...,9), the size defaults to 256x144. The frames use the HOME Menu's animation clock.
using System.Globalization;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: render-banner <banner.bnr|game.cia|model.cgfx> <outdir> [t0,t1,...] [WxH]");
    return 1;
}

var input = File.ReadAllBytes(args[0]);
var banner = FindBanner(input);
var times = args.Length > 2
    ? args[2].Split(',').Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray()
    : Enumerable.Range(0, 10).Select(i => (double)i).ToArray();
var (w, h) = (256, 144);
if (args.Length > 3)
{
    var size = args[3].Split('x');
    (w, h) = (int.Parse(size[0], CultureInfo.InvariantCulture), int.Parse(size[1], CultureInfo.InvariantCulture));
}

Directory.CreateDirectory(args[1]);
using var scene = BannerScene.Load(banner);
Console.WriteLine($"animation: {scene.Duration:0.00} s");
var frames = new List<SKBitmap>();
foreach (var t in times)
{
    using var frame = scene.Render(t, w, h);
    frames.Add(OverGrey(frame));
    Save(frame, Path.Combine(args[1], $"t{t.ToString("0.0", CultureInfo.InvariantCulture)}.png"));
}

var cols = Math.Min(frames.Count, 5);
var rows = (frames.Count + cols - 1) / cols;
using var sheet = new SKBitmap(cols * w, rows * h, SKColorType.Rgba8888, SKAlphaType.Opaque);
using (var canvas = new SKCanvas(sheet))
{
    canvas.Clear(new SKColor(60, 64, 72));
    for (var i = 0; i < frames.Count; i++) canvas.DrawBitmap(frames[i], (i % cols) * w, (i / cols) * h);
}
Save(sheet, Path.Combine(args[1], "sheet.png"));
Console.WriteLine($"wrote {frames.Count} frames and sheet.png to {Path.GetFullPath(args[1])}");
foreach (var f in frames) f.Dispose();
return 0;

static Banner FindBanner(byte[] data)
{
    if (data.Length >= 4 && data.AsSpan(0, 4).SequenceEqual("CBMD"u8)) return Banner.Parse(data);
    if (data.Length >= 4 && data.AsSpan(0, 4).SequenceEqual("CGFX"u8)) return new Banner(data, []);
    var cia = Cia.Parse(data);
    var ncch = Ncch.Parse(cia.Content);
    return Banner.Parse(ncch.ExeFs.Get("banner"));
}

static SKBitmap OverGrey(SKBitmap frame)
{
    var o = new SKBitmap(frame.Width, frame.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
    using var canvas = new SKCanvas(o);
    canvas.Clear(new SKColor(60, 64, 72));
    canvas.DrawBitmap(frame, 0, 0);
    return o;
}

static void Save(SKBitmap bmp, string path)
{
    using var image = SKImage.FromBitmap(bmp);
    using var png = image.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(path, png.ToArray());
}
