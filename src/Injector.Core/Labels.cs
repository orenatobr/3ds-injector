using System.Text.RegularExpressions;

namespace Injector.Core;

/// <summary>Finds the label picture of a game in a folder the user keeps (for example a pack of cartridge labels).</summary>
public static partial class Labels
{
    private static readonly string[] Extensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];
    private const int MaxFiles = 50_000, MaxDepth = 3, MinPartial = 8;
    private const long MaxBytes = 8 << 20;

    /// <summary>
    /// The picture in <paramref name="folder"/> (subfolders up to three levels deep) whose name matches the ROM's, or <c>null</c>.
    /// An identical name wins, then the same name ignoring case, region tags and punctuation, then a name that contains the other
    /// (so "Super Mario 64 DS" finds "Super Mario 64"; the shorter name must be long and most of the longer one).
    /// </summary>
    public static string? Find(string folder, string romFileStem)
    {
        if (!Directory.Exists(folder)) return null;
        var wanted = Normalize(romFileStem);
        if (wanted.Length == 0) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = MaxDepth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.Hidden };
        string? best = null;
        var bestScore = 0;
        var seen = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
            {
                if (++seen > MaxFiles) break;
                if (!Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;
                var stem = Path.GetFileNameWithoutExtension(file);
                var score = Score(romFileStem, wanted, stem);
                if (score <= bestScore) continue;
                if (new FileInfo(file).Length > MaxBytes) continue;
                (best, bestScore) = (file, score);
                if (score == 3) break;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return best;
    }

    private static int Score(string rom, string wanted, string stem)
    {
        if (string.Equals(stem, rom, StringComparison.OrdinalIgnoreCase)) return 3;
        var n = Normalize(stem);
        if (n.Length == 0) return 0;
        if (n == wanted) return 2;
        // One name inside the other counts only when it is long enough and most of the other: "Mario" must not take "Super Mario Bros Deluxe".
        var (shorter, longer) = n.Length <= wanted.Length ? (n, wanted) : (wanted, n);
        return shorter.Length >= MinPartial && shorter.Length * 10 >= longer.Length * 6 && longer.Contains(shorter, StringComparison.Ordinal) ? 1 : 0;
    }

    /// <summary>Lower case letters and digits only, without the tags in brackets.</summary>
    internal static string Normalize(string name) => NotAlphanumeric().Replace(Tags().Replace(name, ""), "").ToLowerInvariant();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[^\p{L}\p{N}]")]
    private static partial Regex NotAlphanumeric();
}
