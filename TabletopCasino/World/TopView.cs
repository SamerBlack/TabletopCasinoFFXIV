using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;

namespace TabletopCasino.World;

// What the window shows of the table, seen from right above it: around which spot, and how much from left to right, in yalms.
// The players' side is at the bottom. No game code here.
public readonly record struct TopView(Vector2 Middle, float Width)
{
    public const float Aspect = 2.2f; // the picture's width by its height
    private const float Above = 3.2f, Near = 0.1f;

    private static readonly TopView Cloth = new(new Vector2(RouletteLayout.Printed.Left + RouletteLayout.Printed.Right, RouletteLayout.Printed.Top + RouletteLayout.Printed.Bottom) / 2, 1.44f);
    private static readonly TopView Whole = new(Vector2.Zero, 2.68f);
    private static readonly TopView Wheel = new(new Vector2(-0.53f, 0), 1.6f);
    private static readonly TopView HalfRound = new(new Vector2(0, 0.008f), 2.0f);
    private const double Closer = WheelSpin.Land - 5;

    // The cloth for betting, the whole table when the ball starts, the wheel for the end, and back. since: seconds in this phase
    public static TopView At(Phase phase, double since, bool blackjack = false) => blackjack ? HalfRound : phase switch
    {
        Phase.Rolling when since > Closer => Glide(Whole, Wheel, (since - Closer) / 1.6),
        Phase.Rolling => Glide(Cloth, Whole, since / 1.2),
        Phase.Paying => Glide(Wheel, Cloth, (since - 1.6) / 1.1),
        _ => Cloth,
    };

    private static TopView Glide(TopView from, TopView to, double part)
    {
        var t = (float)Math.Clamp(part, 0, 1);
        t = t * t * (3 - 2 * t);
        return new TopView(Vector2.Lerp(from.Middle, to.Middle, t), float.Lerp(from.Width, to.Width, t));
    }

    // For a table at 0, 0, 0 that isn't turned
    public SceneInput Scene(int width, int height)
    {
        var scale = 2 * Above / Width;
        var lens = new Matrix4x4(scale, 0, 0, 0, 0, scale * width / height, 0, 0, 0, 0, 0, -1, 0, 0, Near, 0);
        var spot = new Vector3(Middle.X, RouletteLayout.TopY, Middle.Y);
        return new SceneInput { Width = width, Height = height, ViewProjection = Matrix4x4.CreateLookAt(spot + new Vector3(0, Above, 0), spot, -Vector3.UnitZ) * lens };
    }

    // One of each chip in a row of cells, three by three, to use as small pictures
    private const int InRow = 3;
    public static readonly Vector2 Cell = new(0.076f, 0.056f); // yalms
    public const int ChipsWide = 1140, ChipsHigh = 840;
    public static readonly TopView Chips = new(Vector2.Zero, Cell.X * InRow);

    public static PlacedTable OneOfEach() => new(Vector3.Zero, 0, HighRoller: true, OnlyChips: true, Chips: [.. Pile.Values.Select((_, i) =>
        new ChipStack((i % InRow - 1) * Cell.X, (i / InRow - 1) * Cell.Y, [.. Pile.Values.Select((_, v) => v == i ? 1 : 0)], 0))]);

    // Where a chip is in that picture, as parts of it
    public static (Vector2 From, Vector2 To) ChipAt(int value)
    {
        var from = new Vector2(value % InRow, value / InRow) / InRow;
        return (from, from + new Vector2(1f / InRow));
    }
}
