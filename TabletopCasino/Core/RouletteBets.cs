using System;
using System.Collections.Generic;
using System.Linq;

namespace TabletopCasino.Core;

// A bet the server knows by this name, the numbers it covers, and where its chips lie on the cloth
public sealed record Bet(string Name, IReadOnlyList<int> Numbers, float X, float Z)
{
    // What is won on top of the bet, for each chip. Only to show it: the server works out what is paid.
    public int Pays => 36 / Numbers.Count - 1;

    public string Label => Name switch
    {
        "low" => "1 to 18", "high" => "19 to 36", "even" => "Even", "odd" => "Odd", "red" => "Red", "black" => "Black",
        "dozen1" => "1st 12", "dozen2" => "2nd 12", "dozen3" => "3rd 12",
        "column1" or "column2" or "column3" => $"Column of {Numbers[0]}",
        _ => Name.Replace("-", ", "),
    };
}

// Every bet on the cloth, and which one a click means
public static class RouletteBets
{
    // How close to a line a click has to be, in parts of a number's field
    private const float NearLineX = 0.22f, NearLineZ = 0.18f, BelowEdge = 0.12f;

    private static readonly Area First = RouletteLayout.Number(3); // the corner next to zero at the dealer's side
    private static readonly float Wide = First.Right - First.Left, High = First.Bottom - First.Top;

    // By place, counted in half fields: odd is the middle of a field, even is the line before it
    private static readonly Dictionary<(int X, int Z), Bet> inside = MakeInside();
    private static readonly Bet zero = Middle("0", [0], RouletteLayout.Number(0));
    private static readonly List<(Area Area, Bet Bet)> outside = MakeOutside();

    public static readonly IReadOnlyDictionary<string, Bet> All = inside.Values.Append(zero).Concat(outside.Select(o => o.Bet)).ToDictionary(b => b.Name);

    // The bet at a place on the cloth, or null
    public static Bet? At(float x, float z)
    {
        var (across, down) = ((x - First.Left) / Wide, (z - First.Top) / High);
        if (down >= 0 && down < 3 + BelowEdge && across < 12)
        {
            if (across < -NearLineX)
                return across >= -1 && down < 3 ? zero : null;
            var (placeX, placeZ) = (Math.Clamp(Place(across, NearLineX), 0, 23), Math.Clamp(Place(down, NearLineZ), 1, 6));
            return inside[(placeX, placeZ)];
        }
        foreach (var (area, bet) in outside)
            if (x >= area.Left && x < area.Right && z >= area.Top && z < area.Bottom)
                return bet;
        return null;
    }

    private static int Place(float at, float near)
    {
        var line = MathF.Round(at);
        return MathF.Abs(at - line) < near ? (int)line * 2 : (int)MathF.Floor(at) * 2 + 1;
    }

    private static Dictionary<(int, int), Bet> MakeInside()
    {
        var bets = new Dictionary<(int, int), Bet>();
        for (var x = 0; x <= 23; x++)
            for (var z = 1; z <= 6; z++)
            {
                // The fields that touch this place. The lower edge stands for all three rows.
                var columns = x % 2 == 1 ? [x / 2] : new[] { x / 2 - 1, x / 2 };
                var rows = z == 6 ? [0, 1, 2] : z % 2 == 1 ? [z / 2] : new[] { z / 2 - 1, z / 2 };
                // Column -1 is zero
                var numbers = columns.SelectMany(c => rows.Select(r => c < 0 ? 0 : c * 3 + 3 - r)).Distinct().Order().ToArray();
                bets[(x, z)] = new Bet(string.Join("-", numbers), numbers, First.Left + x * Wide / 2, First.Top + z * High / 2);
            }
        return bets;
    }

    private static List<(Area, Bet)> MakeOutside()
    {
        var all = Enumerable.Range(1, 36).ToArray();
        // In the order of the fields after the 37 numbers
        var bets = new (string Name, Func<int, bool> Covers)[]
        {
            ("column3", n => n % 3 == 0), ("column2", n => n % 3 == 2), ("column1", n => n % 3 == 1),
            ("dozen1", n => n <= 12), ("dozen2", n => n is > 12 and <= 24), ("dozen3", n => n > 24),
            ("low", n => n <= 18), ("even", n => n % 2 == 0), ("red", RouletteLayout.IsRed), ("black", n => !RouletteLayout.IsRed(n)), ("odd", n => n % 2 == 1), ("high", n => n > 18),
        };
        return RouletteLayout.Fields.Skip(37).Zip(bets, (field, bet) => (field.Area, Middle(bet.Name, all.Where(bet.Covers).ToArray(), field.Area))).ToList();
    }

    private static Bet Middle(string name, IReadOnlyList<int> numbers, Area area) => new(name, numbers, (area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2);
}
