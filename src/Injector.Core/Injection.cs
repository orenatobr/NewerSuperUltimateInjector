using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.Gbc;
using Injector.Core.N64;
using Injector.Core.Nds;
using SkiaSharp;

namespace Injector.Core;

/// <summary>Everything needed to make a GBA Virtual Console CIA.</summary>
public sealed class GbaRequest
{
    /// <summary>Path of the <c>.gba</c> ROM.</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Save hardware; <c>null</c> detects it (or keeps the base CIA's, when it holds the same game).</summary>
    public GbaSave? Save { get; init; }
    /// <summary>A GBA Virtual Console CIA, decrypted, whose emulator settings are kept; <c>null</c> uses the app's own base.</summary>
    public string? BaseCiaPath { get; init; }
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>Publisher line of the SMDH.</summary>
    public string Publisher { get; init; } = "Game Boy Advance";
    /// <summary>The banner is the app's own 3D cartridge with the picture on its label and a name plate under it, instead of the flat Virtual Console style card.</summary>
    public bool Cartridge { get; init; }
}

/// <summary>Everything needed to make a Game Boy or Game Boy Color Virtual Console CIA.</summary>
public sealed class GbcRequest
{
    /// <summary><see cref="GameSystem.Gb"/> or <see cref="GameSystem.Gbc"/>: the look, the file tag and the ID range.</summary>
    public GameSystem System { get; init; } = GameSystem.Gbc;
    /// <summary>Path of the <c>.gbc</c> or <c>.gb</c> ROM.</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>A Game Boy or Game Boy Color Virtual Console CIA, decrypted: the emulator and its settings come from it.</summary>
    public required string BaseCiaPath { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Box art or title screen; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>The banner is the app's own 3D cartridge with the picture on its label and a name plate under it, instead of the flat Virtual Console style card.</summary>
    public bool Cartridge { get; init; }
}

/// <summary>Everything needed to make an N64 (ctr64) CIA.</summary>
public sealed class N64Request
{
    /// <summary>Path of the ROM (.z64, .v64 or .n64).</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Per-game settings; <c>null</c> uses the recommended ones.</summary>
    public string? Settings { get; init; }
    /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>The banner is the app's own 3D cartridge with the picture on its label and a name plate under it, instead of the flat Virtual Console style card.</summary>
    public bool Cartridge { get; init; }
}

/// <summary>Everything needed to make a DS CIA.</summary>
public sealed class NdsRequest
{
    /// <summary>Path of the ROM (.nds) on this computer; it goes into the CIA only when <see cref="KeysFolder"/> is given.</summary>
    public required string RomPath { get; init; }
    /// <summary>Where the CIA is written.</summary>
    public required string OutputPath { get; init; }
    /// <summary>Game name for the HOME Menu.</summary>
    public required string Title { get; init; }
    /// <summary>
    /// Folder of the SD card that holds the ROM under the same file name, such as <c>/roms/nds</c>. With <see cref="KeysFolder"/>
    /// the ROM is not there any more, and only the saves in its <c>saves</c> folder are brought over.
    /// </summary>
    public required string SdFolder { get; init; }
    /// <summary>
    /// Folder with the console's <c>boot9.bin</c> and <c>movable.sed</c> (or <c>essential.exefs</c>). When given, the CIA holds the
    /// ROM, which the console installs inside the title, and works only on that console.
    /// </summary>
    public string? KeysFolder { get; init; }
    /// <summary>Unique title ID (20 bits); <c>null</c> derives one from the ROM's header.</summary>
    public uint? UniqueId { get; init; }
    /// <summary>Box art or title screen; <c>null</c> draws a placeholder.</summary>
    public byte[]? Picture { get; init; }
    /// <summary>Release year for the banner plate.</summary>
    public string? Year { get; init; }
    /// <summary>The banner is the app's own 3D game card with the picture on its label and a name plate under it, instead of the flat card.</summary>
    public bool Cartridge { get; init; }
}

/// <summary>What a finished job reports.</summary>
/// <param name="Path">The CIA that was written.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="UniqueId">The title ID's unique part that was used.</param>
/// <param name="Notes">Things the user should know (guesses the app made).</param>
public sealed record InjectionResult(string Path, long Bytes, uint UniqueId, IReadOnlyList<string> Notes);

/// <summary>The jobs the UI runs: read the files, draw the art, inject, write the CIA.</summary>
public static class Injection
{
    /// <summary>Version of ctr64 inside the built-in template.</summary>
    public const string Ctr64Version = "0.9.6";

    /// <summary>First and last unique ID the app hands out for GBA titles.</summary>
    public const uint GbaIdFirst = 0x90000, GbaIdLast = 0xEFFFF;

    /// <summary>First and last unique ID the app hands out for N64 titles (ctr64 CIAs live around 0xF77xx).</summary>
    public const uint N64IdFirst = 0xF7800, N64IdLast = 0xF7FFF;

    /// <summary>First and last unique ID the app hands out for DS forwarders (YANBF's own forwarders live at 0xFF400-0xFF7FF).</summary>
    public const uint NdsIdFirst = 0xF8000, NdsIdLast = 0xFBFFF;

    /// <summary>First and last unique ID the app hands out for Game Boy Color titles.</summary>
    public const uint GbcIdFirst = 0x80000, GbcIdLast = 0x8FFFF;

    /// <summary>First and last unique ID the app hands out for Game Boy titles.</summary>
    public const uint GbIdFirst = 0x70000, GbIdLast = 0x7FFFF;

    /// <summary>The unique ID for a Game Boy or Game Boy Color ROM, in the range of its console.</summary>
    public static uint SuggestGameBoyId(GameSystem system, byte[] rom) =>
        system == GameSystem.Gb ? SuggestId(rom, GbIdFirst, GbIdLast) : SuggestId(rom, GbcIdFirst, GbcIdLast);

    /// <summary>
    /// The default file name of a CIA: <c>[CIA][GBA] Name - Subtitle (USA) (Rev 1).cia</c>. The name is the ROM's file name without its
    /// tags (the region, languages and revision of No-Intro names); the region (USA, EUR, JPN...) and the revision are the ones the ROM's
    /// own header says, so they are there for a ROM with any file name.
    /// </summary>
    /// <param name="system">The console of the game.</param>
    /// <param name="rom">The ROM, in any byte order; for a DS game its header is enough.</param>
    /// <param name="romFileStem">The ROM's file name without extension.</param>
    public static string OutputFileName(GameSystem system, byte[] rom, string romFileStem)
    {
        var header = system == GameSystem.N64 ? N64RomInfo.ToBigEndian(rom) : rom;
        // the destination (last letter of the game code) and the version byte
        var (destination, revision, tag) = system switch
        {
            GameSystem.Gba => ((char)header[0xAF], header[0xBC], "GBA"),
            GameSystem.N64 => ((char)header[0x3E], header[0x3F], "N64"),
            // newer Color games end their code with the region's letter; the others only say Japan or not
            // the header says 0 for Japan and also for early world releases, so there the "(World)" of the file name decides
            GameSystem.Gb => (header[0x14A] == 0 && !romFileStem.Contains("(World)") ? 'J' : 'W', header[0x14C], "GB"),
            GameSystem.Gbc => (GbcRomInfo.Read(rom).GameCode?[3] ?? (header[0x14A] == 0 ? 'J' : 'W'), header[0x14C], "GBC"),
            _ => ((char)header[0x0F], header[0x1E], "NDS"),
        };
        var region = destination switch
        {
            'E' or 'N' => "USA",
            'J' => "JPN",
            'K' => "KOR",
            'C' => "CHN",
            'W' when system is GameSystem.Gb or GameSystem.Gbc => "WLD",
            'P' or 'D' or 'F' or 'I' or 'S' or 'X' or 'Y' or 'Z' or 'H' or 'L' or 'W' or 'U' => "EUR",
            _ => "WLD",
        };
        var name = System.Text.RegularExpressions.Regex.Replace(romFileStem, @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();
        if (name.Length == 0) name = romFileStem;
        return $"[CIA][{tag}] {N64.N64Injector.SafeName(name)} ({region}) (Rev {revision}).cia";
    }

    /// <summary>
    /// A stable unique ID for a ROM: the same ROM always gets the same one, so installing it again updates the title
    /// in place instead of adding a copy to the HOME Menu.
    /// </summary>
    public static uint SuggestId(byte[] rom, uint first, uint last) => first + Bin.Crc32(rom) % (last - first + 1);

    /// <summary>
    /// The unique ID for an N64 ROM: the one a game the author already installed has (so the new CIA replaces it), otherwise
    /// a stable one from the ROM's contents.
    /// </summary>
    public static uint SuggestN64Id(byte[] bigEndianRom) =>
        N64Catalog.Known.TryGetValue(N64RomInfo.Read(bigEndianRom).Crc, out var k) ? k.UniqueId : SuggestId(bigEndianRom, N64IdFirst, N64IdLast);

    /// <summary>What the art needs; the same inputs drive the preview and the real build.</summary>
    public sealed class ArtInputs
    {
        /// <summary>Which console the title is for.</summary>
        public required GameSystem System { get; init; }
        /// <summary>Game name.</summary>
        public required string Title { get; init; }
        /// <summary>Title screen or box art; <c>null</c> draws a placeholder.</summary>
        public byte[]? Picture { get; init; }
        /// <summary>Release year for the plate.</summary>
        public string? Year { get; init; }
        /// <summary>Publisher line.</summary>
        public string? Publisher { get; init; }
        /// <summary>The game's own square icon (a DS ROM has one), framed instead of the picture.</summary>
        public byte[]? IconPicture { get; init; }
        /// <summary>Draw the app's own 3D cartridge banner (the picture goes on its label, the name and year on a plate under it).</summary>
        public bool Cartridge { get; init; }
    }

    /// <summary>The finished art.</summary>
    /// <param name="Smdh">The SMDH bytes (icon and names).</param>
    /// <param name="Banner">The banner bytes.</param>
    /// <param name="Icon">48x48 icon, for preview.</param>
    /// <param name="BannerPreview">The banner's pictures, for preview.</param>
    public sealed record ArtSet(byte[] Smdh, byte[] Banner, SKBitmap Icon, SKBitmap BannerPreview) : IDisposable
    {
        /// <summary>Frees the bitmaps.</summary>
        public void Dispose() { Icon.Dispose(); BannerPreview.Dispose(); }
    }

    /// <summary>Draws the icon and the banner with the app's own look (or its own 3D cartridge when asked).</summary>
    /// <exception cref="InjectorException">The picture cannot be used.</exception>
    public static ArtSet MakeArt(ArtInputs a)
    {
        var baseSmdh = Ncch.Parse(Cia.Parse(N64Injector.BuiltInTemplate()).Content).ExeFs.Get("icon");
        var (tag, maker, kind) = a.System switch
        {
            GameSystem.Gba => ("GBA", "Game Boy Advance", CartridgeKind.Gba),
            GameSystem.N64 => ("N64", $"Nintendo 64 (ctr64 {Ctr64Version})", CartridgeKind.N64),
            GameSystem.Gb => ("GB", "Game Boy", CartridgeKind.Gb),
            GameSystem.Gbc => ("GBC", "Game Boy Color", CartridgeKind.Gbc),
            _ => ("NDS", "Nintendo DS", CartridgeKind.Ds),
        };
        using var shot = Picture(a.Picture, tag);
        var publisher = a.Publisher ?? maker;
        using var own = a.IconPicture is { } data ? Images.Decode(data) : null;
        var icon = own is null ? Styles.Icon(shot) : Styles.SquareIcon(own);
        if (a.Cartridge)
        {
            var banner = CartridgeBanner.Build(kind, shot, a.Title, a.Year);
            return new ArtSet(Smdh.Build(baseSmdh, a.Title, a.Title, publisher, icon), banner.Build(), icon, CartridgeFrame(banner));
        }
        var flat = Styles.Banner(shot, a.Title, a.Year, tag, green: a.System != GameSystem.Gba);
        return new ArtSet(Smdh.Build(baseSmdh, a.Title, a.Title, publisher, icon), Banner.FromImage(flat).Build(), icon, flat);
    }

    /// <summary>A still of the cartridge at rest (the preview when the app cannot play the animation).</summary>
    private static SKBitmap CartridgeFrame(Banner banner)
    {
        using var scene = BannerScene.Load(banner);
        return scene.Render(0, 256, 144);
    }

    /// <summary>Makes a GBA Virtual Console CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunGba(GbaRequest r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var info = GbaRomInfo.Read(rom);
        var save = r.Save;
        byte[] baseCia;
        if (string.IsNullOrWhiteSpace(r.BaseCiaPath))
        {
            log?.Report("Building the app's own GBA base");
            baseCia = GbaBase.Build();
        }
        else
        {
            log?.Report("Reading the base CIA");
            baseCia = ReadFile(r.BaseCiaPath);
            if (string.Equals(Path.GetFullPath(r.OutputPath), Path.GetFullPath(r.BaseCiaPath), StringComparison.OrdinalIgnoreCase))
                throw new InjectorException("The output file would overwrite the base CIA; choose another name.");
            save ??= GbaInjector.SaveOfSameGame(baseCia, info.GameCode);
        }
        var notes = new List<string>();
        if (info.SaveSizeIsGuess && save is null) notes.Add("This game uses EEPROM and the file does not say whether it is 8 or 64 KiB. 8 KiB was assumed: if saving fails, choose EEPROM 64 KiB.");

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = GameSystem.Gba, Title = r.Title, Picture = r.Picture, Year = r.Year, Publisher = r.Publisher, Cartridge = r.Cartridge,
        });

        var id = r.UniqueId ?? SuggestId(rom, GbaIdFirst, GbaIdLast);
        log?.Report("Building the CIA");
        var cia = GbaInjector.Inject(baseCia, rom, new GbaOptions { UniqueId = id, Save = save, Smdh = art.Smdh, Banner = art.Banner });
        return Write(r.OutputPath, r.RomPath, cia, id, notes, log);
    }

    /// <summary>Makes a Game Boy or Game Boy Color Virtual Console CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunGbc(GbcRequest r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        GbcRomInfo.Read(rom);
        log?.Report("Reading the base CIA");
        var baseCia = ReadFile(r.BaseCiaPath);
        if (string.Equals(Path.GetFullPath(r.OutputPath), Path.GetFullPath(r.BaseCiaPath), StringComparison.OrdinalIgnoreCase))
            throw new InjectorException("The output file would overwrite the base CIA; choose another name.");

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = r.System, Title = r.Title, Picture = r.Picture, Year = r.Year, Cartridge = r.Cartridge,
        });

        var id = r.UniqueId ?? SuggestGameBoyId(r.System, rom);
        log?.Report("Building the CIA");
        var cia = GbcInjector.Inject(baseCia, rom, new GbcOptions { UniqueId = id, Smdh = art.Smdh, Banner = art.Banner });
        return Write(r.OutputPath, r.RomPath, cia, id, ["The CIA holds Nintendo's emulator from your base CIA: keep it for your own console."], log);
    }

    /// <summary>Makes an N64 CIA.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunN64(N64Request r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM");
        var rom = ReadFile(r.RomPath);
        var z64 = N64RomInfo.ToBigEndian(rom);

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = GameSystem.N64, Title = r.Title, Picture = r.Picture, Year = r.Year, Cartridge = r.Cartridge,
        });

        var id = r.UniqueId ?? SuggestN64Id(z64);
        // The RomFS file name sets the save and games/<ROM>.txt on the SD: known games keep the name of their installed CIA.
        var romName = N64Catalog.RomNames.GetValueOrDefault(N64RomInfo.Read(z64).Crc) ?? Path.GetFileNameWithoutExtension(r.RomPath);
        log?.Report("Building the CIA");
        var cia = N64Injector.Inject(rom, new N64Options
        {
            UniqueId = id, Title = r.Title, RomName = romName,
            BigMemory = true, Settings = r.Settings, Smdh = art.Smdh, Banner = art.Banner,
        });
        return Write(r.OutputPath, r.RomPath, cia, id, [], log);
    }

    /// <summary>Makes a DS CIA: a forwarder, or with the console's keys one that holds the ROM.</summary>
    /// <exception cref="InjectorException">An input is unusable; the message says which.</exception>
    public static InjectionResult RunNds(NdsRequest r, IProgress<string>? log = null)
    {
        log?.Report("Reading the ROM's header");
        var info = ReadNds(r.RomPath);
        var fileName = Path.GetFileName(r.RomPath);
        var launch = NdsInjector.LaunchPath(r.SdFolder, fileName);
        var keys = string.IsNullOrWhiteSpace(r.KeysFolder) ? null : SdKeys.Load(r.KeysFolder);

        log?.Report("Drawing the icon and banner");
        using var art = MakeArt(new ArtInputs
        {
            System = GameSystem.Nds, Title = r.Title, Picture = r.Picture, Year = r.Year, Cartridge = r.Cartridge,
            Publisher = info.Publisher, IconPicture = info.Icon,
        });

        var id = r.UniqueId ?? SuggestId(info.Header, NdsIdFirst, NdsIdLast);
        log?.Report("Building the CIA");
        var options = new NdsOptions
        {
            UniqueId = id, Title = r.Title, GameCode = info.GameCode, LaunchPath = launch, Smdh = art.Smdh, Banner = art.Banner,
        };
        const string Needs = "The console needs nds-bootstrap with YANBF's forwarder files (bootstrap.cia installed and /_nds/ntr-forwarder/sdcard.nds).";
        if (keys is null)
            return Write(r.OutputPath, r.RomPath, NdsInjector.Inject(options), id,
                [$"The CIA starts {launch} from the SD card: keep the ROM there under that name.", Needs], log);

        var save = Path.GetFileNameWithoutExtension(launch);
        return Write(r.OutputPath, r.RomPath, output =>
        {
            using var rom = File.OpenRead(r.RomPath);
            NdsInjector.InjectWithRom(output, options, rom, keys, save, r.SdFolder);
        }, id,
        [
            $"The CIA holds the ROM and only works on the console with the folder Nintendo 3DS/{keys.Id0}.",
            $"Saves go to sd:/3ds/nds/saves/{save}.sav; one in {r.SdFolder.TrimEnd('/')}/saves is copied there the first time.",
            Needs + " The CIA updates sdcard.nds itself and keeps the old one as sdcard.nds.orig.",
        ], log);
    }

    /// <summary>Reads a DS ROM's header and banner without loading the whole ROM.</summary>
    /// <exception cref="InjectorException">The file cannot be read or is not a DS ROM.</exception>
    public static NdsRomInfo ReadNds(string path)
    {
        try
        {
            using var rom = File.OpenRead(path);
            return NdsRomInfo.Read(rom);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InjectorException($"Could not read {path}: {e.Message}");
        }
    }

    private static SKBitmap Picture(byte[]? data, string tag)
    {
        if (data is not null) return Images.Decode(data);
        var bmp = new SKBitmap(320, 240, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(bmp);
        c.Clear(new SKColor(24, 28, 44));
        using var p = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var f = new SKFont(Styles.Face(), 96);
        c.DrawText(tag, 160, 140, SKTextAlign.Center, f, p);
        return bmp;
    }

    private static byte[] ReadFile(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InjectorException($"Could not read {path}: {e.Message}");
        }
    }

    private static InjectionResult Write(string output, string rom, byte[] cia, uint id, List<string> notes, IProgress<string>? log) =>
        Write(output, rom, file => file.Write(cia), id, notes, log);

    private static InjectionResult Write(string output, string rom, Action<Stream> cia, uint id, List<string> notes, IProgress<string>? log)
    {
        var full = Path.GetFullPath(output);
        if (string.Equals(full, Path.GetFullPath(rom), StringComparison.OrdinalIgnoreCase))
            throw new InjectorException("The output file would overwrite the ROM; choose another name.");
        log?.Report($"Writing {Path.GetFileName(full)}");
        var tmp = full + ".part";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            using (var file = File.Create(tmp)) cia(file);
            var length = new FileInfo(tmp).Length;
            File.Move(tmp, full, overwrite: true);
            return new InjectionResult(full, length, id, notes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InjectorException($"Could not write {full}: {e.Message}");
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
