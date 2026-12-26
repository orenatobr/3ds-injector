using System.Text;

namespace Injector.Core.N64;

/// <summary>The per-game settings file of ctr64 (<c>key=value</c> lines; later lines win).</summary>
public static class N64Settings
{
    /// <summary>
    /// The recommended settings: Sharp filter, 4:3 with black sides, no borders, the defaults ctr64's compatibility list was
    /// measured with, and ctr64's default button map (Z on L, C buttons on X and Y).
    /// </summary>
    public const string Recommended =
        "volume=100 audio=1 vru_mode=0 frameskip=4 speed_limit=1 threaded_video=1 threaded_audio=1 debug_info=0 fb_copy=-1 " +
        "fb_emulation=1 remember_blocks=1 fast_compile=0 anti_aliasing=0 wide_mode=1 screen_filter=1 scanlines=0 scanline_dir=0 " +
        "aspect=0 borders=0 profiler=0 dark_mode=1 bottom_screen=0 bottom_game=0 vertical_carousel=0 stick_range=100 swap_dpad=0 " +
        "swap_cstick=0 map_A=A map_B=B map_Z=L map_L=ZL map_R=R map_Start=START map_C-Up=X map_C-Down=none map_C-Left=Y map_C-Right=none";

    /// <summary>Builds the file text: <see cref="Recommended"/> with <paramref name="overrides"/> replacing keys of the same name.</summary>
    public static string Build(IReadOnlyDictionary<string, string>? overrides = null)
    {
        var pairs = Recommended.Split(' ').Select(p => p.Split('=', 2)).ToList();
        foreach (var (k, v) in overrides ?? new Dictionary<string, string>())
        {
            var i = pairs.FindIndex(p => p[0] == k);
            if (i >= 0) pairs[i][1] = v; else pairs.Add([k, v]);
        }
        var sb = new StringBuilder();
        foreach (var p in pairs) sb.Append(p[0]).Append('=').Append(p[1]).Append('\n');
        return sb.ToString();
    }

    /// <summary>The recommended settings for the ROM with this header CRC, including its per-game overrides from the catalog.</summary>
    public static string For(ulong crc) => Build(N64Catalog.SettingsOverrides.GetValueOrDefault(crc));
}
