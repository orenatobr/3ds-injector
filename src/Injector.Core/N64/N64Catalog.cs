// Generated from the ROMs and CIAs the author had already installed (see the README). The key is CRC1 and CRC2 of the ROM header.
namespace Injector.Core.N64;

/// <summary>Games installed before this app existed: keeping their title IDs makes a new CIA replace the old title in place.</summary>
public static class N64Catalog
{
    /// <summary>Known dumps by header CRC.</summary>
    public static readonly IReadOnlyDictionary<ulong, (uint UniqueId, string Title, int Year)> Known = new Dictionary<ulong, (uint, string, int)>
    {
        [0x635A2BFF8B022326] = (0xF7700, "Super Mario 64", 1996),
        [0xCD7559ACB26CF5AE] = (0xF7701, "Banjo-Kazooie", 1998),
        [0xC2E9AA9A475D70AA] = (0xF7702, "Banjo-Tooie", 2000),
        [0xF568D51E7E49BA1E] = (0xF7703, "Bomberman 64", 1997),
        [0x4BCDFF47AAA3AF8F] = (0xF7704, "Castlevania", 1999),
        [0x1CC0633887388926] = (0xF7705, "Castlevania: Legacy of Darkness", 1999),
        [0x30C7AC507704072D] = (0xF7706, "Conker's Bad Fur Day", 2001),
        [0xE402430DD2FCFC9D] = (0xF7707, "Diddy Kong Racing", 1997),
        [0xEC58EABFAD7C7169] = (0xF7708, "Donkey Kong 64", 1999),
        [0xDF5741919EB5123D] = (0xF7709, "Earthworm Jim 3D", 1999),
        [0xB30ED9783003C9F9] = (0xF770A, "F-Zero X", 1998),
        [0xDCBC50D109FD1AA3] = (0xF770B, "GoldenEye 007", 1997),
        [0x8A6009B694ACE150] = (0xF770C, "Jet Force Gemini", 1999),
        [0xF908CA4C36464327] = (0xF770D, "Killer Instinct Gold", 1996),
        [0x46039FB40337822C] = (0xF770E, "Kirby 64: The Crystal Shards", 2000),
        [0x5354631C03A2DEF0] = (0xF770F, "The Legend of Zelda: Majora's Mask", 2000),
        [0x693BA2AEB7F14E9F] = (0xF7710, "The Legend of Zelda: Ocarina of Time", 1998),
        [0x3E5055B62E92DA52] = (0xF7711, "Mario Kart 64", 1997),
        [0xBFA526B40691E430] = (0xF7712, "Mischief Makers", 1997),
        [0x0ADAECA7B17F9795] = (0xF7713, "Ogre Battle 64: Person of Lordly Caliber", 2000),
        [0x65EEE53AED7D733C] = (0xF7714, "Paper Mario", 2001),
        [0xCA12B54771FA4EE4] = (0xF7715, "Pokémon Snap", 1999),
        [0x9C8FB2FA9B84A09B] = (0xF7716, "Pokémon Stadium", 2000),
        [0x03571182892FD06D] = (0xF7717, "Pokémon Stadium 2", 2001),
        [0xBA780BA00F21DB34] = (0xF7718, "Star Fox 64", 1997),
        [0x2F700DCD176CC5C9] = (0xF7719, "Turok: Dinosaur Hunter", 1997),
        [0x2388984CDA7B3CC5] = (0xF771A, "Turok: Rage Wars", 1999),
        [0xE0B92B94B9A7E025] = (0xF771B, "Turok 2: Seeds of Evil", 1998),
        [0x89A579F1667E97EF] = (0xF771C, "Turok 3: Shadow of Oblivion", 2000),
        [0x2337D8E86B8E7CEC] = (0xF771D, "Yoshi's Story", 1998),
        [0x41F2B98FB458B466] = (0xF771E, "Perfect Dark", 2000),
    };

    /// <summary>
    /// Canonical ROM file names by header CRC. The name of the ROM inside the CIA's RomFS decides the save file and
    /// <c>games/&lt;ROM&gt;.txt</c> on the SD card, so known games keep the names of the CIAs already installed.
    /// </summary>
    public static readonly IReadOnlyDictionary<ulong, string> RomNames = new Dictionary<ulong, string>
    {
        [0x635A2BFF8B022326] = "Super Mario 64 (USA)",
        [0xCD7559ACB26CF5AE] = "Banjo-Kazooie (USA) (Rev 1)",
        [0xC2E9AA9A475D70AA] = "Banjo-Tooie (USA)",
        [0xF568D51E7E49BA1E] = "Bomberman 64 (USA)",
        [0x4BCDFF47AAA3AF8F] = "Castlevania (USA) (Rev 2)",
        [0x1CC0633887388926] = "Castlevania - Legacy of Darkness (USA)",
        [0x30C7AC507704072D] = "Conker's Bad Fur Day (USA)",
        [0xE402430DD2FCFC9D] = "Diddy Kong Racing (USA) (En,Fr) (Rev 1)",
        [0xEC58EABFAD7C7169] = "Donkey Kong 64 (USA)",
        [0xDF5741919EB5123D] = "Earthworm Jim 3D (USA)",
        [0xB30ED9783003C9F9] = "F-Zero X (USA)",
        [0xDCBC50D109FD1AA3] = "GoldenEye 007 (USA)",
        [0x8A6009B694ACE150] = "Jet Force Gemini (USA)",
        [0xF908CA4C36464327] = "Killer Instinct Gold (USA) (Rev 2)",
        [0x46039FB40337822C] = "Kirby 64 - The Crystal Shards (USA)",
        [0x5354631C03A2DEF0] = "Legend of Zelda, The - Majora's Mask (USA)",
        [0x693BA2AEB7F14E9F] = "Legend of Zelda, The - Ocarina of Time (USA) (Rev 2)",
        [0x3E5055B62E92DA52] = "Mario Kart 64 (USA)",
        [0xBFA526B40691E430] = "Mischief Makers (USA) (Rev 1)",
        [0x0ADAECA7B17F9795] = "Ogre Battle 64 - Person of Lordly Caliber (USA) (Rev 1)",
        [0x65EEE53AED7D733C] = "Paper Mario (USA)",
        [0xCA12B54771FA4EE4] = "Pokemon Snap (USA)",
        [0x9C8FB2FA9B84A09B] = "Pokemon Stadium (USA) (Rev 2)",
        [0x03571182892FD06D] = "Pokemon Stadium 2 (USA)",
        [0xBA780BA00F21DB34] = "Star Fox 64 (USA) (Rev 1)",
        [0x2F700DCD176CC5C9] = "Turok - Dinosaur Hunter (USA) (Rev 2)",
        [0x2388984CDA7B3CC5] = "Turok - Rage Wars (USA) (Rev 1)",
        [0xE0B92B94B9A7E025] = "Turok 2 - Seeds of Evil (USA) (Rev 1)",
        [0x89A579F1667E97EF] = "Turok 3 - Shadow of Oblivion (USA)",
        [0x2337D8E86B8E7CEC] = "Yoshi's Story (USA) (En,Ja)",
        [0x41F2B98FB458B466] = "Perfect Dark (USA) (Rev 1)",
    };

    /// <summary>Per-game replacements for keys of <see cref="N64Settings.Recommended"/>, by header CRC.</summary>
    public static readonly IReadOnlyDictionary<ulong, IReadOnlyDictionary<string, string>> SettingsOverrides = new Dictionary<ulong, IReadOnlyDictionary<string, string>>
    {
        // Pokemon Stadium 2: ctr64's compatibility measurements used frameskip=0 for this game.
        [0x03571182892FD06D] = new Dictionary<string, string> { ["frameskip"] = "0" },
    };

    /// <summary>Games whose border crop is off from the first run, by header CRC: Pokemon Stadium 2 and Perfect Dark.</summary>
    public static readonly IReadOnlySet<ulong> NoCrop = new HashSet<ulong> { 0x03571182892FD06D, 0x41F2B98FB458B466 };
}
