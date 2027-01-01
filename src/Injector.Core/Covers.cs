using System.Text;
using System.Text.RegularExpressions;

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
    /// <param name="cover">Prefer the box art (for a cartridge label).</param>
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
                if (data is { Length: > 8 } && data[0] == 0x89 && data[1] == 'P') return data;
            }
            catch (HttpRequestException) { }
        }
        return null;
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
