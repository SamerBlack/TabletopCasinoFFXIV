using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;

public class ShapeTests
{
    public static IEnumerable<object[]> Shapes() => new (string, Func<Mesh>)[] { ("ball", TableShapes.Ball), ("shadow", TableShapes.Shadow) }.Concat(
        new[] { TableLook.Classic, TableLook.HighRoller }.SelectMany(look => new (string, Func<Mesh>)[]
        {
            ("table", () => TableShapes.Table(look)), ("leg", () => TableShapes.Leg(look)), ("bowl", () => TableShapes.Bowl(look)), ("rotor", () => TableShapes.Rotor(look)), ("chip", () => TableShapes.Chips(0, 1)), ("chips", () => TableShapes.Chips(5, 10)), ("plaque", () => TableShapes.Chips(6, 1)), ("plaques", () => TableShapes.Chips(8, 10)), ("half-round table", () => TableShapes.BlackjackTable(look)), ("card", () => TableShapes.Card(51, look.Rich)), ("disc", () => TableShapes.Disc(Vector4.One)),
        })).Select(s => new object[] { s.Item1, s.Item2 });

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
        Assert.True(TableShapes.Bowl(TableLook.HighRoller).Vertices.Min(v => v.Position.Y) >= 0);
        Assert.True(TableShapes.Rotor(TableLook.HighRoller).Vertices.Min(v => v.Position.Y) > 0);
    }

    // Also at the round corners
    [Fact]
    public void Legs_stay_under_the_table()
    {
        var wide = TableShapes.Leg(TableLook.Classic).Vertices.Concat(TableShapes.Leg(TableLook.HighRoller).Vertices).Max(v => new Vector2(v.Position.X, v.Position.Z).Length());
        foreach (var leg in TableShapes.Legs)
        {
            var past = Vector2.Max(new Vector2(MathF.Abs(leg.X), MathF.Abs(leg.Z)) - new Vector2(RouletteLayout.HalfLength, RouletteLayout.HalfWidth) + new Vector2(RouletteLayout.Rim + TableShapes.Corner), Vector2.Zero);
            Assert.True(past.Length() + wide < TableShapes.Corner + 0.016f);
        }
    }

    [Fact]
    public void A_long_leg_keeps_its_top()
    {
        var top = TableShapes.Leg(TableLook.HighRoller).Vertices.MaxBy(v => v.Position.Y).Position;
        Assert.Equal(top.Y, Vector3.Transform(top, TableShapes.LongLeg(0.3f)).Y, 0.0001f);
        Assert.Equal(-0.3f, Vector3.Transform(Vector3.Zero, TableShapes.LongLeg(0.3f)).Y, 0.0001f);
    }
}
