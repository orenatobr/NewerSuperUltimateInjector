using System.Text;
using Injector.Core;
using Injector.Core.Art;
using Injector.Core.Formats;
using Injector.Core.Nds;
using SkiaSharp;
using Xunit;

namespace Injector.Tests;

public sealed class NdsTests
{
    private static NdsRomInfo Read(byte[] rom) => NdsRomInfo.Read(new MemoryStream(rom));

    private static byte[] Inject(string path = "sd:/roms/nds/Game.nds") => NdsInjector.Inject(new NdsOptions
    {
        UniqueId = 0xFF403, Title = "A Game", GameCode = "ACVP", LaunchPath = path,
    });

    [Fact]
    public void The_header_and_banner_give_the_code_revision_publisher_and_icon()
    {
        var info = Read(Synthetic.NdsRom("YR9P", 1));
        Assert.Equal("YR9P", info.GameCode);
        Assert.Equal(1, info.Revision);
        Assert.Equal("Acme", info.Publisher);
        using var icon = Images.Decode(info.Icon!);
        Assert.Equal((32, 32), (icon.Width, icon.Height));
        Assert.Equal(new SKColor(255, 0, 0), icon.GetPixel(0, 0));
        Assert.Equal(new SKColor(255, 0, 0), icon.GetPixel(31, 31));
    }

    [Fact]
    public void A_rom_without_a_banner_is_accepted_and_has_no_icon()
    {
        var info = Read(Synthetic.NdsRom(banner: false));
        Assert.Null(info.Icon);
        Assert.Null(info.Publisher);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(0x2000)]
    public void A_file_that_is_not_a_ds_rom_is_refused(int size) =>
        Assert.Throws<InjectorException>(() => Read(new byte[size]));

    [Theory]
    [InlineData("/roms/nds", "sd:/roms/nds/Game.nds")]
    [InlineData("sd:/roms/nds/", "sd:/roms/nds/Game.nds")]
    [InlineData(@"roms\nds", "sd:/roms/nds/Game.nds")]
    [InlineData("/", "sd:/Game.nds")]
    public void The_launch_path_is_built_from_the_folder_of_the_sd_card(string folder, string expected) =>
        Assert.Equal(expected, NdsInjector.LaunchPath(folder, "Game.nds"));

    [Fact]
    public void The_launch_path_is_composed_because_a_mac_can_hand_out_decomposed_names() =>
        Assert.Equal("sd:/roms/Pok\u00e9mon.nds", NdsInjector.LaunchPath("roms", "Poke\u0301mon.nds"));

    [Theory]
    [InlineData("roms", "What?.nds")]
    [InlineData("ro:ms", "Game.nds")]
    [InlineData("roms", "line\nbreak.nds")]
    public void A_path_the_sd_card_cannot_hold_is_refused(string folder, string name) =>
        Assert.Throws<InjectorException>(() => NdsInjector.LaunchPath(folder, name));

    [Fact]
    public void The_cia_holds_the_launch_path_alone_without_a_newline_and_the_hashes_hold()
    {
        var cia = Cia.Parse(Inject("sd:/roms/nds/Castlevania (Europe).nds"));
        Verify.Ncch(cia.Content);
        var ncch = Ncch.Parse(cia.Content);
        var file = Assert.Single(RomFsBuilder.Read(ncch.RomFs));
        Assert.Equal("path.txt", file.Path);
        Assert.Equal("sd:/roms/nds/Castlevania (Europe).nds", Encoding.UTF8.GetString(file.Data));
        Assert.Equal(0x000400000FF40300UL, cia.TitleId);
        Assert.Equal(cia.TitleId, ncch.ProgramId);
        Assert.Equal("CTR-H-ACVP", ncch.ProductCode);
        Assert.Equal("A Game", Encoding.ASCII.GetString(ncch.ExHeader, 0, 6));
    }

    [Fact]
    public void The_title_version_is_above_the_one_of_a_yanbf_forwarder_so_that_it_installs_over_it()
    {
        var cia = Cia.Parse(Inject());
        Assert.True(Bin.U16Be(cia.Tmd, Cia.BodyStart(cia.Tmd) + 0x9C) > (1 << 10 | 6 << 4 | 3));
    }

    [Fact]
    public void The_stub_inside_the_template_is_the_one_that_was_built_and_reviewed()
    {
        var code = Ncch.Parse(Cia.Parse(NdsInjector.BuiltInTemplate()).Content).ExeFs.Get(".code");
        Assert.Equal("2173BCE593BFD70F8B3AE62CED8B3FAF39B6736B31C02407E1A4F7D8344F1CA1", Convert.ToHexString(Bin.Sha256(code)));
    }

    [Theory]
    [InlineData("AMHP", 1, "[CIA][NDS] Metroid Prime - Hunters (EUR) (Rev 1).cia")]
    [InlineData("IRBO", 0, "[CIA][NDS] Metroid Prime - Hunters (WLD) (Rev 0).cia")]
    public void The_default_name_reads_region_and_revision_from_the_ds_header(string code, byte revision, string expected) =>
        Assert.Equal(expected, Injection.OutputFileName(GameSystem.Nds, Synthetic.NdsRom(code, revision), "Metroid Prime - Hunters (Europe) (En,Fr)"));

    [Fact]
    public void A_job_writes_a_cia_with_the_path_of_the_rom_and_an_id_that_does_not_change()
    {
        using var dir = new TempDir();
        var rom = Path.Combine(dir.Path, "Hero (USA).nds");
        File.WriteAllBytes(rom, Synthetic.NdsRom());
        var request = new NdsRequest { RomPath = rom, OutputPath = Path.Combine(dir.Path, "h.cia"), Title = "Hero", SdFolder = "/roms/nds", Cartridge = true };
        var first = Injection.RunNds(request);
        var second = Injection.RunNds(request);
        Assert.Equal(first.UniqueId, second.UniqueId);
        Assert.InRange(first.UniqueId, Injection.NdsIdFirst, Injection.NdsIdLast);
        Assert.Contains(first.Notes, n => n.Contains("sd:/roms/nds/Hero (USA).nds"));
        var ncch = Ncch.Parse(Cia.Parse(File.ReadAllBytes(first.Path)).Content);
        Assert.Equal("sd:/roms/nds/Hero (USA).nds", Encoding.UTF8.GetString(RomFsBuilder.Read(ncch.RomFs)[0].Data));
        Assert.Equal("Acme", Encoding.Unicode.GetString(ncch.ExeFs.Get("icon"), 0x8 + 0x80 + 0x100, 8));
    }

    [Fact]
    public void Covers_come_from_the_ds_collection() =>
        Assert.Contains("Nintendo_-_Nintendo_DS", Covers.Urls(GameSystem.Nds, "Game (USA)")[0]);
}
