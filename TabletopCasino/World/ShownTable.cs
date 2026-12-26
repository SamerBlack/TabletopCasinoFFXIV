using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using TabletopCasino.Core;

namespace TabletopCasino.World;

// The roulette table in the world. Call Update every frame.
public sealed class ShownTable
{
    private const double FadeTime = 0.6;
    private const int Remembered = 8;

    private readonly Stopwatch clock = Stopwatch.StartNew(); // fine enough for a rolling ball
    private readonly List<int> last = [];
    private Spot? spot;
    private (double Start, int Result)? spin;
    private double shown;
    private double? leaving;
    private bool landed = true;

    public PlacedTable? Now { get; private set; }
    public bool Standing => spot != null && leaving == null;
    public bool Rolling => !landed;
    public IReadOnlyList<int> Last => last; // newest first, and only what the ball has already shown

    private double Time => clock.Elapsed.TotalSeconds;

    // Says what to change, or null when the table stands
    public string? Place(Vector3 me, float facing)
    {
        var found = Placement.Find(me, facing, Ground, Blocked);
        if (found.Problem != null)
            return found.Problem;
        Clear();
        spot = found;
        shown = Time;
        return null;
    }

    public void Spin(int result)
    {
        if (!Standing || Rolling)
            return;
        spin = (Time, result);
        landed = false;
    }

    public void Remove()
    {
        if (Standing)
            leaving = Time;
    }

    // At once, for when the place is gone too
    public void Clear()
    {
        (spot, spin, leaving, landed, Now) = (null, null, null, true, null);
        last.Clear();
    }

    public void Update()
    {
        if (spot is not { } at)
            return;
        var now = Time;
        var opacity = Math.Min((now - shown) / FadeTime, 1) - (leaving is { } since ? (now - since) / FadeTime : 0);
        if (leaving != null && opacity <= 0)
        {
            Clear();
            return;
        }
        if (!landed && spin is { } rolling && now - rolling.Start >= WheelSpin.Land)
        {
            landed = true;
            last.Insert(0, rolling.Result);
            if (last.Count > Remembered)
                last.RemoveAt(Remembered);
        }
        Now = new PlacedTable(at.Position, at.Rotation, spin is { } s ? WheelSpin.At(now - s.Start, s.Result) : null, at.Legs, (float)Math.Clamp(opacity, 0, 1));
    }

    private static float? Ground(Vector3 from, float reach) =>
        BGCollisionModule.RaycastMaterialFilter(from, -Vector3.UnitY, out var hit, reach) ? hit.Point.Y : null;

    private static bool Blocked(Vector3 from, Vector3 to)
    {
        var way = to - from;
        return BGCollisionModule.RaycastMaterialFilter(from, Vector3.Normalize(way), out _, way.Length());
    }
}
