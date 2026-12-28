using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;

namespace TabletopCasino.Core;

// Where this player sits. Saved, so a crash doesn't lose the table. The key must never be shown or logged.
public sealed class Seat
{
    public string Player { get; set; } = "";
    public string Place { get; set; } = "";
    public string Table { get; set; } = "";
    public string Key { get; set; } = "";
}

// A request for a seat at someone's table
public sealed record Asking(string Table, double Until);

// The tables here as told by the server, the one this player sits at, and the bets they are placing. What is won is never worked out here: the server is the referee.
public sealed class CasinoTable(Seat? saved = null, TimeSpan? firstRetry = null) : IDisposable
{
    public const double ClosingTime = 5, TurnTime = 30; // seconds, for the countdowns
    public const double AskTime = 60;
    public const long MostAtOnce = 999_999_999; // for one payment, as much as a character can carry
    private const double SendEvery = 0.15; // the server takes 10 messages a second

    private static readonly Dictionary<string, int[]> NoBets = [];

    private ServerLink? link;
    private (string Server, string Place, string Player, bool Watch)? connection;
    private bool upToDate, unsent;
    private double sentAt;
    private long acted = -1; // the last decision that was sent
    private long count; // of the newest bets that were sent
    private readonly List<Dictionary<string, int[]>> history = []; // my bets after each click, for Undo
    private Dictionary<string, int[]> before = NoBets; // in the round before

    // Seconds on a fine clock, for the ball
    public static double Now => Stopwatch.GetElapsedTime(0).TotalSeconds;

    public LinkState State => link?.State ?? LinkState.Off;
    public Seat? Seat { get; private set; } = saved;
    public string? Notice { get; private set; }
    // How the last round ended: at roulette the number that came up, and what this player won (more than 0) or lost
    public (int? Number, long Net)? Outcome { get; private set; }

    // Tables here where this player doesn't sit, by their id
    public Dictionary<string, CasinoGame> Others { get; } = [];
    public Asking? Asking { get; private set; }

    private CasinoGame? game;
    public CasinoGame? Game => Elsewhere ? null : game;

    // The table is in another place, or belongs to another character
    public bool Elsewhere => Seat != null && (Seat.Place != connection?.Place || Seat.Player != connection?.Player);
    // Buttons only work while this is true
    public bool Ready => State == LinkState.Online && upToDate && Seat != null && Game != null;
    public bool CanOpen => State == LinkState.Online && (Seat == null || Elsewhere);
    public bool CanBet => Ready && Me != null && Game!.Phase is Phase.Open or Phase.Closing;
    public bool CanStart => BetweenRounds && IsHost;

    public bool IsHost => Game != null && Game.Host == Seat?.Player;
    public bool Betting => Me != null; // the bank of a gil table doesn't
    public bool BetweenRounds => Ready && Game!.Phase == Phase.Open;

    // Someone has bet, so there is something to deal
    public bool CanDeal => CanStart && (OnTable > 0 || Game!.Players.Any(p => p.Bets.Count > 0));
    // What this player may do with their cards now: hit, stand, double, split. Empty when it isn't their turn.
    public IReadOnlyList<string> Choices => Ready && Game!.Turn is { } turn && turn.Player == Seat?.Player && turn.Step != acted ? turn.Can : [];

    public PlayerAtTable? Me => Game?.Players.FirstOrDefault(p => p.Player == Seat?.Player);
    public IReadOnlyDictionary<string, int[]> Bets => history.Count > 0 ? history[^1] : NoBets;
    public long OnTable => Pile.Amount(Bets.Values);
    // What can still be bet. While chips are being paid, Chips no longer counts the bets.
    public long Free => Me is not { } me ? 0 : Game!.Gil ? Game.High - OnTable : Game!.Phase == Phase.Paying ? me.Chips : me.Chips - OnTable;
    public bool CanUndo => CanBet && history.Count > 1;
    public bool CanRepeat => CanBet && before.Count > 0 && Pile.Amount(before.Values) <= Free;

    public event Action? SeatChanged;

    // Does nothing when already connected this way
    public void Connect(string server, string place, string player, bool watch = true)
    {
        if (connection == (server, place, player, watch))
            return;
        Disconnect();
        connection = (server, place, player, watch);
        link = new ServerLink(server, place, player, watch, firstRetry);
    }

    public void Disconnect()
    {
        link?.Dispose();
        link = null;
        connection = null;
        Lost();
    }

    public void Dispose() => link?.Dispose();

    // Call every frame
    public void Update()
    {
        while (link is { } current && current.Messages.TryDequeue(out var message))
        {
            if (message == null)
                Lost();
            else
                Handle(message);
        }
        if (unsent && CanBet && Now - sentAt > SendEvery)
            SendBets();
    }

    // What the player does

    // low and high are only for gil
    public void Open(Spot spot, bool gil = false, long low = 1000, long high = CasinoGame.NoLimit, bool visible = true, bool highRoller = false, bool blackjack = false)
    {
        if (!CanOpen)
            return;
        Notice = null;
        link!.Send(new { type = "open", game = blackjack ? "blackjack" : "roulette", kind = gil ? "gil" : "chips", style = highRoller ? "highroller" : "classic", low, high, visible, position = Numbers(spot.Position), rotation = spot.Rotation, legs = Numbers(spot.Legs) });
    }

    public void Move(Spot spot)
    {
        if (CanStart)
            link!.Send(new { type = "move", table = game!.Id, position = Numbers(spot.Position), rotation = spot.Rotation, legs = Numbers(spot.Legs) });
    }

    public void Join(string table)
    {
        if (!CanOpen || Asking != null || !Others.ContainsKey(table))
            return;
        Notice = null;
        link!.Send(new { type = "join", table });
        Asking = new Asking(table, Now + AskTime); // the answer replaces it
    }

    public void Answer(string player, bool accept) => Tell(IsHost, new { type = "answer", table = game?.Id, player, accept });
    public void Remove(string player) => Tell(IsHost && BetweenRounds, new { type = "remove", table = game?.Id, player });
    public void Leave() => Tell(!IsHost && BetweenRounds, new { type = "leave", table = game?.Id });

    // This much of the total between the host and this player was paid
    public void Paid(string player, long amount) => Tell(true, new { type = "paid", table = game?.Id, player, amount });
    // Answers the other one's Paid, or takes back an own one with no
    public void Confirm(string player, long amount, bool yes) => Tell(true, new { type = "confirm", table = game?.Id, player, amount, yes });

    private void Tell(bool allowed, object message)
    {
        if (Ready && allowed)
            link!.Send(message);
    }

    // Without a connection it is only forgotten here. The server closes it by itself after a while.
    public void Close()
    {
        if (Ready && !CanStart)
            return;
        if (Ready)
            link!.Send(new { type = "close", table = game!.Id });
        else
            LeaveSeat();
    }

    // The host starts the round: the ball, or the cards
    public void Start()
    {
        if (Game?.Blackjack == true ? !CanDeal : !CanStart)
            return;
        if (unsent)
            SendBets();
        link!.Send(new { type = game!.Blackjack ? "deal" : "spin", table = game.Id });
    }

    // One of Choices
    public void Act(string choice)
    {
        if (!Choices.Contains(choice))
            return;
        acted = game!.Turn!.Step;
        link!.Send(new { type = "act", table = game.Id, step = acted, @do = choice });
    }

    // chip: its value
    public void Place(string bet, long chip)
    {
        if (!CanBet || !ChipStack.Values(Game!).Contains(chip) || chip > Free || Pile.Amount(Bets.GetValueOrDefault(bet) ?? []) + chip > Pile.MostOnSpot)
            return;
        Change(new Dictionary<string, int[]>(Bets) { [bet] = Pile.Add(Bets.GetValueOrDefault(bet), Pile.Of(chip)) });
    }

    // One chip back from a spot: the kind in hand when there is one, or else the one on top
    public void Take(string bet, long chip)
    {
        if (!CanBet || !Bets.TryGetValue(bet, out var chips))
            return;
        var value = Array.IndexOf(Pile.Values, chip);
        if (value < 0 || chips[value] == 0)
            value = Array.FindIndex(chips, count => count > 0);
        var bets = new Dictionary<string, int[]>(Bets) { [bet] = [.. chips.Select((count, i) => i == value ? count - 1 : count)] };
        if (Pile.Amount(bets[bet]) == 0)
            bets.Remove(bet);
        Change(bets);
    }

    public void Undo()
    {
        if (!CanUndo)
            return;
        history.RemoveAt(history.Count - 1);
        unsent = true;
    }

    public void Clear()
    {
        if (CanBet && Bets.Count > 0)
            Change([]);
    }

    // The bets of the round before, on top of those already there
    public void Repeat()
    {
        if (!CanRepeat)
            return;
        var bets = new Dictionary<string, int[]>(Bets);
        foreach (var (name, chips) in before)
            bets[name] = Pile.Add(bets.GetValueOrDefault(name), chips);
        Change(bets);
    }

    private void Change(Dictionary<string, int[]> bets)
    {
        history.Add(bets);
        unsent = true;
    }

    private void SendBets()
    {
        link!.Send(new { type = "bet", table = game!.Id, count = ++count, bets = Bets });
        (unsent, sentAt) = (false, Now);
    }

    private static float[] Numbers(Vector3 v) => [v.X, v.Y, v.Z];
    private static float[] Numbers(Vector4 v) => [v.X, v.Y, v.Z, v.W];

    // What the server says

    private void Lost()
    {
        upToDate = false;
        Asking = null;
        Others.Clear();
    }

    private void Handle(ServerMessage m)
    {
        switch (m.Type)
        {
            case "welcome" when Seat != null && !Elsewhere:
                link!.Send(new { type = "sit", table = Seat.Table, key = Seat.Key });
                break;
            case "seat" when m is { Table: not null, Key: not null }:
                LeaveSeat();
                Asking = null;
                Others.Remove(m.Table);
                Seat = new Seat { Player = connection!.Value.Player, Place = connection.Value.Place, Table = m.Table, Key = m.Key };
                SeatChanged?.Invoke();
                break;
            case "table" when m is { Id: not null, Seated: true }:
                if (m.Id == Seat?.Table)
                    Show(m);
                break;
            // Not one's own: that comes again as soon as this player has sat down
            case "table" when m.Id != null && (m.Id != Seat?.Table || Elsewhere):
                if (CasinoGame.From(m, Others.GetValueOrDefault(m.Id), Now) is { } other)
                    Others[m.Id] = other;
                break;
            case "left" when m.Table == Seat?.Table:
                LeaveSeat();
                Notice = "You no longer sit at that table.";
                break;
            case "gone" when m.Table != null:
                Others.Remove(m.Table);
                if (m.Table == Seat?.Table)
                    LeaveSeat();
                break;
            case "unanswered" when m.Table == Asking?.Table:
                Asking = null;
                Notice = "No answer from the host.";
                break;
            case "no":
                Refused(m);
                break;
        }
    }

    private void Show(ServerMessage m)
    {
        if (CasinoGame.From(m, game, Now) is not { } shown)
            return;
        var first = !upToDate;
        (game, upToDate) = (shown, true);
        if (Me is not { } me)
        {
            // The bank wins what the players lose
            Outcome = shown.Phase switch
            {
                Phase.Paying => (Number(shown), -shown.Players.Sum(Gain)),
                Phase.Open or Phase.Closing => Outcome,
                _ => null,
            };
            return;
        }
        if (first)
            count = Math.Max(count, me.Count);
        if (shown.Phase is not (Phase.Open or Phase.Closing))
        {
            if (me.Bets.Count > 0)
                before = me.Bets;
            Outcome = shown.Phase == Phase.Paying && !(shown.Blackjack && me.Staked == 0) ? (Number(shown), Gain(me)) : null;
            unsent = false; // too late
        }
        // While newer bets are on their way, those here are right
        if (!unsent && me.Count >= count)
            TakeBets(me);
    }

    private static int? Number(CasinoGame game) => game.Last.Count > 0 ? game.Last[0] : null;
    private static long Gain(PlayerAtTable player) => (player.Won?.Back ?? 0) - player.Staked;

    private void TakeBets(PlayerAtTable me)
    {
        if (history.Count > 0 && Bets.Count == me.Bets.Count && me.Bets.All(b => Bets.GetValueOrDefault(b.Key) is { } chips && chips.SequenceEqual(b.Value)))
            return;
        history.Clear();
        if (me.Bets.Count > 0)
            history.Add(NoBets);
        history.Add(me.Bets);
    }

    private void Refused(ServerMessage m)
    {
        switch (m.About)
        {
            case "sit":
                LeaveSeat();
                Notice = "Your last table was closed because you were away.";
                break;
            case "act":
                acted = -1;
                break;
            case "bet":
                unsent = false;
                if (Me is { } me)
                    TakeBets(me);
                break;
            case "join":
                Asking = null;
                Notice = m.Reason switch
                {
                    "full" => "All seats at that table are taken.",
                    "playing" => "Your last seat is still kept for you. It is free again 5 minutes after you left it.",
                    "slow" => "That's a lot of requests. Wait a minute and try again.",
                    _ => "That table is closed.",
                };
                break;
            case "answer" when m.Reason == "full":
                Notice = "All seats are taken.";
                break;
            case "paid" or "confirm":
                Notice = "The other one was faster. Look at the total again.";
                break;
            case "open":
                Notice = m.Reason switch
                {
                    "playing" => "Your last seat or table is still kept for you. It is free again 5 minutes after you left it.",
                    "full" => "There are too many tables here.",
                    _ => "The table couldn't be opened.",
                };
                break;
        }
    }

    private void LeaveSeat()
    {
        (game, Outcome, Notice, upToDate, unsent, before, count) = (null, null, null, false, false, NoBets, 0);
        acted = -1;
        history.Clear();
        if (Seat == null)
            return;
        Seat = null;
        SeatChanged?.Invoke();
    }
}
