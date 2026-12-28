using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using static TabletopCasino.Core.BlackjackLayout;
using static TabletopCasino.Core.RouletteLayout;

namespace TabletopCasino.Core;

// The models that only blackjack needs. In the same order as those of the roulette table: from the cloth outwards.
public static partial class TableShapes
{
    // In the order of Legs. Those of the players stand further in, because the table is round there.
    private static readonly Vector3[] BlackjackLegs = [new(-0.78f, 0, -0.36f), new(0.78f, 0, -0.36f), new(-0.52f, 0, 0.36f), new(0.52f, 0, 0.36f)];

    public static Vector3[] LegsOf(bool blackjack) => blackjack ? BlackjackLegs : Legs;

    public static Mesh BlackjackTable(TableLook look)
    {
        const float y = TopY, length = 100 / 124f; // whole diamonds of Quilt, where the roulette table has 124
        var (mesh, wood) = (new Mesh(), look.Wood);
        var edge = Mesh.HalfRound(Radius, Straight, Corner);
        mesh.Sheet(edge, y, Vector3.UnitY, look.Cloth, look.ClothMade);
        foreach (ref var vertex in CollectionsMarshal.AsSpan(mesh.Vertices))
            vertex.Print = BlackjackPrint.Cloth(vertex.Position.X, vertex.Position.Z);

        mesh.Around(edge, [new(0.002f, y + 0.006f), new(-0.007f, y + 0.005f), new(-0.009f, y)], Gold, Surface.Metal);
        mesh.Around(edge, [new(0.056f, y - 0.034f), new(0.066f, y - 0.026f), new(0.070f, y - 0.010f), new(0.069f, y + 0.008f), new(0.062f, y + 0.023f), new(0.050f, y + 0.032f),
            new(0.035f, y + 0.035f), new(0.020f, y + 0.032f), new(0.008f, y + 0.022f), new(0.001f, y + 0.008f), new(0, y)], look.Leather, look.LeatherMade, length);
        mesh.Around(edge, [new(0.040f, y - 0.046f), new(0.054f, y - 0.044f), new(0.057f, y - 0.039f), new(0.054f, y - 0.034f), new(0.046f, y - 0.032f)], Gold, Surface.Metal);
        mesh.Around(edge, [new(0.016f, LegHeight), new(0.016f, y - 0.066f), new(0.024f, y - 0.056f), new(0.042f, y - 0.046f)], wood, Surface.Plank);
        mesh.Around(edge, [new(0.010f, LegHeight - 0.004f), new(0.020f, LegHeight - 0.002f), new(0.023f, LegHeight + 0.004f), new(0.020f, LegHeight + 0.010f), new(0.014f, LegHeight + 0.012f)], Gold, Surface.Metal);
        mesh.Sheet(Mesh.HalfRound(Radius + 0.016f, Straight - 0.016f, Corner + 0.016f), LegHeight, -Vector3.UnitY, wood, Surface.Plank);

        // A framed panel in front of each seat, with a diamond between them, and one long one on the dealer's side
        const float low = LegHeight + 0.026f, high = y - 0.076f, wide = 0.0035f, half = 0.178f, body = Radius + 0.016f;
        const float apart = 28 * MathF.PI / 180;
        for (var seat = 0; seat < Seats; seat++)
        {
            var middle = SeatAngle(seat);
            Curve(mesh, middle - half, middle + half, body + 0.001f, low, high, look.Panel, look.PanelMade);
            foreach (var (from, to, bottom, top) in (ReadOnlySpan<(float, float, float, float)>)[(-half, half, low, low + wide), (-half, half, high - wide, high),
                         (-half, -half + wide / body, low, high), (half - wide / body, half, low, high)])
                Curve(mesh, middle + from, middle + to, body + 0.0025f, bottom, top, Gold, Surface.Metal);
        }
        for (var i = 0; i < Seats + 1; i++)
        {
            var (angle, center, size) = ((i - 2.5f) * apart, (low + high) / 2, 0.020f);
            Vector3 P(float aside, float up) => OnCurve(angle + aside / body, body + 0.0025f, center + up);
            mesh.Quad(P(-size, 0), P(0, size), P(size, 0), P(0, -size), OnCurve(angle, 1, 0) - OnCurve(angle, 0, 0), Gold, Surface.Metal);
            if (look.Rich) // gold posts next to it
                foreach (var side in (ReadOnlySpan<float>)[-0.043f, 0.043f])
                    Curve(mesh, angle + (side - 0.005f) / body, angle + (side + 0.005f) / body, body + 0.004f, LegHeight + 0.012f, y - 0.074f, Gold, Surface.Metal);
        }
        const float back = Straight - 0.016f, long_ = 0.72f;
        mesh.Quad(new(-long_, low, back - 0.001f), new(long_, low, back - 0.001f), new(long_, high, back - 0.001f), new(-long_, high, back - 0.001f), -Vector3.UnitZ, look.Panel, look.PanelMade);
        foreach (var (left, right, bottom, top) in (ReadOnlySpan<(float, float, float, float)>)[(-long_, long_, low, low + wide), (-long_, long_, high - wide, high), (-long_, -long_ + wide, low, high), (long_ - wide, long_, low, high)])
            mesh.Box(new(left, bottom, back - 0.0025f), new(right, top, back), Gold, Surface.Metal);

        var tray = new Mesh();
        ChipTray(tray, look);
        mesh.Add(tray, new Vector3(-0.48f, 0, -0.022f));
        AddShoe(mesh, look);
        AddDiscards(mesh, look);
        return mesh;
    }

    private static Vector3 OnCurve(float angle, float distance, float height)
    {
        var at = BlackjackLayout.At(angle, distance);
        return new Vector3(at.X, height, at.Y);
    }

    // A strip of the curved side
    private static void Curve(Mesh mesh, float from, float to, float distance, float low, float high, Vector4 color, Surface surface)
    {
        var steps = Math.Max(1, (int)MathF.Ceiling((to - from) / 0.04f));
        for (var i = 0; i < steps; i++)
        {
            var (a, b) = (float.Lerp(from, to, i / (float)steps), float.Lerp(from, to, (i + 1) / (float)steps));
            var first = mesh.Vertices.Count;
            foreach (var angle in (ReadOnlySpan<float>)[a, b])
                foreach (var height in (ReadOnlySpan<float>)[low, high])
                    mesh.Vertices.Add(new Vertex(OnCurve(angle, distance, height), OnCurve(angle, 1, 0) - OnCurve(angle, 0, 0), color, surface));
            mesh.Indices.AddRange([first, first + 1, first + 3, first, first + 3, first + 2]);
        }
    }

    // The box that the cards come out of. Its mouth points at the middle of the table.
    private static void AddShoe(Mesh mesh, TableLook look)
    {
        const float front = 0.56f, back = 0.80f, near = -0.455f, far = -0.335f, low = 0.030f, high = 0.092f, y = TopY;
        var up = Vector3.Normalize(new Vector3(low - high, back - front, 0));
        foreach (var z in (ReadOnlySpan<float>)[near, far])
            mesh.Quad(new(front, y, z), new(back, y, z), new(back, y + high, z), new(front, y + low, z), Vector3.UnitZ * (z == near ? -1 : 1), look.Wood, Surface.Plank);
        mesh.Quad(new(back, y, near), new(back, y, far), new(back, y + high, far), new(back, y + high, near), Vector3.UnitX, look.Wood, Surface.Beam);
        mesh.Quad(new(front, y + low, near), new(front, y + low, far), new(back, y + high, far), new(back, y + high, near), up, look.Wood, Surface.Plank);
        mesh.Quad(new(front, y, near), new(front, y, far), new(front, y + low, far), new(front, y + low, near), -Vector3.UnitX, Rgb(0x0a0908), Surface.Label);
        // Gold along the edges, and a diamond on the lid
        const float gold = 0.004f;
        foreach (var z in (ReadOnlySpan<float>)[near - 0.001f, far + 0.001f - gold])
        {
            mesh.Quad(new Vector3(front, y + low, z) + up * 0.001f, new Vector3(front, y + low, z + gold) + up * 0.001f, new Vector3(back, y + high, z + gold) + up * 0.001f, new Vector3(back, y + high, z) + up * 0.001f, up, Gold, Surface.Metal);
            mesh.Box(new(front, y, z), new(back, y + 0.004f, z + gold), Gold, Surface.Metal);
        }
        mesh.Box(new(front - 0.002f, y + low - 0.005f, near - 0.001f), new(front + 0.003f, y + low + 0.002f, far + 0.001f), Gold, Surface.Metal);
        mesh.Box(new(front - 0.002f, y, near - 0.001f), new(front + 0.003f, y + low, near + 0.005f), Gold, Surface.Metal);
        mesh.Box(new(front - 0.002f, y, far - 0.005f), new(front + 0.003f, y + low, far + 0.001f), Gold, Surface.Metal);
        mesh.Box(new(back - 0.003f, y + high - 0.004f, near - 0.001f), new(back + 0.002f, y + high + 0.002f, far + 0.001f), Gold, Surface.Metal);
        Vector3 Lid(float along, float across) => new Vector3(float.Lerp(front, back, along), y + float.Lerp(low, high, along), (near + far) / 2 + across) + up * 0.001f;
        mesh.Quad(Lid(0.36f, 0), Lid(0.5f, 0.026f), Lid(0.64f, 0), Lid(0.5f, -0.026f), up, Gold, Surface.Metal);
    }

    // Where the played cards go: a tray with some cards in it. TableRenderer lays the back of one on top.
    public const float DiscardsHigh = 0.016f;

    private static void AddDiscards(Mesh mesh, TableLook look)
    {
        var (at, tray) = (new Vector3(Discards.X, TopY, Discards.Y), new Mesh());
        const float x = CardHigh / 2 + 0.008f, z = CardWide / 2 + 0.008f;
        tray.Around(x, z, 0.008f, [new(0, 0), new(0, 0.007f), new(-0.002f, 0.009f), new(-0.005f, 0.009f), new(-0.006f, 0.004f)], Gold, Surface.Metal);
        tray.Sheet(x, z, 0.008f, 0.004f, Vector3.UnitY, look.Inlay, Surface.Plank);
        for (var i = 0; i < 8; i++) // the edges of the cards
            tray.Around(CardHigh / 2, CardWide / 2, 0.007f, [new(-0.0004f, 0.004f + i * 0.0015f), new(0, 0.0045f + i * 0.0015f), new(-0.0004f, 0.0054f + i * 0.0015f)], i % 2 == 0 ? Ivory : Dim(Ivory, 0.8f), Surface.Label);
        mesh.Add(tray, at);
    }

    // One card that lies face up, with its middle at 0, 0, 0. Its other side shows the back.
    public static Mesh Card(int card, bool highRoller)
    {
        const float x = CardWide / 2, z = CardHigh / 2, corner = 0.007f;
        var mesh = new Mesh();
        var edge = Mesh.RoundedCorners(x, z, corner);
        mesh.Around(edge, [new(0, 0), new(0, CardThick)], Dim(Ivory, 0.9f), Surface.Label);
        foreach (ref var vertex in CollectionsMarshal.AsSpan(mesh.Vertices))
            vertex.Print = default;
        foreach (var (height, up, print) in (ReadOnlySpan<(float, float, Vector4)>)[(CardThick, 1, BlackjackPrint.Card(card)), (0, -1, BlackjackPrint.Card(highRoller ? BlackjackPrint.RoyalBack : BlackjackPrint.ClassicBack))])
        {
            var first = mesh.Vertices.Count;
            mesh.Sheet(edge, height, Vector3.UnitY * up, Rgb(0xfbf8f0), Surface.Label);
            foreach (ref var vertex in CollectionsMarshal.AsSpan(mesh.Vertices)[first..])
            {
                // The back is seen from below, so its left is at the right
                var part = new Vector2(up * vertex.Position.X / x, vertex.Position.Z / z) / 2 + new Vector2(0.5f);
                vertex.Print = new Vector2(float.Lerp(print.X, print.Z, part.X), float.Lerp(print.Y, print.W, part.Y));
            }
        }
        return mesh;
    }
}
