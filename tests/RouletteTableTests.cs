using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using TabletopCasino.Core;

// Runs only next to a real server: "npm run test:plugin" in the server folder. Time runs 10 times as fast there.
public sealed class ServerFactAttribute : FactAttribute
{
    public ServerFactAttribute()
    {
        if (RouletteTableTests.Server == null)
            Skip = "Needs the server: run 'npm run test:plugin' in the server folder";
    }
}

public sealed class RouletteTableTests : IDisposable
{
    public static string? Server => Environment.GetEnvironmentVariable("CASINO_TEST_SERVER");

    private static readonly Spot Here = new(new Vector3(1, 2, 3), 0.5f, new Vector4(0, 0.1f, 0, 0.2f), null);

    private readonly string place = Scramble.Place(1, 2, Guid.NewGuid().ToString()), alice = Scramble.Player("Alice Smith", "Ragnarok");
    private RouletteTable table = new(null, TimeSpan.FromMilliseconds(50));

    public void Dispose() => table.Dispose();

    private async Task Until(Func<bool> done, string what)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < TimeSpan.FromSeconds(6); await Task.Delay(5))
        {
            table.Update();
            if (done()) return;
        }
        Assert.Fail("Never happened: " + what);
    }

    private async Task Open()
    {
        table.Connect(Server!, place, alice);
        await Until(() => table.CanOpen, "online");
        table.Open(Here);
        await Until(() => table.Ready, "table opens");
    }

    private bool Has(params (string Name, long Chips)[] bets) =>
        table.Me!.Bets.Count == bets.Length && bets.All(b => table.Me.Bets.GetValueOrDefault(b.Name) is { } chips && Pile.Amount(chips) == b.Chips);

    [ServerFact]
    public async Task A_whole_round()
    {
        await Open();
        Assert.Equal((Here.Position, Here.Rotation, Here.Legs), (table.Game!.Position, table.Game.Rotation, table.Game.Legs));
        Assert.Equal((100_000_000, 0, false), (table.Free, table.OnTable, table.CanRepeat));

        // Every number with 1000 and red with 100,000, clicked much faster than the server allows messages
        for (var n = 0; n <= 36; n++)
            table.Place($"{n}", 1000);
        table.Place("red", 100_000);
        Assert.Equal((137_000, 99_863_000), (table.OnTable, table.Free));
        table.Spin(); // the bets go along, although they weren't sent yet

        await Until(() => table.Game!.Phase == Phase.Rolling, "rolling");
        Assert.Equal(38, table.Me!.Bets.Count);
        Assert.False(table.CanBet);
        table.Place("17", 1000);
        Assert.Equal(137_000, table.OnTable);
        var (start, result) = table.Game!.Spin!.Value;
        Assert.InRange(RouletteTable.Now - start, 0, 1);
        Assert.Null(table.Outcome);
        Assert.Empty(table.Game.Last);

        await Until(() => table.Game!.Phase == Phase.Paying, "paid");
        var net = 36_000 - 137_000 + (RouletteLayout.IsRed(result) ? 200_000 : 0);
        Assert.Equal((result, net), table.Outcome);
        Assert.Equal(100_000_000 + net, table.Free);
        Assert.Equal((start, result), table.Game.Spin); // the ball stays, and doesn't start again
        Assert.Equal(RouletteLayout.IsRed(result) ? 2 : 1, ChipStack.Of(table.Game, alice, table.Bets).Count);

        await Until(() => table.Game!.Phase == Phase.Open, "next round");
        Assert.Equal((0, 100_000_000 + net, false), (table.OnTable, table.Free, table.CanUndo));
        table.Repeat();
        Assert.Equal(137_000, table.OnTable);
        await Until(() => table.Me!.Bets.Count == 38, "same bets again");
        table.Undo();
        Assert.Equal(0, table.OnTable);
        await Until(() => Has(), "taken back");
    }

    [ServerFact]
    public async Task Undo_and_clear()
    {
        await Open();
        table.Place("17-20", 1000);
        table.Place("17-20", 1000);
        table.Place("red", 25_000);
        await Until(() => Has(("17-20", 2000), ("red", 25_000)), "bets arrive");
        Assert.Equal([2, 0, 0, 0, 0, 0, 0, 0, 0], table.Me!.Bets["17-20"]);
        table.Undo();
        await Until(() => Has(("17-20", 2000)), "one less");
        table.Clear();
        await Until(() => Has(), "nothing left");
        table.Undo(); // also brings back what was cleared
        await Until(() => Has(("17-20", 2000)), "back");
        table.Place("17-20", 5000);
        table.Take("17-20", 5000); // the kind in hand
        await Until(() => Has(("17-20", 2000)), "taken");
        table.Take("17-20", 25_000); // no such chip there, so the one on top
        await Until(() => Has(("17-20", 1000)), "taken from the top");
        table.Take("17-20", 1000);
        table.Take("17-20", 1000); // nothing left
        table.Take("red", 1000);
        await Until(() => Has(), "all taken");
        table.Undo();
        table.Undo();
        await Until(() => Has(("17-20", 2000)), "back again");
        table.Place("red", 2000); // there is no such chip
        Assert.Equal(2000, table.OnTable);
        for (var i = 0; i < 120; i++) // more than there is
            table.Place("red", 1_000_000);
        for (var i = 0; i < 300; i++) // as high as one likes
            table.Place("17-20", 1000);
        await Until(() => Has(("17-20", 302_000), ("red", 99_000_000)), "towers");
        Assert.Equal([302, 0, 0, 0, 0, 0, 0, 0, 0], table.Me!.Bets["17-20"]);
    }

    // Window and server must mean the same by every name
    [ServerFact]
    public async Task The_server_takes_every_bet_on_the_cloth_and_pays_what_the_window_says()
    {
        await Open();
        foreach (var bet in RouletteBets.All.Values)
            table.Place(bet.Name, 1000);
        await Until(() => table.Me!.Bets.Count == 157, "all of them");
        table.Spin();
        await Until(() => table.Game!.Phase == Phase.Paying, "paid");
        var number = table.Game!.Last[0];
        var won = RouletteBets.All.Values.Where(b => b.Numbers.Contains(number)).ToList();
        Assert.Equal(won.Select(b => b.Name).Order(), table.Me!.Won!.Bets.Order());
        Assert.Equal(won.Sum(b => 1000 + 1000 * b.Pays), table.Me.Won.Back);
    }

    [ServerFact]
    public async Task The_table_is_still_there_after_a_crash()
    {
        await Open();
        table.Place("17", 5000);
        await Until(() => Has(("17", 5000)), "bet arrives");
        var seat = table.Seat;
        table.Dispose();
        table = new RouletteTable(seat, TimeSpan.FromMilliseconds(50));
        Assert.True(table.Elsewhere);
        table.Connect(Server!, place, alice);
        await Until(() => table.Ready, "back at the table");
        Assert.Equal(5000, Pile.Amount(table.Bets["17"]));
        table.Place("17", 5000);
        await Until(() => Has(("17", 10_000)), "betting goes on");
        table.Undo();
        table.Undo();
        await Until(() => Has(), "all taken back");
    }

    [ServerFact]
    public async Task Going_away_and_coming_back()
    {
        await Open();
        table.Connect(Server!, Scramble.Place(1, 3, "x"), alice);
        Assert.Null(table.Game);
        await Until(() => table.State == LinkState.Online, "online elsewhere");
        Assert.True(table is { Elsewhere: true, CanOpen: true, Ready: false });
        table.Connect(Server!, place, alice);
        await Until(() => table.Ready, "back");
    }

    [ServerFact]
    public async Task Closing_and_opening_another()
    {
        await Open();
        var changes = 0;
        table.SeatChanged += () => changes++;
        table.Close();
        await Until(() => table.Seat == null, "closed");
        Assert.Equal(1, changes);
        Assert.Null(table.Game);
        table.Open(Here);
        await Until(() => table.Ready, "a new one");

        // The seat was lost on this side only
        using var other = new RouletteTable(null, TimeSpan.FromMilliseconds(50));
        other.Connect(Server!, place, alice);
        await Until(() => { other.Update(); return other.CanOpen; }, "online");
        other.Open(Here);
        await Until(() => { other.Update(); return other.Notice != null; }, "says that the old one is still open");
    }

    [ServerFact]
    public async Task A_seat_that_is_gone_is_forgotten()
    {
        table.Dispose();
        table = new RouletteTable(new Seat { Player = alice, Place = place, Table = alice, Key = alice }, TimeSpan.FromMilliseconds(50));
        table.Connect(Server!, place, alice);
        await Until(() => table.Seat == null, "forgotten");
        Assert.NotNull(table.Notice);
        Assert.True(table.CanOpen);
    }

    [Fact]
    public async Task Without_a_server_it_keeps_trying_and_can_be_closed()
    {
        table.Dispose();
        table = new RouletteTable(new Seat { Player = alice, Place = place, Table = alice, Key = alice }, TimeSpan.FromMilliseconds(50));
        table.Connect("http://127.0.0.1:1", place, alice);
        await Until(() => table.State == LinkState.Offline, "offline");
        table.Open(Here);
        table.Spin();
        table.Place("17", 1000);
        table.Close();
        Assert.Null(table.Seat);
    }
}
