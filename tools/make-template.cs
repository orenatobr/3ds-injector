#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Turns any CIA built from the patched ctr64 into the template the app embeds: the RomFS keeps only settings.txt and the
// banner is dropped (the app always writes the Virtual Console banner of the user's template). The icon stays as a placeholder.
//   dotnet run tools/make-template.cs <ctr64 single-game.cia> <out template.cia>
using System.Text;
using Injector.Core.Formats;
using Injector.Core.N64;

var cia = Cia.Parse(File.ReadAllBytes(args[0]));
var ncch = Ncch.Parse(cia.Content);
ncch.RomFs = RomFsBuilder.Build([("settings.txt", Encoding.UTF8.GetBytes(N64Settings.Build()))]);
ncch.ExeFs.Files.RemoveAll(f => f.Name == "banner");
Array.Clear(ncch.ExHeader, 0, 8);
"ctr64"u8.CopyTo(ncch.ExHeader);
cia.Content = ncch.Build();
cia.Seal(cia.TitleId, TitleIds.SaveDataSize(ncch.ExHeader));
File.WriteAllBytes(args[1], cia.Build());
Console.WriteLine($"template: {new FileInfo(args[1]).Length} bytes");
