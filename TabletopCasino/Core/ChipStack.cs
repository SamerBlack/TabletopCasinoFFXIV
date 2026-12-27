using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// One player's chips on one spot of the cloth. Color is the player's place in TableShapes.PlayerColors.
// When several players bet on the same spot, their chips stand on each other: Below says how many are underneath, and Nth whose turn it is.
public readonly record struct ChipStack(float X, float Z, int Count, int Color, long Amount = 0, int Below = 0, int Nth = 0)
{
    private const int Highest = 12;

    // What lies on a table. mine: this player's newest bets, which may not have reached the server yet.
    public static List<ChipStack> Of(RouletteGame game, string me, IReadOnlyDictionary<string, long> mine)
    {
        var stacks = new List<ChipStack>();
        var spots = game.Players.SelectMany(player => (player.Player == me ? mine : player.Bets)
                // Once the number is known the losing chips are taken away
                .Where(bet => player.Won == null || player.Won.Bets.Contains(bet.Key))
                .Where(bet => RouletteBets.All.ContainsKey(bet.Key))
                .Select(bet => (Bet: RouletteBets.All[bet.Key], Amount: bet.Value, player.Seat)))
            .GroupBy(bet => bet.Bet);
        foreach (var spot in spots)
        {
            var (below, nth, highest) = (0, 0, Math.Max(1, Highest / spot.Count()));
            foreach (var (bet, amount, seat) in spot)
            {
                var count = Math.Min(CountOf(amount), highest);
                stacks.Add(new ChipStack(bet.X, bet.Z, count, seat, amount, below, nth++));
                below += count;
            }
        }
        return stacks;
    }

    // As few chips as possible of 1, 5, 10, 50, 100 and so on, and never a tower
    public static int CountOf(long amount)
    {
        long count = 0;
        for (; amount > 0; amount /= 10)
            count += amount % 10 / 5 + amount % 5;
        return (int)Math.Clamp(count, 1, Highest);
    }

    public static readonly IReadOnlyList<long> Practice = [10, 50, 100, 500, 1000];

    // The chips to choose from at a table: the smallest bet, and round numbers above it
    public static IReadOnlyList<long> Values(RouletteGame game)
    {
        if (!game.Gil)
            return Practice;
        var values = new List<long> { game.Low };
        for (long round = 1; round <= game.High && values.Count < 5; round *= 10)
            if (round > game.Low)
                values.Add(round);
        return values;
    }
}
