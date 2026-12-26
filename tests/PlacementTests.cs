using System;
using System.Numerics;
using TabletopCasino.Core;

public class PlacementTests
{
    private static readonly Vector3 Me = new(100, 5, -40);

    [Theory]
    [InlineData(0)]
    [InlineData(1.2f)]
    [InlineData(-2.9f)]
    public void Goes_in_front_with_the_player_at_the_dealers_side(float facing)
    {
        var spot = Placement.Find(Me, facing, (_, _) => 5, (_, _) => false);
        Assert.Null(spot.Problem);
        Assert.Equal(Vector4.Zero, spot.Legs);
        Assert.Equal(Placement.Ahead, Vector3.Distance(Me, spot.Position), 0.001f);
        Assert.True(Matrix4x4.Invert(Matrix4x4.CreateRotationY(spot.Rotation) * Matrix4x4.CreateTranslation(spot.Position), out var back));
        var onTable = Vector3.Transform(Me, back);
        Assert.Equal(-Placement.Ahead, onTable.Z, 0.001f);
        Assert.Equal(0, onTable.X, 0.001f);
    }

    [Fact]
    public void Stands_level_on_the_highest_ground()
    {
        var spot = Placement.Find(Me, 0, (at, _) => at.X > Me.X ? 5.2f : 5, (_, _) => false);
        Assert.Null(spot.Problem);
        Assert.Equal(5.2f, spot.Position.Y, 0.001f);
        Assert.Equal(0.2f, spot.Legs.X, 0.001f);
        Assert.Equal(0, spot.Legs.Y, 0.001f);
    }

    [Fact]
    public void Says_when_there_is_no_ground_or_no_room()
    {
        Assert.Contains("level", Placement.Find(Me, 0, (at, _) => at.Z > Me.Z + 1.5f ? null : 5, (_, _) => false).Problem);
        Assert.Contains("room", Placement.Find(Me, 0, (_, _) => 5, (_, to) => to.X > Me.X + 1).Problem);
    }
}
