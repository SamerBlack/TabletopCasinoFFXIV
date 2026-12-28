using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace TabletopCasino.Core;

// A card at this moment. Card: see Cards. At: its middle, with the height above the cloth. Turn: around the upright axis, 0 when it reads from the players' side.
// Flip: 0 lies face up, 1 face down.
public readonly record struct CardPose(int Card, Vector3 At, float Turn, float Flip);

// The cards on one table: they slide out of the shoe one after the other, turn over, and are cleared away. Worked out from the server's phases and their times.
// The server tells all cards of a deal at once, so the window must use Landed and not the game's own hands, or it gives them away too early.
public sealed class MovingCards
{
    // As long as on the server: a card dealt, and one that the dealer draws
    private const double Deal = 0.35, Draws = 0.9;
    private const double Slides = 0.45, Moves = 0.3, Flips = 0.4, TurnsOver = 0.8, FirstDraw = 1.3;
    public const int Dealer = -1; // as a seat

    private sealed class Moving
    {
        public int Card;
        public Vector3 From, To;
        public float TurnFrom, TurnTo;
        public double Start, Length;
        public double? FlipsAt; // null: stays face down
        public bool SlideHeard, FlipHeard;
    }

    private readonly Dictionary<(int Seat, int Hand, int Index), Moving> cards = [];
    private readonly List<Moving> leaving = [];
    private string? table;

    private static double Ease(double part) => 1 - Math.Pow(1 - Math.Clamp(part, 0, 1), 3);

    // Call every frame before the others. now: on CasinoTable.Now
    public void Update(CasinoGame? game, double now)
    {
        if (game is not { Blackjack: true } || game.Id != table)
        {
            cards.Clear();
            leaving.Clear();
            table = game?.Id;
        }
        if (game is not { Blackjack: true })
            return;
        leaving.RemoveAll(c => now > c.Start + c.Length);
        var (dealer, players) = (game.Dealer, game.Players.Where(p => p.Hands is { Count: > 0 }).OrderBy(p => p.Seat).ToList());
        if (dealer == null)
        {
            foreach (var card in cards.Values)
            {
                Go(card, new Vector3(BlackjackLayout.Discards.X, 0.02f, BlackjackLayout.Discards.Y), 0, now, 0.55);
                card.SlideHeard = false;
                leaving.Add(card);
            }
            cards.Clear();
            return;
        }
        // Someone who sees the table only now finds the cards where they are
        var fresh = cards.Count == 0;
        // After a split the second card starts a hand of its own
        foreach (var player in players.Where(p => p.Hands!.Count == 2 && !cards.Keys.Any(k => k.Seat == p.Seat && k.Hand == 1)))
            if (cards.Remove((player.Seat, 0, 1), out var second))
                cards[(player.Seat, 1, 0)] = second;

        var drawn = 0;
        foreach (var (order, player) in players.Index())
            foreach (var (hand, held) in player.Hands!.Index())
                foreach (var (index, card) in held.Cards.Index())
                {
                    var at = BlackjackLayout.Card(player.Seat, hand, player.Hands!.Count, index, held.Cards.Count);
                    var start = game.Phase == Phase.Dealing ? game.PhaseBegan + (index * (players.Count + 1) + order) * Deal : fresh ? now - 10 : now + 0.25 + 0.4 * drawn;
                    if (Put((player.Seat, hand, index), card, at, BlackjackLayout.SeatAngle(player.Seat), start, now))
                        drawn++;
                }
        var count = dealer.Cards.Count + (dealer.Hidden ? 1 : 0);
        for (var index = 0; index < count; index++)
        {
            var known = index < dealer.Cards.Count ? dealer.Cards[index] : Cards.Back;
            var start = index >= 2 && game.Phase is Phase.Dealer ? game.PhaseBegan + FirstDraw + (index - 2) * Draws
                : game.Phase == Phase.Dealing ? game.PhaseBegan + (index * (players.Count + 1) + players.Count) * Deal : now - 10;
            Put((Dealer, 0, index), known, BlackjackLayout.DealerCard(index, count), 0, start, now);
            var card = cards[(Dealer, 0, index)];
            // The hidden one is turned over
            if (card.Card == Cards.Back && known != Cards.Back)
                (card.Card, card.FlipsAt, card.FlipHeard) = (known, game.Phase == Phase.Dealer ? Math.Max(now, game.PhaseBegan + TurnsOver) : now, false);
        }
    }

    // Returns whether the card is new
    private bool Put((int Seat, int Hand, int Index) key, int card, Vector2 at, float turn, double start, double now)
    {
        // Each lies a little higher than the one before
        var to = new Vector3(at.X, key.Index * 0.0016f, at.Y);
        if (!cards.TryGetValue(key, out var known))
        {
            cards[key] = new Moving
            {
                Card = card, From = new Vector3(BlackjackLayout.Shoe.X - 0.05f, 0.03f, BlackjackLayout.Shoe.Y), To = to, TurnFrom = MathF.PI / 2, TurnTo = turn, Start = start, Length = Slides,
                FlipsAt = card == Cards.Back ? null : start + 0.18,
            };
            return true;
        }
        if (known.To != to)
            Go(known, to, turn, now, Moves);
        return false;
    }

    private static void Go(Moving card, Vector3 to, float turn, double now, double length)
    {
        var from = Pose(card, now);
        (card.From, card.TurnFrom, card.To, card.TurnTo, card.Start, card.Length) = (from.At, from.Turn, to, turn, now, length);
    }

    private static CardPose Pose(Moving card, double now)
    {
        var part = (float)Ease((now - card.Start) / card.Length);
        // Low over the table while it slides, and higher while it turns over
        var flip = 1 - (card.FlipsAt is { } since ? (float)Math.Clamp((now - since) / Flips, 0, 1) : 0);
        flip = flip * flip * (3 - 2 * flip);
        var lift = 0.022f * MathF.Sin(MathF.PI * Math.Clamp(part, 0, 1)) + 0.5f * BlackjackLayout.CardWide * MathF.Sin(MathF.PI * flip);
        return new CardPose(card.Card, Vector3.Lerp(card.From, card.To, part) + new Vector3(0, lift, 0), float.Lerp(card.TurnFrom, card.TurnTo, part), flip);
    }

    // Everything that is out of the shoe
    public List<CardPose> Poses(double now) => [.. cards.Values.Concat(leaving).Where(c => now >= c.Start).Select(c => Pose(c, now))];

    // The cards of a hand that lie on the table and can be read, in order
    public List<int> Landed(int seat, int hand, double now) =>
        [.. cards.Where(c => c.Key.Seat == seat && c.Key.Hand == hand && c.Value.FlipsAt is { } flips && now >= flips + Flips * 0.7).OrderBy(c => c.Key.Index).Select(c => c.Value.Card)];

    // What can be heard since the last call, and where. Not what is more than a second ago.
    public List<Cue> Heard(double now)
    {
        var cues = new List<Cue>();
        foreach (var card in cards.Values)
        {
            if (!card.SlideHeard && now >= card.Start)
            {
                card.SlideHeard = true;
                if (card.Start > now - 1)
                    cues.Add(new Cue(CasinoSound.CardSlide, card.To.X, card.To.Z));
            }
            if (!card.FlipHeard && card.FlipsAt is { } flips && now >= flips + Flips * 0.6)
            {
                card.FlipHeard = true;
                if (flips > now - 1)
                    cues.Add(new Cue(CasinoSound.CardFlip, card.To.X, card.To.Z));
            }
        }
        // The whole pile slides into the tray together, even if every card has already flipped.
        if (leaving.Any(c => !c.SlideHeard))
        {
            cues.Add(new Cue(CasinoSound.CardSlide, BlackjackLayout.Discards.X, BlackjackLayout.Discards.Y));
            leaving.ForEach(c => c.SlideHeard = true);
        }
        return cues;
    }
}
