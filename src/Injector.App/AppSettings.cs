using System.Text.Json;

namespace Injector.App;

/// <summary>What the app remembers between runs, in the user's application data folder.</summary>
public sealed class AppSettings
{
    /// <summary>Folder of the last ROM.</summary>
    public string? RomFolder { get; set; }

    /// <summary>Folder of the last output file.</summary>
    public string? OutputFolder { get; set; }

    /// <summary>Folder of the user's cartridge label pictures.</summary>
    public string? LabelFolder { get; set; }

    /// <summary>Last mode: <c>gba</c>, <c>n64</c>, <c>nds</c> or <c>gbc</c>.</summary>
    public string Mode { get; set; } = "gba";

    /// <summary>Folder of the SD card where the DS ROMs are.</summary>
    public string SdFolder { get; set; } = "/roms/nds";

    /// <summary>Folder with the console's <c>boot9.bin</c> and <c>movable.sed</c>; empty makes CIAs without the ROM.</summary>
    public string KeysFolder { get; set; } = "";

    /// <summary>The Game Boy Advance Virtual Console CIA to build on; empty uses the app's own base.</summary>
    public string GbaBaseCia { get; set; } = "";
    /// <summary>The Game Boy Color Virtual Console CIA the emulator comes from.</summary>
    public string GbcBase { get; set; } = "";
    /// <summary>The Game Boy Virtual Console CIA the Game Boy mode builds on.</summary>
    public string GbBase { get; set; } = "";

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
