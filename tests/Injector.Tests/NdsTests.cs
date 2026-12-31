using System.Security.Cryptography;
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
        Assert.Equal("2220E0987EE241B050CC064BB3D4AC4F481588D8B07F257A4CAE833DAD4FEBF7", Convert.ToHexString(Bin.Sha256(code)));
    }

    // made-up keys; the expected values come from pyctr 0.7 with the same ones, not from this code
    private static readonly byte[] KeyX = [.. Enumerable.Range(0, 16).Select(i => (byte)i)];
    private static readonly byte[] KeyY = [.. Enumerable.Range(16, 16).Select(i => (byte)i)];
    private const string Installed = "/title/00040000/0f800000/content/000f8000.app";

    [Fact]
    public void The_sd_keys_give_the_same_values_as_pyctr()
    {
        var keys = SdKeys.FromKeys(KeyX, KeyY);
        Assert.Equal("09C4BDCE56980781E4E4FF89099D4162", Convert.ToHexString(SdKeys.NormalKey(KeyX, KeyY)));
        Assert.Equal(UInt128.Parse("E96D8F518E3352BA756479D16435FEA6", System.Globalization.NumberStyles.HexNumber), SdKeys.Counter(Installed));
        Assert.Equal("732c2efc2bfa2b0793ff03daeb2d4707", keys.Id0);
        Assert.Equal(Installed, NdsInjector.ContentPath(0xF8000));

        var data = Enumerable.Range(0, 48).Select(i => (byte)i).ToArray();
        keys.Apply(Installed, 0, data);
        Assert.Equal("C1263DB8568045D6A7F8A5A13CB2413675E1C930734F4966B5FF81A99C7C995334A319FCCF6A76F231A1E911C8340B33", Convert.ToHexString(data));
        data = [.. Enumerable.Range(0, 48).Select(i => (byte)i)];
        keys.Apply(Installed, 4096, data);
        Assert.Equal("8676E815258568B93C9AF59517212DEED9148C17661D25390A29631CAFB0EB3C61B688139188754E66A0218ECE32FB97", Convert.ToHexString(data));
    }

    [Fact]
    public void A_keys_folder_without_a_real_boot9_is_refused()
    {
        using var dir = new TempDir();
        Assert.Contains("boot9.bin", Assert.Throws<InjectorException>(() => SdKeys.Load(dir.Path)).Message);
        File.WriteAllBytes(Path.Combine(dir.Path, "boot9.bin"), new byte[0x10000]);
        Assert.Contains("not a dump", Assert.Throws<InjectorException>(() => SdKeys.Load(dir.Path)).Message);
    }

    [Theory]
    [InlineData(0x8000)] // a whole number of 0x200 blocks
    [InlineData(0x300123)] // spans several write buffers and needs padding
    public void A_cia_with_the_rom_installs_it_in_the_clear_and_every_hash_holds(int size)
    {
        var rom = Synthetic.NdsRom();
        Array.Resize(ref rom, size);
        new Random(1).NextBytes(rom.AsSpan(0x4000));
        Bin.Put32(rom, 0x20, 0x4000); // where the ARM9 program starts
        var keys = SdKeys.FromKeys(KeyX, KeyY);
        var output = new MemoryStream();
        NdsInjector.InjectWithRom(output, new NdsOptions { UniqueId = 0xF8000, Title = "A Game", GameCode = "ACVP" },
            new MemoryStream(rom), keys, "A Game (USA)", "/roms/nds");
        var d = output.ToArray();

        static int Up(long n) => (int)Bin.Align(n, 0x40);
        int certs = (int)Bin.U32(d, 8), ticketSize = (int)Bin.U32(d, 12), tmdSize = (int)Bin.U32(d, 16), meta = (int)Bin.U32(d, 20);
        var ticketAt = Up(0x2020) + Up(certs);
        var tmdAt = ticketAt + Up(ticketSize);
        var contentAt = tmdAt + Up(tmdSize);
        var tmd = d[tmdAt..(tmdAt + tmdSize)];
        var m = Cia.BodyStart(tmd);
        Assert.Equal(2, Bin.U16Be(tmd, m + 0x9E));
        Assert.Equal(0x000400000F800000UL, Bin.U64Be(tmd, m + 0x4C));

        var ncchSize = (int)Bin.U64Be(tmd, m + 0x9C4 + 8);
        var romSize = (int)Bin.U64Be(tmd, m + 0x9C4 + 0x30 + 8);
        Assert.Equal(Bin.Align(size, 0x200), romSize);
        Assert.Equal((ulong)(ncchSize + romSize), Bin.U64(d, 24));
        Assert.Equal(contentAt + ncchSize + Up(romSize) + Up(meta), d.Length);
        Assert.Equal(0xA0, d[0x20]); // contents 0 and 2
        Assert.Equal(0x05, d[ticketAt + Cia.BodyStart(d.AsSpan(ticketAt)) + 0x190]);
        Assert.Equal(0xF8000u, Bin.U32Be(tmd, m + 0x9C4 + 0x30));
        Assert.Equal(NdsInjector.RomContentIndex, Bin.U16Be(tmd, m + 0x9C4 + 0x34));

        var ncch = d[contentAt..(contentAt + ncchSize)];
        var installed = d[(contentAt + ncchSize)..(contentAt + ncchSize + romSize)];
        Assert.Equal(Bin.Sha256(ncch), tmd[(m + 0x9C4 + 0x10)..(m + 0x9C4 + 0x30)]);
        Assert.Equal(Bin.Sha256(installed), tmd[(m + 0x9C4 + 0x40)..(m + 0x9C4 + 0x60)]);
        Assert.Equal(2, Bin.U16Be(tmd, m + 0xC4 + 2));
        Assert.Equal(Bin.Sha256(tmd.AsSpan(m + 0x9C4, 0x60)), tmd[(m + 0xC8)..(m + 0xE8)]);
        Assert.Equal(Bin.Sha256(tmd.AsSpan(m + 0xC4, 0x900)), tmd[(m + 0xA4)..(m + 0xC4)]);

        // the installer takes a content only with a title header: a plain one, for the child content of this title
        Assert.Equal("NCCH"u8.ToArray(), installed[0x100..0x104]);
        Assert.Equal((uint)(romSize / 0x200), Bin.U32(installed, 0x104));
        Assert.Equal(0x000600000F800000UL, Bin.U64(installed, 0x108));
        Assert.Equal(0x000400000F800000UL, Bin.U64(installed, 0x118));
        Assert.Equal(0x04, installed[0x18F] & 0x04); // not encrypted
        Assert.Equal(1u, Bin.U32(installed, 0x1B0));
        Assert.Equal((uint)(romSize / 0x200 - 1), Bin.U32(installed, 0x1B4));
        Assert.Equal(1u, Bin.U32(installed, 0x1B8));
        Assert.Equal(Bin.Sha256(installed.AsSpan(0x200, 0x200)), installed[0x1E0..0x200]);

        // what the console writes to the card: the content XOR its keystream, which is the ROM again but for the header,
        // and the stub puts the ROM's own first bytes back there
        keys.Apply(Installed, 0, installed);
        Assert.Equal(rom[0x200..], installed[0x200..size]);
        Assert.All(installed[size..], b => Assert.Equal(0, b));

        Verify.Ncch(ncch);
        var files = RomFsBuilder.Read(Ncch.Parse(ncch).RomFs).ToDictionary(f => f.Path, f => f.Data);
        Assert.Equal(NdsInjector.SdForwarder(), files["sdcard.nds"]);
        Assert.Equal(rom[..0x200], files["header.bin"]);
        Assert.Equal(
            $"{keys.Id0}\n{Installed}\n16384\n{Convert.ToHexStringLower(rom.AsSpan(0x4000, 0x20))}\nA Game (USA)\nsd:/roms/nds/saves\n",
            Encoding.UTF8.GetString(files["vc.txt"]));
    }

    [Fact]
    public void The_sd_forwarder_reads_the_save_path_and_hands_other_games_to_the_original()
    {
        var binary = NdsInjector.SdForwarder().AsSpan();
        Assert.True(binary.IndexOf("sd:/_nds/ntr-forwarder/save.txt"u8) >= 0);
        Assert.True(binary.IndexOf("sd:/_nds/ntr-forwarder/sdcard.nds.orig"u8) >= 0);
        // the stub tells this file, and which build of it, from the user's by its last bytes (nds/build.sh)
        var tag = "NSUI-SDCARD:" + Convert.ToHexStringLower(SHA256.HashData(binary[..^28]))[..16];
        Assert.Equal(tag, Encoding.ASCII.GetString(binary[^28..]));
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
