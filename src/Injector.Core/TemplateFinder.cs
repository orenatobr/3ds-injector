namespace Injector.Core;

/// <summary>Looks for a usable GBA Virtual Console CIA in the folders where people keep their CIAs, so that nobody has to browse for one.</summary>
public static class TemplateFinder
{
    private const long MinBytes = 1 << 20, MaxBytes = 40 << 20;
    private const int MaxChecked = 12;

    /// <summary>
    /// Returns the first CIA under <paramref name="roots"/> that passes <see cref="Injection.InspectTemplate"/>, or <c>null</c>.
    /// Only files with "gba" in their path are looked at (the dumps of GBA titles are filed that way), smallest first, and at most a
    /// dozen are read, so the search stays quick.
    /// </summary>
    public static string? Find(IEnumerable<string> roots, int depth = 3)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = depth, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        var candidates = new List<FileInfo>();
        foreach (var root in roots.Where(Directory.Exists))
        {
            try
            {
                foreach (var f in new DirectoryInfo(root).EnumerateFiles("*.cia", options))
                    if (f.Length is >= MinBytes and <= MaxBytes && f.FullName.Contains("gba", StringComparison.OrdinalIgnoreCase)) candidates.Add(f);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        foreach (var f in candidates.OrderBy(f => f.Length).Take(MaxChecked))
        {
            // a Virtual Console GBA title has an AGB- product code; anything else in a folder is not what the user keeps there
            try { if (Injection.InspectTemplate(f.FullName).Contains("(AGB-", StringComparison.Ordinal)) return f.FullName; }
            catch (Formats.InjectorException) { }
        }
        return null;
    }

    /// <summary>The folders searched on the user's computer.</summary>
    public static IEnumerable<string> DefaultRoots()
    {
        foreach (var f in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory })
            yield return Environment.GetFolderPath(f);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }
}
