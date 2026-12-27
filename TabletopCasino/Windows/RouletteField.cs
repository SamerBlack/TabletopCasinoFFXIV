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

    // Returns the bet that was clicked, or null. stacks: everyone's chips. bets: mine. seat: for my color. winner: the number to light up.
    public static Bet? Draw(float width, IReadOnlyList<ChipStack> stacks, IReadOnlyDictionary<string, long> bets, bool open, long chip, int seat, int? winner, bool highRoller)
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
        void Stack(float x, float z, int nth, string text, Vector4 paint)
        {
            var color = ImGui.ColorConvertFloat4ToU32(paint);
            // Several players on one spot: next to each other, a little overlapping
            var middle = At(x, z) + new Vector2(nth, -nth) * radius * 0.5f;
            list.AddCircleFilled(middle, radius, color, 24);
            list.AddCircle(middle, radius, Ivory, 24, thick);
            Text(list, middle, radius * (text.Length > 3 ? 0.85f : 1.05f), Ivory, text);
        }
        foreach (var stack in stacks)
            Stack(stack.X, stack.Z, stack.Nth, Short(stack.Amount), Paint(stack.Color));
        if (aimed == null)
            return null;
        if (!bets.ContainsKey(aimed.Name))
            Stack(aimed.X, aimed.Z, 0, Short(chip), Paint(seat) with { W = 0.55f });
        ImGui.SetTooltip($"{aimed.Label}\nPays {aimed.Pays} to 1{(bets.TryGetValue(aimed.Name, out var mine) ? $"\nYour bet: {MainWindow.Money(mine)}" : "")}");
        return clicked ? aimed : null;
    }

    public static Vector4 Paint(int seat) => TableShapes.PlayerColors[seat % TableShapes.PlayerColors.Length];

    private static string Short(long amount) => amount switch
    {
        >= 1_000_000 => Rounded(amount / 1_000_000m) + "m",
        >= 1000 => Rounded(amount / 1000m) + "k",
        _ => $"{amount}",
    };

    // Never more than there is
    private static string Rounded(decimal amount) => FormattableString.Invariant($"{(amount >= 100 ? decimal.Floor(amount) : decimal.Floor(amount * 10) / 10):0.#}");

    private static void Text(ImDrawListPtr list, Vector2 middle, float height, uint color, string text)
    {
        var size = ImGui.CalcTextSize(text) * (height / ImGui.GetFontSize());
        list.AddText(ImGui.GetFont(), height, middle - size / 2, color, text);
    }

    private static uint Color(int rgb) => ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(rgb));
}
