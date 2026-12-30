using System.Text;
using Injector.Core.Formats;

namespace Injector.Core.Nds;

/// <summary>What to change in the forwarder template.</summary>
public sealed class NdsOptions
{
    /// <summary>20-bit unique part of the title ID.</summary>
    public required uint UniqueId { get; init; }

    /// <summary>Name of the game (used for the ExeFS name).</summary>
    public required string Title { get; init; }

    /// <summary>The four character game code of the ROM, for the product code.</summary>
    public required string GameCode { get; init; }

    /// <summary>Where the ROM is on the SD card, as <see cref="NdsInjector.LaunchPath"/> writes it.</summary>
    public required string LaunchPath { get; init; }

    /// <summary>Replacement SMDH; <c>null</c> keeps the template's.</summary>
    public byte[]? Smdh { get; init; }

    /// <summary>Replacement banner; <c>null</c> keeps the template's.</summary>
    public byte[]? Banner { get; init; }
}

/// <summary>
/// Makes the CIA that starts a DS game from the HOME Menu. A DS game runs in the console's DS mode, which cannot read anything
/// inside a CIA, so the CIA does not hold the ROM: it is a small forwarder (the stub of YANBF, see <c>nds/build.sh</c>) that
/// tells nds-bootstrap which file of the SD card to start.
/// </summary>
public static class NdsInjector
{
    /// <summary>The forwarder template that ships with the app.</summary>
    public static byte[] BuiltInTemplate() => Art.Banner.Resource("nds-template.cia");

    /// <summary>Builds the CIA from the built-in template.</summary>
    public static byte[] Inject(NdsOptions o) => Inject(BuiltInTemplate(), o);

    /// <summary>Builds the CIA.</summary>
    /// <param name="templateCia">The forwarder template.</param>
    /// <param name="o">What to change.</param>
    /// <exception cref="InjectorException">The template cannot be used.</exception>
    public static byte[] Inject(byte[] templateCia, NdsOptions o)
    {
        var cia = Cia.Parse(templateCia);
        var ncch = Ncch.Parse(cia.Content);
        // no newline at the end: nds-bootstrap would take it as part of the file name
        ncch.RomFs = RomFsBuilder.Build([("path.txt", Encoding.UTF8.GetBytes(o.LaunchPath))]);
        if (o.Smdh is { } smdh) ncch.ExeFs.Set("icon", smdh);
        if (o.Banner is { } banner) ncch.ExeFs.Set("banner", banner);
        var tid = ncch.Retitle(o.UniqueId, o.Title);
        ncch.ProductCode = "CTR-H-" + new string(o.GameCode.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : 'A').ToArray());

        cia.Content = ncch.Build();
        cia.Seal(tid, TitleIds.SaveDataSize(ncch.ExHeader));
        if (o.Smdh is { } s) cia.SetSmdh(s);
        return cia.Build();
    }

    /// <summary><c>sd:/folder/file</c>, the line the forwarder hands to nds-bootstrap.</summary>
    /// <param name="folder">Folder of the SD card that holds the ROM, such as <c>/roms/nds</c>.</param>
    /// <param name="fileName">File name of the ROM, exactly as it is on the SD card.</param>
    /// <exception cref="InjectorException">The SD card cannot hold such a path.</exception>
    public static string LaunchPath(string folder, string fileName)
    {
        folder = folder.Trim().Replace('\\', '/');
        if (folder.StartsWith("sd:", StringComparison.OrdinalIgnoreCase)) folder = folder[3..];
        var parts = folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Append(fileName).ToArray();
        if (parts.Any(p => p.Any(c => c < ' ' || "\\/:*?\"<>|".Contains(c))))
            throw new InjectorException("The SD card cannot hold a folder or file name with \\ : * ? \" < > | in it: rename the ROM or the folder.");
        // macOS can hand out decomposed names; the FAT card holds them composed
        return "sd:/" + string.Join('/', parts).Normalize(NormalizationForm.FormC);
    }
}
