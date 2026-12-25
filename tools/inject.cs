#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Dev helper: dotnet run tools/inject.cs -- n64 <rom> <out.cia> <title> <uniqueIdHex> [picture.png] [bigmem]
using Injector.Core.Art;
using Injector.Core.N64;
using SkiaSharp;

var rom = File.ReadAllBytes(args[1]);
var title = args[3];
SKBitmap pic = args.Length > 5 ? Images.Decode(File.ReadAllBytes(args[5])) : new SKBitmap(320, 240);
var smdh = Smdh.Build(Injector.Core.Formats.Ncch.Parse(Injector.Core.Formats.Cia.Parse(N64Injector.BuiltInTemplate()).Content).ExeFs.Get("icon"), title, title, "Nintendo 64 (ctr64 0.9.6)", Styles.Icon(pic, Styles.ShortLabel(title)));
var banner = Banner.Simple(Styles.BannerPicture(pic, title, "N64")).Build();
var tpl = Environment.GetEnvironmentVariable("INJECT_TEMPLATE") is { Length: > 0 } t ? File.ReadAllBytes(t) : N64Injector.BuiltInTemplate();
var cia = N64Injector.Inject(tpl, rom, new N64Options
{
    UniqueId = Convert.ToUInt32(args[4], 16), Title = title, RomName = Path.GetFileNameWithoutExtension(args[1]),
    BigMemory = args.Contains("bigmem"), Smdh = smdh, Banner = banner,
});
File.WriteAllBytes(args[2], cia);
Console.WriteLine($"{args[2]}: {cia.Length} bytes");
