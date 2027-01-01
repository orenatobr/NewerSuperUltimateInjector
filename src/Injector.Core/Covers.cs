using System.Text;
using System.Text.RegularExpressions;
using Injector.Core.Art;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core;

/// <summary>The consoles the app can inject for.</summary>
public enum GameSystem
{
    /// <summary>The original Game Boy, as a Virtual Console title.</summary>
    Gb,
    /// <summary>Game Boy Advance, as a Virtual Console title.</summary>
    Gba,
    /// <summary>Nintendo 64, through ctr64.</summary>
    N64,
    /// <summary>Nintendo DS, as a forwarder that starts the ROM from the SD card with nds-bootstrap.</summary>
    Nds,
    /// <summary>Game Boy Color, in the Virtual Console emulator of a CIA the user gives.</summary>
    Gbc,
}

/// <summary>Finds a title screen for a ROM in the public libretro-thumbnails collection (only when the user asks).</summary>
public static partial class Covers
{
    private const long MaxBytes = 8 << 20;
    private const string Base = "https://raw.githubusercontent.com/libretro-thumbnails/";

    /// <summary>
    /// The candidate image URLs for a ROM, best first: title screen, in-game snap, then box art. For a cartridge label the box art
    /// comes first, since a label shows the cover of the game.
    /// </summary>
    public static IReadOnlyList<string> Urls(GameSystem system, string romFileStem, bool cover = false)
    {
        var repo = system switch
        {
            GameSystem.Gb => "Nintendo_-_Game_Boy",
            GameSystem.Gba => "Nintendo_-_Game_Boy_Advance",
            GameSystem.N64 => "Nintendo_-_Nintendo_64",
            GameSystem.Gbc => "Nintendo_-_Game_Boy_Color",
            _ => "Nintendo_-_Nintendo_DS",
        };
        var names = new[] { romFileStem, RevisionTag().Replace(romFileStem, "").Trim() }.Distinct().Select(Safe).Distinct().ToList();
        var order = cover ? new[] { "Named_Boxarts", "Named_Titles", "Named_Snaps" } : new[] { "Named_Titles", "Named_Snaps", "Named_Boxarts" };
        return (from folder in order
                from name in names
                select $"{Base}{repo}/master/{folder}/{Uri.EscapeDataString(name)}.png").ToList();
    }

    /// <summary>libretro file names replace the characters a file system dislikes with underscores.</summary>
    public static string Safe(string name) => new string(name.Select(c => "&*/:`<>?\\|\"".Contains(c) ? '_' : c).ToArray());

    /// <summary>Downloads the first candidate that exists, or returns <c>null</c>.</summary>
    /// <param name="http">The client.</param>
    /// <param name="system">The console of the ROM.</param>
    /// <param name="romFileStem">The ROM's file name without extension.</param>
    /// <param name="cover">Prefer the box art (for a cartridge label), fitted to the label by <see cref="LabelArt"/>.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task<byte[]?> TryDownloadAsync(HttpClient http, GameSystem system, string romFileStem, bool cover = false, CancellationToken ct = default)
    {
        foreach (var url in Urls(system, romFileStem, cover))
        {
            try
            {
                var data = await GetAsync(http, url, ct);
                // a second name of a game is a link in the repository, served as the text of the target's file name
                if (data is { Length: <= 256 } && Encoding.UTF8.GetString(data) is var alias && alias.EndsWith(".png", StringComparison.Ordinal)
                    && alias.IndexOfAny(['/', '\\']) < 0)
                    data = await GetAsync(http, url[..(url.LastIndexOf('/') + 1)] + Uri.EscapeDataString(alias), ct);
                if (data is { Length: > 8 } && data[0] == 0x89 && data[1] == 'P')
                    // a Japanese box has no name down its side
                    return cover && url.Contains("/Named_Boxarts/") && !romFileStem.Contains("(Japan") ? LabelArt(data, system) : data;
            }
            catch (HttpRequestException) { }
        }
        return null;
    }

    /// <summary>
    /// A Game Boy, Game Boy Color or GBA box has the console's name down its left side (and a GBA one its seals along the bottom),
    /// which a cartridge label does not. The art between them is kept whole, at the shape of the label, with a blurred copy of
    /// itself on the sides. Anything else (another console, a box that is not square, not a picture) is returned as it is.
    /// </summary>
    /// <param name="boxArt">The box art.</param>
    /// <param name="system">The console of the box.</param>
    public static byte[] LabelArt(byte[] boxArt, GameSystem system)
    {
        var (spine, keep, kind) = system switch
        {
            GameSystem.Gb => (0.21f, 1f, CartridgeKind.Gb),
            GameSystem.Gbc => (0.21f, 1f, CartridgeKind.Gbc),
            GameSystem.Gba => (0.242f, 0.865f, CartridgeKind.Gba),
            _ => (0f, 0f, default(CartridgeKind)),
        };
        if (spine == 0) return boxArt;
        SKBitmap decoded;
        try { decoded = Images.Decode(boxArt); } // refuses a picture with too many pixels before unpacking it
        catch (InjectorException) { return boxArt; } // whoever reads the picture next says what is wrong with it
        using var box = decoded;
        // libretro's boxes are 512 pixels; far outside that it is not a box art to rework
        if (box.Height is < 64 or > 2048 || Math.Abs((float)box.Width / box.Height - 1) > 0.1f) return boxArt;

        var left = (int)(box.Width * spine);
        using var art = new SKBitmap(box.Width - left, (int)(box.Height * keep));
        using (var c = new SKCanvas(art)) c.DrawBitmap(box, -left, 0);
        var (width, height) = (art.Height * CartridgeBanner.LabelWidthOf(kind) / CartridgeBanner.LabelHeightOf(kind), art.Height);
        using var label = new SKBitmap(width, height);
        using (var c = new SKCanvas(label))
        {
            using var blur = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(height / 25f, height / 25f, SKShaderTileMode.Clamp) };
            var tall = art.Height * (float)width / art.Width;
            using var image = SKImage.FromBitmap(art);
            c.DrawImage(image, new SKRect(0, (height - tall) / 2, width, (height + tall) / 2), new SKSamplingOptions(SKFilterMode.Linear), blur);
            c.DrawBitmap(art, (width - art.Width) / 2f, 0);
        }
        using var data = label.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static async Task<byte[]?> GetAsync(HttpClient http, string url, CancellationToken ct)
    {
        using var r = await http.GetAsync(url, ct);
        if (!r.IsSuccessStatusCode || r.Content.Headers.ContentLength > MaxBytes) return null;
        var data = await r.Content.ReadAsByteArrayAsync(ct);
        return data.Length <= MaxBytes ? data : null;
    }

    [GeneratedRegex(@"\s*\((Rev \d+|v\d[\d.]*|Beta[^)]*|Proto[^)]*)\)")]
    private static partial Regex RevisionTag();
}
