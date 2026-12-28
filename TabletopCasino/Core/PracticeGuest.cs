using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// A pretend person, to try tables alone. It is a second connection from this PC, with an id that belongs to no character.
// As a host it opens a gil table and runs it. As a player it asks for a seat at a table and bets.
public sealed class PracticeGuest(string name, TimeSpan? firstRetry = null) : IDisposable
{
    private const double Thinks = 1.5, SpinsAfter = 8; // seconds

    private readonly CasinoTable table = new(null, firstRetry);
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
    public bool Blackjack { get; set; }
    // Its seat was taken away, its table is closed, or it got no seat
    public bool Done => table.Seat == null && (hadSeat || leaving || (asked && table.Asking == null));

    public void Dispose() => table.Dispose();

    // Says that everything it owes is paid
    public void SayPaid()
    {
        if (table.Game is { Gil: true } game && !table.IsHost && game.Owed.GetValueOrDefault(Id) is < 0 and var owed)
            table.Paid(Id, Math.Min(-owed, CasinoTable.MostAtOnce));
    }

    // As soon as the round is over
    public void Leave() => leaving = true;

    // Call every frame
    public void Update(string server, string place)
    {
        table.Connect(server, place, Id);
        table.Update();
        hadSeat |= table.Seat != null;
        var now = CasinoTable.Now;
        if (now < busyUntil)
            return;
        busyUntil = now + (firstRetry == null ? Thinks : 0.05);
        if (table.Seat == null && leaving)
            return;
        if (table.Seat == null)
        {
            if (Opens is { } spot && !hadSeat)
                table.Open(spot, true, CasinoGame.Lows(HighRoller)[0], highRoller: HighRoller, blackjack: Blackjack);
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
                table.Start();
        }
        else if (table.Choices.Count > 0)
        {
            var hand = table.Me!.Hands![game.Turn!.Hand].Cards;
            table.Act(Cards.Advice(hand, game.Dealer!.Cards[0], table.Choices));
        }
        else if (table.CanBet && table.Bets.Count == 0)
        {
            var values = ChipStack.Values(game);
            if (game.Blackjack)
            {
                for (var (chip, i) = (values[Random.Shared.Next((values.Count + 1) / 2)], Random.Shared.Next(1, 4)); i > 0; i--)
                    table.Place(BlackjackLayout.Spot, chip);
                return;
            }
            var bets = RouletteBets.All.Keys.ToArray();
            foreach (var bet in Random.Shared.GetItems(bets, 3))
                table.Place(bet, values[Random.Shared.Next((values.Count + 1) / 2)]);
        }
    }
}
