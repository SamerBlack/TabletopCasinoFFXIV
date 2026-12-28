using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;

public class BlackjackTests
{
    private static int Card(string name, int suit = 0) => Array.IndexOf(["A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K"], name) + 13 * suit;
    private static List<int> Hand(string names) => [.. names.Split(' ').Select((n, i) => Card(n, i % 4))];

    internal static CasinoGame Game(Phase phase, double began, DealerHand? dealer, params PlayerAtTable[] players) =>
        new("table", "host", default, 0, default, phase, began, null, [], players, false, 1000, long.MaxValue, true, new Dictionary<string, long>(), new Dictionary<string, Claim>(), [], Blackjack: true, Dealer: dealer);

    internal static PlayerAtTable Player(int seat, params CardHand[] hands) =>
        new($"p{seat}", 0, new() { [BlackjackLayout.Spot] = Pile.Of(5000) }, 0, null, seat, [.. hands]);

    private static CardHand Held(string names, string? result = null, long bet = 5000) => new(Hand(names), Pile.Of(bet), result);

    [Theory]
    [InlineData("A K", "21")]
    [InlineData("A 6", "7/17")]
    [InlineData("A 6 10", "17")]
    [InlineData("A A 9", "21")]
    [InlineData("A A", "2/12")]
    [InlineData("K Q 2", "22")]
    public void Totals(string hand, string text)
    {
        Assert.Equal(text, Cards.Text(Hand(hand)));
        Assert.Equal(text.Split('/')[^1], Cards.Text(Hand(hand), true));
    }

    [Fact]
    public void Guests_only_do_what_is_allowed()
    {
        string[] all = ["hit", "stand", "double", "split"];
        Assert.Equal("split", Cards.Advice(Hand("8 8"), Card("10"), all));
        Assert.Equal("hit", Cards.Advice(Hand("8 3"), Card("6"), ["hit", "stand"]));
        string[] pair = ["hit", "stand", "double"];
        Assert.Equal("double", Cards.Advice(Hand("8 3"), Card("6"), pair));
        Assert.Equal("stand", Cards.Advice(Hand("10 3"), Card("6"), pair));
        Assert.Equal("hit", Cards.Advice(Hand("10 3"), Card("7"), pair));
        for (var a = 0; a < 13; a++)
            for (var b = 0; b < 13; b++)
                for (var dealer = 0; dealer < 13; dealer++)
                    Assert.Contains(Cards.Advice([a, b], dealer, ["hit", "stand"]), (string[])["hit", "stand"]);
    }

    [Fact]
    public void Everything_has_its_own_place_on_the_cloth()
    {
        bool OnCloth(Vector2 at, float room) => at.Y - room > BlackjackLayout.Straight && Vector2.Distance(at, BlackjackLayout.Middle) + room < BlackjackLayout.Radius;
        var half = new Vector2(BlackjackLayout.CardWide, BlackjackLayout.CardHigh).Length() / 2;
        for (var seat = 0; seat < BlackjackLayout.Seats; seat++)
        {
            Assert.True(OnCloth(BlackjackLayout.Bet(seat), BlackjackLayout.CircleSize));
            for (var hands = 1; hands <= 2; hands++)
                for (var hand = 0; hand < hands; hand++)
                    for (var card = 0; card < 8; card++)
                    {
                        var at = BlackjackLayout.Card(seat, hand, hands, card, 8);
                        Assert.True(OnCloth(at, half));
                        for (var other = 0; other < BlackjackLayout.Seats; other++)
                            Assert.True(Vector2.Distance(at, BlackjackLayout.Bet(other)) > BlackjackLayout.CircleSize + BlackjackLayout.CardWide / 2);
                        Assert.True(Vector2.Distance(at, BlackjackLayout.DealerCard(1, 2)) > 2 * BlackjackLayout.CardHigh);
                    }
        }
        // First seat at the dealer's left: they look towards +Z, so that is +X
        Assert.True(BlackjackLayout.Bet(0).X > 0.5f && BlackjackLayout.Bet(4).X < -0.5f);
        for (var count = 2; count < 11; count++)
            Assert.True(BlackjackLayout.DealerCard(count - 1, count).X + half < BlackjackLayout.Shoe.X);
    }

    [Fact]
    public void Chips_follow_the_hands()
    {
        var none = new Dictionary<string, int[]>();
        var betting = Game(Phase.Open, 0, null, Player(1), Player(3));
        var mine = new Dictionary<string, int[]> { [BlackjackLayout.Spot] = Pile.Of(25_000) };
        Assert.Equal([5000, 25_000], ChipStack.Of(betting, "p3", mine).Select(s => s.Amount)); // my newest, not the server's
        var end = Game(Phase.Paying, 0, new DealerHand(Hand("10 8"), false),
            Player(0, Held("10 10", "win")), Player(1, Held("10 5 9", "bust")), Player(2, Held("A K", "blackjack")), Player(3, Held("8 10", "push"), Held("8 7", "lose")));
        var stacks = ChipStack.Of(end, "", none);
        Assert.Equal([(0, 5000), (0, 5000), (2, 5000), (2, 7500), (3, 5000)], stacks.Select(s => (s.Color, s.Amount)));
        Assert.Equal(stacks.Count, stacks.Select(s => (s.X, s.Z)).Distinct().Count());
        Assert.All(ChipStack.Of(Game(Phase.Paying, 0, new([1, 2], false), Player(0, new CardHand([0, 12], [999, 1, 1, 1, 1, 1, 0, 0, 0], "blackjack"))), "", none), s => Assert.True(s.Chips[Pile.FirstPlaque..].All(c => c == 0)));
        // Nobody can fill the table until the game stands still
        Assert.True(ChipStack.Of(Game(Phase.Playing, 0, new([1], true), [.. Enumerable.Range(0, 5).Select(s => Player(s, new CardHand([1, 2], [900_000, 0, 0, 0, 0, 0, 0, 0, 0], null)))]), "", none).Sum(s => s.Count) <= ChipStack.MostOnTable);
    }

    [Fact]
    public void Cards_come_one_after_the_other_and_nothing_is_told_early()
    {
        var cards = new MovingCards();
        PlayerAtTable[] players = [Player(0, Held("10 6")), Player(2, Held("A 5"))];
        var game = Game(Phase.Dealing, 100, new DealerHand(Hand("9"), true), players);
        List<int> Landed(int seat, double at, int hand = 0) { cards.Update(game, at); return cards.Landed(seat, hand, at); }
        Assert.Empty(Landed(0, 100.1));
        Assert.Single(cards.Poses(100.1));
        Assert.Equal((1, 0), (Landed(0, 100.7).Count, Landed(MovingCards.Dealer, 100.7).Count));
        Assert.Equal((2, 2, 1), (Landed(0, 103).Count, Landed(2, 103).Count, Landed(MovingCards.Dealer, 103).Count));
        var hidden = cards.Poses(103).Single(c => c.Card == Cards.Back);
        Assert.Equal((1, BlackjackLayout.DealerCard(1, 2)), (hidden.Flip, new Vector2(hidden.At.X, hidden.At.Z)));
        Assert.Equal(6, cards.Poses(103).Count);

        // A new card is on its way first
        game = Game(Phase.Playing, 103, game.Dealer, Player(0, Held("10 6 4")), players[1]);
        Assert.Equal(2, Landed(0, 104).Count);
        Assert.Equal(3, Landed(0, 105).Count);

        // The dealer turns over, then draws one after the other. The server pays after 1.7 seconds and 0.9 for each.
        game = Game(Phase.Dealer, 110, new DealerHand(Hand("9 2 3 6"), false), Player(0, Held("10 6 4")), players[1]);
        Assert.Single(Landed(MovingCards.Dealer, 110.1));
        Assert.Equal((2, 3, 4), (Landed(MovingCards.Dealer, 111.3).Count, Landed(MovingCards.Dealer, 112.3).Count, Landed(MovingCards.Dealer, 110 + 1.7 + 2 * 0.9).Count));
        Assert.DoesNotContain(cards.Poses(113.5), c => c.Card == Cards.Back || c.Flip > 0);

        // Cleared away
        game = Game(Phase.Open, 120, null, players[0] with { Hands = [] }, players[1] with { Hands = [] });
        Assert.Empty(Landed(0, 120));
        Assert.Equal(9, cards.Poses(120.2).Count);
        cards.Update(game, 121);
        Assert.Empty(cards.Poses(121));
    }

    [Fact]
    public void Only_the_player_who_can_act_hears_the_start_of_their_turn()
    {
        var dealing = Game(Phase.Dealing, 0, new DealerHand(Hand("9"), true), Player(0, Held("8 8")), Player(1, Held("7 3")));
        var mine = dealing with { Phase = Phase.Playing, Turn = new("p0", 0, 1, ["hit", "stand", "split"]) };
        var other = mine with { Turn = new("p1", 0, 2, []) };
        static bool Rings(CasinoGame before, CasinoGame now, string me = "p0") =>
            TableSounds.Heard((before, []), now, [], me).Any(c => c.Sound == CasinoSound.YourTurn);

        Assert.True(Rings(dealing, mine));
        Assert.False(Rings(mine, mine));
        Assert.False(Rings(mine, mine with { Turn = new("p0", 0, 2, ["hit", "stand"]) })); // still my turn after a hit
        Assert.False(Rings(mine, other));
        Assert.True(Rings(other, mine with { Turn = mine.Turn! with { Step = 3 } }));
        Assert.False(Rings(dealing, mine, ""));
        Assert.False(Rings(dealing, mine, "p1"));
        Assert.False(Rings(dealing, other, "p1")); // watching, no private choices
        Assert.False(Rings(dealing, mine with { Phase = Phase.Dealer }));
        Assert.False(Rings(dealing, mine with { Blackjack = false }));
    }

    [Fact]
    public void Each_card_slides_once_and_flips_only_when_revealed()
    {
        var cards = new MovingCards();
        var player = Player(0, Held("10 6"));
        var game = Game(Phase.Dealing, 0, new DealerHand(Hand("9"), true), player);
        CasinoSound[] At(double now)
        {
            cards.Update(game, now);
            return cards.Heard(now).Select(c => c.Sound).ToArray();
        }

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal([CasinoSound.CardSlide], At(i * 0.35 + 0.01));
            Assert.Empty(At(i * 0.35 + 0.02));
            if (i > 0)
                Assert.Equal([CasinoSound.CardFlip], At(i * 0.35 + 0.1)); // previous card
        }
        Assert.Empty(At(1.6)); // dealer's second card is face down
        game = Game(Phase.Playing, 2, game.Dealer, Player(0, Held("10 6 4")));
        Assert.Empty(At(2));
        Assert.Equal([CasinoSound.CardSlide], At(2.26));
        Assert.Equal([CasinoSound.CardFlip], At(2.68));
        game = game with { Phase = Phase.Dealer, PhaseBegan = 3, Dealer = new(Hand("9 10"), false) };
        Assert.Empty(At(3));
        Assert.Equal([CasinoSound.CardFlip], At(4.05));
        Assert.Empty(At(4.1));
        game = Game(Phase.Open, 5, null, Player(0));
        Assert.Equal([CasinoSound.CardSlide], At(5)); // one sweep into the discard tray
        Assert.Empty(At(5.1));
    }

    [Fact]
    public void Splitting_moves_the_second_card()
    {
        var cards = new MovingCards();
        var dealer = new DealerHand(Hand("9"), true);
        cards.Update(Game(Phase.Playing, 0, dealer, Player(4, new CardHand([7, 20], Pile.Of(5000), null))), 50); // seen only now: they lie there already
        Assert.Equal([7, 20], cards.Landed(4, 0, 50));
        Assert.Empty(cards.Heard(50));
        var after = Game(Phase.Playing, 51, dealer, Player(4, new CardHand([7, 3], Pile.Of(5000), null), new CardHand([20, 4], Pile.Of(5000), null)));
        cards.Update(after, 51);
        Assert.Equal((1, 1), (cards.Landed(4, 0, 51.1).Count, cards.Landed(4, 1, 51.1).Count));
        cards.Update(after, 52.2);
        Assert.Equal(4, cards.Heard(52.2).Count); // two slide and turn over
        Assert.Equal([7, 3], cards.Landed(4, 0, 53));
        Assert.Equal([20, 4], cards.Landed(4, 1, 53));
        Assert.Empty(cards.Heard(53));
    }

    [Fact]
    public void A_broken_message_is_ignored()
    {
        ServerMessage Message(List<int> cards, int seat = 0, string game = "blackjack") => new("table", null, null, null, null, "t", "h", [0, 0, 0], 0, [0, 0, 0, 0], "playing", 0, null, [],
            [new PlayerAtTable("p", 0, [], 0, null, seat, [new CardHand(cards, Pile.Of(1000), null)])], Game: game, Dealer: new DealerHand([1], true));
        Assert.Single(CasinoGame.From(Message([1, 51]), null, 0)!.Players);
        Assert.Empty(CasinoGame.From(Message([1, 52]), null, 0)!.Players);
        Assert.Empty(CasinoGame.From(Message([1, 2], 5), null, 0)!.Players);
        Assert.Null(CasinoGame.From(Message([1, 2], 0, "poker"), null, 0));
    }
}
