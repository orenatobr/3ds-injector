using Xunit;

namespace Injector.Tests;

/// <summary>Finds the optional <c>_ref</c> folder of real console-validated files (never committed).</summary>
public static class Ref
{
    public static readonly string? Dir = Find();

    private static string? Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "_ref", "cias"))) return Path.Combine(d.FullName, "_ref");
        return null;
    }

    public static string Path_(string rel) => Path.Combine(Dir!, rel);

    public static string Glob(string folder, string pattern) => Directory.GetFiles(Path_(folder), pattern).Single();
}

/// <summary>A fact that is skipped when the real reference files are absent (CI).</summary>
public sealed class RefFactAttribute : FactAttribute
{
    public RefFactAttribute() { if (Ref.Dir is null) Skip = "no _ref folder with real files"; }
}
