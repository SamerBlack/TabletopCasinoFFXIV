using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;

public class ShapeTests
{
    public static IEnumerable<object[]> Shapes() => new (string, Func<Mesh>)[]
    {
        ("table", TableShapes.Table), ("leg", TableShapes.Leg), ("bowl", TableShapes.Bowl), ("rotor", TableShapes.Rotor), ("ball", TableShapes.Ball), ("shadow", TableShapes.Shadow),
    }.Select(s => new object[] { s.Item1, s.Item2 });

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Shapes_are_whole(string name, Func<Mesh> make)
    {
        var mesh = make();
        Assert.True(mesh.Indices.Count > 0 && mesh.Indices.Count % 3 == 0, name);
        Assert.All(mesh.Indices, i => Assert.InRange(i, 0, mesh.Vertices.Count - 1));
        Assert.All(mesh.Vertices, v =>
        {
            Assert.InRange(v.Position.Length(), 0, 2);
            Assert.Equal(1, v.Normal.Length(), 0.001f);
            Assert.InRange(v.Print.X, 0, 1);
            Assert.InRange(v.Print.Y, 0, 1);
        });
    }

    [Fact]
    public void Wheel_stands_on_the_table()
    {
        Assert.True(TableShapes.Bowl().Vertices.Min(v => v.Position.Y) >= 0);
        Assert.True(TableShapes.Rotor().Vertices.Min(v => v.Position.Y) > 0);
    }

    [Fact]
    public void A_long_leg_keeps_its_top()
    {
        var top = TableShapes.Leg().Vertices.MaxBy(v => v.Position.Y).Position;
        Assert.Equal(top.Y, Vector3.Transform(top, TableShapes.LongLeg(0.3f)).Y, 0.0001f);
        Assert.Equal(-0.3f, Vector3.Transform(Vector3.Zero, TableShapes.LongLeg(0.3f)).Y, 0.0001f);
    }
}
