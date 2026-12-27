using System;
using System.Collections.Generic;

namespace TabletopCasino.Core;

// How far the wheel has turned, and where the ball is, measured from the middle of the wheel and the top of the table.
// Angles in radians, growing clockwise as seen from above.
public readonly record struct BallSpot(float Rotor, float Angle, float Radius, float Height, bool Visible);

// One spin, worked out from the time and the result alone, so everyone who watches sees the same
public static class WheelSpin
{
    public const double Land = 13, Stop = 18; // seconds until the ball lies still (the server's "rolling"), and until the wheel does
    public const float BallSize = 0.012f;

    // The path a ball can roll on: distance from the middle, height. TableShapes makes the wheel from the same numbers.
    public const float TrackEdge = 0.352f, TrackHeight = 0.068f, RingEdge = 0.262f, RingHeight = 0.036f;
    public const float PocketEdge = 0.212f, PocketTop = 0.030f, PocketEnd = 0.165f, PocketFloor = 0.016f;

    private const int WheelTurns = 4;
    public const double InHand = 0.4; // the dealer has the ball
    // Turns per second against the wheel: Slowing for each second left, and Rolling until it gets caught in the last Caught seconds
    private const float Slowing = 0.1f, Rolling = 0.4f, Caught = 1.2f;
    private const float OnTrack = TrackEdge - BallSize, InPocket = 0.19f;
    public const double LeavesTrack = 3.6, Bounces = 2; // seconds left
    public const double Drop = Land - LeavesTrack; // elapsed time when the ball leaves the wooden rim
    public const int Hops = 5;

    // Clockwise, as on every wheel with one zero
    public static readonly IReadOnlyList<int> Order =
        [0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26];

    private static readonly int[] Places = MakePlaces();

    private static int[] MakePlaces()
    {
        var places = new int[37];
        for (var i = 0; i < places.Length; i++)
            places[Order[i]] = i;
        return places;
    }

    // Where the middle of a number's pocket is on the wheel
    public static float PocketAngle(int number) => MathF.Tau * Places[number] / 37;

    public static BallSpot At(double seconds, int result)
    {
        var part = (float)Math.Clamp(seconds / Stop, 0, 1);
        var rotor = WheelTurns * MathF.Tau * part * part * (3 - 2 * part); // whole turns, so every spin starts from the same place
        var left = (float)Math.Clamp(Land - seconds, 0, Land);
        var angle = rotor + PocketAngle(result) + MathF.Tau * (Slowing / 2 * left * left + Rolling * (left - Caught * (1 - MathF.Exp(-left / Caught))));
        var (radius, height) = Path(left);
        return new BallSpot(rotor, angle, radius, height + BallSize, seconds >= InHand);
    }

    private static (float Radius, float Height) Path(float left)
    {
        if (left > Bounces)
        {
            var down = Smooth((float)((LeavesTrack - left) / (LeavesTrack - Bounces)));
            var radius = float.Lerp(OnTrack, RingEdge, down);
            return (radius, float.Lerp(RingHeight, TrackHeight, (radius - RingEdge) / (TrackEdge - RingEdge)));
        }
        // Hops over the pockets, each lower than the one before
        var near = left / (float)Bounces;
        var ground = float.Lerp(PocketFloor, RingHeight, Smooth(near * 1.6f));
        return (float.Lerp(InPocket, RingEdge, Smooth(near)), ground + 0.05f * near * MathF.Abs(MathF.Sin(near * MathF.PI * Hops)));
    }

    private static float Smooth(float part)
    {
        part = Math.Clamp(part, 0, 1);
        return part * part * (3 - 2 * part);
    }
}
