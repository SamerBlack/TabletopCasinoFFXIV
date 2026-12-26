using System;
using System.Numerics;
using static TabletopCasino.Core.RouletteLayout;
using static TabletopCasino.Core.WheelSpin;

namespace TabletopCasino.Core;

// The models, all made here. The wheel's parts have their middle at 0, 0, 0 and stand on the table's top.
public static class TableShapes
{
    private const float LegHeight = TopY - 0.15f, CushionTop = TopY + 0.022f;

    private static readonly Vector4 Cloth = Rgb(0x1b6a43), DarkWood = Rgb(0x6b3a22), Bowlwood = Rgb(0x7d4526), Brass = Rgb(0xd9a848), Ivory = Rgb(0xf4efe2);
    private static readonly Vector4 Red = Rgb(0xa81c1c), Black = Rgb(0x17171a), Green = Rgb(0x137a45);

    // Where the legs stand. The numbers in a Vector4 about legs are in this order.
    public static readonly Vector3[] Legs = [new(-1.18f, 0, -0.43f), new(1.18f, 0, -0.43f), new(-1.18f, 0, 0.43f), new(1.18f, 0, 0.43f)];

    public static Vector4 Rgb(int rgb) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);

    // A leg that reaches further down than usual, with its top still at the table
    public static Matrix4x4 LongLeg(float extra) => Matrix4x4.CreateScale(1, (LegHeight + extra) / LegHeight, 1) * Matrix4x4.CreateTranslation(0, -extra, 0);

    public static Mesh Leg()
    {
        var mesh = new Mesh();
        mesh.Spin([new(0, 0), new(0.040f, 0), new(0.044f, 0.03f), new(0.030f, 0.06f), new(0.027f, 0.10f), new(0.045f, 0.42f), new(0.050f, 0.55f), new(0.034f, 0.62f), new(0.046f, 0.65f), new(0.046f, 0.67f)], DarkWood, Surface.Wood, 24);
        mesh.Box(new(-0.055f, 0.67f, -0.055f), new(0.055f, LegHeight, 0.055f), DarkWood, Surface.Wood);
        return mesh;
    }

    // Without legs and wheel
    public static Mesh Table()
    {
        var mesh = new Mesh();
        const float x = HalfLength, z = HalfWidth, insideX = x - Rim, insideZ = z - Rim;
        mesh.Box(new(-x + 0.04f, LegHeight, -z + 0.04f), new(x - 0.04f, TopY - 0.03f, z - 0.04f), DarkWood, Surface.Plank);
        mesh.Quad(new(-insideX, TopY, -insideZ), new(insideX, TopY, -insideZ), new(insideX, TopY, insideZ), new(-insideX, TopY, insideZ), Vector3.UnitY, Cloth, Surface.Cloth);
        // A little higher than the cloth, so the two don't flicker through each other
        const float print = TopY + 0.001f;
        var p = Printed;
        mesh.Quad(new(p.Left, print, p.Top), new(p.Right, print, p.Top), new(p.Right, print, p.Bottom), new(p.Left, print, p.Bottom), Vector3.UnitY, Cloth, Surface.Cloth, PrintPlan.Cloth);

        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var (zs, xs) = (Sorted(side * insideZ, side * z), Sorted(side * insideX, side * x));
            mesh.Box(new(-x, TopY - 0.035f, zs.Low), new(x, CushionTop, zs.High), DarkWood, Surface.Plank);
            mesh.Box(new(xs.Low, TopY - 0.035f, -insideZ), new(xs.High, CushionTop, insideZ), DarkWood, Surface.Beam);
            // A thin brass line around the cloth
            var (zl, xl) = (Sorted(side * insideZ, side * (insideZ - 0.006f)), Sorted(side * insideX, side * (insideX - 0.006f)));
            mesh.Box(new(-insideX, TopY, zl.Low), new(insideX, TopY + 0.004f, zl.High), Brass, Surface.Metal);
            mesh.Box(new(xl.Low, TopY, -insideZ), new(xl.High, TopY + 0.004f, insideZ), Brass, Surface.Metal);
        }
        return mesh;
    }

    private static (float Low, float High) Sorted(float a, float b) => (MathF.Min(a, b), MathF.Max(a, b));

    // The part of the wheel that stands still
    public static Mesh Bowl()
    {
        var mesh = new Mesh();
        mesh.Spin([new(0.385f, 0), new(0.400f, 0.012f), new(0.400f, 0.078f), new(0.394f, 0.088f), new(0.382f, 0.093f), new(0.370f, 0.092f), new(0.360f, 0.086f),
            new(TrackEdge, TrackHeight), new(RingEdge, RingHeight), new(RingEdge, 0.01f)], Bowlwood, Surface.Wood, 96);
        mesh.Spin([new(0.366f, 0.0925f), new(0.362f, 0.0905f), new(0.3595f, 0.086f)], Brass, Surface.Metal, 96);
        // Small brass pieces that a real ball bumps into
        for (var i = 0; i < 8; i++)
        {
            var (inner, outer, wide) = i % 2 == 0 ? (0.292f, 0.318f, 0.004f) : (0.301f, 0.309f, 0.012f);
            mesh.Box(new(inner, 0.040f, -wide), new(outer, 0.0585f, wide), Brass, Surface.Metal, MathF.Tau * (i + 0.5f) / 8);
        }
        return mesh;
    }

    // The part that turns: numbers, pockets and the middle
    public static Mesh Rotor()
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
                mesh.Quad(At(a, ringInner, PocketTop), At(b, ringInner, PocketTop), At(b, ringInner, PocketFloor), At(a, ringInner, PocketFloor), -outwards, color, Surface.Label);
                mesh.Quad(At(a, ringInner, PocketFloor), At(b, ringInner, PocketFloor), At(b, PocketEnd, PocketFloor), At(a, PocketEnd, PocketFloor), Vector3.UnitY, color, Surface.Label);
                mesh.Quad(At(a, PocketEnd, PocketFloor), At(b, PocketEnd, PocketFloor), At(b, PocketEnd, PocketTop + 0.004f), At(a, PocketEnd, PocketTop + 0.004f), outwards, color, Surface.Label);
            }
            // The walls between pockets, and a fine line between numbers
            mesh.Box(new(PocketEnd, PocketFloor, -0.0011f), new(PocketEdge, PocketTop, 0.0011f), Brass, Surface.Metal, start);
            mesh.Box(new(PocketEdge, PocketFloor, -0.0006f), new(ringOuter - 0.001f, PocketTop + 0.001f, 0.0006f), Brass, Surface.Metal, start);
        }

        mesh.Spin([new(PocketEnd, PocketTop + 0.004f), new(0.150f, 0.040f), new(0.100f, 0.054f), new(0.045f, 0.066f), new(0.030f, 0.068f)], Bowlwood, Surface.Wood);
        mesh.Spin([new(0.040f, 0.066f), new(0.036f, 0.074f), new(0.018f, 0.082f), new(0.012f, 0.094f), new(0.012f, 0.108f), new(0.020f, 0.114f), new(0.022f, 0.122f),
            new(0.014f, 0.130f), new(0.009f, 0.134f), new(0.012f, 0.142f), new(0.009f, 0.150f), new(0, 0.153f)], Brass, Surface.Metal, 32);
        for (var i = 0; i < 4; i++)
        {
            mesh.Box(new(0.010f, 0.098f, -0.004f), new(0.070f, 0.105f, 0.004f), Brass, Surface.Metal, MathF.Tau * i / 4);
            mesh.Box(new(0.064f, 0.094f, -0.007f), new(0.078f, 0.109f, 0.007f), Brass, Surface.Metal, MathF.Tau * i / 4);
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
