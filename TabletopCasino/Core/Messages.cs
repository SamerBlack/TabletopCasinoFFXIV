using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace TabletopCasino.Core;

// Any message from the server; which parts are filled in depends on the type. See server/PROTOCOL.md.
public sealed record ServerMessage(
    string? Type, string? Table, string? Key, string? About, string? Reason,
    string? Id, string? Host, float[]? Position, float Rotation, float[]? Legs, string? Phase, double Elapsed, int? Result, List<int>? Last, List<PlayerAtTable>? Players,
    string? Kind = null, long Low = 1, long? High = null, bool Visible = true, bool Seated = false,
    Dictionary<string, long>? Owed = null, Dictionary<string, Claim>? Claims = null, List<string>? Asks = null, string? Style = null,
    string? Game = null, DealerHand? Dealer = null, TurnNow? Turn = null);

// Bets are chips as in Pile. Seat is for the color. Chips and Count are only filled in for this player. Chips counts those on the table too, until the round is paid.
public sealed record PlayerAtTable(string Player, long Chips, Dictionary<string, int[]> Bets, long Count, Winnings? Won, int Seat = 0, List<CardHand>? Hands = null)
{
    // Everything this player has on the table, also what they doubled and split
    public long Staked => Hands is { Count: > 0 } ? Hands.Sum(h => Pile.Amount(h.Bet)) : Pile.Amount(Bets.Values);
}

// Blackjack. A card is a number, see Cards. Bet counts doubling. Result: null until the round is paid, then win, lose, push, bust or blackjack.
public sealed record CardHand(List<int> Cards, int[] Bet, string? Result);

// Hidden: there is a second card, but nobody is told which one
public sealed record DealerHand(List<int> Cards, bool Hidden);

// Whose decision it is. Can: what they may do, only filled in for that player. Step changes with every decision.
public sealed record TurnNow(string Player, int Hand, long Step, List<string> Can);

// One of the two says that this much was paid, and the other hasn't answered yet
public sealed record Claim(string By, long Amount);

// Back: everything the player got, with the winning bets themselves in it
public sealed record Winnings(long Back, List<string> Bets);

// Rolling is only for roulette. Dealing, Playing and Dealer (who draws their own cards) are only for blackjack.
public enum Phase { Open, Closing, Rolling, Dealing, Playing, Dealer, Paying }

// A table as the server last described it. PhaseBegan and Spin.Start are in seconds on CasinoTable.Now.
public sealed record CasinoGame(
    string Id, string Host, Vector3 Position, float Rotation, Vector4 Legs, Phase Phase, double PhaseBegan,
    (double Start, int Result)? Spin, IReadOnlyList<int> Last, IReadOnlyList<PlayerAtTable> Players,
    // For gil the host is the bank. Low and High: the smallest bet, and the most one player may bet per round.
    bool Gil, long Low, long High, bool Visible,
    // By player, what the host owes them, or they owe the host when it is less than 0. Only the host gets those of others.
    IReadOnlyDictionary<string, long> Owed, IReadOnlyDictionary<string, Claim> Claims,
    IReadOnlyList<string> Asks, // who wants a seat, only for the host
    bool HighRoller = false, // the other design, without the small chips
    bool Blackjack = false, DealerHand? Dealer = null, TurnNow? Turn = null)
{
    public int Seats => SeatsAt(Blackjack);
    public static int SeatsAt(bool blackjack) => blackjack ? BlackjackLayout.Seats : 8;
    public long StartChips => HighRoller ? HighRollerChips : ClassicChips;
    public const long ClassicChips = 100_000_000, HighRollerChips = 1_000_000_000; // play chips to begin with, only to say it in the window
    public const long NoLimit = 999_999_999; // for High: as much as a character can carry

    // The chips of a design. Each can be the smallest at a table.
    public static IReadOnlyList<long> Lows(bool highRoller) => highRoller ? Pile.Values[2..] : Pile.Values[..Pile.FirstPlaque];

    private const double LongAgo = 1000; // the wheel stands still

    // Null when something is missing. before: what was known about the same table
    public static CasinoGame? From(ServerMessage m, CasinoGame? before, double now)
    {
        Phase? phase = m.Phase switch { "open" => Phase.Open, "closing" => Phase.Closing, "rolling" => Phase.Rolling, "dealing" => Phase.Dealing, "playing" => Phase.Playing, "dealer" => Phase.Dealer, "paying" => Phase.Paying, _ => null };
        if (phase is not { } current || m is not { Id: not null, Host: not null, Position.Length: 3, Legs.Length: 4, Last: not null, Players: not null })
            return null;
        var blackjack = m.Game == "blackjack";
        if (blackjack ? m.Dealer is { Cards: null } || m.Turn is { Can: null } or { Player: null } : m.Game != "roulette")
            return null;
        if (before?.Id != m.Id)
            before = null;
        var began = now - m.Elapsed / 1000;
        (double, int)? spin = m.Result is { } result
            ? before is { Phase: Phase.Rolling, Spin: { } running } && running.Result == result ? running : (began, result)
            // The ball stays where it is until the next spin
            : m.Last.Count == 0 ? null : before?.Spin is { } landed && landed.Result == m.Last[0] ? landed : (now - LongAgo, m.Last[0]);
        return new CasinoGame(m.Id, m.Host, new Vector3(m.Position), m.Rotation, new Vector4(m.Legs), current, began, spin, m.Last,
            m.Players.Where(p => p is { Player: not null, Bets: not null, Seat: >= 0 } && p.Seat < SeatsAt(blackjack) && p.Bets.Values.All(IsPile)
                && (p.Hands ?? []).All(h => h is { Cards: not null } && h.Cards.All(Cards.Exists) && IsPile(h.Bet))).ToList(),
            m.Kind == "gil", m.Low, m.High ?? long.MaxValue, m.Visible, m.Owed ?? [], m.Claims ?? [], m.Asks ?? [], m.Style == "highroller",
            blackjack, m.Dealer, m.Turn);
    }

    private static bool IsPile(int[]? chips) => chips?.Length == Pile.Values.Length;
}
