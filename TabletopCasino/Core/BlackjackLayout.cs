using System;
using System.Numerics;

namespace TabletopCasino.Core;

// Sizes of the half-round table in yalms, measured as in RouletteLayout: the dealer at the straight side (-Z), the players around the curve (+Z).
// Vector2 is x and z. Seats and texts are placed by an angle and a distance from Middle, the middle of the curve. The angle is 0 towards +Z and grows towards +X.
public static class BlackjackLayout
{
    public const int Seats = 5;
    public const string Spot = "hand"; // the server's name for the only bet

    public const float Radius = 1.05f, Straight = -0.50f; // of the cloth, and where its straight side is
    public const float CircleAt = 0.875f, CircleSize = 0.064f;
    public const float CardWide = 0.100f, CardHigh = 0.140f, CardThick = 0.0012f;
    public const float HalfLength = Radius + RouletteLayout.Rim, HalfWidth = 0.62f;
    private const float Between = 28 * MathF.PI / 180, HandAt = 0.640f, FanRight = 0.028f, FanUp = 0.012f, DealerAt = -0.282f;

    public static readonly Vector2 Middle = new(0, Straight);
    // Where cards come from and go to
    public static readonly Vector2 Shoe = new(0.60f, -0.395f), Discards = new(-0.62f, -0.395f);

    // The first one is at the dealer's left, and plays first
    public static float SeatAngle(int seat) => (2 - seat) * Between;

    public static Vector2 At(float angle, float distance) => Middle + distance * new Vector2(MathF.Sin(angle), MathF.Cos(angle));

    // sideways: to the right as the player sees it. up: towards the dealer.
    private static Vector2 At(int seat, float distance, float sideways, float up)
    {
        var (sin, cos) = MathF.SinCos(SeatAngle(seat));
        return At(SeatAngle(seat), distance - up) + sideways * new Vector2(cos, -sin);
    }

    // Where chips lie. won: what the dealer pays
    public static Vector2 Bet(int seat, int hand = 0, int hands = 1, bool won = false) =>
        At(seat, CircleAt, hands == 1 ? 0 : hand == 0 ? -0.036f : 0.036f, won ? 0.062f : 0);

    // The middle of a card in a player's hand. Later ones lie on the earlier ones, whose corner stays in sight.
    public static Vector2 Card(int seat, int hand, int hands, int index, int count)
    {
        var step = count < 3 ? FanRight : MathF.Min(FanRight, (hands == 1 ? 0.14f : 0.062f) / (count - 1));
        var start = hands == 1 ? -FanRight / 2 : hand == 0 ? -0.098f : 0.064f;
        return At(seat, HandAt, start + index * step, index * FanUp * step / FanRight);
    }

    // Above a player's hand from the middle of the table: for the total
    public static Vector2 Label(int seat, int hand, int hands) => At(seat, 0.765f, hands == 1 ? 0 : hand == 0 ? -0.085f : 0.085f, 0);

    // The dealer's cards lie next to each other. When there are many, all but the first two overlap.
    public static Vector2 DealerCard(int index, int count)
    {
        const float apart = CardWide + 0.008f, half = apart / 2;
        return new Vector2(index < 2 ? index * apart - half : half + (index - 1) * MathF.Min(apart, 0.32f / (count - 2)), DealerAt);
    }
}
