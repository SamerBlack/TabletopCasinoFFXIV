using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// Chips lying on the cloth. Color is the place in TableShapes.PlayerColors, one for each player.
public readonly record struct ChipStack(float X, float Z, int Count, int Color)
{
    public static readonly IReadOnlyList<long> Values = [10, 50, 100, 500, 1000];
    private const int Highest = 12;

    // What lies on a table. mine: this player's newest bets, which may not have reached the server yet.
    public static List<ChipStack> Of(RouletteGame game, string me, IReadOnlyDictionary<string, long> mine) =>
        game.Players.SelectMany((player, color) => (player.Player == me ? mine : player.Bets)
            // Once the number is known the losing chips are taken away
            .Where(bet => player.Won == null || player.Won.Bets.Contains(bet.Key))
            .Where(bet => RouletteBets.All.ContainsKey(bet.Key))
            .Select(bet => new ChipStack(RouletteBets.All[bet.Key].X, RouletteBets.All[bet.Key].Z, CountOf(bet.Value), color))).ToList();

    // As few chips as possible, and never a tower
    public static int CountOf(long amount)
    {
        long count = 0;
        foreach (var value in Values.Reverse())
            (count, amount) = (count + amount / value, amount % value);
        return (int)long.Clamp(count, 1, Highest);
    }
}
