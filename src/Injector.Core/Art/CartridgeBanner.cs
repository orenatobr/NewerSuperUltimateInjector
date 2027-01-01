using System.Numerics;
using Injector.Core.Formats;
using SkiaSharp;

namespace Injector.Core.Art;

/// <summary>The cartridge a 3D banner shows.</summary>
public enum CartridgeKind
{
    /// <summary>A Game Boy Advance cartridge: wide and flat, with a narrower connector foot.</summary>
    Gba,
    /// <summary>A Nintendo 64 cartridge: taller and squarer, with a narrower connector foot.</summary>
    N64,
    /// <summary>A Nintendo DS game card: a small, nearly square card with its contacts on the back.</summary>
    Ds,
    /// <summary>A Game Boy Color cartridge: matte grey plastic, a little taller than wide.</summary>
    Gbc,
    /// <summary>An original Game Boy cartridge.</summary>
    Gb,
}

/// <summary>
/// The app's own 3D banner: a cartridge with the game's picture on its label that rests facing the front for a few seconds and then
/// turns once around, the way the HOME Menu shows some Game Boy titles. The model is authored here (nothing of Nintendo's): the
/// plain banner model of bannertool (MIT) provides the file skeleton, and the geometry, the texture and a turning animation are
/// written into it. The sound is the app's own jingle.
/// </summary>
/// <remarks>
/// This has been checked by reading the result back with the app's own CGFX reader and by drawing it, never on a console.
/// </remarks>
public static class CartridgeBanner
{
    /// <summary>Height in texture pixels of the label region; the picture is cropped to the proportion of the label.</summary>
    public static int LabelHeightOf(CartridgeKind kind) => kind == CartridgeKind.Gba ? 120 : 160;

    /// <summary>Width in texture pixels of the label region: a GBA label is 2:1 (as on the real cartridge), an N64 and a DS label are nearly square (taller than wide), a Game Boy Color label is a little wider than tall.</summary>
    public static int LabelWidthOf(CartridgeKind kind) => kind switch { CartridgeKind.Gba => 240, CartridgeKind.N64 => 140, CartridgeKind.Gbc or CartridgeKind.Gb => 190, _ => 144 };

    // The DS label leaves this region of the atlas free (x, y, width, height): the contacts on the back of the card are drawn there.
    private const int ContactsX = 146, ContactsWidth = 108, ContactsHeight = 40;

    /// <summary>The animation: seconds at rest facing the front, then seconds for one turn (30 frames per second in the file).</summary>
    private const float RestFrames = 150, TurnFrames = 60, EndFrames = 300;

    // The texture (256x256) from the top: the label, the name plate under it (256x32), four small cells of plain grey for the plastic
    // and the label of the back (squeezed into 40 rows; it is drawn at its real proportion and stretched back when it is mapped).
    private const int AtlasWidth = 256, AtlasHeight = 256, PlateTop = 160, PlateHeight = 32, StripTop = 192, CellHeight = 6;
    private const int BackTop = StripTop + 4 * CellHeight, BackHeight = AtlasHeight - BackTop;

    /// <summary>Height of the whole model (cartridge, gap and plate) in model units; the cartridge is scaled to fit it.</summary>
    private const float ModelHeight = 13.4f, PlateGap = 0.5f;

    /// <summary>Builds the banner: the cartridge with its name plate, and the sound.</summary>
    /// <param name="kind">Which cartridge.</param>
    /// <param name="label">The picture for the label (any size; it is cropped to the label's proportion).</param>
    /// <param name="title">Name on the plate.</param>
    /// <param name="year">Release year on the plate, or <c>null</c>.</param>
    public static Banner Build(CartridgeKind kind, SKBitmap label, string title, string? year) =>
        new(BuildModel(kind, label, title, year), Banner.Resource("jingle.bcwav"));

    /// <summary>Builds the CGFX model of the cartridge and its name plate.</summary>
    public static byte[] BuildModel(CartridgeKind kind, SKBitmap label, string title, string? year)
    {
        var plate = Styles.Layout(title, year);
        var mesh = Geometry(kind);
        using var atlas = Atlas(kind, label, title, year, plate);
        return Assemble(Banner.Resource("banner-model.cgfx"), mesh, Pica.Encode(atlas, PicaFormat.Rgba4));
    }

    // ---- geometry ----

    private readonly record struct Vertex(float X, float Y, float Z, float U, float V);

    private sealed class Mesh
    {
        public List<Vertex> Vertices { get; } = [];

        public List<byte> Indices { get; } = [];

        /// <summary>Number of indices that belong to the cartridge; the ones after it are the name plate (its own sub mesh and bone).</summary>
        public int PlateStart { get; set; }

        /// <summary>Adds a convex polygon (counter-clockwise seen from where <paramref name="facing"/> points) as a fan.</summary>
        public void Polygon(IReadOnlyList<Vertex> corners, Vector3 facing) => Face([.. corners.Select(Add)], facing);

        private readonly Dictionary<Vertex, int> known = [];

        /// <summary>
        /// Adds a vertex and returns its index, to build faces that share vertices. A vertex that is exactly like one that is already
        /// there is not added again: the shading is in the texture, so two such vertices cannot be told apart.
        /// </summary>
        public int Add(Vertex vertex)
        {
            if (known.TryGetValue(vertex, out var index)) return index;
            Vertices.Add(vertex);
            return known[vertex] = Vertices.Count - 1;
        }

        /// <summary>Adds a convex face on vertices that are already there, wound so that it is seen from where <paramref name="facing"/> points.</summary>
        public void Face(IReadOnlyList<int> corners, Vector3 facing)
        {
            var normal = Vector3.Cross(Pos(Vertices[corners[1]]) - Pos(Vertices[corners[0]]), Pos(Vertices[corners[2]]) - Pos(Vertices[corners[0]]));
            var list = normal.LengthSquared() > 0 && Vector3.Dot(normal, facing) < 0 ? corners.Reverse().ToList() : corners.ToList();
            for (var i = 1; i + 1 < list.Count; i++)
            {
                Indices.Add((byte)list[0]);
                Indices.Add((byte)list[i]);
                Indices.Add((byte)list[i + 1]);
            }
        }

        private static Vector3 Pos(Vertex v) => new(v.X, v.Y, v.Z);
    }

    /// <summary>
    /// The outline and label of a cartridge: convex front pieces, the outline to extrude, the label rectangle and the depth. The
    /// pieces from <c>DarkFrom</c> on get the darker plastic, <c>Marks</c> are thin dark rectangles on the front (centre x, centre y,
    /// half width, half height) and <c>Decals</c> are convex polygons painted on it. The label sits in a recess <c>Recess</c> deep
    /// with its corners cut by <c>Chamfer</c>; <c>Bevel</c> is the width of the lit and shaded strips along the edge.
    /// </summary>
    private sealed record Shape(
        Vector2[][] Pieces, Vector2[] Outline, Vector2 LabelCenter, Vector2 LabelSize, float Depth, float ConnectorY,
        float Recess, float Chamfer, float Bevel,
        Vector4[]? Marks = null, Vector2[][]? Decals = null, int DarkFrom = 1, Vector4 Back = default, Vector4[]? BackMarks = null, Vector4? BackColumn = null, int MarkCell = CellDark,
        float CutBottomLeft = 0, Vector4? Contacts = null, (Vector2[] Outer, Vector2[] Inner)? Hollow = null);

    private static Shape ShapeOf(CartridgeKind kind) => kind == CartridgeKind.Gb
        // the original Game Boy cartridge, from a photo of one beside a Color one: the same moulding with the top right corner cut
        // out, where the console's power switch locks it in
        ? ShapeOf(CartridgeKind.Gbc) with
        {
            Pieces =
            [
                [new(-6.9f, -8.1f), new(6.9f, -8.1f), new(7.1f, -7.9f), new(7.1f, 7.2f), new(-7.0143f, 7.2f), new(-7.1f, 6.9f), new(-7.1f, -7.9f)],
                [new(-7.0143f, 7.2f), new(5.6f, 7.2f), new(5.6f, 8.1f), new(-6.4f, 8.1f), new(-6.9f, 7.6f)],
            ],
            Outline =
            [
                new(-6.9f, -8.1f), new(6.9f, -8.1f), new(7.1f, -7.9f), new(7.1f, 7.2f), new(5.6f, 7.2f), new(5.6f, 8.1f),
                new(-6.4f, 8.1f), new(-6.9f, 7.6f), new(-7.0143f, 7.2f), new(-7.1f, 6.9f), new(-7.1f, -7.9f),
            ],
        }
        : kind == CartridgeKind.Gbc
        // Game Boy Color cartridge (57 x 65 x 8 mm, 14.2 x 16.2 x 2.1 here), measured on a photo of a real one: rounded top
        // corners, a recess with round ends across the top (the real one has its lettering there, left out), grip ridges on both
        // sides of it, a label a little wider than tall and an arrow under it. One screw in the middle of the back.
        ? new Shape(
            [[
                new(-6.9f, -8.1f), new(6.9f, -8.1f), new(7.1f, -7.9f), new(7.1f, 6.9f), new(6.9f, 7.6f), new(6.4f, 8.1f),
                new(-6.4f, 8.1f), new(-6.9f, 7.6f), new(-7.1f, 6.9f), new(-7.1f, -7.9f),
            ]],
            [
                new(-6.9f, -8.1f), new(6.9f, -8.1f), new(7.1f, -7.9f), new(7.1f, 6.9f), new(6.9f, 7.6f), new(6.4f, 8.1f),
                new(-6.4f, 8.1f), new(-6.9f, 7.6f), new(-7.1f, 6.9f), new(-7.1f, -7.9f),
            ],
            new Vector2(0, -1.9f), new Vector2(11.15f, 9.4f), 2.1f, -8.1f,
            Recess: 0.12f, Chamfer: 0.35f, Bevel: 0.2f,
            Marks:
            [
                new(-6.5f, 6.4f, 0.4f, 0.14f), new(-6.5f, 5.7f, 0.4f, 0.14f), new(-6.5f, 5.0f, 0.4f, 0.14f),
                new(6.5f, 6.4f, 0.4f, 0.14f), new(6.5f, 5.7f, 0.4f, 0.14f), new(6.5f, 5.0f, 0.4f, 0.14f),
            ],
            Decals:
            [
                [new(-1.3f, -7.05f), new(0, -7.75f), new(1.3f, -7.05f)],
            ],
            Hollow: (Stadium(0, 5.35f, 5.6f, 1.6f), Stadium(0, 5.35f, 5.25f, 1.25f)),
            MarkCell: CellShade,
            DarkFrom: 99,
            Back: new Vector4(0, -2.2f, 5f, 3f),
            BackMarks: [new(0, 3.2f, 0.7f, 0.7f)])
        : kind == CartridgeKind.Ds
        // DS game card (33 x 35 x 3.8 mm, 13.2 x 14 x 1.52 here), measured on a photo: a nearly square body with small rounded top
        // corners, a step on each side near the bottom (lower on the right), a label that takes most of the front with a large cut at
        // its bottom left corner, an arrow under it and, on the back, a row of contacts.
        ? new Shape(
            [
                [new(-6.6f, -5.3f), new(6.6f, -5.9f), new(6.6f, 6.65f), new(6.45f, 6.9f), new(6.2f, 7f), new(-6.2f, 7f), new(-6.45f, 6.9f), new(-6.6f, 6.65f)],
                [new(-6.35f, -6.2f), new(-5.95f, -6.75f), new(-5.4f, -7f), new(6f, -7f), new(6.35f, -6.7f), new(6.35f, -5.889f), new(-6.35f, -5.311f)],
            ],
            [
                new(-6.35f, -6.2f), new(-5.95f, -6.75f), new(-5.4f, -7f), new(6f, -7f), new(6.35f, -6.7f), new(6.35f, -5.889f), new(6.6f, -5.9f),
                new(6.6f, 6.65f), new(6.45f, 6.9f), new(6.2f, 7f), new(-6.2f, 7f), new(-6.45f, 6.9f), new(-6.6f, 6.65f), new(-6.6f, -5.3f),
                new(-6.35f, -5.311f),
            ],
            new Vector2(0, 0.21f), new Vector2(10.9f, 12.05f), 1.52f, -7f,
            Recess: 0.1f, Chamfer: 0.25f, Bevel: 0.18f,
            Marks: [new(-6.05f, -5.9f, 0.05f, 0.55f), new(6.05f, -6.35f, 0.05f, 0.4f)],
            Decals: [[new(-0.75f, -6.1f), new(0, -6.65f), new(0.75f, -6.1f)]],
            MarkCell: CellWallShade,
            DarkFrom: 99,
            Back: new Vector4(0, 2.2f, 5.2f, 2.6f),
            CutBottomLeft: 1.15f,
            Contacts: new Vector4(0, -4.6f, 5.4f, 1.4f))
        : kind == CartridgeKind.Gba
        // GBA cartridge (65 x 35 x 8 mm, 24 x 13 x 3 here), measured on two photos of a real one: a flange across the top (full width,
        // rounded top corners, about a fifth of the height), a body a little narrower under it, a foot a little narrower still for
        // the last third, and a 2:1 label that takes most of the body. The back has a raised column in the middle with a screw
        // hole above and below a label recess.
        ? new Shape(
            [
                [new(-12, 3.77f), new(12, 3.77f), new(12, 5.4f), new(11.8f, 6.0f), new(11.3f, 6.4f), new(10.5f, 6.5f), new(-10.5f, 6.5f), new(-11.3f, 6.4f), new(-11.8f, 6.0f), new(-12, 5.4f)],
                [new(-11.45f, -2.2f), new(11.45f, -2.2f), new(11.45f, 3.77f), new(-11.45f, 3.77f)],
                [new(-11.1f, -6.1f), new(-10.7f, -6.5f), new(10.7f, -6.5f), new(11.1f, -6.1f), new(11.1f, -2.2f), new(-11.1f, -2.2f)],
            ],
            [
                new(-10.7f, -6.5f), new(10.7f, -6.5f), new(11.1f, -6.1f), new(11.1f, -2.2f), new(11.45f, -2.2f), new(11.45f, 3.77f),
                new(12, 3.77f), new(12, 5.4f), new(11.8f, 6.0f), new(11.3f, 6.4f), new(10.5f, 6.5f), new(-10.5f, 6.5f),
                new(-11.3f, 6.4f), new(-11.8f, 6.0f), new(-12, 5.4f), new(-12, 3.77f), new(-11.45f, 3.77f), new(-11.45f, -2.2f),
                new(-11.1f, -2.2f), new(-11.1f, -6.1f),
            ],
            new Vector2(0, -0.69f), new Vector2(17.2f, 8.6f), 3.0f, -6.5f,
            Recess: 0.25f, Chamfer: 0.35f, Bevel: 0.2f,
            // the arched recess above the label (the real one has its lettering there, left out) and the chevron under it
            Decals: [[new(-2.3f, -5.4f), new(2.3f, -5.4f), new(0, -6.2f)]],
            Hollow: (Arc(0, 3.9f, 8.6f, 1.75f), Arc(0, 4.2f, 7.8f, 1.15f)),
            DarkFrom: 99,
            Back: new Vector4(0, 1.98f, 4.6f, 2.18f),
            BackMarks: [new(0, 5.44f, 0.5f, 0.5f), new(0, -1.16f, 0.5f, 0.5f)],
            BackColumn: new Vector4(0, 2.05f, 5.5f, 4.45f))
        // N64 Game Pak (116 x 76.6 x 18.5 mm, 17 x 11.2 x 2.7 here), measured on a photo: a flat bottom, a centre column with a
        // domed top and a nearly square label (half the width, most of the height), two side wings whose top slopes down to rounded
        // outer corners, thin grooves between them and a small step at the bottom of each wing.
        : new Shape(
            [
                [new(-5f, -5.61f), new(5f, -5.61f), new(5f, 5.05f), new(2.5f, 5.47f), new(0, 5.61f), new(-2.5f, 5.47f), new(-5f, 5.05f)],
                [new(5f, -5.61f), new(8.5f, -5.61f), new(8.5f, 3.2f), new(8.35f, 3.7f), new(7.8f, 4.2f), new(6.6f, 4.7f), new(5f, 4.9f)],
                [new(-8.5f, -5.61f), new(-5f, -5.61f), new(-5f, 4.9f), new(-6.6f, 4.7f), new(-7.8f, 4.2f), new(-8.35f, 3.7f), new(-8.5f, 3.2f)],
            ],
            [
                new(-8.5f, -5.61f), new(8.5f, -5.61f), new(8.5f, 3.2f), new(8.35f, 3.7f), new(7.8f, 4.2f), new(6.6f, 4.7f), new(5f, 4.9f),
                new(5f, 5.05f), new(2.5f, 5.47f), new(0, 5.61f), new(-2.5f, 5.47f), new(-5f, 5.05f), new(-5f, 4.9f),
                new(-6.6f, 4.7f), new(-7.8f, 4.2f), new(-8.35f, 3.7f), new(-8.5f, 3.2f),
            ],
            new Vector2(0, -0.13f), new Vector2(8.2f, 9.27f), 2.7f, -5.61f,
            Recess: 0.12f, Chamfer: 0.6f, Bevel: 0.12f,
            Marks:
            [
                new(-5f, -0.3f, 0.05f, 5.2f), new(5f, -0.3f, 0.05f, 5.2f),
                new(-7.87f, -2.4f, 0.64f, 0.05f), new(7.87f, -2.4f, 0.64f, 0.05f),
                new(-7.23f, -4.0f, 0.05f, 1.6f), new(7.23f, -4.0f, 0.05f, 1.6f),
            ],
            MarkCell: CellWallShade, // the seams are dark grey, not black
            DarkFrom: 99,
            // the back (photo of a real one): a wide dark label under the dome and a screw hole on each side above it
            Back: new Vector4(0, -0.55f, 5.8f, 3.05f),
            BackMarks:
            [
                new(-5.2f, 4.3f, 0.3f, 0.3f), new(5.2f, 4.3f, 0.3f, 0.3f), // the screws
                new(-5f, -0.3f, 0.05f, 5.2f), new(5f, -0.3f, 0.05f, 5.2f), // the grooves between the column and the wings
                new(-7.0f, -4.7f, 0.7f, 0.45f), new(7.0f, -4.7f, 0.7f, 0.45f), // the notches at the bottom corners
            ]);

    /// <summary>A convex cap: flat along the bottom, arched above it (a crescent band of half width <paramref name="half"/> and height <paramref name="rise"/>).</summary>
    private static Vector2[] Arc(float cx, float bottom, float half, float rise)
    {
        const int steps = 8;
        var pts = new List<Vector2> { new(cx - half, bottom), new(cx + half, bottom) };
        for (var i = steps - 1; i >= 1; i--)
        {
            var x = (2f * i / steps - 1) * half;
            pts.Add(new Vector2(cx + x, bottom + rise * MathF.Pow(1 - (x / half) * (x / half), 0.75f)));
        }
        return [.. pts]; // left to right along the bottom, then back along the arch: counter-clockwise
    }

    // The strip under the plate holds plain colours in a grid of 4 rows by 4 columns of 64 texels; a cell is addressed by its index
    // (row = index % 4, column = index / 4) and sampled in the middle of its column.
    private const int CellFront = 0, CellBack = 1, CellSide = 2, CellDark = 3, CellLit = 4, CellShade = 5, CellWallLit = 6, CellWallShade = 7, CellDecal = 8;

    private static float CellU(int cell) => (cell / 4 + 0.5f) / 4;

    /// <summary>Width over height of the label on the back of a cartridge.</summary>
    private static float BackAspect(Shape s) => s.Back.Z / s.Back.W;

    /// <summary>Texture coordinate (V up) of a row inside a cell; <paramref name="t"/> is 0 at the top of the cell and 1 at its bottom.</summary>
    private static float CellV(int cell, float t) => 1 - (StripTop + cell % 4 * CellHeight + 1 + t * (CellHeight - 2)) / AtlasHeight;

    // The light comes from the upper left of the picture: edges that face it are lit, edges that face away are shaded.
    private static readonly Vector2 Light = Vector2.Normalize(new Vector2(-0.45f, 0.9f));

    private static Mesh Geometry(CartridgeKind kind)
    {
        var s = ShapeOf(kind);
        var mesh = new Mesh();
        float front = s.Depth / 2, back = -s.Depth / 2;
        var top = s.Outline.Max(p => p.Y);
        var height = top - s.Outline.Min(p => p.Y);
        var width = s.Outline.Max(p => p.X) - s.Outline.Min(p => p.X);
        var middle = (top + s.Outline.Min(p => p.Y)) / 2;

        // The plate is the same rectangle under every cartridge (4 times as wide as tall: it has room for two lines), so that the plates
        // of a GBA and an N64 start at the same height; the cartridge is scaled to fill what is left of the model above it and its gap.
        var plateWidth = PlateWidth;
        var plateHeight = plateWidth / PlateAspect;
        var k = (ModelHeight - PlateGap - plateHeight) / height;
        var cartridgeY = ModelHeight / 2 - height * k / 2;

        // The bone of the base model sits one unit up, so the geometry is moved down to stay centred on the screen.
        Vertex At(Vector2 p, float z, float u, float v) => new(p.X * k, (p.Y - middle) * k + cartridgeY - 1, z * k, u, v);

        // The front is the pieces with a hole cut out for the label, which sits lower, at the bottom of a recess.
        var hole = LabelHole(s);
        for (var n = 0; n < s.Pieces.Length; n++)
        {
            var piece = s.Pieces[n];
            var frontCell = n < s.DarkFrom ? CellFront : CellSide; // the connector foot of a GBA cartridge is darker than the body
            foreach (var part in Subtract(piece, hole))
                mesh.Polygon(part.Select(p => At(p, front, CellU(frontCell), CellV(frontCell, (top - p.Y) / height))).ToList(), Vector3.UnitZ);
            mesh.Polygon(piece.Select(p => At(p, back, CellU(CellBack), CellV(CellBack, (top - p.Y) / height))).ToList(), -Vector3.UnitZ);
        }

        // The sides share the vertices of the outline at the front and at the back; the connector edge has its own, darker, quad.
        {
            var (u, v) = (CellU(CellSide), CellV(CellSide, 0.5f));
            var ring = s.Outline.Select(p => (Front: mesh.Add(At(p, front, u, v)), Back: mesh.Add(At(p, back, u, v)))).ToArray();
            for (var i = 0; i < s.Outline.Length; i++)
            {
                var j = (i + 1) % s.Outline.Length;
                Vector2 p = s.Outline[i], q = s.Outline[j];
                var edge = q - p;
                var outwards = new Vector3(edge.Y, -edge.X, 0);
                if (p.Y == s.ConnectorY && q.Y == s.ConnectorY)
                {
                    var (ud, vd) = (CellU(CellDark), CellV(CellDark, 0.5f));
                    mesh.Polygon([At(p, front, ud, vd), At(q, front, ud, vd), At(q, back, ud, vd), At(p, back, ud, vd)], outwards);
                }
                else mesh.Face([ring[i].Front, ring[j].Front, ring[j].Back, ring[i].Back], outwards);
            }
        }

        // The rounded edge of the moulding: a lit strip where the edge faces the light and a shaded one where it faces away.
        Bevel(mesh, s, At, front + 0.02f, Vector3.UnitZ, Light);

        foreach (var m in s.Marks ?? []) Quad(mesh, new Vector2(m.X, m.Y), new Vector2(m.Z, m.W), front + 0.03f, At, CellU(s.MarkCell), CellV(s.MarkCell, 0.5f));
        foreach (var d in s.Decals ?? [])
            mesh.Polygon(d.Select(p => At(p, front + 0.03f, CellU(CellDecal), CellV(CellDecal, 0.5f))).ToList(), Vector3.UnitZ);
        if (s.Hollow is { } hollow) Hollow(mesh, hollow.Outer, hollow.Inner, At, front + 0.03f);
        // The recess: its walls (lit where they face the light) and its floor, which carries the picture.
        var l = s.LabelCenter - s.LabelSize / 2;
        var floor = front - s.Recess;
        for (var i = 0; i < hole.Count; i++)
        {
            Vector2 p = hole[i], q = hole[(i + 1) % hole.Count];
            var inward = Vector2.Normalize(new Vector2(-(q - p).Y, (q - p).X));
            var cell = Vector2.Dot(inward, Light) > 0.1f ? CellWallLit : CellWallShade;
            var (u, v) = (CellU(cell), CellV(cell, 0.5f));
            mesh.Polygon([At(p, front, u, v), At(q, front, u, v), At(q, floor, u, v), At(p, floor, u, v)], new Vector3(inward, 0));
        }

        Vertex OnLabel(Vector2 p) => At(
            p, floor,
            (p.X - l.X) / s.LabelSize.X * LabelWidthOf(kind) / AtlasWidth,
            1 - (float)LabelHeightOf(kind) / AtlasHeight + (p.Y - l.Y) / s.LabelSize.Y * LabelHeightOf(kind) / AtlasHeight);
        mesh.Polygon(hole.Select(OnLabel).ToList(), Vector3.UnitZ);

        // The back: the screw holes, a dark frame and the label, seen from behind (so the texture runs from +X to -X).
        BackQuad(mesh, At, s, back);
        if (s.Contacts is { } pins)
        {
            // seen from behind, so the texture runs from +X to -X
            float u0 = (ContactsX + 1f) / AtlasWidth, u1 = (ContactsX + ContactsWidth - 1f) / AtlasWidth;
            float vTop = 1 - 1f / AtlasHeight, vBottom = 1 - (ContactsHeight - 1f) / AtlasHeight;
            float l0 = pins.X - pins.Z, r0 = pins.X + pins.Z, b0 = pins.Y - pins.W, t0 = pins.Y + pins.W;
            mesh.Polygon(
                [At(new(l0, b0), back - 0.04f, u1, vBottom), At(new(r0, b0), back - 0.04f, u0, vBottom), At(new(r0, t0), back - 0.04f, u0, vTop), At(new(l0, t0), back - 0.04f, u1, vTop)],
                -Vector3.UnitZ);
        }
        mesh.PlateStart = mesh.Indices.Count;
        AddPlate(mesh, plateWidth, plateHeight, -ModelHeight / 2 + plateHeight / 2);
        return mesh;
    }

    /// <summary>
    /// A moulded recess painted flat on the face: a ring between two outlines with the same number of points (counter-clockwise),
    /// shaded where the recess hides the light and lit where it faces it, around a floor that gets lighter towards the bottom.
    /// </summary>
    private static void Hollow(Mesh mesh, Vector2[] outer, Vector2[] inner, Func<Vector2, float, float, float, Vertex> at, float z)
    {
        var (low, high) = (outer.Min(p => p.Y), outer.Max(p => p.Y));
        mesh.Polygon(inner.Select(p => at(p, z, CellU(CellDecal), CellV(CellDecal, (p.Y - low) / (high - low)))).ToList(), Vector3.UnitZ);
        for (var i = 0; i < outer.Length; i++)
        {
            var j = (i + 1) % outer.Length;
            var edge = outer[j] - outer[i];
            var lit = Vector2.Dot(Vector2.Normalize(new Vector2(-edge.Y, edge.X)), Light);
            var cell = lit > 0.1f ? CellLit : lit < -0.1f ? CellWallShade : CellShade;
            var (u, v) = (CellU(cell), CellV(cell, 0.5f));
            mesh.Polygon([at(outer[i], z, u, v), at(outer[j], z, u, v), at(inner[j], z, u, v), at(inner[i], z, u, v)], Vector3.UnitZ);
        }
    }

    /// <summary>A rectangle with round ends (centre x, centre y, half width, half height), counter-clockwise: up the right end, down the left one.</summary>
    private static Vector2[] Stadium(float x, float y, float halfWidth, float radius) =>
        [.. Enumerable.Range(0, 12).Select(i =>
        {
            var angle = MathF.PI * ((i % 6) / 5f - 0.5f + i / 6);
            var end = i < 6 ? halfWidth - radius : radius - halfWidth;
            return new Vector2(x + end + MathF.Cos(angle) * radius, y + MathF.Sin(angle) * radius);
        })];

    /// <summary>The opening of the label: its rectangle with the corners cut off, counter-clockwise.</summary>
    private static List<Vector2> LabelHole(Shape s)
    {
        var (l, r, c) = (s.LabelCenter - s.LabelSize / 2, s.LabelCenter + s.LabelSize / 2, s.Chamfer);
        var bl = s.CutBottomLeft > 0 ? s.CutBottomLeft : c; // a DS card has one corner cut much more than the others
        return c <= 0
            ? [l, new(r.X, l.Y), r, new(l.X, r.Y)]
            : [new(l.X + bl, l.Y), new(r.X - c, l.Y), new(r.X, l.Y + c), new(r.X, r.Y - c), new(r.X - c, r.Y), new(l.X + c, r.Y), new(l.X, r.Y - c), new(l.X, l.Y + bl)];
    }

    /// <summary>The part of a convex polygon on the left of the line from <paramref name="a"/> to <paramref name="b"/> (still convex).</summary>
    private static List<Vector2> Clip(IReadOnlyList<Vector2> poly, Vector2 a, Vector2 b)
    {
        static float Side(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
        var result = new List<Vector2>();
        for (var i = 0; i < poly.Count; i++)
        {
            Vector2 cur = poly[i], next = poly[(i + 1) % poly.Count];
            float dc = Side(a, b, cur), dn = Side(a, b, next);
            if (dc >= 0) result.Add(cur);
            if ((dc > 0 && dn < 0) || (dc < 0 && dn > 0)) result.Add(cur + (next - cur) * (dc / (dc - dn)));
        }
        return result.Where((p, i) => (p - result[(i + 1) % result.Count]).LengthSquared() > 1e-8f).ToList();
    }

    /// <summary>A convex polygon (counter-clockwise) minus a convex hole: the convex pieces that remain.</summary>
    private static IEnumerable<List<Vector2>> Subtract(IReadOnlyList<Vector2> piece, IReadOnlyList<Vector2> hole)
    {
        Vector2 lo = new(hole.Min(p => p.X), hole.Min(p => p.Y)), hi = new(hole.Max(p => p.X), hole.Max(p => p.Y));
        if (piece.Max(p => p.X) <= lo.X || piece.Min(p => p.X) >= hi.X || piece.Max(p => p.Y) <= lo.Y || piece.Min(p => p.Y) >= hi.Y)
        {
            yield return piece.ToList(); // the hole does not touch it
            yield break;
        }

        var rest = piece.ToList();
        for (var i = 0; i < hole.Count && rest.Count >= 3; i++)
        {
            Vector2 a = hole[i], b = hole[(i + 1) % hole.Count];
            var outside = Clip(rest, b, a);
            if (outside.Count >= 3 && Math.Abs(Area(outside)) > 1e-4f) yield return outside;
            rest = Clip(rest, a, b);
        }
    }

    private static float Area(IReadOnlyList<Vector2> poly)
    {
        var sum = 0f;
        for (var i = 0; i < poly.Count; i++)
        {
            Vector2 p = poly[i], q = poly[(i + 1) % poly.Count];
            sum += p.X * q.Y - q.X * p.Y;
        }
        return sum / 2;
    }

    /// <summary>
    /// Strips along the inside of the outline, flat on the face: the edges that face the light get the lit plastic and the ones that
    /// face away the shaded plastic, so the edge of the moulding reads as rounded. The connector edge is left alone.
    /// </summary>
    private static void Bevel(Mesh mesh, Shape s, Func<Vector2, float, float, float, Vertex> at, float z, Vector3 facing, Vector2 light)
    {
        var o = s.Outline;
        var count = o.Length;
        Vector2 Normal(int i)
        {
            var e = o[(i + 1) % count] - o[i];
            return Vector2.Normalize(new Vector2(e.Y, -e.X)); // outwards: the outline runs counter-clockwise
        }

        // each corner moves inwards along the bisector so that neighbouring strips meet without a gap
        var inner = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            Vector2 before = Normal((i + count - 1) % count), after = Normal(i);
            inner[i] = o[i] - (before + after) / Math.Max(1 + Vector2.Dot(before, after), 0.25f) * s.Bevel;
        }

        // Edges that go the same way make one run of strips that share their vertices.
        int EdgeCell(int i)
        {
            if (o[i].Y == s.ConnectorY && o[(i + 1) % count].Y == s.ConnectorY) return -1;
            var lit = Vector2.Dot(Normal(i), light);
            return Math.Abs(lit) < 0.3f ? -1 : lit > 0 ? CellLit : CellShade;
        }

        var first = Enumerable.Range(0, count).FirstOrDefault(i => EdgeCell(i) != EdgeCell((i + count - 1) % count)); // a run never wraps around the start
        for (var n = 0; n < count; n++)
        {
            var i = (first + n) % count;
            var cell = EdgeCell(i);
            if (cell < 0) continue;
            var (u, v) = (CellU(cell), CellV(cell, 0.5f));
            int Pair(int c, out int inside) { inside = mesh.Add(at(inner[c], z, u, v)); return mesh.Add(at(o[c], z, u, v)); }
            var start = Pair(i, out var startIn);
            var end = i;
            var (previousOut, previousIn) = (start, startIn);
            while (EdgeCell(end) == cell && n < count)
            {
                end = (end + 1) % count;
                var next = Pair(end, out var nextIn);
                mesh.Face([previousOut, next, nextIn, previousIn], facing);
                (previousOut, previousIn) = (next, nextIn);
                n++;
                if (EdgeCell(end) != cell) break;
            }
            n--;
        }
    }

    private static void BackQuad(Mesh mesh, Func<Vector2, float, float, float, Vertex> at, Shape s, float back)
    {
        var (cx, cy, hw, hh) = (s.Back.X, s.Back.Y, s.Back.Z, s.Back.W);
        if (s.BackColumn is { } col)
            Quad(mesh, new Vector2(col.X, col.Y), new Vector2(col.Z, col.W), back - 0.02f, at, CellU(CellFront), CellV(CellFront, 0.5f), -Vector3.UnitZ);
        foreach (var m in s.BackMarks ?? [])
        {
            // the screw holes are round, the other marks are the small notches of the moulding
            var polygon = m.Z == m.W ? Disc(new Vector2(m.X, m.Y), m.Z) : [new(m.X - m.Z, m.Y - m.W), new(m.X + m.Z, m.Y - m.W), new(m.X + m.Z, m.Y + m.W), new(m.X - m.Z, m.Y + m.W)];
            var cell = m.Z == m.W ? CellDark : CellShade;
            mesh.Polygon(polygon.Select(p => at(p, back - 0.03f, CellU(cell), CellV(cell, 0.5f))).ToList(), -Vector3.UnitZ);
        }

        float v0 = 1 - (BackTop + 1f) / AtlasHeight, v1 = 1 - (AtlasHeight - 1f) / AtlasHeight;
        var l = new Vector2(cx - hw - 0.15f, cy - hh - 0.15f);
        var r = new Vector2(cx + hw + 0.15f, cy + hh + 0.15f);
        float u0 = 1f / AtlasWidth, u1 = 1 - 1f / AtlasWidth;
        mesh.Polygon(
        [
            at(new Vector2(l.X, l.Y), back - 0.1f, u1, v1), at(new Vector2(r.X, l.Y), back - 0.1f, u0, v1),
            at(new Vector2(r.X, r.Y), back - 0.1f, u0, v0), at(new Vector2(l.X, r.Y), back - 0.1f, u1, v0),
        ], -Vector3.UnitZ);
    }

    /// <summary>An eight-sided disc, counter-clockwise.</summary>
    private static Vector2[] Disc(Vector2 center, float radius) =>
        [.. Enumerable.Range(0, 8).Select(i => center + radius * new Vector2(MathF.Cos((i + 0.5f) * MathF.PI / 4), MathF.Sin((i + 0.5f) * MathF.PI / 4)))];

    private const float PlateWidth = 14.4f, PlateAspect = 4f;

    /// <summary>
    /// The name plate: one face under the cartridge, looking at the camera. It has its own sub mesh bound to its own bone, which
    /// the animation never moves, so it stays still while the cartridge turns.
    /// </summary>
    private static void AddPlate(Mesh mesh, float width, float height, float centerY)
    {
        float x = width / 2, y0 = centerY - 1 - height / 2, y1 = centerY - 1 + height / 2, z = 0.12f;
        float u0 = 1f / AtlasWidth, u1 = 1 - 1f / AtlasWidth;
        float vBottom = 1 - (PlateTop + PlateHeight - 1f) / AtlasHeight, vTop = 1 - (PlateTop + 1f) / AtlasHeight;
        mesh.Polygon([new(-x, y0, z, u0, vBottom), new(x, y0, z, u1, vBottom), new(x, y1, z, u1, vTop), new(-x, y1, z, u0, vTop)], Vector3.UnitZ);
    }

    private static void Quad(Mesh mesh, Vector2 center, Vector2 half, float z, Func<Vector2, float, float, float, Vertex> at, float u, float v, Vector3? facing = null) =>
        mesh.Polygon(
        [
            at(center + new Vector2(-half.X, -half.Y), z, u, v), at(center + new Vector2(half.X, -half.Y), z, u, v),
            at(center + new Vector2(half.X, half.Y), z, u, v), at(center + new Vector2(-half.X, half.Y), z, u, v),
        ], facing ?? Vector3.UnitZ);

    // ---- texture ----

    private static SKBitmap Atlas(CartridgeKind kind, SKBitmap label, string title, string? year, Styles.PlateLayout plate)
    {
        var atlas = new SKBitmap(AtlasWidth, AtlasHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(atlas);
        c.Clear(new SKColor(40, 42, 50));
        using (var cover = kind == CartridgeKind.Ds ? WithoutSpine(label) : null)
        using (var art = Images.Cover(cover ?? label, LabelWidthOf(kind), LabelHeightOf(kind), 0.35))
            c.DrawBitmap(art, 0, 0);

        // The plate: the grey of its edge fills the texture around it, so the rounded corners do not show a different colour.
        using (var edge = new SKPaint { Color = new SKColor(170, 174, 182) })
            c.DrawRect(0, PlateTop, AtlasWidth, PlateHeight, edge);
        // the drawing is made in 256x64 and squeezed to the 32 rows of the plate, which the model stretches back to a 4:1 face
        c.Save();
        c.Translate(0, PlateTop);
        c.Scale(1, 0.5f);
        Styles.DrawTallPlate(c, plate, TagOf(kind));
        c.Restore();

        if (kind == CartridgeKind.Ds) DrawContacts(c);

        // Greys only: every channel of a texel is stored in 4 bits, and unequal channels would tint the steps of a gradient.
        if (kind == CartridgeKind.Gba)
        {
            // charcoal plastic, as on the photo of a real cartridge; the lit and shaded edges and the walls of the recess are its lighter and darker steps
            Cell(c, CellFront, Scale(106, 1f), Scale(86, 1f));
            Cell(c, CellBack, Scale(94, 1f), Scale(76, 1f));
            Cell(c, CellSide, Scale(62, 1f), Scale(46, 1f));
            Cell(c, CellLit, Scale(136, 1f), Scale(122, 1f));
            Cell(c, CellShade, Scale(60, 1f), Scale(48, 1f));
            Cell(c, CellWallLit, Scale(92, 1f), Scale(80, 1f));
            Cell(c, CellWallShade, Scale(40, 1f), Scale(30, 1f));
            Cell(c, CellDecal, Scale(74, 1f), Scale(58, 1f));
        }
        else if (kind is CartridgeKind.Gbc or CartridgeKind.Gb)
        {
            // the matte grey plastic of the classic cartridge, lighter than the GBA's
            Cell(c, CellFront, new SKColor(153, 153, 153), new SKColor(136, 136, 136));
            Cell(c, CellBack, new SKColor(136, 136, 136), new SKColor(119, 119, 119));
            Cell(c, CellSide, new SKColor(102, 102, 102), new SKColor(85, 85, 85));
            Cell(c, CellLit, new SKColor(187, 187, 187), new SKColor(170, 170, 170));
            Cell(c, CellShade, new SKColor(102, 102, 102), new SKColor(85, 85, 85));
            Cell(c, CellWallLit, new SKColor(170, 170, 170), new SKColor(153, 153, 153));
            Cell(c, CellWallShade, new SKColor(85, 85, 85), new SKColor(68, 68, 68));
            Cell(c, CellDecal, new SKColor(136, 136, 136), new SKColor(119, 119, 119));
        }
        else if (kind == CartridgeKind.Ds)
        {
            // the dark grey plastic of a DS card
            Cell(c, CellFront, Scale(94, 1f), Scale(80, 1f));
            Cell(c, CellBack, Scale(78, 1f), Scale(66, 1f));
            Cell(c, CellSide, Scale(58, 1f), Scale(46, 1f));
            Cell(c, CellLit, Scale(126, 1f), Scale(110, 1f));
            Cell(c, CellShade, Scale(52, 1f), Scale(40, 1f));
            Cell(c, CellWallLit, Scale(86, 1f), Scale(74, 1f));
            Cell(c, CellWallShade, Scale(38, 1f), Scale(28, 1f));
            Cell(c, CellDecal, Scale(50, 1f), Scale(44, 1f));
        }
        else
        {
            // the plastic of an N64 cartridge is mid grey
            Cell(c, CellFront, Scale(204, 0.9f), Scale(153, 0.9f));
            Cell(c, CellBack, Scale(187, 0.9f), Scale(153, 0.9f));
            Cell(c, CellSide, Scale(119, 0.9f), Scale(85, 0.9f));
            Cell(c, CellLit, Scale(238, 0.9f), Scale(221, 0.9f));
            Cell(c, CellShade, Scale(102, 0.9f), Scale(85, 0.9f));
            Cell(c, CellWallLit, Scale(170, 0.9f), Scale(153, 0.9f));
            Cell(c, CellWallShade, Scale(85, 0.9f), Scale(68, 0.9f));
            Cell(c, CellDecal, Scale(119, 0.9f), Scale(102, 0.9f));
        }
        Cell(c, CellDark, new SKColor(51, 51, 51), new SKColor(34, 34, 34));
        DrawBack(c, kind, title, year);
        return atlas;
    }

    /// <summary>
    /// A DS box has the "Nintendo DS" spine strip down its left side, which the label of a real card does not have. A picture with
    /// the shape of a DS box (about 1.11 wide) loses that strip; any other picture (a label, a title screen) is left as it is.
    /// </summary>
    private static SKBitmap? WithoutSpine(SKBitmap picture)
    {
        var aspect = (double)picture.Width / picture.Height;
        if (aspect is < 1.07 or > 1.17) return null;
        var strip = (int)Math.Round(picture.Width * 0.11);
        var art = new SKBitmap(picture.Width - strip, picture.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var c = new SKCanvas(art);
        c.DrawBitmap(picture, -strip, 0);
        return art;
    }

    private static string TagOf(CartridgeKind kind) => kind switch { CartridgeKind.Gba => "GBA", CartridgeKind.N64 => "N64", CartridgeKind.Gbc => "GBC", CartridgeKind.Gb => "GB", _ => "NDS" };

    /// <summary>The contacts of a DS card: a dark slot with seventeen gold pins.</summary>
    private static void DrawContacts(SKCanvas c)
    {
        using var slot = new SKPaint { Color = new SKColor(34, 34, 34) };
        c.DrawRect(ContactsX, 0, ContactsWidth, ContactsHeight, slot);
        using var gold = new SKPaint { Color = new SKColor(221, 187, 85) };
        using var worn = new SKPaint { Color = new SKColor(153, 119, 51) };
        for (var i = 0; i < 17; i++)
        {
            c.DrawRect(ContactsX + 4 + i * 6, 4, 4, 26, gold);
            c.DrawRect(ContactsX + 4 + i * 6, 30, 4, 7, worn);
        }
    }

    /// <summary>
    /// The label on the back: charcoal with the title and year, a code strip and lines standing in for fine print. It is drawn at the
    /// real proportion of the label and then squeezed into the 40 rows of the atlas. Nothing of Nintendo's is used.
    /// </summary>
    private static void DrawBack(SKCanvas c, CartridgeKind kind, string title, string? year)
    {
        var plain = kind != CartridgeKind.N64; // GBA, GBC and DS: lines in the plastic itself, no sticker
        var pale = kind is CartridgeKind.Gbc or CartridgeKind.Gb; // the grey Game Boy plastic: the back keeps its colour and the lettering is darker
        var aspect = BackAspect(ShapeOf(kind));
        var (w, h) = (AtlasWidth, (int)MathF.Round(AtlasWidth / aspect));
        using var art = new SKBitmap(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var k = new SKCanvas(art))
        {
            // A GBA cartridge has a recess of the plastic's own colour with embossed lines; an N64 one has a dark sticker.
            k.Clear(pale ? new SKColor(119, 119, 119) : plain ? new SKColor(62, 62, 62) : new SKColor(84, 88, 100));
            using var face = Styles.Face();
            using (var edge = new SKPaint { Color = pale ? new SKColor(153, 153, 153) : plain ? new SKColor(96, 96, 96) : new SKColor(120, 124, 136), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 })
                k.DrawRect(new SKRect(4, 4, w - 4, h - 4), edge);

            using var ink = new SKPaint { Color = pale ? new SKColor(51, 51, 51) : plain ? new SKColor(140, 140, 140) : new SKColor(232, 232, 236), IsAntialias = true };
            using var dim = new SKPaint { Color = plain ? new SKColor(110, 110, 110) : new SKColor(196, 198, 206), IsAntialias = true };
            var line = string.IsNullOrWhiteSpace(year) ? title : $"{title} ({year})";
            if (plain)
            {
                // an empty oval where the maker's mark would be, the title and the console under it
                using var oval = new SKPaint { Color = dim.Color, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3 };
                k.DrawRoundRect(new SKRect(w * 0.2f, h * 0.09f, w * 0.8f, h * 0.38f), h * 0.14f, h * 0.14f, oval);
                for (var size = 28; size >= 12; size -= 2)
                {
                    using var f = new SKFont(face, size);
                    if (f.MeasureText(line) > w * 0.84f && size > 12) continue;
                    k.DrawText(line, w / 2f, h * 0.64f, SKTextAlign.Center, f, ink);
                    break;
                }
                using var tagFont = new SKFont(face, 16);
                k.DrawText(TagOf(kind), w / 2f, h * 0.88f, SKTextAlign.Center, tagFont, dim);
            }
            else
            {
                for (var size = 30; size >= 12; size -= 2)
                {
                    using var f = new SKFont(face, size);
                    if (f.MeasureText(line) > 160 && size > 12) continue;
                    k.DrawText(line, 16, h * 0.28f, SKTextAlign.Left, f, ink);
                    break;
                }
                using (var tagFont = new SKFont(face, 14))
                    k.DrawText("N64", 16, h * 0.28f + 22, SKTextAlign.Left, tagFont, dim);

                // fine print: lines of different length
                using var grey = new SKPaint { Color = new SKColor(172, 175, 186), IsAntialias = true };
                float[] lengths = [150, 160, 140, 156, 90];
                for (var i = 0; i < lengths.Length; i++)
                    k.DrawRoundRect(new SKRect(16, h * 0.5f + i * (h * 0.085f), 16 + lengths[i], h * 0.5f + i * (h * 0.085f) + 3.5f), 1.5f, 1.5f, grey);

                // a code strip: light box with dark bars
                var box = new SKRect(w - 66, h * 0.14f, w - 14, h * 0.4f);
                using (var light = new SKPaint { Color = new SKColor(226, 228, 232) }) k.DrawRect(box, light);
                using var bar = new SKPaint { Color = new SKColor(44, 46, 54) };
                float[] widths = [2, 1, 3, 1, 1, 2, 3, 1, 2, 1, 1, 3, 2, 1, 1, 2];
                var x = box.Left + 4;
                for (var i = 0; i < widths.Length && x < box.Right - 4; i++, x += widths[i % widths.Length] + 1.5f)
                    if (i % 2 == 0) k.DrawRect(x, box.Top + 4, widths[i], box.Height - 8, bar);

                using var seal = new SKPaint { Color = new SKColor(196, 198, 206), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
                k.DrawRoundRect(new SKRect(w - 62, h * 0.6f, w - 18, h * 0.8f), 4, 4, seal);
                k.DrawCircle(w - 40, h * 0.7f, h * 0.05f, dim);
            }
        }
        using var sampling = new SKPaint { IsAntialias = true };
        c.DrawBitmap(art, new SKRect(0, 0, w, h), new SKRect(0, BackTop, AtlasWidth, AtlasHeight), sampling);
    }

    private static SKColor Scale(int grey, float k) => new((byte)(grey * k), (byte)(grey * k), (byte)(grey * k));

    private static void Cell(SKCanvas c, int cell, SKColor top, SKColor bottom)
    {
        float left = cell / 4 * (AtlasWidth / 4), rowTop = StripTop + cell % 4 * CellHeight;
        var rect = new SKRect(left, rowTop, left + AtlasWidth / 4, rowTop + CellHeight);
        using var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom), [top, bottom], SKShaderTileMode.Clamp) };
        c.DrawRect(rect, p);
    }

    // ---- the file ----

    // Places in the plain model (verified before anything is changed, so a different asset fails loudly instead of producing garbage).
    private const int DataEnd = 0x14F8;
    private const int SkeletalAnimations = 0x64;
    private const int BoneBillboard = 0x1000;
    private const int IndexCount = 0xE10, IndexPointer = 0xE14, VertexBytes = 0xE48, VertexPointer = 0xE4C;
    private const int TexturePointer = 0x1054, OldTexture = 0x1580;
    private const int BoxCenter = 0xD98, BoxSize = 0xDC8;
    private const int RawBase = 0x1500;

    // The skeleton (its bone count, the pointer to the bone dictionary, the bone) and the shape (its sub mesh count and list, the sub
    // mesh and its face descriptor) of the plain model: the plate adds a second bone and a second sub mesh bound to it.
    private const int SkeletonBoneCount = 0xEEC, SkeletonBoneDictionary = 0xEF0, BoneObject = 0xF2C, BoneObjectSize = 0xE0;
    private const int ShapeSubMeshCount = 0xD74, ShapeSubMeshes = 0xD78, SubMeshObject = 0xDD4, FaceDescriptor = 0xE08, FaceDescriptorSize = 0x2C;

    private static byte[] Assemble(byte[] plain, Mesh mesh, byte[] texels)
    {
        Expect(plain, 0, 0x58464743); // "CGFX"
        Expect(plain, DataEnd, 0x47414D49); // "IMAG"
        Expect(plain, IndexCount, 6);
        Expect(plain, VertexBytes, 80);
        Expect(plain, BoneBillboard, 5);
        Expect(plain, SkeletalAnimations, 0);
        if (texels.Length != AtlasWidth * AtlasHeight * 2) throw new InjectorException("The cartridge texture has the wrong size.");
        if (mesh.Vertices.Count > 255) throw new InjectorException("The cartridge has too many vertices.");
        if (Ptr(plain, TexturePointer) != OldTexture || Ptr(plain, IndexPointer) != RawBase) throw new InjectorException("The base banner model is not the expected one.");

        Expect(plain, SkeletonBoneCount, 1);
        Expect(plain, ShapeSubMeshCount, 1);
        Expect(plain, FaceDescriptor, 0x1401);
        var animation = AnimationBlock(out var dictionaryAt);
        var plateBase = DataEnd + animation.Length;
        var plateBlock = PlateBlock(plain, plateBase, out var descriptorAt, out var boneDictionaryAt, out var subMeshesAt);
        var shift = animation.Length + plateBlock.Length;
        var imag = DataEnd + shift;

        // Raw data: the indices of the cartridge and of the plate, the vertices, the texture (texels on a 0x80 boundary like the original).
        int cartridgeIndices = mesh.PlateStart, plateIndices = mesh.Indices.Count - mesh.PlateStart;
        var indexAt = imag + 8;
        var plateIndexAt = Align(indexAt + cartridgeIndices, 4);
        var vertexAt = Align(plateIndexAt + plateIndices, 8);
        var textureAt = Align(vertexAt + mesh.Vertices.Count * 20, 0x80);
        var o = new byte[textureAt + texels.Length];
        plain.AsSpan(0, DataEnd).CopyTo(o);
        animation.CopyTo(o, DataEnd);
        plateBlock.CopyTo(o, plateBase);
        Bin.Put32(o, imag, 0x47414D49);
        Bin.Put32(o, imag + 4, (uint)(o.Length - imag));
        mesh.Indices.CopyTo(0, o, indexAt, cartridgeIndices);
        mesh.Indices.CopyTo(cartridgeIndices, o, plateIndexAt, plateIndices);
        for (var i = 0; i < mesh.Vertices.Count; i++)
        {
            var v = mesh.Vertices[i];
            var at = vertexAt + 20 * i;
            foreach (var (j, f) in new[] { v.X, v.Y, v.Z, v.U, v.V }.Select((f, j) => (j, f))) BitConverter.GetBytes(f).CopyTo(o, at + 4 * j);
        }
        texels.CopyTo(o, textureAt);

        // Retarget what the plain model points at, and fix the sizes.
        Bin.Put32(o, 0xC, (uint)o.Length);
        Bin.Put32(o, 0x18, Bin.U32(plain, 0x18) + (uint)shift);
        Bin.Put32(o, SkeletalAnimations, 1);
        Bin.Put32(o, SkeletalAnimations + 4, (uint)(DataEnd + dictionaryAt - (SkeletalAnimations + 4)));
        Bin.Put32(o, BoneBillboard, 0);
        Bin.Put32(o, IndexCount, (uint)cartridgeIndices);
        Bin.Put32(o, IndexPointer, (uint)(indexAt - IndexPointer));
        var plateDescriptor = plateBase + descriptorAt;
        Bin.Put32(o, plateDescriptor + 8, (uint)plateIndices);
        Bin.Put32(o, plateDescriptor + 0xC, (uint)(plateIndexAt - (plateDescriptor + 0xC)));
        Bin.Put32(o, SkeletonBoneCount, 2);
        Bin.Put32(o, SkeletonBoneDictionary, (uint)(plateBase + boneDictionaryAt - SkeletonBoneDictionary));
        Bin.Put32(o, ShapeSubMeshCount, 2);
        Bin.Put32(o, ShapeSubMeshes, (uint)(plateBase + subMeshesAt - ShapeSubMeshes));
        Bin.Put32(o, VertexBytes, (uint)(mesh.Vertices.Count * 20));
        Bin.Put32(o, VertexPointer, (uint)(vertexAt - VertexPointer));
        Bin.Put32(o, TexturePointer, (uint)(textureAt - TexturePointer));
        // the texture object of the plain model describes 256x128: make it 256x256 (the object and its image header sit before the data)
        var (texture, image) = TextureObject(plain);
        Bin.Put32(o, texture + 0x18, AtlasHeight);
        Bin.Put32(o, image + 8, (uint)texels.Length);

        var min = new Vector3(mesh.Vertices.Min(v => v.X), mesh.Vertices.Min(v => v.Y), mesh.Vertices.Min(v => v.Z));
        var max = new Vector3(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z));
        var center = (min + max) / 2;
        var size = max - min;
        PutFloats(o, BoxCenter, center.X, center.Y, center.Z);
        PutFloats(o, BoxSize, size.X, size.Y, size.Z);
        return o;
    }

    /// <summary>Where the texture object (TXOB) of the plain model and its image header are; the model has exactly one texture.</summary>
    private static (int Texture, int Image) TextureObject(byte[] d)
    {
        Expect(d, 0x1C + 8, 1);
        var entry = 0x1C + 12 + (int)Bin.U32(d, 0x1C + 12) + 0x1C;
        var texture = entry + 12 + (int)Bin.U32(d, entry + 12);
        var image = texture + 0x38 + (int)Bin.U32(d, texture + 0x38);
        Expect(d, texture + 0x18, 128);
        Expect(d, texture + 0x1C, 256);
        if (image + 12 != TexturePointer) throw new InjectorException("The base banner model is not the expected one.");
        return (texture, image);
    }

    private static void PutFloats(byte[] o, int at, params float[] values)
    {
        for (var i = 0; i < values.Length; i++) BitConverter.GetBytes(values[i]).CopyTo(o, at + 4 * i);
    }

    private static void Expect(byte[] d, int at, uint value)
    {
        if (at + 4 > d.Length || Bin.U32(d, at) != value) throw new InjectorException("The base banner model is not the expected one.");
    }

    private static int Ptr(byte[] d, int slot) => slot + (int)Bin.U32(d, slot);

    private static int Align(int v, int a) => (v + a - 1) / a * a;

    private const uint Dict = 0x54434944, Canm = 0x4D4E4143;

    /// <summary>
    /// The objects added to the data section: the skeletal animation that holds the bone still and then turns it once around
    /// (a dictionary with one entry for the animation, one for the bone, the element, its key frame group and its curve, and
    /// the names they use). Every pointer is relative to its own slot, so the block can be placed anywhere. The size is a
    /// multiple of 0x80, so the raw data after it keeps its alignment.
    /// </summary>
    /// <param name="dictionaryAt">Offset of the animation dictionary inside the block.</param>
    private static byte[] AnimationBlock(out int dictionaryAt)
    {
        const int animation = 0x00, animDict = 0x28, elemDict = 0x54, element = 0x80, group = 0xBC, curve = 0xD4, strings = 0x128;
        const string animName = "COMMON", kindName = "SkeletalAnimation", boneName = "banner";
        var nameAt = strings;
        var kindAt = nameAt + animName.Length + 1;
        var boneAt = kindAt + kindName.Length + 1;
        var b = new byte[Align(boneAt + boneName.Length + 1, 0x80)];

        void U(int at, uint v) => Bin.Put32(b, at, v);
        void F(int at, float v) => BitConverter.GetBytes(v).CopyTo(b, at);
        void P(int slot, int target) => U(slot, (uint)(target - slot));
        void Text(int at, string s) => System.Text.Encoding.ASCII.GetBytes(s).CopyTo(b, at);

        Text(nameAt, animName);
        Text(kindAt, kindName);
        Text(boneAt, boneName);

        U(animation, Canm);
        U(animation + 4, 0x05000000);
        P(animation + 8, nameAt);
        P(animation + 0xC, kindAt);
        U(animation + 0x10, 1); // loops
        F(animation + 0x14, EndFrames);
        U(animation + 0x18, 1);
        P(animation + 0x1C, elemDict);

        Dictionary(b, animDict, (animName, nameAt, animation));
        Dictionary(b, elemDict, (boneName, boneAt, element));

        U(element, 0x03EF0000); // only the rotation about Y exists
        P(element + 4, boneAt);
        P(element + 8, boneAt);
        U(element + 0x10, 5);
        P(element + 0x14 + 4 * 4, group);

        F(group + 4, EndFrames);
        U(group + 0xC, 4);
        U(group + 0x10, 1);
        P(group + 0x14, curve);

        F(curve + 4, EndFrames);
        U(curve + 8, 8);
        U(curve + 0xC, 4);
        F(curve + 0x10, 1 / EndFrames);
        var turn = (float)(2 * Math.PI);
        var keys = new (float Frame, float Value)[] { (0, 0), (RestFrames, 0), (RestFrames + TurnFrames, turn), (EndFrames, turn) };
        for (var i = 0; i < keys.Length; i++)
        {
            F(curve + 0x14 + 16 * i, keys[i].Frame);
            F(curve + 0x14 + 16 * i + 4, keys[i].Value);
        }
        dictionaryAt = animDict;
        return b;
    }

    /// <summary>
    /// A CGFX dictionary: the header, a root node and one node per entry, forming a Patricia tree over the bits of the names (bit
    /// <c>n</c> is bit <c>n % 8</c> of character <c>n / 8</c>, characters past the end count as zero). Nodes get the order of the
    /// entries; the tree is built the way the console's own tools build it (checked against dictionaries of real banner models).
    /// </summary>
    /// <param name="b">The bytes to write into.</param>
    /// <param name="at">Where the dictionary starts.</param>
    /// <param name="entries">Name, where the name text is, and where the object is (all in the coordinates of <paramref name="b"/>).</param>
    internal static void Dictionary(byte[] b, int at, params (string Name, int NameAt, int ObjAt)[] entries)
    {
        var n = entries.Length;
        var reference = new int[n + 1];
        var left = new ushort[n + 1];
        var right = new ushort[n + 1];
        reference[0] = -1;
        static int Bit(string key, int bit) => bit >> 3 < key.Length ? (key[bit >> 3] >> (bit & 7)) & 1 : 0;
        // forward edges go to a smaller reference bit (and never to the root); the others lead back to a node already seen
        bool Forward(int parent, int child) => child != 0 && (parent == 0 || reference[child] < reference[parent]);
        int Child(int node, string key) => Bit(key, reference[node]) == 1 ? right[node] : left[node];

        for (var i = 1; i <= n; i++)
        {
            var key = entries[i - 1].Name;
            int parent = 0, child = left[0];
            while (Forward(parent, child)) { parent = child; child = Child(parent, key); }
            var other = child == 0 ? "" : entries[child - 1].Name;
            var bit = Math.Max(key.Length, other.Length) * 8 - 1;
            while (bit >= 0 && Bit(key, bit) == Bit(other, bit)) bit--;
            if (bit < 0) throw new InjectorException("A dictionary cannot hold the same name twice.");

            parent = 0; child = left[0];
            while (Forward(parent, child) && reference[child] > bit) { parent = child; child = Child(parent, key); }
            reference[i] = bit;
            if (Bit(key, bit) == 1) { right[i] = (ushort)i; left[i] = (ushort)child; } else { left[i] = (ushort)i; right[i] = (ushort)child; }
            if (parent == 0) left[0] = (ushort)i;
            else if (Bit(key, reference[parent]) == 1) right[parent] = (ushort)i;
            else left[parent] = (ushort)i;
        }

        Bin.Put32(b, at, Dict);
        Bin.Put32(b, at + 4, (uint)(0xC + 16 * (n + 1)));
        Bin.Put32(b, at + 8, (uint)n);
        for (var i = 0; i <= n; i++)
        {
            var node = at + 0xC + 16 * i;
            Bin.Put32(b, node, (uint)reference[i]);
            Bin.Put32(b, node + 4, left[i] | (uint)right[i] << 16);
            if (i == 0) continue;
            Bin.Put32(b, node + 8, (uint)(entries[i - 1].NameAt - (node + 8)));
            Bin.Put32(b, node + 12, (uint)(entries[i - 1].ObjAt - (node + 12)));
        }
    }

    /// <summary>
    /// What the name plate needs in the model: a second bone that nothing animates (a copy of the first, called "plate"), the
    /// dictionary of the two bones, a second sub mesh bound to that bone with its face descriptor (a copy of the first one, whose
    /// index count and pointer the caller sets), and the list of the two sub meshes. Pointers to what the plain model already has
    /// are written relative to where this block will be. The size is a multiple of 0x80, like the animation block.
    /// </summary>
    /// <param name="plain">The plain model.</param>
    /// <param name="baseAt">Offset of the block in the finished file.</param>
    /// <param name="descriptorAt">Offset, inside the block, of the face descriptor of the plate.</param>
    /// <param name="boneDictionaryAt">Offset, inside the block, of the dictionary of the bones.</param>
    /// <param name="subMeshesAt">Offset, inside the block, of the list of the sub meshes.</param>
    private static byte[] PlateBlock(byte[] plain, int baseAt, out int descriptorAt, out int boneDictionaryAt, out int subMeshesAt)
    {
        const int names = 0x00, bone = 0x10, boneDictionary = 0xF0, subMeshes = 0x130, subMesh = 0x138, boneIndices = 0x14C;
        const int faces = 0x150, face = 0x154, descriptors = 0x164, spare = 0x168, descriptor = 0x16C;
        var b = new byte[Align(descriptor + FaceDescriptorSize, 0x80)];
        void U(int at, uint v) => Bin.Put32(b, at, v);
        void P(int slot, int target) => U(slot, (uint)(target - slot));
        int Outside(int absolute) => absolute - baseAt;

        System.Text.Encoding.ASCII.GetBytes("banner").CopyTo(b, names);
        System.Text.Encoding.ASCII.GetBytes("plate").CopyTo(b, names + 8);

        plain.AsSpan(BoneObject, BoneObjectSize).CopyTo(b.AsSpan(bone));
        P(bone, names + 8);     // the name
        U(bone + 8, 1);          // the index of the bone
        // The plain bone turns to face the camera about the Y axis (5): that is kept, so whatever the console does with the first
        // bone's turn, the plate keeps facing the front. The cartridge's own bone has it switched off, or it could not turn.
        U(bone + 0xD4, 5);
        Dictionary(b, boneDictionary, ("banner", names, Outside(BoneObject)), ("plate", names + 8, bone));

        P(subMeshes, Outside(SubMeshObject));
        P(subMeshes + 4, subMesh);
        U(subMesh, 1);
        P(subMesh + 4, boneIndices);
        // Rigid, not "none" like the cartridge: the console's own banner, photographed on a 3DS, turned a plate that was only
        // bound to a second bone as a sub mesh without skinning, so a plate that must stay is bound to its bone as a rigid part.
        U(subMesh + 8, 1);
        U(subMesh + 0xC, 1);
        P(subMesh + 0x10, faces);
        U(boneIndices, 1);       // the plate is placed by bone 1
        P(faces, face);
        U(face, 1);
        P(face + 4, descriptors);
        U(face + 8, 1);
        P(face + 0xC, spare);
        P(descriptors, descriptor);
        plain.AsSpan(FaceDescriptor, FaceDescriptorSize).CopyTo(b.AsSpan(descriptor));

        (descriptorAt, boneDictionaryAt, subMeshesAt) = (descriptor, boneDictionary, subMeshes);
        return b;
    }
}
