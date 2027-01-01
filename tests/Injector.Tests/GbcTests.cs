using Injector.Core;
using Injector.Core.Formats;
using Injector.Core.Gbc;
using Xunit;

namespace Injector.Tests;

public class GbcTests
{
    [Fact]
    public void Header_fields_are_read_and_non_roms_rejected()
    {
        var info = GbcRomInfo.Read(Synthetic.GbcRom("HELLO", "BXYP", 2, size: 0x10000));
        Assert.Equal(("HELLO", "BXYP", 2, false), (info.Title, info.GameCode, (int)info.Revision, info.Japanese));
        Assert.Null(GbcRomInfo.Read(Synthetic.GbcRom("OLD STYLE GAME", color: false)).GameCode);
        Assert.Throws<InjectorException>(() => GbcRomInfo.Read(new byte[0x100]));
        Assert.Throws<InjectorException>(() => GbcRomInfo.Read(new byte[0x8000]));        // no header checksum
        Assert.Throws<InjectorException>(() => GbcRomInfo.Read(Synthetic.GbcRom()[..0x6000]));
    }

    [Fact]
    public void A_rom_with_the_logo_and_a_wrong_checksum_is_read()
    {
        var rom = Synthetic.GbcRom("KONG LAND", color: false);
        rom[0x14D]++;
        Assert.Throws<InjectorException>(() => GbcRomInfo.Read(rom));
        new byte[] { 0xCE, 0xED, 0x66, 0x66 }.CopyTo(rom, 0x104);
        Assert.Equal("KONG LAND", GbcRomInfo.Read(rom).Title);
    }

    [Fact]
    public void Only_the_game_the_art_and_the_ids_change()
    {
        var template = Synthetic.GbcTemplate();
        var rom = Synthetic.GbcRom("NEW GAME", "BNEE", size: 0x10000);
        var smdh = Synthetic.Smdh("New Game");
        var banner = Synthetic.VcBanner().Build();
        var raw = GbcInjector.Inject(template, rom, new GbcOptions { UniqueId = 0x81234, Smdh = smdh, Banner = banner });

        var cia = Cia.Parse(raw);
        Verify.Ncch(cia.Content);
        Verify.Tmd(raw, cia.Tmd, cia.Content);
        var (before, after) = (Ncch.Parse(Cia.Parse(template).Content), Ncch.Parse(cia.Content));
        var files = RomFsBuilder.Read(after.RomFs).ToDictionary(f => f.Path, f => f.Data);
        var old = RomFsBuilder.Read(before.RomFs).ToDictionary(f => f.Path, f => f.Data);
        Assert.Equal(old.Keys.Order(), files.Keys.Order());
        Assert.Equal(rom, files["rom/rom.bin"]);
        Assert.All(old.Where(f => f.Key != "rom/rom.bin"), f => Assert.Equal(f.Value, files[f.Key]));
        Assert.Equal(before.ExeFs.Get(".code"), after.ExeFs.Get(".code"));
        Assert.Equal(smdh, after.ExeFs.Get("icon"));
        Assert.Equal(banner, after.ExeFs.Get("banner"));
        Assert.Equal(0x0004000008123400UL, cia.TitleId);
        Assert.Equal(cia.TitleId, after.ProgramId);
        Assert.Equal("CGB-P-BNEE", after.ProductCode);
    }

    [Fact]
    public void A_cia_that_is_not_a_gbc_virtual_console_one_is_refused()
    {
        var e = Assert.Throws<InjectorException>(() =>
            GbcInjector.Inject(Synthetic.GbaTemplate(), Synthetic.GbcRom(), new GbcOptions { UniqueId = 1 }));
        Assert.Contains("Game Boy Color", e.Message);
    }

    [Fact]
    public void An_original_game_boy_job_gets_its_own_ids_and_product_code()
    {
        var dir = Directory.CreateTempSubdirectory("gb-").FullName;
        try
        {
            var rom = Path.Combine(dir, "Land (World).gb");
            var template = Path.Combine(dir, "base.cia");
            File.WriteAllBytes(rom, Synthetic.GbcRom("LAND", color: false));
            File.WriteAllBytes(template, Synthetic.GbcTemplate());
            var result = Injection.RunGbc(new GbcRequest { System = GameSystem.Gb, RomPath = rom, OutputPath = Path.Combine(dir, "out.cia"), Title = "Land", BaseCiaPath = template, Cartridge = true });
            Assert.InRange(result.UniqueId, Injection.GbIdFirst, Injection.GbIdLast);
            Assert.Equal("DMG-P-XXXX", Ncch.Parse(Cia.Parse(File.ReadAllBytes(result.Path)).Content).ProductCode);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData(1, "Land (USA, Europe)", "WLD")]
    [InlineData(0, "Land (World)", "WLD")]   // early world releases carry the byte of Japan
    [InlineData(0, "Land (Japan)", "JPN")]
    public void A_game_boy_file_name_says_the_region(int destination, string stem, string region)
    {
        var rom = Synthetic.GbcRom("LAND", color: false);
        rom[0x14A] = (byte)destination;
        rom[0x14D] = (byte)(rom[0x14D] + 1 - destination);   // keep the header checksum right
        Assert.Equal($"[CIA][GB] Land ({region}) (Rev 0).cia", Injection.OutputFileName(GameSystem.Gb, rom, stem));
    }

    [Fact]
    public void Original_game_boy_covers_come_from_its_own_collection() =>
        Assert.All(Covers.Urls(GameSystem.Gb, "Tetris (World)"), u => Assert.Contains("Nintendo_-_Game_Boy/", u));

    [Fact]
    public void No_two_consoles_share_a_title_id_range()
    {
        var ranges = new (uint First, uint Last)[]
        {
            (Injection.GbIdFirst, Injection.GbIdLast), (Injection.GbcIdFirst, Injection.GbcIdLast), (Injection.GbaIdFirst, Injection.GbaIdLast),
            (Injection.N64IdFirst, Injection.N64IdLast), (Injection.NdsIdFirst, Injection.NdsIdLast),
        }.OrderBy(r => r.First).ToList();
        Assert.All(ranges.Zip(ranges.Skip(1)), pair => Assert.True(pair.First.Last < pair.Second.First, $"{pair.First} overlaps {pair.Second}"));
    }

    [Theory]
    [InlineData(28, 4)]   // the first file names itself as its next sibling
    [InlineData(12, 8)]   // the root directory names itself as its first child
    public void A_base_whose_romfs_tables_loop_is_refused(int tableField, int entryField)
    {
        var image = RomFsBuilder.Build([("rom/rom.bin", new byte[16]), ("a.bin", new byte[16])]);
        var level3 = Bin.Align(0x60 + (int)Bin.U32(image, 8), 0x1000);
        var entry = level3 + (int)Bin.U32(image, level3 + tableField);
        Bin.Put32(image, entry + entryField, 0);
        var e = Assert.Throws<InjectorException>(() => RomFsBuilder.Read(image));
        Assert.Contains("loop", e.Message);
    }

    [Theory]
    [InlineData(28, 0x1000u)]      // a name longer than any file name
    [InlineData(32, 0x002F002Fu)]  // a name made of path separators
    public void A_base_with_a_bad_romfs_name_is_refused(int field, uint value)
    {
        var image = RomFsBuilder.Build([("ab", new byte[16]), ("cd", new byte[0x4000])]);
        var level3 = Bin.Align(0x60 + (int)Bin.U32(image, 8), 0x1000);
        Bin.Put32(image, level3 + (int)Bin.U32(image, level3 + 28) + field, value);
        Assert.Throws<InjectorException>(() => RomFsBuilder.Read(image));
    }

    [Theory]
    [InlineData("BAAE", 0, "USA")]
    [InlineData("BAAP", 0, "EUR")]
    [InlineData("BAAJ", 1, "JPN")]
    public void The_file_name_says_the_region_and_revision_of_the_header(string code, int revision, string region) =>
        Assert.Equal($"[CIA][GBC] My Game ({region}) (Rev {revision}).cia",
            Injection.OutputFileName(GameSystem.Gbc, Synthetic.GbcRom("MY GAME", code, (byte)revision), "My Game (World)"));

    [Fact]
    public void Covers_come_from_the_game_boy_color_collection() =>
        Assert.All(Covers.Urls(GameSystem.Gbc, "Shantae (USA)"), u => Assert.Contains("Nintendo_-_Game_Boy_Color", u));

    [Fact]
    public void A_job_reads_the_files_and_writes_the_cia()
    {
        var dir = Directory.CreateTempSubdirectory("gbc-").FullName;
        try
        {
            var rom = Path.Combine(dir, "Game (USA).gbc");
            var template = Path.Combine(dir, "base.cia");
            File.WriteAllBytes(rom, Synthetic.GbcRom());
            File.WriteAllBytes(template, Synthetic.GbcTemplate());
            var request = new GbcRequest { RomPath = rom, OutputPath = Path.Combine(dir, "out.cia"), Title = "Game", BaseCiaPath = template, Cartridge = true };
            var result = Injection.RunGbc(request);
            Assert.InRange(result.UniqueId, Injection.GbcIdFirst, Injection.GbcIdLast);
            Assert.Equal(TitleIds.Make(0x0004000000000000, result.UniqueId), Cia.Parse(File.ReadAllBytes(result.Path)).TitleId);
            var same = Assert.Throws<InjectorException>(() => Injection.RunGbc(new GbcRequest
            {
                RomPath = rom, OutputPath = template, Title = "Game", BaseCiaPath = template,
            }));
            Assert.Contains("overwrite", same.Message);
        }
        finally { Directory.Delete(dir, true); }
    }
}
