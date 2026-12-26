using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TabletopCasino.Core;

// What something is made of. TableRenderer's shader knows these numbers. Plain is for shadows.
// The grain of Wood stands upright, that of Plank runs along X and that of Beam along Z. Cloth and Label can be printed on.
public enum Surface { Plain, Wood, Metal, Plank, Beam, Cloth, Label, Leather }

[StructLayout(LayoutKind.Sequential)]
public struct Vertex(Vector3 position, Vector3 normal, Vector4 color, Surface surface = Surface.Plain, Vector2 print = default)
{
    public Vector3 Position = position;
    public Vector3 Normal = normal;
    public Vector4 Color = color;
    public float Surface = (float)surface;
    public Vector2 Print = print; // the place in the printed picture, 0 to 1. Its first corner is empty.
}

public sealed class Mesh
{
    public List<Vertex> Vertices { get; } = [];
    public List<int> Indices { get; } = [];

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector4 color, Surface surface, Vector4 print = default)
    {
        var first = Vertices.Count;
        Vertices.Add(new Vertex(a, normal, color, surface, new Vector2(print.X, print.Y)));
        Vertices.Add(new Vertex(b, normal, color, surface, new Vector2(print.Z, print.Y)));
        Vertices.Add(new Vertex(c, normal, color, surface, new Vector2(print.Z, print.W)));
        Vertices.Add(new Vertex(d, normal, color, surface, new Vector2(print.X, print.W)));
        Indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    public void Box(Vector3 min, Vector3 max, Vector4 color, Surface surface) => Box(min, max, color, surface, 0);

    // turn: around the middle, clockwise as seen from above
    public void Box(Vector3 min, Vector3 max, Vector4 color, Surface surface, float turn)
    {
        var turned = Matrix4x4.CreateRotationY(-turn);
        Vector3 P(int x, int y, int z) => Vector3.Transform(new Vector3(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z), turned);
        void Side(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal) => Quad(a, b, c, d, Vector3.TransformNormal(normal, turned), color, surface);
        Side(P(0, 0, 0), P(0, 1, 0), P(0, 1, 1), P(0, 0, 1), -Vector3.UnitX);
        Side(P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1), Vector3.UnitX);
        Side(P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1), -Vector3.UnitY);
        Side(P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), Vector3.UnitY);
        Side(P(0, 0, 0), P(1, 0, 0), P(1, 1, 0), P(0, 1, 0), -Vector3.UnitZ);
        Side(P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1), Vector3.UnitZ);
    }

    // An outline (distance outwards, height) led around a rectangle with round corners. halfX, halfZ and corner are for distance 0.
    public void Around(float halfX, float halfZ, float corner, ReadOnlySpan<Vector2> outline, Vector4 color, Surface surface)
    {
        var (path, normals) = (RoundedCorners(halfX, halfZ, corner), Normals(outline));
        for (var part = 0; part < normals.Length; part++)
        {
            var (low, high) = (Blend(normals, part, part - 1), Blend(normals, part, part + 1));
            for (var i = 0; i < path.Count; i++)
            {
                var (a, b) = (path[i], path[(i + 1) % path.Count]);
                var first = Vertices.Count;
                // Wood is cut along each side
                var along = b.At - a.At;
                var made = surface == Surface.Plank && MathF.Abs(along.Y) > MathF.Abs(along.X) ? Surface.Beam : surface;
                foreach (var (at, way) in (ReadOnlySpan<(Vector2, Vector2)>)[a, b])
                    foreach (var (point, normal) in (ReadOnlySpan<(Vector2, Vector2)>)[(outline[part], low), (outline[part + 1], high)])
                        Vertices.Add(new Vertex(new(at.X + way.X * point.X, point.Y, at.Y + way.Y * point.X), new(way.X * normal.X, normal.Y, way.Y * normal.X), color, made));
                Indices.AddRange([first, first + 1, first + 3, first, first + 3, first + 2]);
            }
        }
    }

    // A flat rectangle with round corners
    public void Sheet(float halfX, float halfZ, float corner, float height, Vector3 normal, Vector4 color, Surface surface)
    {
        var path = RoundedCorners(halfX, halfZ, corner);
        var first = Vertices.Count;
        Vertices.Add(new Vertex(new(0, height, 0), normal, color, surface));
        foreach (var (at, _) in path)
            Vertices.Add(new Vertex(new(at.X, height, at.Y), normal, color, surface));
        for (var i = 0; i < path.Count; i++)
            Indices.AddRange([first, first + 1 + i, first + 1 + (i + 1) % path.Count]);
    }

    // Points along the edge (x, z), each with the way outwards
    private static List<(Vector2 At, Vector2 Way)> RoundedCorners(float halfX, float halfZ, float corner)
    {
        const int steps = 10;
        var path = new List<(Vector2, Vector2)>();
        foreach (var (i, (x, z)) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) }.Index())
            for (var step = 0; step <= steps; step++)
            {
                var (sin, cos) = MathF.SinCos(MathF.PI / 2 * (i + step / (float)steps));
                path.Add((new Vector2(x * (halfX - corner) + cos * corner, z * (halfZ - corner) + sin * corner), new Vector2(cos, sin)));
            }
        return path;
    }

    private static Vector2[] Normals(ReadOnlySpan<Vector2> outline)
    {
        var normals = new Vector2[outline.Length - 1];
        for (var i = 0; i < normals.Length; i++)
        {
            var along = outline[i + 1] - outline[i];
            normals[i] = Vector2.Normalize(new Vector2(along.Y, -along.X));
        }
        return normals;
    }

    // Gentle bends are shaded round, sharp ones stay an edge
    private static Vector2 Blend(Vector2[] normals, int part, int neighbour) =>
        neighbour >= 0 && neighbour < normals.Length && Vector2.Dot(normals[part], normals[neighbour]) > 0.7f
            ? Vector2.Normalize(normals[part] + normals[neighbour])
            : normals[part];

    // An outline (distance from the middle, height) spun around, like on a lathe. middle: where it stands.
    public void Spin(ReadOnlySpan<Vector2> outline, Vector4 color, Surface surface, int sides = 72, Vector3 middle = default)
    {
        var normals = Normals(outline);
        for (var part = 0; part < normals.Length; part++)
        {
            var (low, high) = (Blend(normals, part, part - 1), Blend(normals, part, part + 1));
            var first = Vertices.Count;
            for (var side = 0; side <= sides; side++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * side / sides);
                Vector3 Turn(Vector2 p) => new(p.X * cos, p.Y, p.X * sin);
                Vertices.Add(new Vertex(middle + Turn(outline[part]), Turn(low), color, surface));
                Vertices.Add(new Vertex(middle + Turn(outline[part + 1]), Turn(high), color, surface));
                if (side < sides)
                    Indices.AddRange([first + side * 2, first + side * 2 + 1, first + side * 2 + 3, first + side * 2, first + side * 2 + 3, first + side * 2 + 2]);
            }
        }
    }
}
