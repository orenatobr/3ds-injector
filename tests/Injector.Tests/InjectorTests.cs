using System.Text;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using Xunit;

namespace Injector.Tests;

public class GbaRomTests
{
    [Theory]
    [InlineData("SRAM_V113", GbaSave.Sram)]
    [InlineData("SRAM_F_V102", GbaSave.Sram)]
    [InlineData("FLASH1M_V103", GbaSave.Flash1MMacronix)]
    [InlineData("FLASH512_V131", GbaSave.Flash512Sst)]
    [InlineData("FLASH512_V121", GbaSave.Flash512Atmel)]
    [InlineData("FLASH_V126", GbaSave.Flash512Atmel)]
    [InlineData("EEPROM_V124", GbaSave.Eeprom8K)]
    [InlineData("EEPROM_V126", GbaSave.Eeprom8KAlt)]
    public void Save_type_comes_from_the_library_string(string lib, GbaSave expected) =>
        Assert.Equal(expected, GbaRomInfo.Read(Fixtures.GbaRom(2 << 20, libs: lib)).Save);

    [Fact]
    public void Rtc_picks_the_rtc_variant_and_no_library_means_no_save()
    {
        Assert.Equal(GbaSave.Flash1MMacronixRtc, GbaRomInfo.Read(Fixtures.GbaRom(2 << 20, libs: ["FLASH1M_V103", "SIIRTC_V001"])).Save);
        Assert.True(GbaRomInfo.Read(Fixtures.GbaRom(2 << 20, libs: "SIIRTC_V001")).HasRtc);
        var none = GbaRomInfo.Read(Fixtures.GbaRom(2 << 20));
        Assert.Equal(GbaSave.None, none.Save);
        Assert.False(none.SaveSizeIsGuess);
        Assert.True(GbaRomInfo.Read(Fixtures.GbaRom(2 << 20, libs: "EEPROM_V124")).SaveSizeIsGuess);
    }

    [Fact]
    public void Header_fields_are_read_and_non_roms_rejected()
    {
        var info = GbaRomInfo.Read(Fixtures.GbaRom(1 << 20, "HELLO", "BXYZ"));
        Assert.Equal(("HELLO", "BXYZ"), (info.Title, info.GameCode));
        Assert.Throws<InjectorException>(() => GbaRomInfo.Read(new byte[100]));
        Assert.Throws<InjectorException>(() => GbaRomInfo.Read(new byte[1 << 20]));
        Assert.Throws<InjectorException>(() => GbaRomInfo.Read(Fixtures.GbaRom((32 << 20) + 4)));
    }

    [Theory]
    [InlineData(1, 1 << 20)] [InlineData(1 << 20, 1 << 20)] [InlineData((1 << 20) + 1, 2 << 20)] [InlineData(8 << 20, 8 << 20)] [InlineData(17 << 20, 32 << 20)]
    public void Padded_size_is_the_next_power_of_two_of_at_least_one_mib(int len, int padded) => Assert.Equal(padded, GbaRomInfo.PaddedSize(len));
}

public class GbaInjectorTests
{
    private static (Cia Cia, Ncch Ncch, byte[] Code) Result(byte[] raw)
    {
        var c = Cia.Parse(raw);
        var n = Ncch.Parse(c.Content);
        Verify.Ncch(c.Content);
        Verify.Tmd(raw, c.Tmd, c.Content);
        return (c, n, n.ExeFs.Get(".code"));
    }

    [Fact]
    public void Injects_rom_footer_ids_and_keeps_every_hash_valid()
    {
        var rom = Fixtures.GbaRom(2 << 20, "MYGAME", "AZ9E", "SRAM_V113");
        rom[0x1234] = 0x42;
        var (cia, ncch, code) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), rom, new GbaOptions { UniqueId = 0x4AB12 }));
        Assert.Equal(rom, code[..rom.Length]);
        Assert.Equal((2 << 20) + 864, code.Length);
        var f = code.Length - 864;
        Assert.Equal((uint)(2 << 20), Bin.U32(code, f + 4));
        Assert.Equal((byte)GbaSave.Sram, code[f + 8]);
        Assert.Equal((uint)(2 << 20), Bin.U32(code, f + 824));
        Assert.Equal((uint)(2 << 20), Bin.U32(code, f + 836));
        Assert.Equal(new byte[] { 0x20, 0x00 }, code[(f + 858)..(f + 860)]);
        Assert.Equal(0x0004000004AB1200UL, cia.TitleId);
        Assert.Equal(0x0004000004AB1200UL, ncch.ProgramId);
        Assert.Equal(0x0004000004AB1200UL, Bin.U64(ncch.ExHeader, 0x1C8));
        Assert.Equal("AGB-P-AZ9E", ncch.ProductCode);
    }

    [Fact]
    public void Roms_below_one_mib_are_padded_and_large_ones_get_the_matching_footer()
    {
        var small = Fixtures.GbaRom(0x4000);
        var (_, _, code) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), small, new GbaOptions { UniqueId = 1 }));
        Assert.Equal((1 << 20) + 864, code.Length);
        var big = Fixtures.GbaRom(24 << 20);
        (_, _, code) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), big, new GbaOptions { UniqueId = 1 }));
        Assert.Equal((32 << 20) + 864, code.Length);
        var f = code.Length - 864;
        Assert.Equal(0x02000000u, Bin.U32(code, f + 4));
        Assert.Equal(new byte[] { 0x00, 0x02 }, code[(f + 858)..(f + 860)]);
    }

    [Fact]
    public void One_mbit_flash_asks_for_the_larger_save_data_and_the_override_wins_over_detection()
    {
        var rom = Fixtures.GbaRom(2 << 20, libs: "FLASH1M_V103");
        var (cia, ncch, code) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), rom, new GbaOptions { UniqueId = 2 }));
        Assert.Equal(new byte[] { 4, 4 }, ncch.ExHeader[0x1C1..0x1C3]);
        Assert.Equal(TitleIds.SaveDataSize(ncch.ExHeader), Bin.U32(cia.Tmd, Cia.BodyStart(cia.Tmd) + 0x5A));
        (_, _, code) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), rom, new GbaOptions { UniqueId = 2, Save = GbaSave.Eeprom64K }));
        Assert.Equal((byte)GbaSave.Eeprom64K, code[code.Length - 864 + 8]);
    }

    [Fact]
    public void Icon_banner_version_and_product_code_are_applied()
    {
        var smdh = Smdh.Build(Fixtures.Smdh(), "Name", "Long", "Pub", null);
        var banner = Encoding.ASCII.GetBytes("CBMD-new-banner");
        var (cia, ncch, _) = Result(GbaInjector.Inject(Fixtures.GbaTemplate(), Fixtures.GbaRom(1 << 20, code: "q?!#"),
            new GbaOptions { UniqueId = 3, Smdh = smdh, Banner = banner, Version = 0x0042 }));
        Assert.Equal(smdh, ncch.ExeFs.Get("icon"));
        Assert.Equal(banner, ncch.ExeFs.Get("banner"));
        Assert.Equal(smdh, cia.Meta[0x400..(0x400 + Cia.SmdhSize)]);
        Assert.Equal((ushort)0x42, Bin.U16Be(cia.Tmd, Cia.BodyStart(cia.Tmd) + 0x9C));
        Assert.Equal("AGB-P-XXXX", ncch.ProductCode);
    }

    [Fact]
    public void Unusable_templates_and_ids_are_refused_with_a_message()
    {
        var rom = Fixtures.GbaRom(1 << 20);
        Assert.Contains("encrypted", Assert.Throws<InjectorException>(() => GbaInjector.Inject(Fixtures.GbaTemplate(encrypted: true), rom, new GbaOptions { UniqueId = 1 })).Message);
        Assert.Contains("not a GBA", Assert.Throws<InjectorException>(() => GbaInjector.Inject(N64Injector.BuiltInTemplate(), rom, new GbaOptions { UniqueId = 1 })).Message);
        Assert.Throws<InjectorException>(() => GbaInjector.Inject(Fixtures.GbaTemplate(), rom, new GbaOptions { UniqueId = 0x100000 }));
        Assert.Throws<InjectorException>(() => GbaInjector.Inject([1, 2, 3], rom, new GbaOptions { UniqueId = 1 }));
    }
}

public class N64InjectorTests
{
    private static N64Options Opts(uint id = 0xF7A01, bool big = false) => new() { UniqueId = id, Title = "Test Game: Édition", RomName = "Test Game (USA)", BigMemory = big };

    [Fact]
    public void The_built_in_template_is_a_valid_ctr64_cia_with_a_settings_only_romfs()
    {
        var t = Cia.Parse(N64Injector.BuiltInTemplate());
        var n = Ncch.Parse(t.Content);
        Verify.Ncch(t.Content);
        Assert.Equal(["settings.txt"], RomFsBuilder.Read(n.RomFs).Select(f => f.Path).ToArray());
        Assert.Equal([".code", "icon", "logo"], n.ExeFs.Files.Select(f => f.Name).ToArray());   // no banner: the app always brings the Virtual Console one
    }

    [Fact]
    public void The_template_carries_the_shipped_ctr64_build_and_no_game_art()
    {
        var n = Ncch.Parse(Cia.Parse(N64Injector.BuiltInTemplate()).Content);
        Assert.Equal("529b2e655cb9e668be772a6703447d01d3aa45f145540ba3181a3a5817ad82b6",
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(n.ExeFs.Get(".code"))));
        Assert.Equal("cadbec80b23f82aa98c7fe6de9c28186555e78b1b3045cf53b5f20f9ec44e490",
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(n.ExeFs.Get("icon"))));
        Assert.Equal("62a5a1f9091aefb46b52e31fbeca2fdba9a99fe2473237e21e35b8d2e5659dff",
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(n.ExeFs.Get("logo"))));
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);                 // 178 MB, as in the console-tested CIAs
        Assert.Equal(0, n.ExHeader[0x24F] & 1);                   // the "NotUseRomFS" bit stays clear: the game lives in the RomFS
        Assert.Equal(new byte[] { 3, 0, 5 }, n.Header[0x18D..0x190]);  // content type executable + data, the RomFS is mounted
    }

    [Fact]
    public void Injects_the_rom_settings_and_ids_and_keeps_every_hash_valid()
    {
        var rom = Fixtures.N64Rom(0x8000);
        var raw = N64Injector.Inject(rom, Opts());
        var cia = Cia.Parse(raw);
        var ncch = Ncch.Parse(cia.Content);
        Verify.Ncch(cia.Content);
        Verify.Tmd(raw, cia.Tmd, cia.Content);
        var files = RomFsBuilder.Read(ncch.RomFs).ToDictionary(f => f.Path, f => f.Data);
        Assert.Equal(rom, files["game/Test Game (USA).z64"]);
        Assert.Equal(N64Settings.Build(), Encoding.UTF8.GetString(files["settings.txt"]));
        Assert.Equal(TitleIds.Make(0x0004000000000000, 0xF7A01), cia.TitleId);
        Assert.Equal("CTR-P-NA01", ncch.ProductCode);
        Assert.Equal("Test Gam", Encoding.ASCII.GetString(ncch.ExHeader, 0, 8));
    }

    [Fact]
    public void Other_byte_orders_are_converted_to_big_endian()
    {
        var z64 = Fixtures.N64Rom();
        var v64 = (byte[])z64.Clone();
        for (var i = 0; i < v64.Length; i += 2) (v64[i], v64[i + 1]) = (v64[i + 1], v64[i]);
        var n64 = (byte[])z64.Clone();
        for (var i = 0; i < n64.Length; i += 4) Array.Reverse(n64, i, 4);
        Assert.Equal(z64, N64RomInfo.ToBigEndian(v64));
        Assert.Equal(z64, N64RomInfo.ToBigEndian(n64));
        Assert.Equal(z64, N64RomInfo.ToBigEndian(z64));
        Assert.Equal(("TEST GAME", 0x1122334455667788UL), (N64RomInfo.Read(z64).InternalName, N64RomInfo.Read(z64).Crc));
        Assert.Throws<InjectorException>(() => N64RomInfo.ToBigEndian(new byte[0x2000]));
        Assert.Throws<InjectorException>(() => N64RomInfo.ToBigEndian(new byte[10]));
    }

    [Fact]
    public void Big_memory_and_custom_settings_and_unsafe_names_are_handled()
    {
        var raw = N64Injector.Inject(Fixtures.N64Rom(), new N64Options { UniqueId = 5, Title = "t", RomName = "a/b:c*d?", BigMemory = true, Settings = "frameskip=0\n" });
        var n = Ncch.Parse(Cia.Parse(raw).Content);
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);
        var files = RomFsBuilder.Read(n.RomFs);
        Assert.Contains(files, f => f.Path == "game/a_b_c_d_.z64");
        Assert.Equal("frameskip=0\n", Encoding.UTF8.GetString(files.Single(f => f.Path == "settings.txt").Data));
        Assert.Equal("game", N64Injector.SafeName("  .. "));
        Assert.Equal(120, N64Injector.SafeName(new string('x', 300)).Length);
    }

    [Fact]
    public void Settings_overrides_replace_or_append_keys()
    {
        var s = N64Settings.Build(new Dictionary<string, string> { ["frameskip"] = "0", ["new_key"] = "1" });
        Assert.Contains("frameskip=0\n", s);
        Assert.DoesNotContain("frameskip=4", s);
        Assert.EndsWith("new_key=1\n", s);
        Assert.Contains("wide_mode=1\n", s);
    }

    [Fact]
    public void Stadium2_gets_frame_skip_off()
    {
        var rom = Fixtures.N64Rom();
        Bin.Put64Be(rom, 0x10, 0x03571182892FD06D);
        var raw = N64Injector.Inject(rom, Opts());
        var files = RomFsBuilder.Read(Ncch.Parse(Cia.Parse(raw).Content).RomFs);
        var settings = Encoding.UTF8.GetString(files.Single(f => f.Path == "settings.txt").Data);
        Assert.Contains("frameskip=0\n", settings);
        Assert.DoesNotContain("frameskip=4", settings);
    }

    [Theory]
    [InlineData(0x03571182892FD06DUL, true)]   // Pokemon Stadium 2
    [InlineData(0x41F2B98FB458B466UL, true)]   // Perfect Dark
    [InlineData(0x1122334455667788UL, false)]  // the ordinary synthetic ROM
    public void Only_Stadium2_and_Perfect_Dark_carry_the_nocrop_marker(ulong crc, bool marked)
    {
        var rom = Fixtures.N64Rom();
        Bin.Put64Be(rom, 0x10, crc);
        var files = RomFsBuilder.Read(Ncch.Parse(Cia.Parse(N64Injector.Inject(rom, Opts())).Content).RomFs);
        var mark = files.Where(f => f.Path == "nocrop").ToArray();
        Assert.Equal(marked, mark.Length == 1);
        if (marked) Assert.Equal("1\n", Encoding.UTF8.GetString(mark[0].Data));
    }

    [Fact]
    public void Title_id_must_fit_20_bits()
    {
        Assert.Throws<InjectorException>(() => N64Injector.Inject(Fixtures.N64Rom(), Opts(0x100000)));
    }
}
