using System;
using System.Collections.Generic;
using TabletopCasino.Core;

namespace TabletopCasino.World;

// How a table looks at this moment: it fades in and out, and the wheel turns or cards move. Call Update every frame.
public sealed class ShownTable
{
    private const double FadeTime = 0.6;

    private CasinoGame? game;
    private List<ChipStack> chips = [];
    private double shown;
    private double? leaving;

    public CasinoGame? Game => leaving == null ? game : null;
    public IReadOnlyList<ChipStack> Chips => chips;
    public MovingCards Cards { get; } = new();
    public PlacedTable? Now { get; private set; }

    // table: the one to show, or null. me and bets: see ChipStack.Of
    public void Update(CasinoGame? table, string me, IReadOnlyDictionary<string, int[]> bets)
    {
        var now = CasinoTable.Now;
        if (table != null)
        {
            if (game == null || leaving != null || (game.Id, game.Position, game.Rotation) != (table.Id, table.Position, table.Rotation))
                (shown, leaving) = (now, null);
            game = table;
            chips = ChipStack.Of(table, me, bets);
        }
        else if (game != null)
            leaving ??= now;
        if (game == null)
            return;
        Cards.Update(game, now);
        var opacity = Math.Min((now - shown) / FadeTime, 1) - (leaving is { } since ? (now - since) / FadeTime : 0);
        if (leaving != null && opacity <= 0)
            Clear();
        else
            Now = new PlacedTable(game.Position, game.Rotation, game.Spin is { } spin ? WheelSpin.At(now - spin.Start, spin.Result) : null, game.Legs, (float)Math.Clamp(opacity, 0, 1), chips, game.HighRoller, Blackjack: game.Blackjack, Cards: Cards.Poses(now));
    }

    // At once, for when the place is gone too
    public void Clear() => (game, leaving, Now) = (null, null, null);
}
