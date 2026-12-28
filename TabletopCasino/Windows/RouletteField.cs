using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using TabletopCasino.Core;
using TabletopCasino.World;

namespace TabletopCasino.Windows;

// The table in the window: the 3D one from above, or a flat field while there is no picture of it. The measures are those of the 3D table.
public static class RouletteField
{
    internal static readonly uint Felt = ImGui.ColorConvertFloat4ToU32(TableLook.Classic.Cloth), Velvet = ImGui.ColorConvertFloat4ToU32(TableLook.HighRoller.Cloth), Line = Color(0xe8c478), Ivory = Color(0xf6f0de), Red = Color(0xaa121a), Black = Color(0x101013),
        Hover = ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, 0.28f)), Winner = Color(0xffd95e),
        White = Color(0xffffff), FaintLine = ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(0xe8c478) with { W = 0.45f });

    internal static float Round => 8 * ImGuiHelpers.GlobalScale;

    // Golden light on a field
    private static void Glow(ImDrawListPtr list, Vector2 from, Vector2 to, float strength, float thick)
    {
        uint Light(float opacity) => ImGui.ColorConvertFloat4ToU32(new Vector4(1, 0.85f, 0.42f, opacity * strength));
        list.AddRectFilled(from, to, Light(0.38f));
        for (var i = 3; i >= 1; i--)
            list.AddRect(from, to, Light(0.22f), thick * i, ImDrawFlags.None, thick * i * 2.2f);
        list.AddRect(from, to, Light(1), 0, ImDrawFlags.None, thick * 1.5f);
    }

    // What a bet is worth, on a small dark plate with the player's color at its left. nth: below the plates of others on the same spot.
    internal static void Label(ImDrawListPtr list, Vector2 top, float height, int nth, string text, Vector4 owner)
    {
        var wide = ImGui.CalcTextSize(text).X * (height / ImGui.GetFontSize());
        var half = new Vector2(wide / 2 + height * 0.42f, height * 0.56f);
        var middle = top + new Vector2(0, half.Y * (1 + nth * 2.1f));
        list.AddRectFilled(middle - half, middle + half, ImGui.ColorConvertFloat4ToU32(new Vector4(0.05f, 0.045f, 0.04f, 0.88f)), height * 0.3f);
        list.AddRectFilled(middle - half, new Vector2(middle.X - half.X + height * 0.26f, middle.Y + half.Y), ImGui.ColorConvertFloat4ToU32(owner), height * 0.3f, ImDrawFlags.RoundCornersLeft);
        list.AddRect(middle - half, middle + half, FaintLine, height * 0.3f);
        Text(list, middle + new Vector2(height * 0.13f, 0), height, Ivory, text);
    }

    // A small picture of a chip. scale: pixels per yalm
    internal static void Sprite(ImDrawListPtr list, ImTextureID chips, Vector2 middle, float scale, int value, float opacity)
    {
        var (from, to) = TopView.ChipAt(value);
        var half = TopView.Cell * scale / 2;
        list.AddImage(chips, middle - half, middle + half, from, to, ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, opacity)));
    }

    // Returns the bet that was clicked, or null, and whether a chip is taken away (right click) instead of laid down. stacks: everyone's chips. bets: mine. chip: the value to lay down. seat: for the ring in my color. winner: the number to light up.
    public static (Bet Bet, bool Take)? Draw(WindowTable.Pictures? pictures, TopView view, Vector2 size, IReadOnlyList<ChipStack> stacks, IReadOnlyDictionary<string, int[]> bets, bool open, long chip, int seat, int? winner, bool highRoller)
    {
        var scale = size.X / view.Width;
        var origin = ImGui.GetCursorScreenPos();
        Vector2 At(float x, float z) => origin + size / 2 + (new Vector2(x, z) - view.Middle) * scale;
        var clicked = ImGui.InvisibleButton("field", size);
        var mouse = (ImGui.GetMousePos() - origin - size / 2) / scale + view.Middle;
        var aimed = open && ImGui.IsItemHovered() ? RouletteBets.At(mouse.X, mouse.Y) : null;

        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(origin, origin + size, pictures != null ? Black : highRoller ? Velvet : Felt, Round);
        if (pictures is { } shown)
            list.AddImageRounded(shown.Table, origin, origin + size, Vector2.Zero, Vector2.One, White, Round);
        list.PushClipRect(origin, origin + size, true);
        var letters = highRoller ? Line : Ivory;
        var thick = MathF.Max(1, scale * 0.0035f);
        foreach (var (index, field) in RouletteLayout.Fields.Index())
        {
            var (from, to) = (At(field.Area.Left, field.Area.Top), At(field.Area.Right, field.Area.Bottom));
            var (middle, half) = ((from + to) / 2, (to - from) / 2);
            var paint = field.Color == FieldColor.Red ? Red : Black;
            if (pictures != null)
            {
                if (index <= 36 && aimed?.Numbers.Contains(index) == true)
                    Glow(list, from, to, 0.55f, thick);
                if (index == winner)
                    Glow(list, from, to, 0.85f + 0.15f * MathF.Sin((float)ImGui.GetTime() * 6), thick * 1.8f);
                continue;
            }
            if (field.Text is "RED" or "BLACK")
            {
                var (x, y) = (new Vector2(half.X * 0.85f, 0), new Vector2(0, half.Y * 0.75f));
                list.AddQuadFilled(middle - x, middle - y, middle + x, middle + y, paint);
                list.AddQuad(middle - x, middle - y, middle + x, middle + y, letters, thick);
            }
            else if (field.Color != FieldColor.Cloth)
            {
                list.AddRectFilled(middle - half * 0.82f, middle + half * 0.82f, paint, half.X * 0.8f);
                if (highRoller)
                    list.AddRect(middle - half * 0.82f, middle + half * 0.82f, Line, half.X * 0.8f, ImDrawFlags.None, thick);
            }
            if (index <= 36 && aimed?.Numbers.Contains(index) == true)
                list.AddRectFilled(from, to, Hover);
            list.AddRect(from, to, Line, 0, ImDrawFlags.None, thick);
            if (field.Text is not ("RED" or "BLACK"))
                Text(list, middle, scale * (index <= 36 ? 0.052f : 0.036f), field.Color == FieldColor.Cloth ? letters : Ivory, field.Text);
            if (index == winner)
                list.AddRect(from, to, Winner, 0, ImDrawFlags.None, thick * 3.5f);
        }

        var radius = scale * 0.023f;
        // The color of the chip on top, the amount of them all, and a ring in the player's color
        void Stack(float x, float z, int nth, long amount, int value, int owner, float opacity = 1)
        {
            // Several players on one spot: next to each other, a little overlapping
            var middle = At(x, z) + new Vector2(nth, -nth) * radius * 0.5f;
            var paint = ImGui.ColorConvertFloat4ToU32(Paint(owner) with { W = opacity });
            if (value >= Pile.FirstPlaque)
            {
                var half = PlaqueHalf * radius + new Vector2(radius * 0.22f);
                list.AddRectFilled(middle - half, middle + half, paint, radius * 0.35f);
                list.AddRect(middle - half, middle + half, Ivory, radius * 0.35f, ImDrawFlags.None, thick);
            }
            else
            {
                list.AddCircleFilled(middle, radius * 1.22f, paint, 24);
                list.AddCircle(middle, radius * 1.22f, Ivory, 24, thick);
            }
            Chip(list, middle, radius, value, Pile.Short(amount), opacity);
        }
        foreach (var stack in stacks)
            if (pictures == null)
                Stack(stack.X, stack.Z, stack.Nth, stack.Amount, stack.Top, stack.Color);
            else
                Label(list, At(stack.X, stack.Z) + new Vector2(0, scale * 0.031f), MathF.Max(scale * 0.021f, 11 * ImGuiHelpers.GlobalScale), stack.Nth, Pile.Short(stack.Amount), Paint(stack.Color));
        // The chip in hand, where none of mine lies yet
        if (aimed != null && !bets.ContainsKey(aimed.Name) && pictures is { } both)
            Sprite(list, both.Chips, At(aimed.X, aimed.Z), scale * 1.12f, Array.IndexOf(Pile.Values, chip), 0.72f);
        list.PopClipRect();
        if (pictures != null)
        {
            var edge = new Vector2(thick);
            list.AddRect(origin, origin + size, Line, Round, ImDrawFlags.None, thick * 1.6f);
            list.AddRect(origin + edge * 3, origin + size - edge * 3, FaintLine, Round * 0.7f, ImDrawFlags.None, MathF.Max(1, thick * 0.6f));
        }
        if (aimed == null)
            return null;
        var mineHere = bets.TryGetValue(aimed.Name, out var mine);
        if (pictures == null && !mineHere)
            Stack(aimed.X, aimed.Z, 0, chip, Array.IndexOf(Pile.Values, chip), seat, 0.55f);
        ImGui.SetTooltip($"{aimed.Label}\nPays {aimed.Pays} to 1{(mineHere ? $"\nYour bet: {MainWindow.Money(Pile.Amount(mine!))}\nRight-click takes a chip away" : "")}");
        return clicked ? (aimed, false) : mineHere && ImGui.IsMouseClicked(ImGuiMouseButton.Right) ? (aimed, true) : null;
    }

    public static Vector4 Paint(int seat) => TableShapes.PlayerColors[seat % TableShapes.PlayerColors.Length];

    private static readonly Vector2 PlaqueHalf = new(1.42f, 0.95f); // when a chip's radius is 1

    // One plaque as seen from above: gold, jewel, and a dark oval with the value
    private static void Plaque(ImDrawListPtr list, Vector2 middle, float radius, int value, string text, float opacity)
    {
        uint Faded(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color with { W = opacity });
        var (half, jewel, gold) = (PlaqueHalf * radius, TableShapes.ChipColors[value], Faded(TableShapes.Rgb(0xe8c478)));
        var (face, inner) = (half - new Vector2(radius * 0.13f), half - new Vector2(radius * 0.22f));
        list.AddRectFilled(middle - half, middle + half, gold, radius * 0.28f);
        list.AddRectFilledMultiColor(middle - face, middle + face, Faded(jewel * 1.15f), Faded(jewel * 0.8f), Faded(jewel * 0.55f), Faded(jewel * 0.9f));
        list.AddRect(middle - inner, middle + inner, gold, 0, ImDrawFlags.None, MathF.Max(1, radius * 0.04f));
        var oval = new Vector2(1.06f, 0.66f) * radius;
        for (var i = 0; i < 32; i++)
            list.PathLineTo(middle + oval * new Vector2(MathF.Cos(MathF.Tau * i / 32), MathF.Sin(MathF.Tau * i / 32)));
        list.PathFillConvex(Faded(TableShapes.Rgb(value == Pile.Values.Length - 1 ? 0x100f14 : value == Pile.FirstPlaque ? 0x032619 : 0x300410)));
        for (var i = 0; i < 32; i++)
            list.PathLineTo(middle + oval * new Vector2(MathF.Cos(MathF.Tau * i / 32), MathF.Sin(MathF.Tau * i / 32)));
        list.PathStroke(gold, ImDrawFlags.Closed, MathF.Max(1, radius * 0.06f));
        Text(list, middle, radius * (text.Length switch { <= 3 => 0.92f, 4 => 0.74f, _ => 0.6f }), gold, text);
    }

    // One chip as seen from above. value: which of Pile.Values
    internal static void Chip(ImDrawListPtr list, Vector2 middle, float radius, int value, string text, float opacity)
    {
        if (value >= Pile.FirstPlaque)
        {
            Plaque(list, middle, radius, value, text, opacity);
            return;
        }
        uint Faded(Vector4 color) => ImGui.ColorConvertFloat4ToU32(color with { W = opacity });
        var gold = value == TableShapes.GoldChip;
        var (color, marks) = (Faded(TableShapes.ChipColors[value]), Faded(TableShapes.Rgb(0xf6f0de)));
        list.AddCircleFilled(middle, radius, color, 32);
        for (var i = 0; i < 6; i++)
        {
            list.PathArcTo(middle, radius * 0.89f, MathF.Tau * (i - 0.22f) / 6, MathF.Tau * (i + 0.22f) / 6, 6);
            list.PathStroke(marks, ImDrawFlags.None, radius * 0.2f);
        }
        var line = gold ? Faded(TableShapes.Rgb(0x462808)) : Faded(TableShapes.Rgb(0xe8c478));
        list.AddCircleFilled(middle, radius * 0.76f, Faded(TableShapes.ChipColors[value] * (gold ? 0.9f : 0.66f)), 32);
        list.AddCircle(middle, radius * 0.76f, line, 32, MathF.Max(1, radius * 0.05f));
        Text(list, middle, radius * (text.Length switch { <= 2 => 1.05f, 3 => 0.9f, 4 => 0.72f, _ => 0.6f }), gold ? Faded(TableShapes.Rgb(0x1a1206)) : value == TableShapes.BlackChip ? line : marks, text);
    }

    // The chips to choose from, in a row on a dark tray. Returns the one that was clicked.
    public static long? ChipTray(WindowTable.Pictures? pictures, IReadOnlyList<long> values, long chosen, long free)
    {
        var (from, room, gap) = (ImGui.GetCursorScreenPos(), ImGui.GetContentRegionAvail().X, ImGui.GetStyle().ItemSpacing.X);
        var pad = ImGui.GetFrameHeight() * 0.25f;
        // Plaques are wider than chips
        var parts = values.Sum(v => Array.IndexOf(Pile.Values, v) >= Pile.FirstPlaque ? PlaqueWide : 1);
        var size = MathF.Min(ImGui.GetFrameHeight() * 2.4f, (room - 4 * pad - gap * (values.Count - 1)) / parts);
        var end = from + new Vector2(parts * size + gap * (values.Count - 1) + 4 * pad, size + 2 * pad);
        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(from, end, Color(0x0d0b0a), Round);
        list.AddRect(from, end, FaintLine, Round);
        ImGui.SetCursorScreenPos(from + new Vector2(2 * pad, pad));
        long? picked = null;
        ImGui.BeginGroup();
        foreach (var value in values)
        {
            if (value != values[0])
                ImGui.SameLine();
            if (ChipButton(pictures?.Chips, size, value, chosen == value, value <= free))
                picked = value;
        }
        ImGui.EndGroup();
        ImGui.SetCursorScreenPos(new Vector2(from.X, end.Y + ImGui.GetStyle().ItemSpacing.Y));
        return picked;
    }

    private const float PlaqueWide = 1.36f; // when a chip is 1

    // A chip to choose. True when it is clicked.
    private static bool ChipButton(ImTextureID? chips, float size, long value, bool chosen, bool enough)
    {
        var plaque = Array.IndexOf(Pile.Values, value) >= Pile.FirstPlaque;
        var from = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"chip{value}", new Vector2(plaque ? size * PlaqueWide : size, size));
        var (list, middle) = (ImGui.GetWindowDrawList(), from + new Vector2(plaque ? size * 0.68f : size / 2, size / 2));
        var hovered = ImGui.IsItemHovered();
        if (chips is { } picture)
        {
            // The one in hand is lifted, in golden light
            if (chosen)
                middle.Y -= size * 0.05f;
            for (var i = chosen ? 5 : 0; i >= 1; i--)
            {
                var (half, light) = (new Vector2(plaque ? 0.60f : 0.42f, 0.42f) * size + new Vector2(size * 0.022f * i), ImGui.ColorConvertFloat4ToU32(new Vector4(1, 0.8f, 0.35f, 0.17f)));
                list.AddRectFilled(middle - half, middle + half, light, plaque ? size * 0.12f : half.X);
            }
            Sprite(list, picture, middle, size * (chosen || hovered ? 17.8f : 16.6f), Array.IndexOf(Pile.Values, value), enough ? 1 : 0.35f);
            if (hovered)
                ImGui.SetTooltip(MainWindow.Money(value));
            return clicked;
        }
        if ((chosen || hovered) && plaque)
            list.AddRect(middle - new Vector2(0.66f, 0.46f) * size, middle + new Vector2(0.66f, 0.46f) * size, chosen ? Winner : Hover, size * 0.14f, ImDrawFlags.None, size * 0.05f);
        else if (chosen || hovered)
            list.AddCircle(middle, size * 0.47f, chosen ? Winner : Hover, 32, size * 0.05f);
        Chip(list, middle, size * 0.42f, Array.IndexOf(Pile.Values, value), Pile.Short(value), enough ? 1 : 0.35f);
        if (hovered)
            ImGui.SetTooltip(MainWindow.Money(value));
        return clicked;
    }

    internal static void Text(ImDrawListPtr list, Vector2 middle, float height, uint color, string text)
    {
        var size = ImGui.CalcTextSize(text) * (height / ImGui.GetFontSize());
        list.AddText(ImGui.GetFont(), height, middle - size / 2, color, text);
    }

    internal static uint Color(int rgb) => ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(rgb));
}
