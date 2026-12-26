using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TabletopCasino.Core;

// What something is made of. TableRenderer's shader knows these numbers. Plain is for shadows.
// The grain of Wood stands upright, that of Plank runs along X and that of Beam along Z. Cloth and Label can be printed on.
public enum Surface { Plain, Wood, Metal, Plank, Beam, Cloth, Label }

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

    // An outline (distance from the middle, height) spun around, like on a lathe. Gentle bends are shaded round, sharp ones stay an edge.
    public void Spin(ReadOnlySpan<Vector2> outline, Vector4 color, Surface surface, int sides = 72)
    {
        var normals = new Vector2[outline.Length - 1];
        for (var i = 0; i < normals.Length; i++)
        {
            var along = outline[i + 1] - outline[i];
            normals[i] = Vector2.Normalize(new Vector2(along.Y, -along.X));
        }
        Vector2 Blend(int part, int neighbour) =>
            neighbour >= 0 && neighbour < normals.Length && Vector2.Dot(normals[part], normals[neighbour]) > 0.7f
                ? Vector2.Normalize(normals[part] + normals[neighbour])
                : normals[part];
        for (var part = 0; part < normals.Length; part++)
        {
            var (low, high) = (Blend(part, part - 1), Blend(part, part + 1));
            var first = Vertices.Count;
            for (var side = 0; side <= sides; side++)
            {
                var (sin, cos) = MathF.SinCos(MathF.Tau * side / sides);
                Vector3 Turn(Vector2 p) => new(p.X * cos, p.Y, p.X * sin);
                Vertices.Add(new Vertex(Turn(outline[part]), Turn(low), color, surface));
                Vertices.Add(new Vertex(Turn(outline[part + 1]), Turn(high), color, surface));
                if (side < sides)
                    Indices.AddRange([first + side * 2, first + side * 2 + 1, first + side * 2 + 3, first + side * 2, first + side * 2 + 3, first + side * 2 + 2]);
            }
        }
    }
}
