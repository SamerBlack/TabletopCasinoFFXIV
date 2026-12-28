using System.Numerics;

namespace TabletopCasino.Core;

// Where things are in the picture for blackjack: the print of the whole cloth, and all the cards below it. See PrintPlan.
public static class BlackjackPrint
{
    public const int Width = 2912, Height = 2300, PerYalm = 1100;
    public const int ClassicBack = Cards.Count, RoyalBack = Cards.Count + 1; // as cards
    public const int CardWide = 196, CardHigh = 274;

    private const int InRow = 14, Apart = 10, Margin = 14, CardsTop = 1160;

    // A spot on the cloth, in pixels
    public static Vector2 Pixel(float x, float z) => new Vector2(x + BlackjackLayout.Radius, z - BlackjackLayout.Straight) * PerYalm + new Vector2(Margin, 2);

    public static Vector2 Cloth(float x, float z) => Pixel(x, z) / new Vector2(Width, Height);

    // The backs are at the end of the first two rows
    public static (int Left, int Top) CardPixels(int card)
    {
        var (column, row) = card >= Cards.Count ? (13, card - Cards.Count) : (card % 13, card / 13);
        return (Margin + column * (CardWide + Apart), CardsTop + row * (CardHigh + Apart));
    }

    public static Vector4 Card(int card)
    {
        var (left, top) = CardPixels(card);
        return new Vector4(left, top, left + CardWide, top + CardHigh) / new Vector4(Width, Height, Width, Height);
    }
}
