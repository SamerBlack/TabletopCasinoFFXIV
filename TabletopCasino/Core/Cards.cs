using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// Playing cards as numbers from 0 to 51, the same as on the server: card % 13 is the rank (0 is the ace), and then come 13 each of
// diamonds, hearts, clubs and spades. Only for showing them: what is won, the server says.
public static class Cards
{
    public const int Count = 52, Back = -1; // Back: nobody knows this one

    private static readonly string[] Ranks = ["A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K"];

    public static bool Exists(int card) => card is >= 0 and < Count;
    public static string Rank(int card) => Exists(card) ? Ranks[card % 13] : "?";
    public static int Suit(int card) => card / 13;
    public static bool IsRed(int card) => Suit(card) < 2;

    private static int Value(int card) => Math.Min(card % 13 + 1, 10);

    // Soft: an ace counts 11
    public static (int Sum, bool Soft) Total(IEnumerable<int> cards)
    {
        var known = cards.Where(Exists).ToList();
        var sum = known.Sum(Value);
        return sum <= 11 && known.Any(c => Value(c) == 1) ? (sum + 10, true) : (sum, false);
    }

    // What to write next to a hand. A soft one can still be counted two ways, 7/17, until it is finished.
    public static string Text(IReadOnlyCollection<int> cards, bool finished = false)
    {
        var (sum, soft) = Total(cards);
        return soft && sum < 21 && !finished ? $"{sum - 10}/{sum}" : $"{sum}";
    }

    // How a careful player goes on, for practice guests
    public static string Advice(IReadOnlyList<int> hand, int dealer, IReadOnlyList<string> can)
    {
        var ((sum, soft), shown) = (Total(hand), Value(dealer));
        if (can.Contains("split") && Value(hand[0]) is 1 or 8)
            return "split";
        if (can.Contains("double") && !soft && sum is 10 or 11 && shown is > 1 and < 10)
            return "double";
        return soft ? sum < 18 ? "hit" : "stand" : sum < 12 || (sum < 17 && shown is 1 or > 6) ? "hit" : "stand";
    }
}
