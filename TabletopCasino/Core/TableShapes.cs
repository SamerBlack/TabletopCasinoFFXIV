using System;
using System.Numerics;
using static TabletopCasino.Core.RouletteLayout;
using static TabletopCasino.Core.WheelSpin;

namespace TabletopCasino.Core;

// Colors and materials of one design
public sealed record TableLook(bool Rich, Vector4 Cloth, Surface ClothMade, Vector4 Wood, Vector4 Inlay, Vector4 LightWood, Vector4 Leather, Surface LeatherMade, Vector4 ChipMarks)
{
    public static readonly TableLook Classic = new(false, TableShapes.Rgb(0x0c5a3b), Surface.Cloth, TableShapes.Rgb(0x5a2a17), TableShapes.Rgb(0x28130c), TableShapes.Rgb(0x8a4f28), TableShapes.Rgb(0x211c1d), Surface.Leather, TableShapes.Rgb(0xf4efe2));
    // Midnight blue velvet, so that red, black and gold all stand out
    public static readonly TableLook HighRoller = new(true, TableShapes.Rgb(0x0f1f50), Surface.Velvet, TableShapes.Rgb(0x17120f), TableShapes.Rgb(0x0f0c0b), TableShapes.Rgb(0x9c7434), TableShapes.Rgb(0xe6dac2), Surface.Quilt, TableShapes.Rgb(0xe9bd5c));
}

// The models, all made here. The wheel's parts have their middle at 0, 0, 0 and stand on the table's top.
public static class TableShapes
{
    private const float LegHeight = TopY - 0.15f;
    public const float Corner = 0.10f; // of the cloth

    private static readonly Vector4 Gold = Rgb(0xe0ab45), Ivory = Rgb(0xf4efe2);
    private static readonly Vector4 Red = Rgb(0xa3161b), Black = Rgb(0x141417), Green = Rgb(0x0f7a45);
    // In the order of Pile.Values: 1K red, 5K blue, 25K green, 50K black, 100K purple, 1M gold
    public static readonly Vector4[] ChipColors = [Rgb(0xb0161f), Rgb(0x1f4fb0), Rgb(0x12703f), Rgb(0x1a1a1d), Rgb(0x6b2a86), Rgb(0xe0a92e)];
    public const int GoldChip = 5;

    // One for each player at a table, for the disc under their chips
    public static readonly Vector4[] PlayerColors = [Rgb(0x1f4fb0), Rgb(0xb5651d), Rgb(0x6b2a86), Rgb(0x1c8a8a), Rgb(0xa3161b), Rgb(0x2a2a2e), Rgb(0xb03a7a), Rgb(0x6f7a1f)];

    // Where the legs stand. The numbers in a Vector4 about legs are in this order.
    public static readonly Vector3[] Legs = [new(-1.16f, 0, -0.41f), new(1.16f, 0, -0.41f), new(-1.16f, 0, 0.41f), new(1.16f, 0, 0.41f)];

    public static Vector4 Rgb(int rgb) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);

    private static Vector4 Dim(Vector4 color, float light) => new(color.X * light, color.Y * light, color.Z * light, color.W);

    // A leg that reaches further down than usual, with its top still at the table
    public static Matrix4x4 LongLeg(float extra) => Matrix4x4.CreateScale(1, (LegHeight + extra) / LegHeight, 1) * Matrix4x4.CreateTranslation(0, -extra, 0);

    // Turned wood with gold at the foot and the neck
    public static Mesh Leg(TableLook look)
    {
        var (mesh, Wood) = (new Mesh(), look.Wood);
        if (look.Rich)
        {
            // A column: a round foot, gold strips up a black shaft, and a crown
            mesh.Spin([new(0, 0), new(0.026f, 0), new(0.040f, 0.010f), new(0.046f, 0.026f), new(0.042f, 0.042f), new(0.030f, 0.054f), new(0.036f, 0.060f), new(0.046f, 0.064f), new(0.046f, 0.072f), new(0.036f, 0.078f)], Gold, Surface.Metal, 32);
            mesh.Spin([new(0.038f, 0.074f), new(0.042f, 0.270f)], Wood, Surface.Wood, 32);
            for (var i = 0; i < 10; i++)
                mesh.Box(new(0.036f, 0.086f, -0.0032f), new(0.0435f, 0.262f, 0.0032f), Gold, Surface.Metal, MathF.Tau * i / 10);
            mesh.Spin([new(0.046f, 0.260f), new(0.050f, 0.270f), new(0.050f, 0.280f), new(0.044f, 0.288f), new(0.052f, 0.302f), new(0.062f, 0.318f), new(0.062f, 0.328f)], Gold, Surface.Metal, 32);
            mesh.Spin([new(0.058f, 0.326f), new(0.060f, LegHeight)], Wood, Surface.Wood, 32);
            return mesh;
        }
        mesh.Spin([new(0, 0), new(0.030f, 0), new(0.036f, 0.006f), new(0.036f, 0.022f), new(0.028f, 0.034f), new(0.026f, 0.050f)], Gold, Surface.Metal, 32);
        mesh.Spin([new(0.025f, 0.048f), new(0.032f, 0.085f), new(0.045f, 0.140f), new(0.056f, 0.190f), new(0.058f, 0.215f), new(0.050f, 0.240f), new(0.034f, 0.256f)], Wood, Surface.Wood, 32);
        mesh.Spin([new(0.034f, 0.252f), new(0.043f, 0.258f), new(0.046f, 0.265f), new(0.043f, 0.272f), new(0.034f, 0.277f)], Gold, Surface.Metal, 32);
        mesh.Spin([new(0.034f, 0.275f), new(0.046f, 0.292f), new(0.060f, 0.305f), new(0.060f, LegHeight)], Wood, Surface.Wood, 32);
        return mesh;
    }

    // Without legs and wheel
    public static Mesh Table(TableLook look)
    {
        var (mesh, Cloth, Wood) = (new Mesh(), look.Cloth, look.Wood);
        const float x = HalfLength - Rim, z = HalfWidth - Rim, y = TopY;
        mesh.Sheet(x, z, Corner, y, Vector3.UnitY, Cloth, look.ClothMade);
        // A little higher than the cloth, so the two don't flicker through each other
        const float print = y + 0.001f;
        var p = Printed;
        mesh.Quad(new(p.Left, print, p.Top), new(p.Right, print, p.Top), new(p.Right, print, p.Bottom), new(p.Left, print, p.Bottom), Vector3.UnitY, Cloth, look.ClothMade, PrintPlan.Cloth);
        if (look.Rich)
        {
            var banner = Banner;
            mesh.Quad(new(banner.Left, print, banner.Top), new(banner.Right, print, banner.Top), new(banner.Right, print, banner.Bottom), new(banner.Left, print, banner.Bottom), Vector3.UnitY, Cloth, look.ClothMade, PrintPlan.Banner);
        }

        // Around the cloth, from the inside out: a gold line, the padded edge, a gold line below it, and the wooden body
        mesh.Around(x, z, Corner, [new(0.002f, y + 0.006f), new(-0.007f, y + 0.005f), new(-0.009f, y)], Gold, Surface.Metal);
        mesh.Around(x, z, Corner, [new(0.056f, y - 0.034f), new(0.066f, y - 0.026f), new(0.070f, y - 0.010f), new(0.069f, y + 0.008f), new(0.062f, y + 0.023f), new(0.050f, y + 0.032f),
            new(0.035f, y + 0.035f), new(0.020f, y + 0.032f), new(0.008f, y + 0.022f), new(0.001f, y + 0.008f), new(0, y)], look.Leather, look.LeatherMade);
        mesh.Around(x, z, Corner, [new(0.040f, y - 0.046f), new(0.054f, y - 0.044f), new(0.057f, y - 0.039f), new(0.054f, y - 0.034f), new(0.046f, y - 0.032f)], Gold, Surface.Metal);
        mesh.Around(x, z, Corner, [new(0.016f, LegHeight), new(0.016f, y - 0.066f), new(0.024f, y - 0.056f), new(0.042f, y - 0.046f)], Wood, Surface.Plank);
        mesh.Around(x, z, Corner, [new(0.010f, LegHeight - 0.004f), new(0.020f, LegHeight - 0.002f), new(0.023f, LegHeight + 0.004f), new(0.020f, LegHeight + 0.010f), new(0.014f, LegHeight + 0.012f)], Gold, Surface.Metal);
        mesh.Sheet(x + 0.016f, z + 0.016f, Corner + 0.016f, LegHeight, -Vector3.UnitY, Wood, Surface.Plank);

        // Gold frames with a diamond between them, let into the long sides
        const float low = LegHeight + 0.026f, high = y - 0.076f, wide = 0.0035f;
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var (from, to) = Sorted(side * (z + 0.015f), side * (z + 0.0185f));
            void Bar(float left, float right, float bottom, float top) => mesh.Box(new(left, bottom, from), new(right, top, to), Gold, Surface.Metal);
            foreach (var middle in (ReadOnlySpan<float>)[-0.76f, 0, 0.76f])
            {
                const float half = 0.31f;
                Bar(middle - half, middle + half, low, low + wide);
                Bar(middle - half, middle + half, high - wide, high);
                Bar(middle - half, middle - half + wide, low, high);
                Bar(middle + half - wide, middle + half, low, high);
            }
            foreach (var at in (ReadOnlySpan<float>)[-0.38f, 0.38f])
            {
                var (center, size) = ((low + high) / 2, 0.022f);
                mesh.Quad(new(at - size, center, side * (z + 0.0185f)), new(at, center + size, side * (z + 0.0185f)), new(at + size, center, side * (z + 0.0185f)), new(at, center - size, side * (z + 0.0185f)), Vector3.UnitZ * side, Gold, Surface.Metal);
            }
        }
        if (look.Rich)
        {
            // A gold line low around the body, and gold posts between the frames
            mesh.Around(x, z, Corner, [new(0.016f, y - 0.074f), new(0.022f, y - 0.072f), new(0.022f, y - 0.066f), new(0.016f, y - 0.064f)], Gold, Surface.Metal);
            foreach (var side in (ReadOnlySpan<int>)[-1, 1])
                foreach (var at in (ReadOnlySpan<float>)[-0.42f, -0.34f, 0.34f, 0.42f])
                {
                    var (from, to) = Sorted(side * (z + 0.015f), side * (z + 0.021f));
                    mesh.Box(new(at - 0.006f, LegHeight + 0.012f, from), new(at + 0.006f, y - 0.074f, to), Gold, Surface.Metal);
                }
        }
        ChipTray(mesh, look);
        return mesh;
    }

    // The bank's chips, at the dealer's edge. Only decoration.
    private static void ChipTray(Mesh mesh, TableLook look)
    {
        const float left = 0.02f, right = 0.94f, top = -0.462f, bottom = -0.342f, apart = 0.048f;
        const int columns = 18;
        mesh.Box(new(left, TopY, top), new(right, TopY + 0.008f, bottom), look.Inlay, Surface.Plank);
        foreach (var z in (ReadOnlySpan<float>)[top, bottom - 0.005f])
            mesh.Box(new(left, TopY, z), new(right, TopY + 0.013f, z + 0.005f), Gold, Surface.Metal);
        foreach (var x in (ReadOnlySpan<float>)[left, right - 0.005f])
            mesh.Box(new(x, TopY, top), new(x + 0.005f, TopY + 0.013f, bottom), Gold, Surface.Metal);
        for (var i = 0; i < columns * 2; i++)
        {
            var (column, row) = (i % columns, i / columns);
            if (look.Rich && column >= 9)
                continue; // for the plaques
            var at = new Vector3((left + right) / 2 + (column - (columns - 1) / 2f) * apart, TopY + 0.008f, (top + bottom) / 2 + (row - 0.5f) * apart);
            var value = column / 3 + (look.Rich ? 3 : 0); // the high rollers' bank only shows the largest
            var count = 5 + (i * 7 + row * 3) % 6;
            for (var chip = 0; chip < count; chip++)
                Chip(mesh, at + new Vector3(0, chip * ChipHeight, 0), value, look, i * 1.7f + chip * 2.4f, chip == count - 1);
        }
        // Plaques of mother-of-pearl in gold, for amounts that no chip is good enough for
        for (var i = 0; look.Rich && i < 12; i++)
        {
            var (column, row) = (i % 6, i / 6);
            var at = new Vector3(0.525f + column * 0.071f, TopY + 0.008f, (top + bottom) / 2 + (row - 0.5f) * apart);
            var count = 4 + i * 5 % 4;
            for (var plaque = 0; plaque < count; plaque++)
                Plaque(mesh, at + new Vector3(MathF.Sin(i + plaque * 2.1f) * 0.0012f, plaque * 0.0056f, 0), PlaqueColors[column / 2]);
        }
    }

    private static readonly Vector4[] PlaqueColors = [Rgb(0xd8c7cf), Rgb(0xb9d2cc), Rgb(0xefe6d2)];

    private static void Plaque(Mesh mesh, Vector3 at, Vector4 color)
    {
        const float x = 0.0305f, z = 0.0195f, line = 0.0022f, thick = 0.005f;
        mesh.Box(at + new Vector3(-x, 0, -z), at + new Vector3(x, thick, z), Gold, Surface.Metal);
        mesh.Box(at + new Vector3(-x + line, 0.0008f, -z + line), at + new Vector3(x - line, thick + 0.0004f, z - line), color, Surface.Label);
        mesh.Box(at + new Vector3(-0.009f, 0.001f, -0.0055f), at + new Vector3(0.009f, thick + 0.0007f, 0.0055f), Gold, Surface.Metal);
    }

    // This many chips on each other, with their middle at 0, 0, 0. value: which of Pile.Values
    public static Mesh Chips(int value, int count, TableLook look)
    {
        var mesh = new Mesh();
        for (var i = 0; i < count; i++)
        {
            // Nobody stacks chips perfectly
            var (x, z) = i == count - 1 ? (0, 0) : MathF.SinCos(i * 2.4f);
            Chip(mesh, new Vector3(x * 0.0006f, i * ChipHeight, z * 0.0006f), value, look, (count - 1 - i) * 1.3f, i == count - 1);
        }
        return mesh;
    }

    // The thin disc under someone's chips, in their color, because the chips themselves say what they are worth
    public static Mesh Disc(Vector4 color)
    {
        var mesh = new Mesh();
        mesh.Spin([new(DiscRadius, 0), new(DiscRadius, DiscHeight), new(0, DiscHeight)], color, Surface.Label, 32);
        return mesh;
    }

    public const float ChipHeight = 0.0062f, DiscHeight = 0.0022f;
    private const float ChipRadius = 0.0205f, DiscRadius = 0.0245f, Middle = 0.0150f, Ring = 0.0162f;

    // Marks on the edge, and the value inside a gold ring. The value always reads from the players' side. The top is only needed where it shows.
    private static void Chip(Mesh mesh, Vector3 at, int value, TableLook look, float turn, bool top)
    {
        var (color, marks, print) = (ChipColors[value], value == GoldChip ? Ivory : look.ChipMarks, PrintPlan.Chip(value));
        const int sides = 24;
        for (var i = 0; i < sides; i++)
        {
            var paint = i % 4 == 0 ? marks : color;
            var (a, b) = (turn + MathF.Tau * i / sides, turn + MathF.Tau * (i + 1) / sides);
            Vector3 P(float angle, float radius, float height) => at + new Vector3(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
            var outwards = P((a + b) / 2, 1, 0) - at;
            const float inset = ChipRadius - 0.0012f, shoulder = ChipHeight - 0.0012f;
            mesh.Quad(P(a, inset, 0), P(b, inset, 0), P(b, ChipRadius, 0.0012f), P(a, ChipRadius, 0.0012f), Vector3.Normalize(outwards - Vector3.UnitY), paint, Surface.Label);
            mesh.Quad(P(a, ChipRadius, 0.0012f), P(b, ChipRadius, 0.0012f), P(b, ChipRadius, shoulder), P(a, ChipRadius, shoulder), outwards, paint, Surface.Label);
            mesh.Quad(P(a, ChipRadius, shoulder), P(b, ChipRadius, shoulder), P(b, inset, ChipHeight), P(a, inset, ChipHeight), Vector3.Normalize(outwards + Vector3.UnitY), paint, Surface.Label);
            if (!top)
                continue;
            mesh.Quad(P(a, inset, ChipHeight), P(b, inset, ChipHeight), P(b, Ring, ChipHeight), P(a, Ring, ChipHeight), Vector3.UnitY, paint, Surface.Label);
            mesh.Quad(P(a, Ring, ChipHeight), P(b, Ring, ChipHeight), P(b, Middle, ChipHeight), P(a, Middle, ChipHeight), Vector3.UnitY, value == GoldChip ? Dim(Gold, 0.45f) : Gold, Surface.Metal);
            var first = mesh.Vertices.Count;
            foreach (var spot in (ReadOnlySpan<Vector3>)[P(a, Middle, ChipHeight), P(b, Middle, ChipHeight), P(0, 0, ChipHeight)])
            {
                var part = new Vector2(spot.X - at.X, spot.Z - at.Z) / (2 * Middle) + new Vector2(0.5f);
                mesh.Vertices.Add(new Vertex(spot, Vector3.UnitY, color, Surface.Label, new Vector2(float.Lerp(print.X, print.Z, part.X), float.Lerp(print.Y, print.W, part.Y))));
            }
            mesh.Indices.AddRange([first, first + 1, first + 2]);
        }
    }

    private static (float Low, float High) Sorted(float a, float b) => (MathF.Min(a, b), MathF.Max(a, b));

    // The part of the wheel that stands still
    public static Mesh Bowl(TableLook look)
    {
        var (mesh, Wood) = (new Mesh(), look.Wood);
        if (look.Rich) // more gold around it
            mesh.Spin([new(0.4005f, 0.004f), new(0.408f, 0.006f), new(0.408f, 0.014f), new(0.4005f, 0.017f)], Gold, Surface.Metal, 96);
        mesh.Spin([new(0.385f, 0), new(0.400f, 0.012f), new(0.400f, 0.078f), new(0.394f, 0.088f), new(0.382f, 0.093f), new(0.370f, 0.092f), new(0.360f, 0.086f),
            new(TrackEdge, TrackHeight), new(RingEdge, RingHeight), new(RingEdge, 0.01f)], Wood, Surface.Wood, 96);
        mesh.Spin([new(0.366f, 0.0925f), new(0.362f, 0.0905f), new(0.3595f, 0.086f)], Gold, Surface.Metal, 96);
        mesh.Spin([new(0.4005f, 0.030f), new(0.4035f, 0.033f), new(0.4035f, 0.041f), new(0.4005f, 0.044f)], Gold, Surface.Metal, 96);
        // Small gold pieces that a real ball bumps into
        for (var i = 0; i < 8; i++)
        {
            var (inner, outer, wide) = i % 2 == 0 ? (0.292f, 0.318f, 0.004f) : (0.301f, 0.309f, 0.012f);
            mesh.Box(new(inner, 0.040f, -wide), new(outer, 0.0585f, wide), Gold, Surface.Metal, MathF.Tau * (i + 0.5f) / 8);
        }
        return mesh;
    }

    // The part that turns: numbers, pockets and the middle
    public static Mesh Rotor(TableLook look)
    {
        const int steps = 3;
        const float wide = MathF.Tau / 37;
        const float ringInner = PocketEdge, ringOuter = RingEdge - 0.002f;
        var mesh = new Mesh();
        static Vector3 At(float angle, float radius, float height) => new(MathF.Cos(angle) * radius, height, MathF.Sin(angle) * radius);
        var ringNormal = Vector2.Normalize(new Vector2(PocketTop - RingHeight, ringOuter - ringInner));

        for (var place = 0; place < 37; place++)
        {
            var number = Order[place];
            var color = number == 0 ? Green : IsRed(number) ? Red : Black;
            var start = PocketAngle(number) - wide / 2;
            var print = PrintPlan.Number(number);
            for (var i = 0; i < steps; i++)
            {
                var (a, b) = (start + wide * i / steps, start + wide * (i + 1) / steps);
                var outwards = At((a + b) / 2, 1, 0);
                var part = print with { X = float.Lerp(print.X, print.Z, i / (float)steps), Z = float.Lerp(print.X, print.Z, (i + 1) / (float)steps) };
                mesh.Quad(At(a, ringOuter, RingHeight), At(b, ringOuter, RingHeight), At(b, ringInner, PocketTop), At(a, ringInner, PocketTop),
                    outwards * ringNormal.X + Vector3.UnitY * ringNormal.Y, color, Surface.Label, part);
                mesh.Quad(At(a, ringInner, PocketTop), At(b, ringInner, PocketTop), At(b, ringInner, PocketFloor), At(a, ringInner, PocketFloor), -outwards, Dim(color, 0.6f), Surface.Label);
                mesh.Quad(At(a, ringInner, PocketFloor), At(b, ringInner, PocketFloor), At(b, PocketEnd, PocketFloor), At(a, PocketEnd, PocketFloor), Vector3.UnitY, Dim(color, 0.75f), Surface.Label);
                mesh.Quad(At(a, PocketEnd, PocketFloor), At(b, PocketEnd, PocketFloor), At(b, PocketEnd, PocketTop + 0.004f), At(a, PocketEnd, PocketTop + 0.004f), outwards, Dim(color, 0.6f), Surface.Label);
            }
            // The walls between pockets, and a fine line between numbers
            mesh.Box(new(PocketEnd, PocketFloor, -0.0011f), new(PocketEdge, PocketTop, 0.0011f), Gold, Surface.Metal, start);
            mesh.Box(new(PocketEdge, PocketFloor, -0.0006f), new(ringOuter - 0.001f, PocketTop + 0.001f, 0.0006f), Gold, Surface.Metal, start);
        }

        // The middle: light and dark wood in turns, with gold between them
        ReadOnlySpan<Vector2> cone = [new(PocketEnd, PocketTop + 0.004f), new(0.150f, 0.040f), new(0.100f, 0.054f), new(0.045f, 0.066f)];
        const int wedges = 16, fine = 4;
        for (var i = 0; i < wedges * fine; i++)
            for (var part = 0; part < cone.Length - 1; part++)
            {
                var (a, b) = (MathF.Tau * i / (wedges * fine), MathF.Tau * (i + 1) / (wedges * fine));
                var (low, high) = (cone[part], cone[part + 1]);
                var up = Vector2.Normalize(new Vector2(high.Y - low.Y, low.X - high.X));
                mesh.Quad(At(a, low.X, low.Y), At(b, low.X, low.Y), At(b, high.X, high.Y), At(a, high.X, high.Y),
                    At((a + b) / 2, up.X, up.Y), i / fine % 2 == 0 ? look.LightWood : look.Inlay, Surface.Wood);
            }
        mesh.Spin([new(PocketEnd + 0.001f, PocketTop + 0.003f), new(PocketEnd, PocketTop + 0.007f), new(PocketEnd - 0.005f, PocketTop + 0.0085f)], Gold, Surface.Metal);
        mesh.Spin([new(0.040f, 0.066f), new(0.036f, 0.074f), new(0.018f, 0.082f), new(0.012f, 0.094f), new(0.012f, 0.108f), new(0.020f, 0.114f), new(0.022f, 0.122f),
            new(0.014f, 0.130f), new(0.009f, 0.134f), new(0.012f, 0.142f), new(0.009f, 0.150f), new(0, 0.153f)], Gold, Surface.Metal, 32);
        for (var i = 0; i < 4; i++)
        {
            mesh.Box(new(0.010f, 0.098f, -0.004f), new(0.070f, 0.105f, 0.004f), Gold, Surface.Metal, MathF.Tau * i / 4);
            mesh.Box(new(0.064f, 0.094f, -0.007f), new(0.078f, 0.109f, 0.007f), Gold, Surface.Metal, MathF.Tau * i / 4);
        }
        return mesh;
    }

    public static Mesh Ball()
    {
        const int steps = 10;
        var outline = new Vector2[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * i / steps - MathF.PI / 2);
            outline[i] = new Vector2(i is 0 or steps ? 0 : cos, sin) * BallSize;
        }
        var mesh = new Mesh();
        mesh.Spin(outline, Ivory, Surface.Label, 20);
        return mesh;
    }

    // A round dark patch, radius 1, that fades out towards the edge
    public static Mesh Shadow()
    {
        const int sides = 32;
        var mesh = new Mesh();
        mesh.Vertices.Add(new Vertex(Vector3.Zero, Vector3.UnitY, new Vector4(0, 0, 0, 0.55f)));
        foreach (var (radius, alpha) in (ReadOnlySpan<(float, float)>)[(0.55f, 0.4f), (1, 0)])
            for (var i = 0; i < sides; i++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * i / sides);
                mesh.Vertices.Add(new Vertex(new Vector3(cos, 0, sin) * radius, Vector3.UnitY, new Vector4(0, 0, 0, alpha)));
            }
        for (var i = 0; i < sides; i++)
        {
            var (a, b) = (1 + i, 1 + (i + 1) % sides);
            mesh.Indices.AddRange([0, a, b, a, a + sides, b + sides, a, b + sides, b]);
        }
        return mesh;
    }
}
