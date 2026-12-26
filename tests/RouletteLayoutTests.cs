using System;
using System.Linq;
using TabletopCasino.Core;

public class RouletteLayoutTests
{
    [Fact]
    public void Half_of_the_numbers_are_red_and_zero_is_not()
    {
        Assert.Equal(18, Enumerable.Range(1, 36).Count(RouletteLayout.IsRed));
        Assert.False(RouletteLayout.IsRed(0));
        // Red and black take turns around the wheel
        var around = WheelSpin.Order.Skip(1).Select(RouletteLayout.IsRed).ToList();
        Assert.All(around.Zip(around.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    // As the players see it from +Z: numbers grow to the right, away from the wheel, and 3 is further away than 1
    [Fact]
    public void Numbers_are_where_they_belong()
    {
        Assert.True(RouletteLayout.Number(3).Top < RouletteLayout.Number(1).Top);
        Assert.Equal(RouletteLayout.Number(1).Left, RouletteLayout.Number(3).Left);
        Assert.True(RouletteLayout.Number(34).Left > RouletteLayout.Number(31).Left);
        Assert.Equal(RouletteLayout.Number(0).Right, RouletteLayout.Number(2).Left);
        Assert.True(RouletteLayout.WheelX < RouletteLayout.Number(0).Left);
        Assert.Throws<ArgumentOutOfRangeException>(() => RouletteLayout.Number(37));
    }

    [Fact]
    public void Fields_fit_on_the_cloth_and_do_not_overlap()
    {
        const float hair = 0.0001f;
        var fields = RouletteLayout.Fields;
        Assert.Equal(37 + 3 + 3 + 6, fields.Count);
        var all = RouletteLayout.Printed;
        Assert.True(all.Right < RouletteLayout.HalfLength - RouletteLayout.Rim);
        Assert.True(all.Bottom < RouletteLayout.HalfWidth - RouletteLayout.Rim);
        Assert.True(RouletteLayout.WheelX + 0.4f < all.Left);
        Assert.True(RouletteLayout.WheelX - 0.4f > -RouletteLayout.HalfLength + RouletteLayout.Rim);
        foreach (var a in fields)
        {
            Assert.True(a.Area.Left > all.Left - hair && a.Area.Right < all.Right + hair && a.Area.Top > all.Top - hair && a.Area.Bottom < all.Bottom + hair, a.Text);
            foreach (var b in fields.Where(b => b != a))
                Assert.False(a.Area.Left < b.Area.Right - hair && b.Area.Left < a.Area.Right - hair && a.Area.Top < b.Area.Bottom - hair && b.Area.Top < a.Area.Bottom - hair, $"{a.Text} and {b.Text}");
        }
    }

    [Fact]
    public void Everything_printed_fits_in_the_picture()
    {
        var cloth = PrintPlan.Pixels(RouletteLayout.Printed);
        Assert.InRange(cloth.Right, 0, PrintPlan.Width - PrintPlan.Margin);
        foreach (var number in Enumerable.Range(0, 37))
        {
            var (left, top) = PrintPlan.NumberPixels(number);
            Assert.True(top > cloth.Bottom && left + PrintPlan.NumberWide < PrintPlan.Width && top + PrintPlan.NumberHigh < PrintPlan.Height);
        }
    }
}
