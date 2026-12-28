using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// Something to hear, where on the table (as in RouletteLayout), and in how many seconds
public readonly record struct Cue(CasinoSound Sound, float X, float Z, double Wait = 0);

public static class TableSounds
{
    public const float Loud = 2.5f, Silent = 14; // yalms: full volume up to Loud, nothing from Silent on
    private const int MostChips = 5; // that are heard one by one

    // What changed on one table. me: this player, who hears it when they win. The rolling ball is not in here.
    public static List<Cue> Heard((CasinoGame Game, IReadOnlyList<ChipStack> Chips)? before, CasinoGame now, IReadOnlyList<ChipStack> chips, string me)
    {
        var cues = new List<Cue>();
        // Not for a table that just came into sight
        if (before is not var (game, old) || game.Id != now.Id)
            return cues;
        var middle = now.Blackjack ? 0 : 0.48f;
        if (game.Phase != Phase.Paying && now.Phase == Phase.Paying)
        {
            if (old.Any(o => !chips.Any(c => Same(o, c))))
                cues.Add(new Cue(CasinoSound.Sweep, middle, 0, 0.3));
            if (now.Players.Any(p => p.Won?.Back > (now.Blackjack ? p.Staked : 0)))
                cues.Add(new Cue(CasinoSound.Payout, chips[0].X, chips[0].Z, 1.3));
            if (now.Players.FirstOrDefault(p => p.Player == me) is { Won: { } won } player && won.Back > player.Staked)
                cues.Add(new Cue(CasinoSound.Win, middle, 0, 1.5));
            return cues;
        }
        if (game.Phase == Phase.Open && now.Phase == Phase.Closing)
            cues.Add(new Cue(CasinoSound.Bell, middle, -0.4f));

        // Only the active seat receives choices. A hit can change the step without passing the turn.
        if (MyTurn(now, me) && !MyTurn(game, me))
            cues.Add(new Cue(CasinoSound.YourTurn, middle, 0));

        var taken = old.Any(o => !chips.Any(c => Same(o, c) && c.Amount >= o.Amount));
        if (taken)
            cues.Add(new Cue(CasinoSound.ChipUp, middle, 0.1f));
        var laid = chips.Where(c => !old.Any(o => Same(o, c) && o.Amount >= c.Amount)).Take(MostChips);
        foreach (var (i, chip) in laid.Index())
            cues.Add(new Cue(chip.Below > 0 || old.Any(o => (o.X, o.Z) == (chip.X, chip.Z)) ? CasinoSound.ChipOnChip : CasinoSound.ChipOnCloth, chip.X, chip.Z, i * 0.075));
        return cues;
    }

    private static bool MyTurn(CasinoGame game, string me) =>
        game is { Blackjack: true, Phase: Phase.Playing, Turn: { Can.Count: > 0 } turn } && me.Length > 0 && turn.Player == me;

    private static bool Same(ChipStack a, ChipStack b) => (a.X, a.Z, a.Color) == (b.X, b.Z, b.Color);

    // Squared, because ears hear half the strength as only a little quieter
    public static float LoudAt(float distance) => MathF.Pow(Math.Clamp((Silent - distance) / (Silent - Loud), 0, 1), 2);
}
