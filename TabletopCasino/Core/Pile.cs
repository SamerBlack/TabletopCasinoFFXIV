using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// The chips there are, and chips on one spot: how many of each value, in the order of Values. The server uses the same order.
public static class Pile
{
    public static readonly long[] Values = [1000, 5000, 25_000, 50_000, 100_000, 1_000_000, 10_000_000, 50_000_000, 100_000_000];
    public const int FirstPlaque = 6; // from here on they are plaques, only for high rollers
    public const long MostOnSpot = 1_000_000_000_000; // the server's limit

    public static long Amount(int[] chips) => chips.Select((count, i) => count * Values[i]).Sum();
    public static long Amount(IEnumerable<int[]> piles) => piles.Sum(Amount);

    public static int[] Add(int[]? chips, int[] more) => chips == null ? more : [.. chips.Zip(more, (a, b) => a + b)];

    // In as few chips as possible
    public static int[] Of(long amount)
    {
        var chips = new int[Values.Length];
        for (var i = Values.Length - 1; i >= 0; amount %= Values[i--])
            chips[i] = (int)(amount / Values[i]);
        return chips;
    }

    // What is written on a chip: 25K
    public static string Short(long amount) => amount switch
    {
        >= 1_000_000 => Rounded(amount / 1_000_000m) + "M",
        >= 1000 => Rounded(amount / 1000m) + "K",
        _ => $"{amount}",
    };

    // Never more than there is
    private static string Rounded(decimal amount) => FormattableString.Invariant($"{(amount >= 100 ? decimal.Floor(amount) : decimal.Floor(amount * 10) / 10):0.#}");
}
