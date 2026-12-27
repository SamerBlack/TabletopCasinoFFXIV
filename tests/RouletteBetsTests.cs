using System.Linq;
using TabletopCasino.Core;

public class RouletteBetsTests
{
    private static readonly Area One = RouletteLayout.Number(1), Seventeen = RouletteLayout.Number(17), Three = RouletteLayout.Number(3);

    private static string? At(float x, float z) => RouletteBets.At(x, z)?.Name;
    private static (float X, float Z) Middle(Area a) => ((a.Left + a.Right) / 2, (a.Top + a.Bottom) / 2);

    [Fact]
    public void Every_bet_can_be_clicked_where_its_chips_lie()
    {
        Assert.Equal(157, RouletteBets.All.Count);
        Assert.All(RouletteBets.All.Values, bet => Assert.Equal(bet, RouletteBets.At(bet.X, bet.Z)));
        Assert.Equal(157, RouletteBets.All.Values.Select(b => (b.X, b.Z)).Distinct().Count());
    }

    [Fact]
    public void The_middle_of_a_field_is_that_field()
    {
        for (var n = 0; n <= 36; n++)
        {
            var (x, z) = Middle(RouletteLayout.Number(n));
            Assert.Equal($"{n}", At(x, z));
        }
        foreach (var (text, name) in new[] { ("1 to 18", "low"), ("EVEN", "even"), ("RED", "red"), ("BLACK", "black"), ("ODD", "odd"), ("19 to 36", "high"), ("1st 12", "dozen1"), ("2nd 12", "dozen2"), ("3rd 12", "dozen3") })
        {
            var (x, z) = Middle(RouletteLayout.Fields.Single(f => f.Text == text).Area);
            Assert.Equal(name, At(x, z));
        }
        // The "2 to 1" at the end of the row of 1 is the column of 1
        Assert.Equal("column1", At(RouletteLayout.Number(34).Right + 0.05f, Middle(One).Z));
        Assert.Equal("column3", At(RouletteLayout.Number(36).Right + 0.05f, Middle(Three).Z));
    }

    [Fact]
    public void Lines_and_corners()
    {
        var (x, z) = Middle(Seventeen);
        Assert.Equal("17-20", At(Seventeen.Right - 0.01f, z));
        Assert.Equal("14-17", At(Seventeen.Left + 0.01f, z));
        Assert.Equal("17-18", At(x, Seventeen.Top + 0.01f));
        Assert.Equal("16-17", At(x, Seventeen.Bottom));
        Assert.Equal("17-18-20-21", At(Seventeen.Right, Seventeen.Top));
        Assert.Equal("16-17-18", At(x, RouletteLayout.Number(16).Bottom));
        Assert.Equal("16-17-18-19-20-21", At(Seventeen.Right, RouletteLayout.Number(16).Bottom + 0.005f));
        Assert.Equal("0-1", At(One.Left, Middle(One).Z));
        Assert.Equal("0-1-2", At(One.Left, One.Top));
        Assert.Equal("0-2-3", At(Three.Left, Three.Bottom));
        Assert.Equal("0-1-2-3", At(One.Left, One.Bottom));
    }

    [Fact]
    public void Outer_edges_are_the_field_next_to_them_and_beyond_is_nothing()
    {
        Assert.Equal("3", At(Middle(Three).X, Three.Top));
        Assert.Equal("35", At(RouletteLayout.Number(35).Right - 0.001f, Middle(RouletteLayout.Number(35)).Z));
        var all = RouletteLayout.Printed;
        Assert.Null(At(all.Left - 0.01f, all.Top + 0.1f));
        Assert.Null(At(0, all.Top - 0.01f));
        Assert.Null(At(0, all.Bottom + 0.01f));
        Assert.Null(At(all.Left + 0.01f, all.Bottom - 0.05f)); // below zero
        for (var x = all.Left - 0.1f; x < all.Right + 0.1f; x += 0.003f)
            for (var z = all.Top - 0.1f; z < all.Bottom + 0.1f; z += 0.003f)
                At(x, z);
    }

    [Theory]
    [InlineData("17", 35)]
    [InlineData("17-20", 17)]
    [InlineData("16-17-18", 11)]
    [InlineData("0-1-2-3", 8)]
    [InlineData("1-2-3-4-5-6", 5)]
    [InlineData("dozen2", 2)]
    [InlineData("red", 1)]
    public void Shows_the_right_odds(string name, int pays) => Assert.Equal(pays, RouletteBets.All[name].Pays);

    [Fact]
    public void Chips_add_up()
    {
        Assert.Equal([2, 0, 0, 0, 1, 3, 0, 0, 0], Pile.Of(3_102_000));
        Assert.Equal([0, 0, 0, 0, 0, 1, 1, 1, 4], Pile.Of(461_000_000));
        Assert.Equal((1_000_000, 25_000, 100_000_000), (RouletteGame.Lows(false)[^1], RouletteGame.Lows(true)[0], RouletteGame.Lows(true)[^1])); // plaques are for high rollers
        Assert.Equal(3_102_000, Pile.Amount(Pile.Of(3_102_000)));
        Assert.Equal([1, 1, 0, 0, 0, 0, 0, 0, 0], Pile.Add(Pile.Of(5000), Pile.Of(1000)));
        Assert.Equal(["1K", "5K", "25K", "50K", "100K", "1M", "10M", "50M", "100M", "1.5M", "126K"], Pile.Values.Append(1_500_000).Append(126_900).Select(Pile.Short));
    }
}
