using Injector.Core;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;

namespace Injector.App;

/// <summary>Checks the engine inside the shipped binary (<c>INJECTOR_SELFTEST=1</c>), with made-up files, so a broken package is caught.</summary>
internal static class SelfTest
{
    public static int RunEngine()
    {
        var failures = 0;
        void Check(string name, Func<bool> test)
        {
            bool ok;
            try { ok = test(); } catch (Exception e) { Console.WriteLine($"[FAIL] {name}: {e.Message}"); failures++; return; }
            Console.WriteLine($"[{(ok ? "ok" : "FAIL")}] {name}");
            if (!ok) failures++;
        }
        var dir = Directory.CreateTempSubdirectory("injector-selftest-").FullName;
        try
        {
            var tpl = Path.Combine(dir, "template.cia");
            File.WriteAllBytes(tpl, Synthetic.GbaTemplate());
            var gbaRom = Path.Combine(dir, "game.gba");
            File.WriteAllBytes(gbaRom, Synthetic.GbaRom(2 << 20, "SELFTEST", "TEST", "SRAM_V113"));
            var n64Rom = Path.Combine(dir, "Game (USA).v64");
            var v64 = Synthetic.N64Rom(0x20000);
            for (var i = 0; i < v64.Length; i += 2) (v64[i], v64[i + 1]) = (v64[i + 1], v64[i]);
            File.WriteAllBytes(n64Rom, v64);

            Check("GBA CIA", () =>
            {
                var r = Injection.RunGba(new GbaRequest { RomPath = gbaRom, TemplatePath = tpl, OutputPath = Path.Combine(dir, "g.cia"), Title = "Self Test", Style = ArtStyle.Simple });
                var cia = Cia.Parse(File.ReadAllBytes(r.Path));
                var code = Ncch.Parse(cia.Content).ExeFs.Get(".code");
                return code.Length == (2 << 20) + 864 && code[code.Length - 864 + 8] == (byte)GbaSave.Sram && cia.TitleId == TitleIds.Make(0x0004000000000000, r.UniqueId);
            });
            Check("N64 CIA", () =>
            {
                var r = Injection.RunN64(new N64Request { RomPath = n64Rom, OutputPath = Path.Combine(dir, "n.cia"), Title = "Self Test" });
                var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
                var rom = RomFsBuilder.Read(n.RomFs).Single(f => f.Path == "game/Game (USA).z64").Data;
                return rom.Length == 0x20000 && Bin.U32Be(rom, 0) == 0x80371240;
            });
            Check("template check refuses the ctr64 CIA", () =>
            {
                try { Injection.InspectGbaTemplate(Path.Combine(dir, "n.cia")); return false; } catch (InjectorException) { return true; }
            });
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILED");
        return failures == 0 ? 0 : 1;
    }
}
