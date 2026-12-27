using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using TabletopCasino.Core;

namespace TabletopCasino.Windows;

// The flat field in the window, with the same measures as the cloth on the 3D table
public static class RouletteField
{
    private static readonly uint Felt = ImGui.ColorConvertFloat4ToU32(TableLook.Classic.Cloth), Velvet = ImGui.ColorConvertFloat4ToU32(TableLook.HighRoller.Cloth), Line = Color(0xe8c478), Ivory = Color(0xf6f0de), Red = Color(0xaa121a), Black = Color(0x101013),
        Hover = ImGui.ColorConvertFloat4ToU32(new Vector4(1, 1, 1, 0.28f)), Winner = Color(0xffd95e);

    // Returns the bet that was clicked, or null. stacks: everyone's chips. bets: mine. chip: the value to lay down. seat: for the ring in my color. winner: the number to light up.
    public static Bet? Draw(float width, IReadOnlyList<ChipStack> stacks, IReadOnlyDictionary<string, int[]> bets, bool open, long chip, int seat, int? winner, bool highRoller)
    {
        var cloth = RouletteLayout.Printed;
        var scale = width / (cloth.Right - cloth.Left);
        var origin = ImGui.GetCursorScreenPos();
        Vector2 At(float x, float z) => origin + new Vector2(x - cloth.Left, z - cloth.Top) * scale;
        var size = new Vector2(width, (cloth.Bottom - cloth.Top) * scale);
        var clicked = ImGui.InvisibleButton("field", size);
        var mouse = (ImGui.GetMousePos() - origin) / scale;
        var aimed = open && ImGui.IsItemHovered() ? RouletteBets.At(mouse.X + cloth.Left, mouse.Y + cloth.Top) : null;

        var list = ImGui.GetWindowDrawList();
        list.AddRectFilled(origin, origin + size, highRoller ? Velvet : Felt, 4);
        var letters = highRoller ? Line : Ivory;
        var thick = MathF.Max(1, scale * 0.0035f);
        foreach (var (index, field) in RouletteLayout.Fields.Index())
        {
            var (from, to) = (At(field.Area.Left, field.Area.Top), At(field.Area.Right, field.Area.Bottom));
            var (middle, half) = ((from + to) / 2, (to - from) / 2);
            var paint = field.Color == FieldColor.Red ? Red : Black;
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
            list.AddCircleFilled(middle, radius * 1.22f, ImGui.ColorConvertFloat4ToU32(Paint(owner) with { W = opacity }), 24);
            list.AddCircle(middle, radius * 1.22f, Ivory, 24, thick);
            Chip(list, middle, radius, value, Pile.Short(amount), opacity);
        }
        foreach (var stack in stacks)
            Stack(stack.X, stack.Z, stack.Nth, stack.Amount, stack.Top, stack.Color);
        if (aimed == null)
            return null;
        if (!bets.ContainsKey(aimed.Name))
            Stack(aimed.X, aimed.Z, 0, chip, Array.IndexOf(Pile.Values, chip), seat, 0.55f);
        ImGui.SetTooltip($"{aimed.Label}\nPays {aimed.Pays} to 1{(bets.TryGetValue(aimed.Name, out var mine) ? $"\nYour bet: {MainWindow.Money(Pile.Amount(mine))}" : "")}");
        return clicked ? aimed : null;
    }

    public static Vector4 Paint(int seat) => TableShapes.PlayerColors[seat % TableShapes.PlayerColors.Length];

    // One chip as seen from above. value: which of Pile.Values
    private static void Chip(ImDrawListPtr list, Vector2 middle, float radius, int value, string text, float opacity)
    {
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

    // A chip to choose. True when it is clicked.
    public static bool ChipButton(float size, long value, bool chosen, bool enough)
    {
        var from = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton($"chip{value}", new Vector2(size));
        var (list, middle) = (ImGui.GetWindowDrawList(), from + new Vector2(size / 2));
        var hovered = ImGui.IsItemHovered();
        if (chosen || hovered)
            list.AddCircle(middle, size * 0.47f, chosen ? Winner : Hover, 32, size * 0.05f);
        Chip(list, middle, size * 0.42f, Array.IndexOf(Pile.Values, value), Pile.Short(value), enough ? 1 : 0.35f);
        if (hovered)
            ImGui.SetTooltip(MainWindow.Money(value));
        return clicked;
    }

    private static void Text(ImDrawListPtr list, Vector2 middle, float height, uint color, string text)
    {
        var size = ImGui.CalcTextSize(text) * (height / ImGui.GetFontSize());
        list.AddText(ImGui.GetFont(), height, middle - size / 2, color, text);
    }

    private static uint Color(int rgb) => ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(rgb));
}
