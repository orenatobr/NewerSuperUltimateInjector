using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Gba;
using Injector.Core.N64;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("injector-test-").FullName;
    public string File(string name, byte[]? data = null)
    {
        var p = System.IO.Path.Combine(Path, name);
        if (data is not null) System.IO.File.WriteAllBytes(p, data);
        return p;
    }
    public void Dispose() => Directory.Delete(Path, true);
}

public class InjectionTests
{
    private static byte[] Png()
    {
        using var b = new SKBitmap(64, 48);
        using (var c = new SKCanvas(b)) c.Clear(SKColors.Orange);
        return Images.Png(b);
    }

    [Fact]
    public void Gba_job_writes_a_valid_cia_with_a_stable_id_its_own_banner_and_reports_guesses()
    {
        using var d = new TempDir();
        var rom = d.File("game.gba", Fixtures.GbaRom(2 << 20, "G", "AAAA", "EEPROM_V124"));
        GbaRequest Req(string name) => new() { RomPath = rom, OutputPath = d.File(name), Title = "My Game", Picture = Png(), Year = "2001" };
        var a = Injection.RunGba(Req("out/a.cia"));
        var b = Injection.RunGba(Req("b.cia"));
        Assert.Equal(a.UniqueId, b.UniqueId);
        Assert.InRange(a.UniqueId, Injection.GbaIdFirst, Injection.GbaIdLast);
        Assert.Contains(a.Notes, n => n.Contains("EEPROM"));
        var cia = Cia.Parse(File.ReadAllBytes(a.Path));
        Verify.Ncch(cia.Content);
        var n = Ncch.Parse(cia.Content);
        Assert.Equal(TitleIds.Make(0x0004000000000000, a.UniqueId), cia.TitleId);
        Assert.Equal("My Game", Smdh.ShortName(n.ExeFs.Get("icon")));
        var banner = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal("CWAV", System.Text.Encoding.ASCII.GetString(banner.Sound, 0, 4));
        Assert.False(File.Exists(a.Path + ".part"));
    }

    [Fact]
    public void Jobs_refuse_to_overwrite_the_rom_and_explain_unreadable_files()
    {
        using var d = new TempDir();
        var rom = d.File("g.gba", Fixtures.GbaRom(1 << 20));
        Assert.Contains("overwrite", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, OutputPath = rom, Title = "T" })).Message);
        Assert.Contains("Could not read", Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = d.File("missing.gba"), OutputPath = d.File("o.cia"), Title = "T" })).Message);
        Assert.Throws<InjectorException>(() =>
            Injection.RunGba(new GbaRequest { RomPath = rom, OutputPath = d.File("o.cia"), Title = "T", Picture = [1, 2, 3] }));
    }

    [Fact]
    public void N64_job_builds_a_cia_in_the_n64_id_range_and_names_the_game()
    {
        using var d = new TempDir();
        var rom = d.File("Some Game (USA).z64", Fixtures.N64Rom(0x10000));
        var r = Injection.RunN64(new N64Request { RomPath = rom, OutputPath = d.File("n.cia"), Title = "Some Game" });
        Assert.InRange(r.UniqueId, Injection.N64IdFirst, Injection.N64IdLast);
        Assert.Empty(r.Notes);
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        var n = Ncch.Parse(cia.Content);
        Verify.Ncch(cia.Content);
        Assert.Equal(2, n.ExHeader[0x20D] & 0xF);
        Assert.Contains(RomFsBuilder.Read(n.RomFs), f => f.Path == "game/Some Game (USA).z64");
        Assert.Contains("Nintendo 64 (ctr64", System.Text.Encoding.Unicode.GetString(n.ExeFs.Get("icon"), 8 + 0x200 + 0x180, 80));
    }

    [Fact]
    public void A_known_game_keeps_its_rom_name_whatever_the_file_is_called()
    {
        using var d = new TempDir();
        Assert.Equal("game/Super Mario 64 (USA).z64", RomFsPathOf(d, 0x635A2BFF8B022326, "renamed.z64"));
    }

    [Fact]
    public void An_unknown_game_keeps_the_name_of_its_file()
    {
        using var d = new TempDir();
        Assert.Equal("game/My Hack.z64", RomFsPathOf(d, 0x1122334455667788, "My Hack.z64"));
    }

    public static TheoryData<ulong, string> CanonicalNames()
    {
        var data = new TheoryData<ulong, string>();
        foreach (var (crc, name) in N64Catalog.RomNames) data.Add(crc, name);
        return data;
    }

    [Theory]
    [MemberData(nameof(CanonicalNames))]
    public void Every_canonical_rom_name_reaches_the_romfs_unchanged(ulong crc, string name)
    {
        using var d = new TempDir();
        Assert.Equal("game/" + name + ".z64", RomFsPathOf(d, crc, "renamed.z64"));
    }

    [Fact]
    public void Canonical_names_cover_exactly_the_known_games()
    {
        Assert.Equal(31, N64Catalog.RomNames.Count);
        Assert.Equal(N64Catalog.Known.Keys.Order(), N64Catalog.RomNames.Keys.Order());
    }

    private static string RomFsPathOf(TempDir d, ulong crc, string fileName)
    {
        var rom = Fixtures.N64Rom(0x10000);
        Bin.Put64Be(rom, 0x10, crc);
        var r = Injection.RunN64(new N64Request { RomPath = d.File(fileName, rom), OutputPath = d.File("n.cia"), Title = "T" });
        var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
        return RomFsBuilder.Read(n.RomFs).Single(f => f.Path.StartsWith("game/")).Path;
    }

    [Fact]
    public void N64_job_draws_the_apps_own_look_with_its_own_sound()
    {
        using var d = new TempDir();
        var r = Injection.RunN64(new N64Request { RomPath = d.File("G (USA).z64", Fixtures.N64Rom(0x10000)), OutputPath = d.File("n.cia"), Title = "My Game", Year = "1999", Picture = Png() });
        var n = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
        var b = Banner.Parse(n.ExeFs.Get("banner"));
        Assert.Equal("CWAV", System.Text.Encoding.ASCII.GetString(b.Sound, 0, 4));
        Assert.Equal("My Game", Smdh.ShortName(n.ExeFs.Get("icon")));
        Verify.Ncch(Cia.Parse(File.ReadAllBytes(r.Path)).Content);
    }

    [Fact]
    public void Gba_job_uses_the_apps_own_base_and_look()
    {
        using var d = new TempDir();
        var r = Injection.RunGba(new GbaRequest { RomPath = d.File("g.gba", Fixtures.GbaRom(2 << 20, "OWN", "QRST", "SRAM_V113")), OutputPath = d.File("g.cia"), Title = "Own Base", Picture = Png() });
        var cia = Cia.Parse(File.ReadAllBytes(r.Path));
        Verify.Ncch(cia.Content);
        Verify.Tmd(File.ReadAllBytes(r.Path), cia.Tmd, cia.Content);
        var n = Ncch.Parse(cia.Content);
        var code = n.ExeFs.Get(".code");
        Assert.Equal((2 << 20) + 864, code.Length);
        Assert.Equal((byte)GbaSave.Sram, code[code.Length - 864 + 8]);
        Assert.Equal("AGB-P-QRST", n.ProductCode);
        Assert.Equal(TitleIds.Make(0x0004000000000000, r.UniqueId), cia.TitleId);
        Assert.Equal(0x30000u, TitleIds.SaveDataSize(n.ExHeader));
    }

    [Fact]
    public void A_gba_job_with_a_base_cia_keeps_its_save_type_for_the_same_game_only()
    {
        using var d = new TempDir();
        // the base holds game WXYZ, set up with an 8 KiB EEPROM
        var baseCia = d.File("base.cia", GbaInjector.Inject(Fixtures.GbaTemplate(), Fixtures.GbaRom(2 << 20, "BASE", "WXYZ"),
            new GbaOptions { UniqueId = 0x91234, Save = GbaSave.Eeprom64K }));
        byte Save(string code)
        {
            var r = Injection.RunGba(new GbaRequest { RomPath = d.File(code + ".gba", Fixtures.GbaRom(2 << 20, code, code, "SRAM_V113")), BaseCiaPath = baseCia, OutputPath = d.File(code + ".cia"), Title = code });
            var exe = Ncch.Parse(Cia.Parse(File.ReadAllBytes(r.Path)).Content).ExeFs.Get(".code");
            return exe[exe.Length - GbaInjector.FooterSize + 8];
        }
        Assert.Equal((byte)GbaSave.Eeprom64K, Save("WXYZ"));
        Assert.Equal((byte)GbaSave.Sram, Save("QRST"));
        var ex = Assert.Throws<InjectorException>(() => Injection.RunGba(new GbaRequest { RomPath = d.File("o.gba", Fixtures.GbaRom(2 << 20)), BaseCiaPath = baseCia, OutputPath = baseCia, Title = "T" }));
        Assert.Contains("overwrite the base", ex.Message);
    }

    [Fact]
    public void Suggested_ids_are_stable_and_inside_the_range()
    {
        var rom = Fixtures.N64Rom();
        Assert.Equal(Injection.SuggestId(rom, 10, 20), Injection.SuggestId((byte[])rom.Clone(), 10, 20));
        Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(Injection.SuggestId(BitConverter.GetBytes(i), 100, 107), 100u, 107u));
    }

}

public class CatalogTests
{
    [Fact]
    public void Known_games_keep_their_ids_and_every_id_is_unique_and_in_the_ctr64_block()
    {
        Assert.Equal(31, N64Catalog.Known.Count);
        Assert.Equal(31, N64Catalog.Known.Values.Select(v => v.UniqueId).Distinct().Count());
        Assert.All(N64Catalog.Known.Values, v => Assert.InRange(v.UniqueId, 0xF7700u, 0xF771Eu));
        var rom = Fixtures.N64Rom();
        Bin.Put64Be(rom, 0x10, 0x635A2BFF8B022326);
        Assert.Equal(0xF7700u, Injection.SuggestN64Id(rom));
        Assert.Equal("Super Mario 64", N64Catalog.Known[0x635A2BFF8B022326].Title);
        Assert.InRange(Injection.SuggestN64Id(Fixtures.N64Rom()), Injection.N64IdFirst, Injection.N64IdLast);
    }
}

public class CoverTests
{
    [Fact]
    public void Urls_follow_the_libretro_layout_and_escape_names()
    {
        var urls = Covers.Urls(GameSystem.N64, "Banjo-Kazooie (USA) (Rev 1)");
        Assert.Equal("https://raw.githubusercontent.com/libretro-thumbnails/Nintendo_-_Nintendo_64/master/Named_Titles/Banjo-Kazooie%20%28USA%29%20%28Rev%201%29.png", urls[0]);
        Assert.Contains(urls, u => u.EndsWith("Named_Titles/Banjo-Kazooie%20%28USA%29.png"));
        Assert.Equal(6, urls.Count);
        Assert.Contains("Game_Boy_Advance", Covers.Urls(GameSystem.Gba, "X (USA)")[0]);
        Assert.Equal("Tom_Jerry_ x", Covers.Safe("Tom/Jerry: x"));
        Assert.Equal("a_b_c", Covers.Safe("a&b*c"));
    }

    [Fact]
    public async Task Download_takes_the_first_png_and_skips_misses_and_errors()
    {
        var calls = new List<string>();
        var handler = new Stub(u =>
        {
            calls.Add(u);
            if (u.Contains("Named_Titles")) return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            if (u.Contains("Named_Snaps") && calls.Count == 3) throw new HttpRequestException("boom");
            return new HttpResponseMessage { Content = new ByteArrayContent([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1]) };
        });
        var data = await Covers.TryDownloadAsync(new HttpClient(handler), GameSystem.Gba, "Game (USA)");
        Assert.NotNull(data);
        Assert.Contains("Named_Snaps", calls[^1]);
        var none = await Covers.TryDownloadAsync(new HttpClient(new Stub(_ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound))), GameSystem.Gba, "Nope");
        Assert.Null(none);
    }

    [Fact]
    public async Task Download_follows_a_libretro_alias_to_its_picture()
    {
        // libretro keeps a second name of a game as a small file that holds the file name of the picture
        var calls = new List<string>();
        var handler = new Stub(u =>
        {
            calls.Add(u);
            return u.Contains("Real") // Uri.ToString() shows the name unescaped
                ? new HttpResponseMessage { Content = new ByteArrayContent([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 1]) }
                : new HttpResponseMessage { Content = new StringContent("Real Name (USA).png") };
        });
        var data = await Covers.TryDownloadAsync(new HttpClient(handler), GameSystem.Gbc, "Other Name (USA)", cover: true);
        Assert.NotNull(data);
        Assert.Equal(2, calls.Count);
        Assert.Contains("Named_Boxarts/Real", calls[1]);
    }

    // a square box: the console's name down the left side (red), the art (green) and, on GBA, the seals along the bottom (blue)
    private static byte[] BoxArt(double spine, double art = 1, int width = 500, int height = 500)
    {
        using var b = new SKBitmap(width, height);
        using (var c = new SKCanvas(b))
        {
            c.Clear(SKColors.Lime);
            using var red = new SKPaint { Color = SKColors.Red };
            using var blue = new SKPaint { Color = SKColors.Blue };
            c.DrawRect(0, (int)(height * art), width, height, blue);
            c.DrawRect(0, 0, (int)(width * spine), height, red);
        }
        using var data = b.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Theory]
    [InlineData(GameSystem.Gba, 0.242, 0.865, 2.0)]
    [InlineData(GameSystem.Gb, 0.21, 1.0, 190.0 / 160)]
    [InlineData(GameSystem.Gbc, 0.21, 1.0, 190.0 / 160)]
    public void Box_art_is_fitted_to_the_cartridge_label_without_the_spine(GameSystem system, double spine, double art, double aspect)
    {
        using var label = SKBitmap.Decode(Covers.LabelArt(BoxArt(spine, art), system));
        Assert.Equal(aspect, (double)label.Width / label.Height, 2);
        for (var y = 0; y < label.Height; y += 5)
            for (var x = 0; x < label.Width; x += 5)
            {
                var p = label.GetPixel(x, y);
                Assert.True(p.Green > 200 && p.Red < 60 && p.Blue < 60, $"only the art is left, found {p} at {x},{y}");
            }
    }

    [Fact]
    public void Only_the_square_box_art_of_the_game_boys_is_changed()
    {
        var square = BoxArt(0.2);
        var tall = BoxArt(0.2, width: 300);
        byte[] junk = [0x89, (byte)'P', (byte)'N', (byte)'G', 1, 2, 3, 4, 5];
        Assert.Same(square, Covers.LabelArt(square, GameSystem.N64));
        Assert.Same(square, Covers.LabelArt(square, GameSystem.Nds));
        Assert.Same(tall, Covers.LabelArt(tall, GameSystem.Gba));
        Assert.Same(junk, Covers.LabelArt(junk, GameSystem.Gba));
        // too small to leave any art, or far bigger than a box art
        var dot = BoxArt(0, width: 1, height: 1);
        var huge = BoxArt(0.2, width: 3000, height: 3000);
        Assert.Same(dot, Covers.LabelArt(dot, GameSystem.Gba));
        Assert.Same(huge, Covers.LabelArt(huge, GameSystem.Gba));
    }

    [Fact]
    public async Task Download_fits_box_art_but_not_a_title_screen_or_a_japanese_box()
    {
        var picture = BoxArt(0.242, 0.865);
        HttpClient Only(string folder) => new(new Stub(u => u.Contains(folder)
            ? new HttpResponseMessage { Content = new ByteArrayContent(picture) }
            : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)));
        Assert.NotEqual(picture, await Covers.TryDownloadAsync(Only("Named_Boxarts"), GameSystem.Gba, "Game (USA)", cover: true));
        Assert.Equal(picture, await Covers.TryDownloadAsync(Only("Named_Boxarts"), GameSystem.Gba, "Game (USA)"));
        Assert.Equal(picture, await Covers.TryDownloadAsync(Only("Named_Titles"), GameSystem.Gba, "Game (USA)", cover: true));
        Assert.Equal(picture, await Covers.TryDownloadAsync(Only("Named_Boxarts"), GameSystem.Gba, "Game (Japan)", cover: true));
    }

    private sealed class Stub(Func<string, HttpResponseMessage> f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(f(request.RequestUri!.ToString()));
    }

    private static byte[] GbaWith(char destination, byte revision)
    {
        var rom = Fixtures.GbaRom(2 << 20, "TESTROM", "AB" + "C" + destination);
        rom[0xBC] = revision;
        return rom;
    }

    private static byte[] N64With(char destination, byte revision)
    {
        var rom = Fixtures.N64Rom();   // big endian
        rom[0x3E] = (byte)destination;
        rom[0x3F] = revision;
        return rom;
    }

    [Fact]
    public void The_default_name_of_a_cia_is_the_console_tag_the_name_of_the_rom_and_the_region_and_revision_of_its_header()
    {
        // the file name's own tags are dropped: the header says the region and the revision
        Assert.Equal("[CIA][GBA] Legend of Zelda, The - The Minish Cap (EUR) (Rev 0).cia",
            Injection.OutputFileName(GameSystem.Gba, GbaWith('P', 0), "Legend of Zelda, The - The Minish Cap (WLD) (Rev 0)"));
        Assert.Equal("[CIA][GBA] Lunar Legend (USA) (Rev 2).cia", Injection.OutputFileName(GameSystem.Gba, GbaWith('E', 2), "Lunar Legend (USA)"));
        Assert.Equal("[CIA][GBA] Mother 3 (JPN) (Rev 0).cia", Injection.OutputFileName(GameSystem.Gba, GbaWith('J', 0), "Mother 3"));   // a name with no tags
        Assert.Equal("[CIA][N64] Banjo-Kazooie (USA) (Rev 1).cia",
            Injection.OutputFileName(GameSystem.N64, N64With('E', 1), "Banjo-Kazooie (USA) (Rev 1)"));
        Assert.Equal("[CIA][N64] Diddy Kong Racing (EUR) (Rev 0).cia",
            Injection.OutputFileName(GameSystem.N64, N64With('P', 0), "Diddy Kong Racing (USA) (En,Fr) (Rev 1)"));   // the header wins over the file name
    }

    [Fact]
    public void The_default_name_of_a_cia_reads_the_header_of_an_n64_rom_in_any_byte_order_and_keeps_a_name_safe()
    {
        var z64 = N64With('J', 3);
        var v64 = (byte[])z64.Clone();
        for (var i = 0; i < v64.Length; i += 2) (v64[i], v64[i + 1]) = (v64[i + 1], v64[i]);
        Assert.Equal("[CIA][N64] Game_ The Sequel (JPN) (Rev 3).cia", Injection.OutputFileName(GameSystem.N64, v64, "Game: The Sequel (Japan)"));
    }
}
