using System.Text;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Nds;

/// <summary>What the injector learns from a DS ROM. Only the header and the banner are read: the ROM itself stays on the SD card.</summary>
/// <param name="Header">The first 0x200 bytes.</param>
/// <param name="GameCode">The four character code at 0x0C.</param>
/// <param name="Revision">The version byte at 0x1E.</param>
/// <param name="Icon">The ROM's own 32x32 icon as a PNG, or <c>null</c> when it has no banner.</param>
/// <param name="Publisher">The last line of the English title in the banner, or <c>null</c>.</param>
public sealed record NdsRomInfo(byte[] Header, string GameCode, int Revision, byte[]? Icon, string? Publisher)
{
    private const int HeaderSize = 0x200;

    // version, checksums, icon (0x20), palette (0x220) and the six titles of the first banner version
    private const int BannerSize = 0x840, BannerIcon = 0x20, BannerPalette = 0x220, EnglishTitle = 0x340, TitleBytes = 0x100;

    /// <summary>Reads the header and the banner.</summary>
    /// <param name="rom">A seekable stream with the ROM.</param>
    /// <exception cref="InjectorException">The file is not a DS ROM.</exception>
    public static NdsRomInfo Read(Stream rom)
    {
        var header = new byte[HeaderSize];
        // 0xCF56 is the CRC of the logo every DS ROM carries in its header (retail and homebrew alike)
        if (rom.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize || Bin.U16(header, 0x15C) != 0xCF56)
            throw new InjectorException("This is not a DS ROM (unknown header).");
        var code = Encoding.ASCII.GetString(header, 0x0C, 4);
        var at = (long)Bin.U32(header, 0x68);
        var banner = new byte[BannerSize];
        if (at >= HeaderSize && at + BannerSize <= rom.Length)
        {
            rom.Position = at;
            rom.ReadExactly(banner);
        }
        if (Bin.U16(banner, 0) == 0) return new(header, code, header[0x1E], null, null); // no banner

        var lines = Encoding.Unicode.GetString(banner, EnglishTitle, TitleBytes).Split('\0')[0]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(header, code, header[0x1E], IconPng(banner), lines.Length > 1 ? lines[^1] : null);
    }

    /// <summary>The icon: 4x4 tiles of 8x8 pixels, 4 bits each (the low nibble is the left pixel), BGR555 palette, colour 0 transparent.</summary>
    private static byte[] IconPng(byte[] banner)
    {
        using var icon = new SKBitmap(32, 32, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var i = 0; i < 32 * 32; i++)
        {
            int tile = i / 64, x = tile % 4 * 8 + i % 8, y = tile / 4 * 8 + i % 64 / 8;
            var index = (banner[BannerIcon + i / 2] >> (i % 2 * 4)) & 0xF;
            var c = Bin.U16(banner, BannerPalette + index * 2);
            static byte Channel(int v) => (byte)(v << 3 | v >> 2);
            icon.SetPixel(x, y, index == 0 ? SKColors.Transparent : new SKColor(Channel(c & 31), Channel(c >> 5 & 31), Channel(c >> 10 & 31)));
        }
        return Images.Png(icon);
    }
}
