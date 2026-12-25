#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Dev helper: renders the textures of a VC style banner to PNGs: dotnet run tools/vcpreview.cs -- template.cia picture.png outdir "Title" 1998
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;

var cia = Cia.Parse(File.ReadAllBytes(args[0]));
var n = Ncch.Parse(cia.Content);
var tpl = Banner.Parse(n.ExeFs.Get("banner"));
Console.WriteLine($"supports: {VcStyle.Supports(tpl)}");
using var shot = Images.Decode(File.ReadAllBytes(args[1]));
var b = VcStyle.Build(tpl, shot, args[3], args.Length > 4 ? args[4] : null, greenFrame: true);
Directory.CreateDirectory(args[2]);
var model = new Cgfx(b.Cgfx);
foreach (var (name, t) in model.Textures())
{
    if (t.Format is not (PicaFormat.Rgba8 or PicaFormat.La8 or PicaFormat.Rgba4)) continue;
    using var bmp = Pica.Decode(model.Data, t.Offset, t.Width, t.Height, t.Format);
    var safe = new string(name.Where(char.IsAsciiLetterOrDigit).ToArray());
    var target = Path.GetFullPath(Path.Combine(args[2], (safe.Length > 0 ? safe : "texture") + ".png"));
    if (!target.StartsWith(Path.GetFullPath(args[2]) + Path.DirectorySeparatorChar)) continue;
    File.WriteAllBytes(target, Images.Png(bmp));
}
using var icon = VcStyle.Icon(n.ExeFs.Get("icon"), shot);
File.WriteAllBytes(Path.Combine(args[2], "icon.png"), Images.Png(icon));
File.WriteAllBytes(Path.Combine(args[2], "banner.bnr"), b.Build());
Console.WriteLine("ok " + b.Build().Length);
