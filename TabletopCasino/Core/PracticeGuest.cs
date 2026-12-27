using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// A pretend person, to try tables alone. It is a second connection from this PC, with an id that belongs to no character.
// As a host it opens a gil table and runs it. As a player it asks for a seat at a table and bets.
public sealed class PracticeGuest(string name, TimeSpan? firstRetry = null) : IDisposable
{
    private const double Thinks = 1.5, SpinsAfter = 8; // seconds

    private readonly RouletteTable table = new(null, firstRetry);
    private double busyUntil;
    private bool hadSeat, asked, leaving;

    public string Name => name;
    public string Id { get; } = Scramble.Player($"{name} {Guid.NewGuid()}", "practice");
    // Its own table, once it is open
    public string? Table => table.Game?.Id;
    // The table it wants to play at
    public string? Wants { get; set; }
    // Where it opens a table, when it is a host
    public Spot? Opens { get; set; }
    public bool HighRoller { get; set; }
    // Its seat was taken away, its table is closed, or it got no seat
    public bool Done => table.Seat == null && (hadSeat || leaving || (asked && table.Asking == null));

    public void Dispose() => table.Dispose();

    // Says that everything it owes is paid
    public void SayPaid()
    {
        if (table.Game is { Gil: true } game && !table.IsHost && game.Owed.GetValueOrDefault(Id) is < 0 and var owed)
            table.Paid(Id, Math.Min(-owed, RouletteTable.MostAtOnce));
    }

    // As soon as the round is over
    public void Leave() => leaving = true;

    // Call every frame
    public void Update(string server, string place)
    {
        table.Connect(server, place, Id);
        table.Update();
        hadSeat |= table.Seat != null;
        var now = RouletteTable.Now;
        if (now < busyUntil)
            return;
        busyUntil = now + (firstRetry == null ? Thinks : 0.05);
        if (table.Seat == null && leaving)
            return;
        if (table.Seat == null)
        {
            if (Opens is { } spot && !hadSeat)
                table.Open(spot, true, HighRoller ? RouletteGame.HighRollerLow : 1000, HighRoller ? 1_000_000 : 100_000, highRoller: HighRoller);
            else if (Wants != null && !hadSeat)
            {
                table.Join(Wants);
                asked |= table.Asking != null;
            }
            return;
        }
        if (!table.Ready)
            return;
        if (leaving)
        {
            if (table.IsHost)
                table.Close();
            else
                table.Leave();
            return;
        }
        var game = table.Game!;
        foreach (var (player, claim) in game.Claims)
            if (claim.By != Id)
                table.Confirm(player, claim.Amount, true);
        if (table.IsHost)
        {
            foreach (var asking in game.Asks)
                table.Answer(asking, true);
            if (game.Players.Any(p => p.Bets.Count > 0) && now - game.PhaseBegan > (firstRetry == null ? SpinsAfter : 0))
                table.Spin();
        }
        else if (table.CanBet && table.Bets.Count == 0)
        {
            var values = ChipStack.Values(game);
            var bets = RouletteBets.All.Keys.ToArray();
            foreach (var bet in Random.Shared.GetItems(bets, 3))
                table.Place(bet, values[Random.Shared.Next((values.Count + 1) / 2)]);
        }
    }
}
