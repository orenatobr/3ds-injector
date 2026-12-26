#:project ../src/Injector.Core/Injector.Core.csproj
#:property TreatWarningsAsErrors=false
#:property PublishAot=false
#:property NuGetAudit=false
// Turns any CIA built from the patched ctr64 into the template the app embeds: the RomFS keeps only settings.txt and the
// banner is dropped (the app always writes its own banner). The icon stays as a placeholder: pass a third CIA (an older
// template) to take the icon from it, so that the icon of a game CIA never reaches the template.
//   dotnet run tools/make-template.cs <ctr64 single-game.cia> <out template.cia> [icon-from.cia]
using System.Text;
using Injector.Core.Formats;
using Injector.Core.N64;

var cia = Cia.Parse(File.ReadAllBytes(args[0]));
var ncch = Ncch.Parse(cia.Content);
ncch.RomFs = RomFsBuilder.Build([("settings.txt", Encoding.UTF8.GetBytes(N64Settings.Build()))]);
ncch.ExeFs.Files.RemoveAll(f => f.Name == "banner");
if (args.Length > 2)
{
    var smdh = Ncch.Parse(Cia.Parse(File.ReadAllBytes(args[2])).Content).ExeFs.Get("icon");
    ncch.ExeFs.Set("icon", smdh);
    cia.SetSmdh(smdh);
}
Array.Clear(ncch.ExHeader, 0, 8);
"ctr64"u8.CopyTo(ncch.ExHeader);
// build.sh's CIA has no RomFS and no 178 MB mode, so makerom marks it "NotUseRomFS" (bit 0 of 0x24F; 0x64F in the descriptor) and
// sets the system mode extension to 1 (low nibble of 0x20D; 0x60D). The console-tested CIAs have the bit clear and the nibble at 2.
foreach (var o in new[] { 0x24F, 0x64F }) ncch.ExHeader[o] &= 0xFE;
foreach (var o in new[] { 0x20D, 0x60D }) ncch.ExHeader[o] = (byte)((ncch.ExHeader[o] & 0xF0) | 2);
// the same for the NCCH flags: without a RomFS makerom writes content type 2 (executable) and sets "NoMountRomFS" (flags[7] bit 1),
// and a game CIA must mount its RomFS: content type 3 (executable and data), flag clear, as in the tested CIAs.
ncch.Header[0x18D] |= 1;
ncch.Header[0x18F] &= 0xFD;
cia.Content = ncch.Build();
cia.Seal(cia.TitleId, TitleIds.SaveDataSize(ncch.ExHeader));
File.WriteAllBytes(args[1], cia.Build());
Console.WriteLine($"template: {new FileInfo(args[1]).Length} bytes");
