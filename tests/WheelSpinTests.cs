using System;
using System.Linq;
using System.Numerics;
using TabletopCasino.Core;

public class WheelSpinTests
{
    private static Vector3 Where(BallSpot s) => new(MathF.Cos(s.Angle) * s.Radius, s.Height, MathF.Sin(s.Angle) * s.Radius);

    [Fact]
    public void Every_number_is_on_the_wheel_once() => Assert.Equal(Enumerable.Range(0, 37), WheelSpin.Order.Order());

    [Fact]
    public void The_ball_ends_in_the_pocket_of_the_result_and_turns_along()
    {
        for (var result = 0; result < 37; result++)
            foreach (var time in new[] { WheelSpin.Land, WheelSpin.Land + 1.3, WheelSpin.Stop, 1e9 })
            {
                var spot = WheelSpin.At(time, result);
                var onWheel = (spot.Angle - spot.Rotor) / MathF.Tau * 37;
                Assert.Equal(result, WheelSpin.Order[(int)MathF.Round(onWheel) % 37]);
                Assert.Equal(onWheel, MathF.Round(onWheel), 0.01f);
                Assert.InRange(spot.Radius, WheelSpin.PocketEnd + WheelSpin.BallSize, WheelSpin.PocketEdge - WheelSpin.BallSize);
                Assert.Equal(WheelSpin.PocketFloor + WheelSpin.BallSize, spot.Height, 0.0001f);
            }
    }

    [Fact]
    public void The_ball_never_jumps_and_never_sinks_into_the_wheel()
    {
        const double step = 1 / 240.0;
        for (var time = 0.5; time < WheelSpin.Stop + 1; time += step)
        {
            var (before, now) = (WheelSpin.At(time - step, 17), WheelSpin.At(time, 17));
            Assert.InRange(Vector3.Distance(Where(before), Where(now)), 0, 0.02f);
            if (now.Radius > WheelSpin.RingEdge)
                Assert.True(now.Height >= WheelSpin.RingHeight + WheelSpin.BallSize - 0.0001f);
            // Over the pockets' walls until it settles between two of them
            if (time < WheelSpin.Land - 0.15 && now.Radius < WheelSpin.PocketEdge)
                Assert.True(now.Height > WheelSpin.PocketFloor + WheelSpin.BallSize);
        }
    }

    [Fact]
    public void The_ball_runs_against_the_wheel()
    {
        var (a, b) = (WheelSpin.At(2, 5), WheelSpin.At(2.1, 5));
        Assert.True(b.Rotor > a.Rotor);
        Assert.True(b.Angle < a.Angle);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    public void Before_the_start_nothing_moves(double time)
    {
        var spot = WheelSpin.At(time, 3);
        Assert.Equal(0, spot.Rotor);
        Assert.False(spot.Visible);
    }

    // Every spin starts where the last one stopped
    [Fact]
    public void The_wheel_stops_after_whole_turns() =>
        Assert.Equal(0, MathF.IEEERemainder(WheelSpin.At(WheelSpin.Stop, 8).Rotor, MathF.Tau), 0.0001f);
}
