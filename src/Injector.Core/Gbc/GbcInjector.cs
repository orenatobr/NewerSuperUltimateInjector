using Injector.Core.Formats;

namespace Injector.Core.Gbc;

/// <summary>What to change in a Game Boy or Game Boy Color Virtual Console CIA.</summary>
public sealed class GbcOptions
{
    /// <summary>20-bit unique part of the title ID (the 3DS tells titles apart by it).</summary>
    public required uint UniqueId { get; init; }

    /// <summary>Replacement SMDH (HOME Menu icon and names); <c>null</c> keeps the template's.</summary>
    public byte[]? Smdh { get; init; }

    /// <summary>Replacement banner (CBMD); <c>null</c> keeps the template's.</summary>
    public byte[]? Banner { get; init; }
}

/// <summary>
/// Injects a Game Boy or Game Boy Color ROM into a Virtual Console CIA, as New Super Ultimate Injector does. The emulator is Nintendo's and
/// is not part of this app: it comes from a CIA the user gives, and everything in it but the game, the art and the IDs is kept.
/// </summary>
public static class GbcInjector
{
    /// <summary>Where the emulator looks for the game in the RomFS.</summary>
    public const string RomPath = "rom/rom.bin";

    /// <summary>Builds the CIA.</summary>
    /// <param name="templateCia">A Game Boy or Game Boy Color Virtual Console CIA with decrypted content.</param>
    /// <param name="rom">The ROM image.</param>
    /// <param name="o">What to change.</param>
    /// <exception cref="InjectorException">The template or the ROM cannot be used.</exception>
    public static byte[] Inject(byte[] templateCia, byte[] rom, GbcOptions o)
    {
        var info = GbcRomInfo.Read(rom);
        var cia = Cia.Parse(templateCia);
        var ncch = Ncch.Parse(cia.Content);
        var files = ncch.RomFs.Length == 0 ? [] : RomFsBuilder.Read(ncch.RomFs);
        var at = files.FindIndex(f => f.Path == RomPath);
        if (at < 0)
            throw new InjectorException($"The base CIA is not a Game Boy or Game Boy Color Virtual Console title (it has no {RomPath}).");
        files[at] = (RomPath, rom);
        ncch.RomFs = RomFsBuilder.Build(files);
        if (o.Smdh is { } smdh) ncch.ExeFs.Set("icon", smdh);
        if (o.Banner is { } banner) ncch.ExeFs.Set("banner", banner);

        var tid = TitleIds.Make(ncch.ProgramId, o.UniqueId);
        TitleIds.PatchExHeader(ncch.ExHeader, tid);
        ncch.ProgramId = ncch.PartitionId = tid;
        ncch.ProductCode = ((rom[0x143] & 0x80) != 0 ? "CGB-P-" : "DMG-P-") + (info.GameCode ?? "XXXX");

        cia.Content = ncch.Build();
        cia.Seal(tid, TitleIds.SaveDataSize(ncch.ExHeader));
        if (o.Smdh is { } s) cia.SetSmdh(s);
        return cia.Build();
    }
}
