using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using TabletopCasino.Core;
using TabletopCasino.World;
using static TabletopCasino.Windows.RouletteField;

namespace TabletopCasino.Windows;

// The blackjack table in the window: the 3D one from above, or a flat one while there is no picture of it. On top of it come amounts, totals and results.
public static class BlackjackField
{
    private static readonly Vector4 Won = TableShapes.Rgb(0x2f9e5e), Lost = TableShapes.Rgb(0xb02a34), Even = TableShapes.Rgb(0x8a8478), Gold = TableShapes.Rgb(0xe8c478);

    private static uint Light(float opacity) => ImGui.ColorConvertFloat4ToU32(new Vector4(1, 0.85f, 0.42f, opacity));

    // Returns whether a chip is taken away (right click) or laid down, or null. cards: as shown at this moment. seat: mine, or null for the bank. bet: mine. chip: the value to lay down.
    public static bool? Draw(WindowTable.Pictures? pictures, TopView view, Vector2 size, IReadOnlyList<ChipStack> stacks, CasinoGame game, MovingCards? cards, int? seat, int[]? bet, bool open, long chip)
    {
        var scale = size.X / view.Width;
        var origin = ImGui.GetCursorScreenPos();
        Vector2 At(Vector2 spot) => origin + size / 2 + (spot - view.Middle) * scale;
        var clicked = ImGui.InvisibleButton("field", size);
        var mouse = (ImGui.GetMousePos() - origin - size / 2) / scale + view.Middle;
        var aimed = open && seat is { } my && ImGui.IsItemHovered() && Vector2.Distance(mouse, BlackjackLayout.Bet(my)) < BlackjackLayout.CircleSize * 1.25f;

        var (list, thick, now) = (ImGui.GetWindowDrawList(), MathF.Max(1, scale * 0.0035f), CasinoTable.Now);
        list.AddRectFilled(origin, origin + size, pictures != null ? Black : game.HighRoller ? Velvet : Felt, Round);
        if (pictures is { } shown)
            list.AddImageRounded(shown.Table, origin, origin + size, Vector2.Zero, Vector2.One, White, Round);
        list.PushClipRect(origin, origin + size, true);
        if (pictures == null)
            Flat(list, At, scale, thick, stacks, cards?.Poses(now) ?? []);

        // Where to bet
        if (open && seat is { } mine)
        {
            var (circle, pulse) = (At(BlackjackLayout.Bet(mine)), 0.6f + 0.4f * MathF.Sin((float)ImGui.GetTime() * 4));
            if (aimed || bet == null)
                for (var i = 1; i <= 4; i++)
                    list.AddCircle(circle, BlackjackLayout.CircleSize * scale + i * thick, Light(aimed ? 0.45f : 0.3f * pulse), 48, thick * i * 1.6f);
            if (bet == null && aimed && pictures is { } both)
                Sprite(list, both.Chips, circle, scale * 1.12f, Array.IndexOf(Pile.Values, chip), 0.72f);
        }

        var letters = MathF.Max(scale * 0.025f, 12 * ImGuiHelpers.GlobalScale);
        // Below each circle what lies in it. What the dealer pays lies closer to the middle, and is told with the result.
        foreach (var chips in stacks.Where(s => Vector2.Distance(new Vector2(s.X, s.Z), BlackjackLayout.Middle) > BlackjackLayout.CircleAt - 0.03f).GroupBy(s => s.Color))
            Label(list, At(BlackjackLayout.Bet(chips.Key) + new Vector2(0, 0.036f)), letters * 0.85f, 0, Pile.Short(chips.Sum(s => s.Amount)), Paint(chips.Key));

        if (cards != null && game.Dealer != null)
        {
            foreach (var player in game.Players)
                foreach (var (index, hand) in (player.Hands ?? []).Index())
                {
                    var landed = cards.Landed(player.Seat, index, now);
                    if (landed.Count == 0)
                        continue;
                    if (game.Turn is { } turn && turn.Player == player.Player && turn.Hand == index)
                        Around(list, At, thick, player.Seat, index, player.Hands!.Count, hand.Cards.Count);
                    var (bust, amount) = (Cards.Total(landed).Sum > 21, Pile.Amount(hand.Bet));
                    var (text, color) = hand.Result switch
                    {
                        "blackjack" => ($"BLACKJACK  +{Pile.Short(amount * 3 / 2)}", Gold),
                        "win" => ($"{Cards.Text(landed, true)}  +{Pile.Short(amount)}", Won),
                        "push" => ($"{Cards.Text(landed, true)}  PUSH", Even),
                        "lose" => ($"{Cards.Text(landed, true)}  LOST", Lost),
                        _ => bust ? ($"{Cards.Text(landed)}  BUST", Lost) : (Cards.Text(landed), Even),
                    };
                    Plate(list, At(BlackjackLayout.Label(player.Seat, index, player.Hands!.Count)), letters, text, color, hand.Result != null || bust);
                }
            var dealer = cards.Landed(MovingCards.Dealer, 0, now);
            if (dealer.Count > 0)
            {
                var (sum, _) = Cards.Total(dealer);
                var text = sum > 21 ? $"{sum}  BUST" : dealer.Count == 2 && sum == 21 ? "BLACKJACK" : Cards.Text(dealer, game.Phase == Phase.Paying);
                var wide = ImGui.CalcTextSize(text).X * (letters / ImGui.GetFontSize()) / 2 + letters * 0.7f;
                Plate(list, At(BlackjackLayout.DealerCard(0, 2)) - new Vector2(BlackjackLayout.CardWide * scale * 0.56f + wide, 0), letters, text, sum > 21 ? Won : Gold, sum > 21);
            }
        }
        list.PopClipRect();
        if (pictures != null)
        {
            var edge = new Vector2(thick);
            list.AddRect(origin, origin + size, Line, Round, ImDrawFlags.None, thick * 1.6f);
            list.AddRect(origin + edge * 3, origin + size - edge * 3, FaintLine, Round * 0.7f, ImDrawFlags.None, MathF.Max(1, thick * 0.6f));
        }
        if (!aimed)
            return null;
        ImGui.SetTooltip(bet == null ? "Your bet" : $"Your bet: {MainWindow.Money(Pile.Amount(bet))}\nRight-click takes a chip away");
        return clicked ? false : bet != null && ImGui.IsMouseClicked(ImGuiMouseButton.Right) ? true : null;
    }

    // Text on a dark plate with a colored edge, or a colored plate for a result
    private static void Plate(ImDrawListPtr list, Vector2 middle, float height, string text, Vector4 color, bool full)
    {
        var half = new Vector2(ImGui.CalcTextSize(text).X * (height / ImGui.GetFontSize()) / 2 + height * 0.5f, height * 0.62f);
        list.AddRectFilled(middle - half, middle + half, ImGui.ColorConvertFloat4ToU32(full ? color with { W = 0.96f } : new Vector4(0.05f, 0.045f, 0.04f, 0.88f)), height * 0.35f);
        list.AddRect(middle - half, middle + half, full ? Line : FaintLine, height * 0.35f, ImDrawFlags.None, MathF.Max(1, height * 0.06f));
        Text(list, middle, height, full && color == Gold ? Black : Ivory, text);
    }

    // Golden light around the hand whose turn it is
    private static void Around(ImDrawListPtr list, Func<Vector2, Vector2> at, float thick, int seat, int hand, int hands, int count)
    {
        var (sin, cos) = MathF.SinCos(BlackjackLayout.SeatAngle(seat));
        var (right, down) = (new Vector2(cos, -sin), new Vector2(sin, cos));
        var (first, last) = (BlackjackLayout.Card(seat, hand, hands, 0, count), BlackjackLayout.Card(seat, hand, hands, count - 1, count));
        var pulse = 0.75f + 0.25f * MathF.Sin((float)ImGui.GetTime() * 5);
        for (var i = 1; i <= 4; i++)
        {
            var (x, y) = (right * (BlackjackLayout.CardWide / 2 + 0.003f * i), down * (BlackjackLayout.CardHigh / 2 + 0.003f * i));
            list.AddQuad(at(first - x + y), at(first - x + (last - first) - right * Vector2.Dot(last - first, right) - y), at(last + x - y), at(first + right * Vector2.Dot(last - first, right) + x + y), Light((i == 1 ? 1 : 0.35f) * pulse), thick * (i == 1 ? 1.4f : i));
        }
    }

    // Circles, chips and cards without any picture
    private static void Flat(ImDrawListPtr list, Func<Vector2, Vector2> at, float scale, float thick, IReadOnlyList<ChipStack> stacks, List<CardPose> cards)
    {
        Text(list, at(BlackjackLayout.At(0, 0.42f)), scale * 0.045f, Line, "BLACKJACK PAYS 3 TO 2");
        for (var seat = 0; seat < BlackjackLayout.Seats; seat++)
            list.AddCircle(at(BlackjackLayout.Bet(seat)), BlackjackLayout.CircleSize * scale, Line, 40, thick);
        foreach (var stack in stacks)
            Chip(list, at(new Vector2(stack.X, stack.Z)), scale * 0.023f, stack.Top, Pile.Short(Pile.Values[stack.Top]), 1);
        foreach (var card in cards)
        {
            var (sin, cos) = MathF.SinCos(card.Turn);
            var (middle, right, down) = (new Vector2(card.At.X, card.At.Z), new Vector2(cos, -sin) * BlackjackLayout.CardWide / 2, new Vector2(sin, cos) * BlackjackLayout.CardHigh / 2);
            var open = card.Flip < 0.5f;
            list.AddQuadFilled(at(middle - right - down), at(middle + right - down), at(middle + right + down), at(middle - right + down), open ? Ivory : Red);
            list.AddQuad(at(middle - right - down), at(middle + right - down), at(middle + right + down), at(middle - right + down), Line, thick);
            if (open)
                Text(list, at(middle - right * 0.45f - down * 0.55f), scale * 0.05f, Cards.IsRed(card.Card) ? Red : Black, Cards.Rank(card.Card));
        }
    }
}
