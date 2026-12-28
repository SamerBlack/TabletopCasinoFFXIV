using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using TabletopCasino.Core;
using TabletopCasino.World;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

// Draws the table off-screen, on Windows' built-in software graphics, with a made-up scene around it
public sealed unsafe class RendererTests : IDisposable
{
    private const int Width = 960, Height = 540;
    private const float Near = 0.1f;

    private readonly ID3D11Device* device;
    private readonly ID3D11DeviceContext* context;
    private static readonly Lazy<TableRenderer.Prepared> Prepared = new();
    private readonly TableRenderer renderer;
    private PlacedTable[] table = [new(new Vector3(100, 5, -40), 0.4f, WheelSpin.At(100, 17))];
    private readonly Matrix4x4 facing = Look(Spot(0, 1.9f, 2.3f), Spot(0, 0.4f, 0));

    // A place measured from the table: x along it, z towards the players
    private static Vector3 Spot(float x, float y, float z) => new Vector3(100, 5, -40) + Vector3.Transform(new Vector3(x, y, z), Matrix4x4.CreateRotationY(0.4f));

    public RendererTests()
    {
        ID3D11Device* d;
        ID3D11DeviceContext* c;
        Check(DirectX.D3D11CreateDevice(null, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP, default, 0, null, 0, D3D11.D3D11_SDK_VERSION, &d, null, &c));
        device = d;
        context = c;
        renderer = new TableRenderer(device, Prepared.Value);
    }

    public void Dispose()
    {
        renderer.Dispose();
        context->Release();
        device->Release();
    }

    [Fact]
    public void Table_is_drawn_and_the_rest_stays_clear()
    {
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing });
        Assert.Equal(255, Alpha(picture, Width / 2, Height / 2));
        Assert.Equal(0, Alpha(picture, 2, 2));
        Assert.InRange(Covered(picture), 0.1, 0.7);
        Save(picture, "table.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(-0.8f, 1.4f, 0.75f), Spot(-0.8f, 0.53f, 0)) }), "wheel.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.45f, 1.5f, 0.6f), Spot(0.45f, 0.53f, 0)) }), "cloth.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(2.5f, 1.7f, 5), Spot(0, 0.4f, 0)) }), "far.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.9f, 1.1f, -1.3f), Spot(0.3f, 0.45f, -0.2f)) }), "dealer.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(1.15f, 0.85f, 0.75f), Spot(1.05f, 0.53f, 0.42f)) }), "edge.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.1f, 0.85f, 0.3f), Spot(0.1f, 0.53f, 0.05f)) }), "print.bmp");
    }

    // The colour under the ball's pocket is the colour of the number, so picture, wheel and result agree
    [Theory]
    [InlineData(0, 1)]
    [InlineData(17, 2)]
    [InlineData(32, 0)]
    public void The_wheel_shows_the_result(int result, int strongest)
    {
        var spot = WheelSpin.At(100, result);
        var (sin, cos) = MathF.SinCos(WheelSpin.PocketAngle(result));
        var at = Spot(RouletteLayout.WheelX + cos * spot.Radius, RouletteLayout.TopY, sin * spot.Radius);
        table[0] = table[0] with { Ball = spot with { Visible = false } };
        var from = Look(at + new Vector3(0, 0.5f, 0.001f), at);
        var seen = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = from }).Rgba.AsSpan((Height / 2 * Width + Width / 2) * 4, 3).ToArray();
        if (strongest == 2) Assert.True(seen.Max() < 90);
        else Assert.True(seen[strongest] > 1.5 * seen[1 - strongest]);
        // And the ball is what lies there
        table[0] = table[0] with { Ball = spot };
        var ball = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = from }).Rgba.AsSpan((Height / 2 * Width + Width / 2) * 4, 3).ToArray();
        Assert.True(ball.Min() > 120);
    }

    // The window finds the bet under the mouse from the view's measures alone
    [Theory]
    [InlineData(Phase.Open, 0)]
    [InlineData(Phase.Rolling, 0.7)]
    [InlineData(Phase.Rolling, 5)]
    [InlineData(Phase.Rolling, 12)]
    [InlineData(Phase.Paying, 4)]
    public void Window_shows_things_where_it_says(Phase phase, double since)
    {
        const int width = 1100, height = 500;
        ChipStack Stack(string bet, int color, params int[] chips) => new(RouletteBets.All[bet].X, RouletteBets.All[bet].Z, [.. chips, .. new int[9 - chips.Length]], color);
        var view = TopView.At(phase, since);
        var scene = view.Scene(width, height);
        foreach (var bet in RouletteBets.All.Values)
        {
            var p = Vector4.Transform(new Vector4(bet.X, RouletteLayout.TopY, bet.Z, 1), scene.ViewProjection);
            var expected = new Vector2(bet.X - view.Middle.X, view.Middle.Y - bet.Z) / view.Width * new Vector2(2, 2 * TopView.Aspect);
            Assert.True(Vector2.Distance(expected, new Vector2(p.X, p.Y) / p.W) < 0.002f, bet.Name);
        }
        foreach (var highRoller in (bool[])[false, true])
        {
            table = [new PlacedTable(Vector3.Zero, 0, WheelSpin.At(phase == Phase.Rolling ? since : 30, 17), HighRoller: highRoller, Chips: [Stack("17", 0, 0, 0, 3, 2, 1), Stack("red", 4, 0, 0, 0, 0, 0, 9), Stack("26", 3, 0, 0, 0, 0, 0, 0, 3), Stack("13", 1, 0, 0, 1), Stack("7-10", 2, 0, 0, 0, 0, 2), Stack("dozen3", 5, 0, 0, 0, 0, 0, 0, 0, 0, 4)])];
            Save(Draw(scene), $"window-{(highRoller ? "royal-" : "")}{phase}-{since:0}.bmp");
        }
    }

    [Fact]
    public void Small_pictures_of_chips()
    {
        table = [TopView.OneOfEach()];
        Draw(TopView.Chips.Scene(TopView.ChipsWide, TopView.ChipsHigh));
        var picture = Read(renderer.Keep());
        Save(picture, "window-chips.bmp");
        for (var value = 0; value < Pile.Values.Length; value++)
        {
            var (from, to) = TopView.ChipAt(value);
            int At(float x, float y) => Alpha(picture, (int)(float.Lerp(from.X, to.X, x) * picture.Width), (int)(float.Lerp(from.Y, to.Y, y) * picture.Height));
            Assert.Equal((255, 0, 0), (At(0.5f, 0.5f), At(0.02f, 0.02f), At(0.98f, 0.98f)));
        }
    }

    [Fact]
    public void High_roller_table_looks_different()
    {
        var plain = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing });
        ChipStack Stack(string bet, int color, params int[] chips) => new(RouletteBets.All[bet].X, RouletteBets.All[bet].Z, [.. chips, .. new int[9 - chips.Length]], color);
        table[0] = table[0] with { HighRoller = true, Chips = [Stack("17", 0, 0, 0, 3, 2, 1), Stack("red", 4, 0, 0, 0, 0, 0, 9), Stack("25-26-28-29", 3, 0, 0, 0, 3), Stack("black", 1, 0, 0, 0, 0, 45), Stack("dozen1", 2, 0, 0, 0, 0, 2)] };
        var rich = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing });
        Save(rich, "royal.bmp");
        var cloth = (285 * Width + 400) * 4; // between the wheel and the numbers
        Assert.True(plain.Rgba[cloth + 1] > plain.Rgba[cloth + 2]); // green
        Assert.True(rich.Rgba[cloth + 2] > rich.Rgba[cloth + 1]); // blue
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(-0.8f, 1.4f, 0.75f), Spot(-0.8f, 0.53f, 0)) }), "royal-wheel.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.45f, 1.5f, 0.7f), Spot(0.45f, 0.53f, 0.05f)) }), "royal-cloth.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(1.15f, 0.85f, 0.85f), Spot(1.0f, 0.50f, 0.42f)) }), "royal-edge.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.4f, 0.75f, 1.5f), Spot(0.4f, 0.42f, 0.4f)) }), "royal-side.bmp");
        table[0] = table[0] with { Chips = [Stack("8", 0, 0, 0, 0, 0, 0, 0, 1), Stack("17", 1, 0, 0, 0, 0, 0, 0, 0, 3), Stack("26", 3, 0, 0, 0, 0, 0, 0, 0, 0, 5), Stack("13", 4, 0, 0, 0, 0, 0, 2, 1, 1, 1), Stack("22", 5, 0, 0, 0, 0, 0, 0, 0, 0, 1)] };
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.35f, 0.92f, 0.22f), Spot(0.35f, 0.54f, -0.04f)) }), "plaques.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.715f, 0.72f, -0.24f), Spot(0.715f, 0.57f, -0.37f)) }), "plaque.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.70f, 0.82f, -0.20f), Spot(0.70f, 0.55f, -0.4f)) }), "royal-bank.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.2f, 1.1f, 1.0f), Spot(0.3f, 0.53f, 0)) }), "royal-seat.bmp");
    }

    // A round in the middle, on both designs. The cards show what they are, and the hidden one its back.
    [Fact]
    public void Blackjack_table()
    {
        PlayerAtTable Player(int seat, params (int[] Cards, int[] Bet, string? Result)[] hands) => new($"{seat}", 0, [], 0, null, seat, [.. hands.Select(h => new CardHand([.. h.Cards], [.. h.Bet, .. new int[9 - h.Bet.Length]], h.Result))]);
        var game = BlackjackTests.Game(Phase.Playing, 0, new DealerHand([24], true),
            Player(0, ([0, 25], [0, 3], null)), Player(1, ([34, 5, 14], [4, 2], null)), Player(2, ([7, 3], [0, 0, 2], null), ([20, 38, 45], [0, 0, 2], null)), Player(3, ([12, 50], [0, 0, 0, 0, 5], null)), Player(4, ([28, 30, 1, 40], [0, 0, 0, 3], null)));
        var moving = new MovingCards();
        moving.Update(game, 100);
        void Shoot(string name, Vector3 from, Vector3 to) => Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(from, to) }), name + ".bmp");
        foreach (var rich in (bool[])[false, true])
        {
            var n = rich ? "blackjack-royal" : "blackjack";
            table = [new PlacedTable(new Vector3(100, 5, -40), 0.4f, Chips: ChipStack.Of(game, "", new System.Collections.Generic.Dictionary<string, int[]>()), HighRoller: rich, Blackjack: true, Cards: moving.Poses(100))];
            Shoot(n, Spot(0, 1.9f, 2.1f), Spot(0, 0.4f, 0));
            Shoot(n + "-seat", Spot(0, 1.25f, 0.95f), Spot(0, 0.5f, -0.05f));
            Shoot(n + "-dealer", Spot(0.9f, 1.15f, -1.2f), Spot(0.35f, 0.5f, -0.3f));
            Shoot(n + "-side", Spot(-0.7f, 0.75f, 1.6f), Spot(-0.1f, 0.42f, 0.3f));
            Shoot(n + "-cards", Spot(-0.05f, 0.95f, 0.45f), Spot(-0.05f, 0.53f, 0.13f));
            table = [table[0] with { Position = Vector3.Zero, Rotation = 0 }];
            var view = TopView.At(Phase.Playing, 0, true);
            var picture = Draw(view.Scene(1200, 545));
            Save(picture, n + "-window.bmp");
            // The middle of a card: ivory next to its suit, and the back of the hidden one is dark
            (int R, int G, int B) At(Vector2 spot)
            {
                var p = (spot - view.Middle) / view.Width * 1200 + new Vector2(600, 272.5f);
                var i = ((int)p.Y * 1200 + (int)p.X) * 4;
                return (picture.Rgba[i], picture.Rgba[i + 1], picture.Rgba[i + 2]);
            }
            var shown = At(BlackjackLayout.DealerCard(0, 2) + new Vector2(0.036f, -0.045f));
            var hidden = At(BlackjackLayout.DealerCard(1, 2) + new Vector2(0.036f, -0.045f));
            Assert.True(shown.G > 150 && hidden.G < 130, $"{shown} {hidden}");
        }
    }

    [Fact]
    public void Several_tables_at_once()
    {
        var from = Look(new Vector3(0, 3.5f, 5.5f), new Vector3(0, 0.3f, -0.5f));
        var input = new SceneInput { Width = Width, Height = Height, ViewProjection = from };
        var chips = new[] { new ChipStack(RouletteBets.All["red"].X, RouletteBets.All["red"].Z, [8, 0, 0, 0, 0, 0, 0, 0, 0], 3) };
        var (left, right, back) = (table[0] with { Position = new Vector3(-1.8f, 0, 0) }, table[0] with { Position = new Vector3(1.8f, 0, 0), Rotation = 0.6f, Chips = chips }, table[0] with { Position = new Vector3(0, 0, -2.6f), Rotation = 3 });
        byte[] Of(params PlacedTable[] tables)
        {
            table = tables;
            return Draw(input).Rgba;
        }
        var alone = new[] { left, right, back }.Select(t => Of(t)).ToArray();
        table = [left, right, back];
        var together = Draw(input);
        Save(together, "tables.bmp");
        // The two in front look the same as when they are alone
        foreach (var picture in alone.Take(2))
        {
            var (solid, same) = (0, 0);
            for (var i = 0; i < picture.Length; i += 4)
                if (picture[i + 3] == 255)
                {
                    solid++;
                    same += Enumerable.Range(i, 3).All(n => Math.Abs(picture[n] - together.Rgba[n]) < 6) ? 1 : 0;
                }
            Assert.True(solid > 5000, $"{solid}");
            Assert.True(same > 0.97 * solid, $"{same} of {solid}");
        }
    }

    // As high as you like, and not slower for it
    [Fact]
    public void Towers_of_chips()
    {
        ChipStack Stack(string bet, params int[] chips) => new(RouletteBets.All[bet].X, RouletteBets.All[bet].Z, [.. chips, .. new int[9 - chips.Length]], 0);
        var up = new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.2f, 1.6f, 4.5f), Spot(0.2f, 5.2f, 0)) };
        var none = Draw(up);
        table[0] = table[0] with { Chips = [Stack("17", 999_999), Stack("red", 1500, 700), Stack("25-26-28-29", 0, 0, 0, 1600), Stack("dozen1", 0, 0, 0, 0, 0, 1100), Stack("column1", 0, 0, 3000), Stack("8", 0, 0, 0, 0, 0, 0, 0, 0, 1300)] };
        var towers = Draw(up);
        Save(towers, "towers.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.2f, 6.9f, 1.6f), Spot(0.2f, 8.1f, 0)) }), "towers-seam.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(1.5f, 1.4f, 12), Spot(1.5f, 18, 0)) }), "towers-far.bmp");
        int Covered(Picture picture) => Enumerable.Range(0, Width).Count(x => picture.Rgba[(5 * Width + x) * 4 + 3] > 0);
        Assert.Equal(0, Covered(none));
        Assert.True(Covered(towers) > 10); // up to the edge of the picture

        // A table full of the highest towers there can be
        table[0] = table[0] with { Chips = [.. RouletteBets.All.Keys.Select(bet => Stack(bet, 1_000_000_000))] };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Draw(up);
        Assert.True(clock.Elapsed.TotalSeconds < 10, $"{clock.Elapsed}"); // with software graphics
    }

    [Fact]
    public void Chips_lie_where_they_were_bet()
    {
        ChipStack Stack(string bet, int color, params int[] chips) => new(RouletteBets.All[bet].X, RouletteBets.All[bet].Z, [.. chips, .. new int[9 - chips.Length]], color);
        var from = Look(Spot(0.3f, 1.25f, 0.55f), Spot(0.3f, 0.53f, -0.02f));
        var without = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = from });
        table[0] = table[0] with { Chips = [Stack("17", 0, 0, 5), Stack("17", 1, 0, 0, 4) with { Below = 5, Nth = 1 }, Stack("17", 4, 3) with { Below = 9, Nth = 2 }, Stack("17-20", 0, 1), Stack("25-26-28-29", 1, 0, 0, 0, 0, 3), Stack("0-1-2", 2, 0, 0, 0, 2), Stack("red", 0, 34), Stack("dozen1", 3, 0, 0, 0, 0, 0, 4), Stack("7-8-9-10-11-12", 4, 0, 0, 2), Stack("column1", 5, 0, 1)] };
        var with = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = from });
        Save(with, "chips.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.3f, 0.95f, 0.35f), Spot(0.3f, 0.53f, 0.02f)) }), "values.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.5f, 0.85f, -0.2f), Spot(0.5f, 0.53f, -0.4f)) }), "bank.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.72f, 0.80f, -0.24f), Spot(0.72f, 0.55f, -0.4f)) }), "million.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(-0.05f, 0.70f, 0.40f), Spot(0.0f, 0.545f, 0.18f)) }), "chip.bmp");
        Save(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(0.4f, 0.75f, 1.5f), Spot(0.4f, 0.42f, 0.4f)) }), "side.bmp");
        int Changed(string bet)
        {
            var p = Vector4.Transform(new Vector4(Spot(RouletteBets.All[bet].X, RouletteLayout.TopY + 0.008f, RouletteBets.All[bet].Z), 1), from);
            var at = ((int)((0.5f - p.Y / p.W / 2) * Height) * Width + (int)((p.X / p.W / 2 + 0.5f) * Width)) * 4;
            return Enumerable.Range(at, 3).Sum(i => Math.Abs(with.Rgba[i] - without.Rgba[i]));
        }
        Assert.All(["17-20", "25-26-28-29", "0-1-2", "dozen1"], (string bet) => Assert.True(Changed(bet) > 20, bet));
        Assert.All(["2", "36", "dozen3", "odd"], (string bet) => Assert.Equal(0, Changed(bet)));
    }

    [Fact]
    public void Fading_makes_the_whole_table_see_through()
    {
        table[0] = table[0] with { Opacity = 0.25f };
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing });
        Assert.InRange(Alpha(picture, Width / 2, Height / 2), 60, 200);
        table[0] = table[0] with { Opacity = 0 };
        Assert.Equal(0, Covered(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing })));
    }

    [Fact]
    public void Slopes_can_be_drawn()
    {
        table[0] = table[0] with { Legs = new Vector4(0.25f, 0, 0.25f, 0), Ball = WheelSpin.At(2, 17) };
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = Look(Spot(-0.6f, 0.8f, 3.2f), Spot(0, 0.3f, 0)) });
        Assert.True(Covered(picture) > 0.05);
        Save(picture, "slope.bmp");
    }

    [Theory]
    [InlineData(0.5f, false)]
    [InlineData(50f, true)]
    public void Only_things_in_front_hide_the_table(float distance, bool visible)
    {
        var depth = Texture(Width, Height, (_, _) => Near / distance);
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing, Depth = depth, DepthScale = Vector2.One });
        Assert.Equal(visible, Covered(picture) > 0);
        depth->Release();
    }

    [Fact]
    public void Empty_sky_does_not_hide_the_table()
    {
        var depth = Texture(Width, Height, (_, _) => 0);
        Assert.True(Covered(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing, Depth = depth, DepthScale = Vector2.One })) > 0);
        depth->Release();
    }

    // The table is as dark as the ground around it, takes on some of its color, and doesn't mind menus or things in front
    [Fact]
    public void Takes_the_light_of_the_ground()
    {
        (double Red, double Green, double Blue) Light((int R, int G, int B) ground, string name, bool menu = false)
        {
            using var fresh = new TableRenderer(device, Prepared.Value);
            var screen = Screen((x, _) => menu && x < Width / 2 ? (255, 0, 255, 255) : (ground.R, ground.G, ground.B, 0));
            var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing, Screen = screen, MenuMask = menu ? screen : null }, fresh);
            screen->Release();
            Save(picture, name, ground);
            var at = Enumerable.Range(0, Width * Height).Where(i => i % Width > Width / 2 && picture.Rgba[i * 4 + 3] == 255).ToList(); // the half without the menu
            double Mean(int channel) => at.Average(i => picture.Rgba[i * 4 + channel]);
            return (Mean(0), Mean(1), Mean(2));
        }
        var day = Light((125, 120, 110), "light-day.bmp");
        var night = Light((22, 27, 42), "light-night.bmp");
        var sunset = Light((150, 95, 55), "light-sunset.bmp");
        Assert.True(night.Green < day.Green * 0.7);
        Assert.True(night.Blue / night.Red > day.Blue / day.Red);
        Assert.True(sunset.Red / sunset.Blue > day.Red / day.Blue);
        var withMenu = Light((125, 120, 110), "light-menu.bmp", menu: true);
        Assert.Equal(day.Green, withMenu.Green, 2.0);
    }

    // Upscaling: the game only fills the top left part of its depth picture
    [Fact]
    public void Depth_lines_up_when_only_part_of_it_is_used()
    {
        // Something close by covers the left half of the screen, which is the left quarter of this picture
        var depth = Texture(Width, Height, (x, _) => x < Width / 4 ? Near / 0.5f : 0);
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing, Depth = depth, DepthScale = new Vector2(0.5f, 0.5f) });
        Assert.Equal(0, Alpha(picture, Width / 2 - 4, Height / 2));
        Assert.Equal(255, Alpha(picture, Width / 2 + 4, Height / 2));
        depth->Release();
    }

    [Fact]
    public void Game_menus_stay_on_top()
    {
        var menus = Texture(Width, Height, (x, _) => x < Width / 2 ? 1 : 0, DXGI_FORMAT.DXGI_FORMAT_A8_UNORM);
        var picture = Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing, MenuMask = menus });
        Assert.Equal(0, Alpha(picture, Width / 2 - 4, Height / 2));
        Assert.Equal(255, Alpha(picture, Width / 2 + 4, Height / 2));
        menus->Release();
    }

    [Fact]
    public void Nothing_shows_when_the_camera_looks_away()
    {
        var away = Look(Spot(0, 1.9f, 2.3f), Spot(0, 3.4f, 4.6f));
        Assert.Equal(0, Covered(Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = away })));
    }

    [Fact]
    public void Keeps_drawing_after_the_window_changes_size()
    {
        Draw(new SceneInput { Width = Width, Height = Height, ViewProjection = facing });
        var picture = Draw(new SceneInput { Width = 640, Height = 360, ViewProjection = facing });
        Assert.Equal((640, 360), (picture.Width, picture.Height));
        Assert.Equal(255, Alpha(picture, 320, 180));
    }

    // Players read the numbers from left to right, with the wheel at their left
    [Fact]
    public void Table_is_not_mirrored()
    {
        float Across(Vector3 at) { var p = Vector4.Transform(new Vector4(at, 1), facing); return p.X / p.W; }
        Assert.True(Across(Spot(RouletteLayout.WheelX, RouletteLayout.TopY, 0)) < Across(Spot(RouletteLayout.Number(2).Left, RouletteLayout.TopY, 0)));
        Assert.True(Across(Spot(RouletteLayout.Number(2).Left, RouletteLayout.TopY, 0)) < Across(Spot(RouletteLayout.Number(35).Left, RouletteLayout.TopY, 0)));
    }

    // The game's camera: right-handed, with depth running from 1 up close to 0 far away
    private static Matrix4x4 Look(Vector3 from, Vector3 to)
    {
        var scale = 1 / MathF.Tan(0.39f);
        var lens = new Matrix4x4(scale * Height / Width, 0, 0, 0, 0, scale, 0, 0, 0, 0, 0, -1, 0, 0, Near, 0);
        return Matrix4x4.CreateLookAt(from, to, Vector3.UnitY) * lens;
    }

    private sealed record Picture(int Width, int Height, byte[] Rgba);

    private static int Alpha(Picture p, int x, int y) => p.Rgba[(y * p.Width + x) * 4 + 3];

    private static double Covered(Picture p) => Enumerable.Range(0, p.Width * p.Height).Count(i => p.Rgba[i * 4 + 3] > 0) / (double)(p.Width * p.Height);

    private ID3D11ShaderResourceView* Texture(int width, int height, Func<int, int, float> value, DXGI_FORMAT format = DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT)
    {
        var bytes = new byte[width * height * (format == DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT ? 4 : 1)];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            if (format == DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT)
                BitConverter.TryWriteBytes(bytes.AsSpan((y * width + x) * 4), value(x, y));
            else
                bytes[y * width + x] = (byte)(value(x, y) * 255);

        ID3D11Texture2D* texture;
        ID3D11ShaderResourceView* view;
        fixed (byte* data = bytes)
        {
            var desc = new D3D11_TEXTURE2D_DESC(format, (uint)width, (uint)height, 1, 1);
            var start = new D3D11_SUBRESOURCE_DATA { pSysMem = data, SysMemPitch = (uint)(bytes.Length / height) };
            Check(device->CreateTexture2D(&desc, &start, &texture));
        }
        Check(device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view));
        texture->Release();
        return view;
    }

    private ID3D11ShaderResourceView* Screen(Func<int, int, (int R, int G, int B, int A)> color)
    {
        var bytes = new byte[Width * Height * 4];
        for (var i = 0; i < Width * Height; i++)
        {
            var (r, g, b, a) = color(i % Width, i / Width);
            (bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]) = ((byte)r, (byte)g, (byte)b, (byte)a);
        }
        ID3D11Texture2D* texture;
        ID3D11ShaderResourceView* view;
        fixed (byte* data = bytes)
        {
            var desc = new D3D11_TEXTURE2D_DESC(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, Width, Height, 1, 1);
            var start = new D3D11_SUBRESOURCE_DATA { pSysMem = data, SysMemPitch = Width * 4 };
            Check(device->CreateTexture2D(&desc, &start, &texture));
        }
        Check(device->CreateShaderResourceView((ID3D11Resource*)texture, null, &view));
        texture->Release();
        return view;
    }

    private Picture Draw(SceneInput scene, TableRenderer? with = null) => Read((with ?? renderer).Draw(scene, table));

    private Picture Read(ID3D11ShaderResourceView* view)
    {
        ID3D11Resource* source;
        view->GetResource(&source);
        D3D11_TEXTURE2D_DESC desc;
        ((ID3D11Texture2D*)source)->GetDesc(&desc);
        desc.Usage = D3D11_USAGE.D3D11_USAGE_STAGING;
        desc.BindFlags = 0;
        desc.MiscFlags = 0;
        desc.CPUAccessFlags = (uint)D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ;
        ID3D11Texture2D* copy;
        Check(device->CreateTexture2D(&desc, null, &copy));
        context->CopyResource((ID3D11Resource*)copy, source);
        D3D11_MAPPED_SUBRESOURCE map;
        Check(context->Map((ID3D11Resource*)copy, 0, D3D11_MAP.D3D11_MAP_READ, 0, &map));
        var (width, height) = ((int)desc.Width, (int)desc.Height);
        var bytes = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
            Marshal.Copy((nint)map.pData + y * (int)map.RowPitch, bytes, y * width * 4, width * 4);
        context->Unmap((ID3D11Resource*)copy, 0);
        copy->Release();
        source->Release();
        return new Picture(width, height, bytes);
    }

    // Over a plain grass colour, so shadows and edges can be judged by eye
    private static void Save(Picture p, string name, (int R, int G, int B)? over = null)
    {
        var below = over ?? (105, 125, 80);
        using var file = new BinaryWriter(File.Create(Path.Combine(AppContext.BaseDirectory, name)));
        file.Write("BM"u8);
        file.Write(54 + p.Width * p.Height * 4);
        file.Write(0);
        file.Write(54);
        file.Write(40);
        file.Write(p.Width);
        file.Write(-p.Height);
        file.Write((short)1);
        file.Write((short)32);
        file.Write(new byte[24]);
        for (var i = 0; i < p.Width * p.Height; i++)
        {
            var a = p.Rgba[i * 4 + 3] / 255f;
            foreach (var (channel, ground) in (ReadOnlySpan<(int, int)>)[(2, below.B), (1, below.G), (0, below.R)])
                file.Write((byte)(p.Rgba[i * 4 + channel] * a + ground * (1 - a)));
            file.Write((byte)255);
        }
    }

    private static void Check(HRESULT result) => Marshal.ThrowExceptionForHR(result);
}
