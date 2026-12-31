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

    /// <summary>Where the ROM is on the SD card, as <see cref="NdsInjector.LaunchPath"/> writes it; unused when the CIA holds the ROM.</summary>
    public string LaunchPath { get; init; } = "";

    /// <summary>Replacement SMDH; <c>null</c> keeps the template's.</summary>
    public byte[]? Smdh { get; init; }

    /// <summary>Replacement banner; <c>null</c> keeps the template's.</summary>
    public byte[]? Banner { get; init; }
}

/// <summary>
/// Makes the CIA that starts a DS game from the HOME Menu. The program in it is a small stub (from YANBF, see <c>nds/build.sh</c>)
/// that tells nds-bootstrap which file of the SD card to start. That file is either a ROM the user keeps on the card
/// (<see cref="Inject(NdsOptions)"/>) or one the CIA brings and installs as part of its own title (<see cref="InjectWithRom(Stream, NdsOptions, Stream, SdKeys, string, string)"/>).
/// The DS mode cannot decrypt the card, so the second way scrambles the ROM with the console's keystream: the console's own
/// encryption undoes it and the installed file is the plain ROM. Such a CIA only works on the console whose keys made it.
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
    public static byte[] Inject(byte[] templateCia, NdsOptions o) =>
        // no newline at the end: nds-bootstrap would take it as part of the file name
        Prepare(templateCia, o, [("path.txt", Encoding.UTF8.GetBytes(o.LaunchPath))]).Build();

    /// <summary>The content index of the ROM: the one of a Download Play child, which nothing opens unless the game itself asks.</summary>
    public const ushort RomContentIndex = 2;

    // above the 1.7.0 of the plain forwarder, so that it installs over it
    private const ushort EmbeddedVersion = 1 << 10 | 8 << 4;

    /// <summary>The forwarder of the SD card that knows where to keep the saves of an installed ROM (see <c>nds/build.sh</c>).</summary>
    public static byte[] SdForwarder() => Art.Banner.Resource("nds-sdcard.nds");

    /// <summary>Where the installed ROM lives, below the console's ID1 folder.</summary>
    public static string ContentPath(uint uniqueId)
    {
        var tid = TitleIds.Make(0x00040000_00000000UL, uniqueId);
        return $"/title/00040000/{(uint)tid:x8}/content/{uniqueId:x8}.app";
    }

    /// <summary>Writes a CIA that carries the ROM, for the console that <paramref name="keys"/> belong to.</summary>
    /// <param name="output">A seekable stream for the CIA.</param>
    /// <param name="o">What to change.</param>
    /// <param name="rom">The ROM, seekable.</param>
    /// <param name="keys">The console's SD keys.</param>
    /// <param name="saveName">Name of the save file, without extension.</param>
    /// <param name="oldSaveFolder">SD folder of a forwarder used before, whose <c>saves</c> are copied over once.</param>
    /// <exception cref="InjectorException">The inputs cannot make a CIA.</exception>
    public static void InjectWithRom(Stream output, NdsOptions o, Stream rom, SdKeys keys, string saveName, string oldSaveFolder)
    {
        if (rom.Length < 0x200) throw new InjectorException("The ROM is too small.");
        var path = ContentPath(o.UniqueId);
        var header = new byte[0x20];
        rom.Position = 0;
        rom.ReadExactly(header);
        // one line each, read by the stub (nds/stub/main.c): console folder, installed file, its first bytes, save name, old save folder
        var lines = string.Join('\n', keys.Id0, path, Convert.ToHexStringLower(header), saveName, LaunchPath(oldSaveFolder, "saves")) + "\n";
        var cia = Prepare(BuiltInTemplate(), o, [("vc.txt", Encoding.UTF8.GetBytes(lines)), ("sdcard.nds", SdForwarder())], EmbeddedVersion);
        var length = Bin.Align(rom.Length, Ncch.Mu);
        cia.WriteWithContent(output, o.UniqueId, RomContentIndex, length, Scrambled(rom, length, keys, path));
    }

    private static IEnumerable<ReadOnlyMemory<byte>> Scrambled(Stream rom, long length, SdKeys keys, string path)
    {
        var buffer = new byte[1 << 20];
        rom.Position = 0;
        for (long at = 0; at < length; at += buffer.Length)
        {
            var size = (int)Math.Min(buffer.Length, length - at);
            var read = rom.ReadAtLeast(buffer.AsSpan(0, size), size, throwOnEndOfStream: false);
            buffer.AsSpan(read, size - read).Clear();
            keys.Apply(path, at, buffer.AsSpan(0, size));
            yield return buffer.AsMemory(0, size);
        }
    }

    private static Cia Prepare(byte[] templateCia, NdsOptions o, (string Path, byte[] Data)[] files, ushort? version = null)
    {
        var cia = Cia.Parse(templateCia);
        var ncch = Ncch.Parse(cia.Content);
        ncch.RomFs = RomFsBuilder.Build(files);
        if (o.Smdh is { } smdh) ncch.ExeFs.Set("icon", smdh);
        if (o.Banner is { } banner) ncch.ExeFs.Set("banner", banner);
        var tid = ncch.Retitle(o.UniqueId, o.Title);
        ncch.ProductCode = "CTR-H-" + new string(o.GameCode.Select(c => char.IsAsciiLetterOrDigit(c) ? char.ToUpperInvariant(c) : 'A').ToArray());

        cia.Content = ncch.Build();
        cia.Seal(tid, TitleIds.SaveDataSize(ncch.ExHeader), version);
        if (o.Smdh is { } s) cia.SetSmdh(s);
        return cia;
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
