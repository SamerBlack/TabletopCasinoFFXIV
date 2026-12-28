using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using TabletopCasino.Core;

public class ChipsAndTotalsTests
{
    private static CasinoGame Game(bool gil = true, long low = 1000, long high = CasinoGame.NoLimit, Dictionary<string, long>? owed = null, params PlayerAtTable[] players) =>
        new("table", "host", default, 0, default, Phase.Open, 0, null, [], players, gil, low, high, true, owed ?? [], new Dictionary<string, Claim>(), []);

    private static PlayerAtTable Player(string id, int seat, params (string Bet, int[] Chips)[] bets) => new(id, 0, bets.ToDictionary(b => b.Bet, b => b.Chips), 0, null, seat);

    [Fact]
    public void Chips_of_several_players_stand_on_each_other()
    {
        var game = Game(players: [Player("a", 3, ("17", [300, 0, 0, 0, 0, 0, 0, 0, 0]), ("red", Pile.Of(1000))), Player("b", 1, ("17", [0, 0, 2, 0, 0, 1, 0, 0, 0])), Player("me", 0, ("17", Pile.Of(1000)))]);
        var stacks = ChipStack.Of(game, "me", new Dictionary<string, int[]> { ["17"] = [0, 7, 0, 0, 0, 0, 0, 0, 0] });
        Assert.Equal([(3, 300, 0, 0), (1, 3, 300, 1), (0, 7, 303, 2)], stacks.Where(s => s.X == RouletteBets.All["17"].X).Select(s => (s.Color, s.Count, s.Below, s.Nth)));
        Assert.Equal(35_000, stacks.Single(s => s.Color == 0).Amount); // the newest bets, not the server's
        Assert.Equal((3, 0), stacks.Where(s => s.X == RouletteBets.All["red"].X).Select(s => (s.Color, s.Below)).Single());
        var crowded = Game(players: Enumerable.Range(0, 8).Select(i => Player($"{i}", i, ("17", [900_000, 0, 0, 0, 0, 90, 0, 0, 0]))).ToArray());
        var drawn = ChipStack.Of(crowded, "", new Dictionary<string, int[]>());
        Assert.Equal((ChipStack.Highest, 90, 990_000_000L), (drawn.Sum(s => s.Count), drawn[7].Chips[5], drawn[7].Amount));
        var everywhere = Game(players: [new("a", 0, RouletteBets.All.Keys.ToDictionary(b => b, _ => new[] { 5000, 0, 0, 0, 0, 0, 0, 0, 0 }), 0, null)]);
        Assert.InRange(ChipStack.Of(everywhere, "", new Dictionary<string, int[]>()).Sum(s => s.Count), 157, ChipStack.MostOnTable);
    }

    [Fact]
    public void Chips_to_choose_from_fit_the_limits()
    {
        Assert.Equal([1000, 5000, 25_000, 50_000, 100_000, 1_000_000], ChipStack.Values(Game()));
        Assert.Equal([5000, 25_000, 50_000], ChipStack.Values(Game(low: 5000, high: 50_000)));
        Assert.Equal([25_000, 50_000, 100_000, 1_000_000, 10_000_000, 50_000_000, 100_000_000], CasinoGame.Lows(true));
        Assert.Equal(CasinoGame.Lows(false), ChipStack.Values(Game()));
    }

    [Fact]
    public void Unpaid_list_follows_the_table_from_both_sides()
    {
        List<Unpaid> list = [];
        bool Update(string me, Dictionary<string, long> owed, string? name = "Bob") => UnpaidList.Update(list, Game(owed: owed), me, _ => name, DateTime.UnixEpoch);
        Assert.True(Update("host", new() { ["a"] = -500, ["b"] = 300, ["c"] = 0 }));
        Assert.Equal([("a", 500), ("b", -300)], list.Select(u => (u.Other, u.Amount)));
        Assert.False(Update("host", new() { ["a"] = -500, ["b"] = 300 }));
        Assert.False(Update("host", new() { ["a"] = -500, ["b"] = 300 }, null)); // out of sight: the name stays
        Assert.True(Update("host", new() { ["a"] = 0, ["b"] = 300 }));
        Assert.Equal("b", list.Single().Other);

        list.Clear();
        Assert.True(Update("a", new() { ["a"] = -500 }, null));
        Assert.Equal(("host", -500, UnpaidList.NoName), (list[0].Other, list[0].Amount, list[0].Name));
        Assert.True(Update("a", new() { ["a"] = 100 }));
        Assert.Equal((100, "Bob"), (list.Single().Amount, list[0].Name));
        // A table that is closed no longer says anything, so the entry stays
        Assert.False(Update("a", []));
        Assert.Single(list);
    }
}

// Next to a real server, see CasinoTableTests
public sealed class GilTableTests : IDisposable
{
    private static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(50);
    private static readonly Spot Here = new(new Vector3(1, 2, 3), 0.5f, default, null);
    private static string Server => CasinoTableTests.Server!;

    private readonly string place = Scramble.Place(1, 2, Guid.NewGuid().ToString()), alice = Scramble.Player("Alice Smith", "Ragnarok"), bob = Scramble.Player("Bob Jones", "Omega");
    private readonly CasinoTable host = new(null, Quick), player = new(null, Quick), watcher = new(null, Quick);
    private readonly List<PracticeGuest> guests = [];

    public void Dispose()
    {
        foreach (var t in (CasinoTable[])[host, player, watcher])
            t.Dispose();
        guests.ForEach(g => g.Dispose());
    }

    private async Task Until(Func<bool> done, string what)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(60); await Task.Delay(5))
        {
            foreach (var t in (CasinoTable[])[host, player, watcher])
                t.Update();
            guests.ForEach(g => g.Update(Server, place));
            if (done()) return;
        }
        Assert.Fail("Never happened: " + what);
    }

    private async Task Open(bool visible = true)
    {
        host.Connect(Server, place, alice);
        player.Connect(Server, place, bob);
        watcher.Connect(Server, place, Scramble.Player("Carol White", "Odin"));
        await Until(() => host.CanOpen && player.CanOpen && watcher.CanOpen, "online");
        host.Open(Here, true, 5000, 100_000, visible);
        await Until(() => host.Ready && player.Others.Count == 1 && watcher.Others.Count == 1, "table opens");
    }

    private async Task Join()
    {
        player.Join(host.Game!.Id);
        await Until(() => host.Game!.Asks.Count == 1, "request arrives");
        host.Answer(bob, true);
        await Until(() => player.Ready && host.Game!.Players.Count == 1, "seated");
    }

    // One round. These bets never come out even.
    private async Task Play()
    {
        player.Place("red", 50_000);
        player.Place("17", 5000);
        await Until(() => host.Game!.Players[0].Bets.Count == 2, "bets arrive");
        host.Start();
        await Until(() => host.Game!.Phase == Phase.Paying && player.Game!.Phase == Phase.Paying, "paid");
    }

    [ServerFact]
    public async Task From_joining_to_settling()
    {
        await Open();
        var seen = player.Others.Values.Single();
        Assert.Equal((true, 5000, 100_000, true, alice), (seen.Gil, seen.Low, seen.High, seen.Visible, seen.Host));
        await Join();
        Assert.Empty(player.Others);
        Assert.Equal((true, false, false, true), (host.IsHost, host.Betting, player.IsHost, player.Betting));
        player.Place("red", 1000);
        player.Place("red", 10_000);
        player.Place("red", 1_000_000);
        player.Start();
        player.Close();
        Assert.Equal((0, 100_000), (player.OnTable, player.Free));

        await Play();
        var net = player.Outcome!.Value.Net;
        Assert.Equal(net, player.Game!.Owed[bob]);
        Assert.Equal(net, host.Game!.Owed[bob]);
        Assert.Equal(-net, host.Outcome!.Value.Net);
        Assert.Equal(player.Outcome.Value.Number, watcher.Others.Values.Single().Last[0]);
        Assert.Empty(watcher.Others.Values.Single().Owed);

        await Until(() => host.BetweenRounds && player.BetweenRounds, "next round");
        player.Paid(bob, Math.Abs(net));
        await Until(() => host.Game!.Claims.Count == 1, "claim arrives");
        Assert.Equal(new Claim(bob, Math.Abs(net)), host.Game!.Claims[bob]);
        host.Confirm(bob, Math.Abs(net), true);
        await Until(() => player.Game!.Owed[bob] == 0 && player.Game.Claims.Count == 0, "settled");

        player.Leave();
        await Until(() => player.Seat == null && host.Game!.Players.Count == 0 && player.Others.Count == 1, "left");
        await Join();
        host.Remove(bob);
        await Until(() => player.Seat == null, "removed");
        host.Close();
        await Until(() => host.Seat == null && watcher.Others.Count == 0 && player.Others.Count == 0, "closed");
    }

    [ServerFact]
    public async Task A_player_comes_back_after_reconnecting()
    {
        await Open(visible: false);
        Assert.False(watcher.Others.Values.Single().Visible);
        await Join();
        await Play();
        var owed = player.Game!.Owed[bob];
        player.Disconnect();
        Assert.Null(player.Game);
        player.Connect(Server, place, bob);
        await Until(() => player.Ready, "back");
        Assert.Equal(owed, player.Game!.Owed[bob]);
        Assert.Empty(player.Others);
        // Without watching, only one's own
        watcher.Connect(Server, place, Scramble.Player("Carol White", "Odin"), false);
        await Until(() => watcher.CanOpen, "online");
        Assert.Empty(watcher.Others);
    }

    [ServerFact]
    public async Task A_guest_plays_at_my_table_and_settles()
    {
        await Open();
        var guest = new PracticeGuest("Guest", Quick) { Wants = host.Game!.Id };
        guests.Add(guest);
        await Until(() => host.Game!.Asks.Count == 1, "guest asks");
        Assert.Equal(guest.Id, host.Game!.Asks[0]);
        host.Answer(guest.Id, true);
        for (var owed = 0L; owed >= 0;) // until it owes something
        {
            await Until(() => host.BetweenRounds && host.Game!.Players.Count == 1 && host.Game.Players[0].Bets.Count > 0, "guest bets");
            await Task.Delay(200);
            host.Start();
            await Until(() => host.Game!.Phase == Phase.Paying, "paid");
            owed = host.Game!.Owed.GetValueOrDefault(guest.Id);
        }
        var all = -host.Game!.Owed[guest.Id];
        guest.SayPaid();
        await Until(() => host.Game!.Claims.Count == 1, "guest says it has paid");
        host.Confirm(guest.Id, all, false);
        await Until(() => host.Game!.Claims.Count == 0, "refused");
        host.Paid(guest.Id, all);
        await Until(() => host.Game!.Claims.Count == 0 && host.Game.Owed[guest.Id] > -all, "guest confirms");
    }

    [ServerFact]
    public async Task Guests_play_blackjack_while_I_watch()
    {
        player.Connect(Server, place, bob);
        var bank = new PracticeGuest("Bank", Quick) { Opens = Here, Blackjack = true };
        guests.Add(bank);
        await Until(() => bank.Table != null && player.Others.Count == 1, "guest opens a table");
        guests.Add(new PracticeGuest("One", Quick) { Wants = bank.Table });
        guests.Add(new PracticeGuest("Two", Quick) { Wants = bank.Table });
        CasinoGame Game() => player.Others.Values.Single();
        for (var decided = false; !decided;)
            await Until(() =>
            {
                if (Game().Turn is { } turn)
                {
                    decided = true;
                    Assert.Empty(turn.Can); // only for who decides
                    Assert.True(Game().Dealer is { Hidden: true, Cards.Count: 1 });
                }
                return Game().Phase == Phase.Paying;
            }, "they play a round");
        Assert.All(Game().Players, p => Assert.All(p.Hands!, h => Assert.NotNull(h.Result)));
        await Until(() => Game().Phase == Phase.Open, "the next one");
    }

    [ServerFact]
    public async Task Guests_run_a_table_that_I_watch_and_join()
    {
        player.Connect(Server, place, bob);
        var bank = new PracticeGuest("Bank", Quick) { Opens = Here };
        guests.Add(bank);
        await Until(() => bank.Table != null && player.Others.Count == 1, "guest opens a table");
        guests.Add(new PracticeGuest("Guest", Quick) { Wants = bank.Table });
        await Until(() => player.Others.Values.Single().Last.Count > 0, "they play a round");
        player.Join(bank.Table!);
        await Until(() => player.Ready, "I sit down");
        bank.Leave();
        await Until(() => bank.Done && player.Seat == null, "guest closes its table");
    }
}
