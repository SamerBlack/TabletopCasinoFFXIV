using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using TabletopCasino.Core;
using TabletopCasino.World;

namespace TabletopCasino.Windows;

// A sign floating above each table close by: host, limits, what is happening and the last numbers
public static class TableSigns
{
    private const float Reach = 15, Height = 1.7f; // yalms

    public static void Draw(IEnumerable<ShownTable> tables, Func<string, string?> nameOf)
    {
        if (Plugin.ObjectTable.LocalPlayer is not { } me)
            return;
        // The nearest is drawn last, on top
        foreach (var game in tables.Select(t => t.Game).OfType<RouletteGame>()
                     .Where(g => Vector3.Distance(g.Position, me.Position) < Reach).OrderByDescending(g => Vector3.Distance(g.Position, me.Position)))
            if (Plugin.GameGui.WorldToScreen(game.Position + Height * Vector3.UnitY, out var at))
                DrawSign(game, nameOf(game.Host), at);
    }

    private static void DrawSign(RouletteGame game, string? host, Vector2 at)
    {
        var white = new Vector4(1, 1, 1, 1);
        var happening = game.Phase switch
        {
            Phase.Closing => "Last bets!",
            Phase.Rolling => "The ball is rolling",
            Phase.Paying => $"{game.Last[0]}, {MainWindow.ColorOf(game.Last[0]).Name}",
            _ => "Bets are open",
        };
        List<(string Text, Vector4 Color)[]> lines = [[(host == null ? (game.HighRoller ? "High roller roulette" : "Roulette") : $"{host}'s {(game.HighRoller ? "high roller table" : "table")}", new Vector4(0.95f, 0.8f, 0.45f, 1))], [(Limits(game), white)], [(happening, white)]];
        if (game.Last.Count > 0)
            lines.Add([.. game.Last.Take(6).Select(n => ($"{n}  ", MainWindow.ColorOf(n).Color))]);

        var list = ImGui.GetBackgroundDrawList(ImGuiHelpers.MainViewport);
        var row = ImGui.GetTextLineHeightWithSpacing();
        float Width((string Text, Vector4 Color)[] line) => line.Sum(part => ImGui.CalcTextSize(part.Text).X);
        var half = new Vector2(lines.Max(Width) / 2 + row * 0.6f, lines.Count * row / 2 + row * 0.3f);
        list.AddRectFilled(at - half, at + half, ImGui.ColorConvertFloat4ToU32(new Vector4(0.05f, 0.05f, 0.06f, 0.8f)), row * 0.3f);
        list.AddRect(at - half, at + half, ImGui.ColorConvertFloat4ToU32(new Vector4(0.8f, 0.65f, 0.35f, 0.9f)), row * 0.3f);
        foreach (var (index, line) in lines.Index())
        {
            var pen = at + new Vector2(-Width(line) / 2, (index - lines.Count / 2f) * row);
            foreach (var (text, color) in line)
            {
                list.AddText(pen, ImGui.ColorConvertFloat4ToU32(color), text);
                pen.X += ImGui.CalcTextSize(text).X;
            }
        }
    }

    private static string Limits(RouletteGame game) => game.Gil ? $"Gil: {MainWindow.Money(game.Low)} to {MainWindow.Money(game.High)}" : "Play chips";
}
