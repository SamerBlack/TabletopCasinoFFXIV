using System;
using System.Numerics;
using System.Threading.Tasks;
using TabletopCasino.Core;
using static TabletopCasino.Core.BlackjackPrint;

namespace TabletopCasino.World;

// The picture for blackjack: the print on the cloth, and the cards. All of it is our own drawing. The same for both designs.
public static partial class TablePicture
{
    private static readonly Vector3 CardRed = new(176, 16, 28), CardBlack = new(18, 18, 22), Burgundy = new(92, 10, 24), Navy = new(14, 26, 66);

    public static Picture MakeBlackjack()
    {
        var pixels = new Picture(BlackjackPrint.Width, BlackjackPrint.Height);
        ArcText(pixels, "B L A C K J A C K   P A Y S   3   T O   2", 0.462f, 1010, 62);
        ArcText(pixels, "DEALER STANDS ON ALL 17s", 0.366f, 620, 40);
        // Two fine lines around the big words
        ArcLine(pixels, 0.505f, 1.02f, 2.2f);
        ArcLine(pixels, 0.418f, 1.02f, 1.1f);
        for (var seat = 0; seat < BlackjackLayout.Seats; seat++)
            Place(pixels, seat);
        Parallel.For(0, Cards.Count + 2, card => Card(pixels, card));
        return pixels;
    }

    // Words along a curve around the middle of the table's straight side, read from outside. distance: of their middle, in yalms
    private static void ArcText(Picture pixels, string text, float distance, int maxWidth, int letters)
    {
        var straight = new Picture(maxWidth + 20, letters * 2);
        Text(straight, text, straight.Width / 2, straight.Height / 2, maxWidth, letters, Vector3.One, false);
        var (middle, radius) = (Pixel(0, BlackjackLayout.Straight), distance * PerYalm);
        float Ink(float x, float y)
        {
            var (left, top) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
            if (left < 0 || top < 0 || left + 1 >= straight.Width || top + 1 >= straight.Height)
                return 0;
            int At(int dx, int dy) => straight.Rgba[((top + dy) * straight.Width + left + dx) * 4 + 3];
            return float.Lerp(float.Lerp(At(0, 0), At(1, 0), x - left), float.Lerp(At(0, 1), At(1, 1), x - left), y - top) / 255;
        }
        var reach = (int)(radius + straight.Height / 2f);
        for (var y = 0; y <= reach; y++)
            for (var x = -reach; x <= reach; x++)
            {
                var from = new Vector2(x, y);
                var along = MathF.Atan2(x, y) * radius;
                var ink = Ink(along + straight.Width / 2f, from.Length() - radius + straight.Height / 2f);
                if (ink > 0)
                    Blend(pixels, (int)middle.X + x, (int)middle.Y + y, Gold, ink);
            }
    }

    // angle: how far it goes to each side. It ends in diamonds.
    private static void ArcLine(Picture pixels, float distance, float angle, float wide)
    {
        var (middle, radius) = (Pixel(0, BlackjackLayout.Straight), distance * PerYalm);
        Paint(pixels, (int)middle.X, (int)(middle.Y + radius / 2), new Vector2(radius + 4, radius / 2 + 4), p =>
        {
            var from = p + new Vector2(0, (int)(middle.Y + radius / 2) - middle.Y);
            return MathF.Abs(MathF.Atan2(from.X, from.Y)) > angle ? 1 : MathF.Abs(from.Length() - radius) - wide;
        }, Gold);
        foreach (var side in (ReadOnlySpan<int>)[-1, 1])
        {
            var at = BlackjackLayout.At(side * angle, distance);
            var end = Pixel(at.X, at.Y);
            Paint(pixels, (int)end.X, (int)end.Y, new Vector2(3 + 4 * wide), p => Diamond(p, new Vector2(3 + 4 * wide)), Gold);
        }
    }

    // One seat: a circle for the chips, and a frame where the cards go
    private static void Place(Picture pixels, int seat)
    {
        var (sin, cos) = MathF.SinCos(BlackjackLayout.SeatAngle(seat));
        // To the seat's own right and down
        Vector2 Own(Vector2 p) => new(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos);
        var at = BlackjackLayout.Bet(seat);
        var circle = Pixel(at.X, at.Y);
        const float size = BlackjackLayout.CircleSize * PerYalm;
        foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0, 3), (9, 1.1f)])
            Paint(pixels, (int)circle.X, (int)circle.Y, new Vector2(size + 4), p => MathF.Abs(p.Length() - size + inside) - wide, Gold);
        const int pearls = 40;
        Paint(pixels, (int)circle.X, (int)circle.Y, new Vector2(size), p =>
        {
            var near = MathF.Round(MathF.Atan2(p.Y, p.X) / MathF.Tau * pearls) * MathF.Tau / pearls;
            return (p - (size - 17) * new Vector2(MathF.Cos(near), MathF.Sin(near))).Length() - 2.2f;
        }, Gold);
        Paint(pixels, (int)circle.X, (int)circle.Y, new Vector2(size), p => Suit(Own(p), seat % 4, 50), Gold);

        var middle = BlackjackLayout.At(BlackjackLayout.SeatAngle(seat), 0.640f);
        var place = Pixel(middle.X, middle.Y);
        var half = new Vector2(BlackjackLayout.CardWide * 0.76f, BlackjackLayout.CardHigh * 0.60f) * PerYalm;
        // Only its corners
        Paint(pixels, (int)place.X, (int)place.Y, new Vector2(half.Length()), p =>
        {
            var own = Vector2.Abs(Own(p));
            return own.X < half.X - 34 || own.Y < half.Y - 34 ? own.X + own.Y > half.X + half.Y - 38 ? MathF.Abs(Box(Own(p), half, 12)) - 1.5f : 1 : MathF.Abs(Box(Own(p), half, 12)) - 1.5f;
        }, Gold);
    }

    private static void Card(Picture pixels, int card)
    {
        var (left, top) = CardPixels(card);
        var (x, y, half) = (left + CardWide / 2, top + CardHigh / 2, new Vector2(CardWide, CardHigh) / 2);
        if (card >= Cards.Count)
        {
            Back(pixels, x, y, half, card == RoyalBack);
            return;
        }
        var (suit, rank, ink) = (Cards.Suit(card), Cards.Rank(card), Cards.IsRed(card) ? CardRed : CardBlack);
        var all = half - new Vector2(1);
        Paint(pixels, x, y, all, p => MathF.Abs(Box(p, half - new Vector2(5), 9)) - 0.9f, Gold);
        // Large in the corner, to be read from where the players stand
        Text(pixels, rank, left + 39, top + 47, 60, 92, ink, false);
        Paint(pixels, left + 39, top + 108, new Vector2(26), p => Suit(p, suit, 48), ink);
        // The other corner is the same upside down
        for (var row = 8; row < 138; row++)
            for (var column = 8; column < 72; column++)
            {
                var (from, to) = (((top + row) * pixels.Width + left + column) * 4, ((top + CardHigh - 1 - row) * pixels.Width + left + CardWide - 1 - column) * 4);
                pixels.Rgba.AsSpan(from, 4).CopyTo(pixels.Rgba.AsSpan(to, 4));
            }
        if (rank == "A")
        {
            foreach (var (away, wide) in (ReadOnlySpan<(float, float)>)[(60, 1.8f), (54, 0.8f)])
                Paint(pixels, x, y, all, p => p.X * p.Y > 0 && MathF.Abs(p.X) > 34 ? 1 : MathF.Abs(p.Length() - away) - wide, Gold);
            Paint(pixels, x, y, all, p => Suit(p, suit, 88), ink);
        }
        else if (rank is "J" or "Q" or "K")
        {
            var oval = new Vector2(44, 64);
            Paint(pixels, x, y, all, p => Oval(p, oval), Cards.IsRed(card) ? Burgundy : Navy);
            foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(0, 2.6f), (7, 0.9f)])
                Paint(pixels, x, y, all, p => MathF.Abs(Oval(p, oval) + inside) - wide, Gold);
            Text(pixels, rank, x, y + 12, 60, 74, Gold, false);
            Paint(pixels, x, y - 32, new Vector2(24, 18), p => Crown(p, rank), Gold);
        }
        else
            Paint(pixels, x, y, all, p => Suit(p, suit, 96), ink);
    }

    // For a king with points, for a queen with pearls, and for a jack a small one
    private static float Crown(Vector2 p, string rank)
    {
        var wide = rank == "J" ? 11f : 18f;
        var band = Box(p - new Vector2(0, 11), new Vector2(wide, 2.4f), 1);
        for (var i = -2; i <= 2; i++)
        {
            if (rank != "Q" && i % 2 != 0)
                continue;
            var at = p - new Vector2(i * wide / 2.2f, 0);
            var high = 13 - 1.6f * MathF.Abs(i);
            band = MathF.Min(band, rank == "Q" ? MathF.Min((at + new Vector2(0, high - 6)).Length() - 3.4f, Box(at - new Vector2(0, 3), new Vector2(1, 8), 0)) : Diamond(at, new Vector2(wide * 0.36f, high)));
        }
        return band;
    }

    // A lattice of diamonds in a gold frame, with a jewel in the middle
    private static void Back(Picture pixels, int x, int y, Vector2 half, bool royal)
    {
        var (field, all, stone) = (half - new Vector2(10), half - new Vector2(1), new Vector2(34, 48));
        Paint(pixels, x, y, all, p => Box(p, field, 8), royal ? Navy : Burgundy);
        Paint(pixels, x, y, all, p =>
        {
            if (Box(p, field - new Vector2(9), 5) > 0 || Diamond(p, stone + new Vector2(10, 14)) < 0)
                return 1;
            var (a, b) = ((p.X / 13 + p.Y / 18) / 2, (p.X / 13 - p.Y / 18) / 2);
            var (nearA, nearB) = (MathF.Abs(a - MathF.Round(a)), MathF.Abs(b - MathF.Round(b)));
            var (cellA, cellB) = (0.5f - nearA, 0.5f - nearB);
            return MathF.Min(MathF.Min(nearA, nearB) * 21 - 0.7f, MathF.Max(cellA, cellB) * 21 - 2.6f);
        }, Gold);
        foreach (var (inside, wide) in (ReadOnlySpan<(float, float)>)[(4, 1.6f), (9, 0.7f)])
            Paint(pixels, x, y, all, p => MathF.Abs(Box(p, field - new Vector2(inside), 6)) - wide, Gold);
        foreach (var (more, wide) in (ReadOnlySpan<(float, float)>)[(0, 2f), (7, 0.9f)])
            Paint(pixels, x, y, all, p => MathF.Abs(Diamond(p, stone + new Vector2(more, more * 1.4f))) - wide, Gold);
        for (var suit = 0; suit < 4; suit++)
        {
            var (at, which) = (new Vector2(suit % 2 == 0 ? 0 : suit == 1 ? 13 : -13, suit % 2 == 1 ? 0 : suit == 0 ? -20 : 20), suit);
            Paint(pixels, x, y, stone, p => Suit(p - at, which, 17), Gold);
        }
    }
}
