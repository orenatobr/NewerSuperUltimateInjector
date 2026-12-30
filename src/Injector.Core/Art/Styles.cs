using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>
/// The app's own Virtual Console look, drawn from plain shapes and colours: an icon with the bevel frame and a banner picture with a
/// framed screen and a name plate. Used when no template is at hand; it resembles the real thing without copying any of its art.
/// </summary>
public static class Styles
{
    private static readonly SKColor Green = new(52, 158, 78), Purple = new(122, 92, 180);

    /// <summary>48x48 icon: a bevel, a black square and the game's 4:3 picture on it.</summary>
    public static SKBitmap Icon(SKBitmap picture)
    {
        var o = Bevel(SKColors.Black);
        using var c = new SKCanvas(o);
        using var pic = Images.Cover(picture, 40, 30);
        c.DrawBitmap(pic, 4, 9);
        return o;
    }

    /// <summary>The same bevel around a game's own square icon, drawn at its real size on white, as the DS menu shows it.</summary>
    public static SKBitmap SquareIcon(SKBitmap icon)
    {
        var o = Bevel(SKColors.White);
        using var c = new SKCanvas(o);
        using var pic = Images.Resize(icon, 32, 32);
        c.DrawBitmap(pic, 8, 8);
        return o;
    }

    private static SKBitmap Bevel(SKColor screen)
    {
        var o = new SKBitmap(48, 48, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(SKColors.Black);
        void Band(int x, int y, int w, int h, byte r, byte g, byte b)
        {
            using var p = new SKPaint { Color = new SKColor(r, g, b) };
            c.DrawRect(x, y, w, h, p);
        }
        Band(0, 0, 2, 48, 180, 174, 180); Band(2, 0, 2, 48, 139, 141, 139);
        Band(44, 0, 2, 48, 139, 141, 139); Band(46, 0, 2, 48, 180, 174, 180);
        Band(0, 0, 48, 2, 255, 250, 255); Band(0, 2, 48, 2, 98, 101, 98);
        Band(0, 44, 48, 2, 190, 187, 197); Band(0, 46, 48, 2, 100, 101, 98);
        using var fill = new SKPaint { Color = screen };
        c.DrawRect(4, 4, 40, 40, fill);
        return o;
    }

    /// <summary>
    /// 256x128 banner picture: the game's screen in a rounded frame, and under it a plate with the console tag on the left and the
    /// title and release year on the right.
    /// </summary>
    /// <param name="picture">The game's picture.</param>
    /// <param name="title">Name for the plate.</param>
    /// <param name="year">Release year, or <c>null</c>.</param>
    /// <param name="tag">Console tag for the badge, such as "N64".</param>
    /// <param name="green">Green frame (N64) instead of purple (GBA).</param>
    public static SKBitmap Banner(SKBitmap picture, string title, string? year, string tag, bool green)
    {
        var o = new SKBitmap(256, 128, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(o);
        c.Clear(new SKColor(225, 228, 233));
        using (var frame = new SKPaint { Color = green ? Green : Purple, IsAntialias = true })
            c.DrawRoundRect(new SKRect(66, 3, 190, 97), 7, 7, frame);
        using (var pic = Images.Cover(picture, 116, 87))
        using (var clip = new SKPath())
        {
            clip.AddRoundRect(new SKRect(70, 7, 186, 94), 3, 3);
            c.Save();
            c.ClipPath(clip, antialias: true);
            c.DrawBitmap(pic, 70, 7);
            c.Restore();
        }

        DrawPlate(c, new SKRect(6, 101, 250, 125), title, year, tag, 6);
        return o;
    }

    /// <summary>
    /// Draws the name plate into <paramref name="area"/>: a white rounded plate with the console tag in a grey badge on the left and
    /// the title and release year on the right. Everything is laid out relative to the height of the area (24 pixels in the banner).
    /// </summary>
    /// <param name="c">Where to draw.</param>
    /// <param name="area">The plate.</param>
    /// <param name="title">Name for the plate.</param>
    /// <param name="year">Release year, or <c>null</c>.</param>
    /// <param name="tag">Console tag for the badge, such as "N64".</param>
    /// <param name="corner">Corner radius of the plate in pixels.</param>
    public static void DrawPlate(SKCanvas c, SKRect area, string title, string? year, string tag, float corner)
    {
        var s = area.Height / 24f;
        using var face = Face();
        using (var plate = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var edge = new SKPaint { Color = new SKColor(170, 174, 182), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f * s })
        {
            c.DrawRoundRect(area, corner, corner, plate);
            c.DrawRoundRect(area, corner, corner, edge);
        }
        var badge = new SKRect(area.Left + 4 * s, area.Top + 4 * s, area.Left + 50 * s, area.Bottom - 4 * s);
        using (var grey = new SKPaint { Color = new SKColor(140, 144, 152), IsAntialias = true })
            c.DrawRoundRect(badge, 4 * s, 4 * s, grey);
        var baseline = area.Top + 16 * s;
        using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var tagFont = new SKFont(face, 12 * s))
            c.DrawText(tag, badge.MidX, baseline, SKTextAlign.Center, tagFont, white);

        using var ink = new SKPaint { Color = new SKColor(32, 32, 32), IsAntialias = true };
        var line = string.IsNullOrWhiteSpace(year) ? title : $"{title}  ({year})";
        var room = area.Right - badge.Right - 14 * s;
        using var f = new SKFont(face, FitUnits(face, line, room, s) * s);
        c.DrawText(line, (badge.Right + area.Right) / 2, baseline, SKTextAlign.Center, f, ink);
    }

    /// <summary>The biggest size (12 down to 7, in the units of the plate: a 24 pixel plate has one unit per pixel) at which the line fits.</summary>
    private static int FitUnits(SKTypeface face, string line, float room, float s)
    {
        for (var size = 12; size > 7; size--)
        {
            using var f = new SKFont(face, size * s);
            if (f.MeasureText(line) <= room) return size;
        }
        return 7;
    }

    // ---- the name plate of the 3D cartridge ----

    // The plate of the 3D cartridge lives in a 256x32 piece of the texture and is always a tall one: the model gives its face a 4:1
    // shape, and the drawing is made in 256x64 and squeezed to half its height to fit the 32 rows (like the back of the cartridge), so
    // on screen the letters are as wide as they are tall. A title that is long for one line would shrink to a size nobody can read on
    // the console (the plate is about 150 pixels wide there, 0.6 pixel per texel), so it goes in two lines; a title that fits in one
    // line at a good size stays in one, in the middle of the white part of the plate.

    /// <summary>The smallest letter size (in texels, which are 0.6 screen pixels wide) the plate may use; below it the text is unreadable.</summary>
    public const float ReadableSize = 12f;

    private const float TallMinSize = ReadableSize, TallMaxSize = 22f, OneLineMinSize = 14f;
    private const float TallLeft = 66f, TallRight = 247f; // where the text goes on the plate, in its 256x64 drawing space

    /// <summary>How the name plate of the cartridge shows a title.</summary>
    /// <param name="Lines">The text lines, one or two; the year is in parentheses after the title, which is the end of the last line.</param>
    /// <param name="Size">Letter size in texels.</param>
    /// <param name="Condense">Horizontal scale of the letters (1 is the normal width).</param>
    public sealed record PlateLayout(string[] Lines, float Size, float Condense);

    /// <summary>Decides how the plate of the 3D cartridge shows <paramref name="title"/>.</summary>
    /// <param name="title">The game's name.</param>
    /// <param name="year">The release year, or <c>null</c>.</param>
    public static PlateLayout Layout(string title, string? year)
    {
        using var face = Face();
        var width = TallRight - TallLeft;
        // the year is where it is on every plate: in parentheses after the title, at the end of the last line
        var tail = string.IsNullOrWhiteSpace(year) ? "" : $"  ({year})";

        // one line, when the letters can stay big
        using (var f = new SKFont(face, TallMaxSize))
        {
            var one = title + tail;
            var size = (float)Math.Floor(Math.Min(TallMaxSize, TallMaxSize * width / f.MeasureText(one)));
            if (size >= OneLineMinSize) return new PlateLayout([one], size, 1);
        }

        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] lines = [title + tail];
        if (words.Length > 1)
        {
            // the split that lets the letters be biggest; a split after a colon or a dash reads better, so it wins when it is close
            using var probe = new SKFont(face, 20);
            var bestScore = float.MinValue;
            for (var i = 1; i < words.Length; i++)
            {
                string[] candidate = [string.Join(' ', words[..i]), string.Join(' ', words[i..]) + tail];
                var wide = Math.Max(probe.MeasureText(candidate[0]), probe.MeasureText(candidate[1]));
                var score = Math.Min(TallMaxSize, 20 * width / wide) + (candidate[0].EndsWith(':') || words[i] == "-" ? 1.5f : 0);
                if (score > bestScore) (bestScore, lines) = (score, candidate);
            }
        }

        float Widest(float size)
        {
            using var f = new SKFont(face, size);
            return lines.Max(l => f.MeasureText(l));
        }
        var chosen = TallMaxSize;
        while (chosen > TallMinSize && Widest(chosen) > width) chosen--;
        var condense = 1f;
        if (Widest(chosen) > width)
        {
            // still too wide at the smallest size: narrower letters, then a cut of the title with an ellipsis (the year stays)
            condense = Math.Max(0.75f, width / Widest(chosen));
            using var f = new SKFont(face, chosen) { ScaleX = condense };
            for (var n = 0; n < lines.Length; n++)
            {
                var end = n == lines.Length - 1 ? tail : "";
                var core = lines[n][..^end.Length];
                while (f.MeasureText(core + end) > width && core.Length > 1)
                {
                    core = core.TrimEnd('…')[..^1].TrimEnd() + "…";
                    lines[n] = core + end;
                }
            }
        }
        return new PlateLayout(lines, chosen, condense);
    }

    /// <summary>
    /// Draws the plate (see <see cref="Layout"/>) into a 256x64 space: the white plate, the grey badge with the console tag and
    /// the title in two lines, with the year in parentheses at the end of the last one.
    /// </summary>
    /// <param name="c">Where to draw (the caller squeezes it to the 32 rows of the texture).</param>
    /// <param name="layout">The lines (the year is at the end of the last one) and the size.</param>
    /// <param name="tag">Console tag for the badge, such as "N64".</param>
    public static void DrawTallPlate(SKCanvas c, PlateLayout layout, string tag)
    {
        using var face = Face();
        var area = new SKRect(2, 2, 254, 62);
        using (var plate = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var edge = new SKPaint { Color = new SKColor(170, 174, 182), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 })
        {
            c.DrawRoundRect(area, 6, 6, plate);
            c.DrawRoundRect(area, 6, 6, edge);
        }
        // the same pill as the one line plate has (46 wide and 4 in from the edge in a plate 24 tall), in the middle of the plate
        const float unit = 28f / 24;
        var badge = new SKRect(2 + 4 * unit, 32 - 9.35f, 2 + 50 * unit, 32 + 9.35f);
        using (var grey = new SKPaint { Color = new SKColor(140, 144, 152), IsAntialias = true })
            c.DrawRoundRect(badge, 4 * unit, 4 * unit, grey);
        using (var white = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var tagFont = new SKFont(face, 12 * unit))
            c.DrawText(tag, badge.MidX, 32 + 12 * unit * 0.36f, SKTextAlign.Center, tagFont, white);

        using var ink = new SKPaint { Color = new SKColor(32, 32, 32), IsAntialias = true };
        using var f = new SKFont(face, layout.Size) { ScaleX = layout.Condense };
        var pitch = layout.Size * 1.12f;
        var block = (layout.Lines.Length - 1) * pitch + layout.Size * 0.72f;
        var baseline = 32 - block / 2 + layout.Size * 0.72f;
        var x = (TallLeft + TallRight) / 2;
        foreach (var l in layout.Lines)
        {
            c.DrawText(l, x, baseline, SKTextAlign.Center, f, ink);
            baseline += pitch;
        }
    }

    /// <summary>A bold sans typeface; falls back to whatever the system has.</summary>
    public static SKTypeface Face() =>
        SKTypeface.FromFamilyName("Arial", new SKFontStyle(SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright))
        ?? SKTypeface.Default;

    /// <summary>Greedy word wrap by measured width.</summary>
    public static List<string> Wrap(string text, SKFont font, float width)
    {
        var lines = new List<string> { "" };
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = (lines[^1] + " " + word).Trim();
            if (lines[^1].Length > 0 && font.MeasureText(candidate) > width) lines.Add(word); else lines[^1] = candidate;
        }
        return lines;
    }
}
