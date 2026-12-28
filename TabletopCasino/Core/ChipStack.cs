using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// One player's chips on one spot of the cloth, see Pile. Color is the player's place in TableShapes.PlayerColors, for the disc under them.
// When several players bet on the same spot, their chips stand on each other: Below says how many are underneath, and Nth whose turn it is.
public readonly record struct ChipStack(float X, float Z, int[] Chips, int Color, long Amount = 0, int Below = 0, int Nth = 0)
{
    // shortcut: a tower is drawn up to 1000 chips (7 yalms), and fewer when more than 10 spots have towers. Bets go on above that, only the picture stops.
    // It keeps a player with a changed add-on from freezing the game of everyone nearby.
    public const int Highest = 1000, MostOnTable = 10_000;

    public int Count => Chips.Sum();
    // The smallest ones lie on top. Which of Pile.Values that is.
    public int Top => Math.Max(0, Array.FindIndex(Chips, count => count > 0));

    // What lies on a table. mine: this player's newest bets, which may not have reached the server yet. most: how high a tower is drawn.
    public static List<ChipStack> Of(CasinoGame game, string me, IReadOnlyDictionary<string, int[]> mine, int most = Highest)
    {
        if (game.Blackjack)
            return AtBlackjack(game, me, mine, most);
        var stacks = new List<ChipStack>();
        var spots = game.Players.SelectMany(player => (player.Player == me ? mine : player.Bets)
                // Once the number is known the losing chips are taken away
                .Where(bet => player.Won == null || player.Won.Bets.Contains(bet.Key))
                .Where(bet => RouletteBets.All.ContainsKey(bet.Key))
                .Select(bet => (Bet: RouletteBets.All[bet.Key], Chips: bet.Value, player.Seat)))
            .GroupBy(bet => bet.Bet).ToList();
        var highest = Math.Min(most, MostOnTable / Math.Max(1, spots.Count));
        foreach (var spot in spots)
        {
            var (below, nth, each) = (0, 0, highest / spot.Count());
            foreach (var (bet, chips, seat) in spot)
            {
                var stack = new ChipStack(bet.X, bet.Z, AtMost(chips, each), seat, Pile.Amount(chips), below, nth++);
                stacks.Add(stack);
                below += stack.Count;
            }
        }
        return stacks;
    }

    // In front of each player, one stack per hand. What they win lies next to it.
    private static List<ChipStack> AtBlackjack(CasinoGame game, string me, IReadOnlyDictionary<string, int[]> mine, int most)
    {
        var stacks = new List<ChipStack>();
        void Add(PlayerAtTable player, int hand, int hands, int[] chips, long amount, bool won = false)
        {
            var at = BlackjackLayout.Bet(player.Seat, hand, hands, won);
            stacks.Add(new ChipStack(at.X, at.Y, AtMost(chips, Math.Min(most, MostOnTable / 20)), player.Seat, amount));
        }
        foreach (var player in game.Players)
        {
            if (player.Hands is not { Count: > 0 } hands)
            {
                if (game.Phase is Phase.Open or Phase.Closing && (player.Player == me ? mine : player.Bets).GetValueOrDefault(BlackjackLayout.Spot) is { } bet)
                    Add(player, 0, 1, bet, Pile.Amount(bet));
                continue;
            }
            foreach (var (i, hand) in hands.Index())
            {
                var amount = Pile.Amount(hand.Bet);
                if (hand.Result is "lose" or "bust")
                    continue;
                Add(player, i, hands.Count, hand.Bet, amount);
                if (hand.Result is "win")
                    Add(player, i, hands.Count, hand.Bet, amount, true);
                if (hand.Result is "blackjack")
                {
                    int[] more = [.. hand.Bet.Select(count => count * 3 / 2)];
                    Add(player, i, hands.Count, Pile.Add(more, Pile.Of(amount * 3 / 2 - Pile.Amount(more))), amount * 3 / 2, true);
                }
            }
        }
        return stacks;
    }

    // The large ones at the bottom are kept
    private static int[] AtMost(int[] chips, int most)
    {
        if (chips.Sum(count => (long)count) <= most)
            return chips;
        var kept = new int[chips.Length];
        for (var i = chips.Length - 1; i >= 0; most -= kept[i--])
            kept[i] = Math.Min(chips[i], most);
        return kept;
    }

    // The chips to choose from at a table
    public static IReadOnlyList<long> Values(CasinoGame game) => [.. CasinoGame.Lows(game.HighRoller).Where(v => v >= game.Low && v <= game.High)];
}
