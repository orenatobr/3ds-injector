using System.Text;
using Injector.Core.Formats;
using Injector.Core.N64;
using Xunit;

namespace Injector.Tests;

public class N64RefTests
{
    [RefFact]
    public void Reinjecting_the_rom_into_a_console_tested_cia_reproduces_it_exactly()
    {
        var raw = File.ReadAllBytes(Ref.Glob("cias", "*Super Mario 64*"));
        var files = RomFsBuilder.Read(Ncch.Parse(Cia.Parse(raw).Content).RomFs);
        var rom = files.Single(f => f.Path.StartsWith("game/")).Data;
        var settings = Encoding.UTF8.GetString(files.Single(f => f.Path == "settings.txt").Data);
        var built = N64Injector.Inject(raw, rom, new N64Options { UniqueId = 0xF7700, Title = "Super Mario 64", RomName = "Super Mario 64 (USA)", Settings = settings });
        Assert.Equal(raw.Length, built.Length);
        var a = Cia.Parse(raw); var b = Cia.Parse(built);
        Assert.Equal(a.Tmd, b.Tmd);
        var na = Ncch.Parse(a.Content); var nb = Ncch.Parse(b.Content);
        Assert.Equal(na.ExHeader, nb.ExHeader);
        Assert.Equal(na.Header, nb.Header);
        Assert.Equal(na.RomFs, nb.RomFs);
        Assert.Equal(raw, built);
    }

    [RefFact]
    public void Big_memory_flips_only_the_system_mode_bytes_of_the_exheader()
    {
        var raw = File.ReadAllBytes(Ref.Glob("cias", "*Super Mario 64*"));
        var files = RomFsBuilder.Read(Ncch.Parse(Cia.Parse(raw).Content).RomFs);
        var rom = files.Single(f => f.Path.StartsWith("game/")).Data;
        var opts = (bool big) => new N64Options { UniqueId = 0xF7700, Title = "Super Mario 64", RomName = "Super Mario 64 (USA)", BigMemory = big };
        var small = Ncch.Parse(Cia.Parse(N64Injector.Inject(raw, rom, opts(false))).Content).ExHeader;
        var large = Ncch.Parse(Cia.Parse(N64Injector.Inject(raw, rom, opts(true))).Content).ExHeader;
        Assert.Equal([0x20D, 0x60D], Enumerable.Range(0, small.Length).Where(i => small[i] != large[i]).ToArray());
        Assert.Equal(1, small[0x20D]);
        Assert.Equal(2, large[0x20D]);
    }
}
