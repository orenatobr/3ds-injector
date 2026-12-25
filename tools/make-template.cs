#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Turns any CIA built from the patched ctr64 into the template the app embeds:
// the RomFS keeps only settings.txt, and the icon and banner become a neutral placeholder.
//   dotnet run tools/make-template.cs <ctr64 single-game.cia> <out template.cia>
using System.Text;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.N64;
using SkiaSharp;

var cia = Cia.Parse(File.ReadAllBytes(args[0]));
var ncch = Ncch.Parse(cia.Content);
ncch.RomFs = RomFsBuilder.Build([("settings.txt", Encoding.UTF8.GetBytes(N64Settings.Build()))]);

using var tile = new SKBitmap(320, 240, SKColorType.Rgba8888, SKAlphaType.Unpremul);
using (var c = new SKCanvas(tile))
{
    c.Clear(new SKColor(24, 28, 44));
    using var p = new SKPaint { Color = SKColors.White, IsAntialias = true };
    using var f = new SKFont(Styles.Face(), 96);
    c.DrawText("N64", 160, 140, SKTextAlign.Center, f, p);
}
using var icon = Styles.Icon(tile, "N64");
var smdh = Smdh.Build(ncch.ExeFs.Get("icon"), "ctr64", "ctr64 (single game)", "ctr64 by gl91306", icon);
ncch.ExeFs.Set("icon", smdh);
ncch.ExeFs.Set("banner", Banner.Simple(Styles.BannerPicture(tile, "ctr64", "N64")).Build());
Array.Clear(ncch.ExHeader, 0, 8);
"ctr64"u8.CopyTo(ncch.ExHeader);
cia.Content = ncch.Build();
cia.SetSmdh(smdh);
cia.Seal(cia.TitleId, TitleIds.SaveDataSize(ncch.ExHeader));
File.WriteAllBytes(args[1], cia.Build());
Console.WriteLine($"template: {new FileInfo(args[1]).Length} bytes");
