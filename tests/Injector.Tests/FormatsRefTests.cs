using Injector.Core.Formats;
using Xunit;

namespace Injector.Tests;

public class FormatsRefTests
{
    [RefFact]
    public void RomFs_rebuild_matches_makerom_byte_for_byte()
    {
        var cia = Cia.Parse(File.ReadAllBytes(Ref.Glob("cias", "*Super Mario 64*")));
        var ncch = Ncch.Parse(cia.Content);
        var files = RomFsBuilder.Read(ncch.RomFs);
        Assert.Equal(["settings.txt", "game/Super Mario 64 (USA).z64"], files.Select(f => f.Path).ToArray());
        Assert.Equal(ncch.RomFs, RomFsBuilder.Build(files));
    }

    [RefFact]
    public void Gba_template_roundtrips_exactly()
    {
        var raw = File.ReadAllBytes(Ref.Path_("gbaref/castlevania.cia"));
        var cia = Cia.Parse(raw);
        var ncch = Ncch.Parse(cia.Content);
        Assert.Equal(cia.Content, ncch.Build());
        Assert.Equal(raw, cia.Build());
    }

    [RefFact]
    public void N64_cia_roundtrips_exactly()
    {
        var raw = File.ReadAllBytes(Ref.Glob("cias", "*Super Mario 64*"));
        var cia = Cia.Parse(raw);
        Assert.Equal(cia.Content, Ncch.Parse(cia.Content).Build());
        Assert.Equal(raw, cia.Build());
    }
}
