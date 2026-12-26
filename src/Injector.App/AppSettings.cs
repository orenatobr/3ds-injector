using System.Text.Json;

namespace Injector.App;

/// <summary>What the app remembers between runs, in the user's application data folder.</summary>
public sealed class AppSettings
{
    /// <summary>The GBA Virtual Console template chosen last time.</summary>
    public string? GbaTemplate { get; set; }

    /// <summary>Folder of the last ROM.</summary>
    public string? RomFolder { get; set; }

    /// <summary>Folder of the last output file.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>Folder of the user's cartridge label pictures.</summary>
    public string? LabelFolder { get; set; }

    /// <summary>Last mode: <c>gba</c> or <c>n64</c>.</summary>
    public string Mode { get; set; } = "gba";

    /// <summary>The folder of the app's own data.</summary>
    public static string Folder { get; } =
        Environment.GetEnvironmentVariable("INJECTOR_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NewerSuperUltimateInjector");

    private static string File_ => Path.Combine(Folder, "settings.json");

    /// <summary>Loads the settings; a missing or damaged file gives the defaults.</summary>
    public static AppSettings Load()
    {
        try { return JsonSerializer.Deserialize<AppSettings>(System.IO.File.ReadAllText(File_)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>Saves the settings; failure to do so is not worth bothering the user about.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
            System.IO.File.WriteAllText(File_, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
