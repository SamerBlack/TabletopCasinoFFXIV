using System;
using System.Numerics;

namespace TabletopCasino.Core;

// Where a table goes. Legs says how much further down than usual each leg has to reach. Problem says what to change, or is null.
public readonly record struct Spot(Vector3 Position, float Rotation, Vector4 Legs, string? Problem);

public static class Placement
{
    public const float Ahead = 1.45f; // from the player to the middle of the table
    private const float MaxStep = 0.35f; // height difference
    private const float Chest = 1.1f;

    // In front of the player, who then stands at the dealer's side. The game turns characters so that 0 is towards +Z.
    // ground gives the height of the ground below a point, looking down no further than the given distance.
    // blocked says whether a wall is between two points.
    public static Spot Find(Vector3 me, float facing, Func<Vector3, float, float?> ground, Func<Vector3, Vector3, bool> blocked, bool blackjack = false)
    {
        var turn = Matrix4x4.CreateRotationY(facing);
        var middle = me + Vector3.Transform(new Vector3(0, 0, Ahead), turn);
        Vector3 At(Vector3 spot) => middle + Vector3.Transform(spot, turn);

        var x = (blackjack ? BlackjackLayout.HalfLength : RouletteLayout.HalfLength) + 0.05f;
        var z = (blackjack ? BlackjackLayout.HalfWidth : RouletteLayout.HalfWidth) + 0.05f;
        var legs = TableShapes.LegsOf(blackjack);
        var up = new Vector3(0, Chest, 0);
        foreach (var corner in (ReadOnlySpan<Vector3>)[Vector3.Zero, new(-x, 0, -z), new(x, 0, -z), new(-x, 0, z), new(x, 0, z)])
            if (blocked(me + up, At(corner) + up))
                return new Spot(middle, facing, default, "There is no room here for the table.");

        var heights = new float[4];
        for (var i = 0; i < 4; i++)
        {
            if (ground(At(legs[i]) + new Vector3(0, MaxStep, 0), MaxStep * 2) is not { } height)
                return new Spot(middle, facing, default, "Find more level ground.");
            heights[i] = height;
        }
        var top = MathF.Max(MathF.Max(heights[0], heights[1]), MathF.Max(heights[2], heights[3]));
        return new Spot(middle with { Y = top }, facing, new Vector4(top - heights[0], top - heights[1], top - heights[2], top - heights[3]), null);
    }
}
