using System.Numerics;
using System.Security.Cryptography;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using TabletopCasino.Core;
using TabletopCasino.World;

namespace TabletopCasino.Windows;

public sealed class MainWindow : Window
{
    private static readonly Vector4 Red = new(0.95f, 0.36f, 0.34f, 1), Green = new(0.35f, 0.8f, 0.5f, 1), Light = new(0.85f, 0.85f, 0.85f, 1), Warning = new(1, 0.7f, 0.35f, 1);

    private readonly Plugin plugin;
    private string? problem;

    // What stands after ### is the window's fixed id: the title can change without losing its place on screen
    public MainWindow(Plugin plugin) : base("Tabletop Casino###TabletopCasinoMain")
    {
        this.plugin = plugin;
        Size = new Vector2(400, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw()
    {
        ImGui.TextWrapped("A roulette table to look at. There are no bets yet.");
        ImGui.Spacing();
        if (plugin.World.Failed)
        {
            ImGui.TextColored(Warning, "The 3D table can't be drawn.");
            ImGui.TextWrapped("Switch the add-on off and on in /xlplugins to try again.");
            return;
        }

        var table = plugin.Table;
        if (Plugin.ObjectTable.LocalPlayer is not { } me)
        {
            ImGui.TextUnformatted("Log in first.");
            return;
        }
        ImGui.BeginDisabled(!WorldTables.Allowed || table.Rolling);
        if (ImGui.Button(table.Standing ? "Move it in front of me" : "Show a table in front of me"))
            problem = table.Place(me.Position, me.Rotation);
        ImGui.EndDisabled();
        if (table.Standing)
        {
            ImGui.SameLine();
            if (ImGui.Button("Remove"))
                table.Remove();
        }
        if (problem != null)
            ImGui.TextColored(Warning, problem);
        if (!table.Standing)
            return;

        ImGui.Spacing();
        ImGui.BeginDisabled(table.Rolling);
        // Only to look at the wheel. In a real game the number comes from the server.
        if (ImGui.Button("Spin"))
            table.Spin(RandomNumberGenerator.GetInt32(37));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(table.Rolling ? "The ball is rolling..." : table.Last.Count > 0 ? $"{table.Last[0]}, {ColorOf(table.Last[0]).Name}" : "");
        if (table.Last.Count == 0)
            return;
        ImGui.TextUnformatted("Last:");
        foreach (var number in table.Last)
        {
            ImGui.SameLine();
            ImGui.TextColored(ColorOf(number).Color, $"{number}");
        }
    }

    private static (string Name, Vector4 Color) ColorOf(int number) =>
        number == 0 ? ("green", Green) : RouletteLayout.IsRed(number) ? ("red", Red) : ("black", Light);
}
