using System;
using System.Globalization;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using TabletopCasino.Core;
using TabletopCasino.World;

namespace TabletopCasino.Windows;

public sealed class MainWindow : Window
{
    private static readonly Vector4 Red = new(0.95f, 0.36f, 0.34f, 1), Green = new(0.35f, 0.8f, 0.5f, 1), Light = new(0.85f, 0.85f, 0.85f, 1), Warning = new(1, 0.7f, 0.35f, 1), Gold = new(0.95f, 0.8f, 0.45f, 1);

    private readonly Plugin plugin;
    private string? problem;

    // What stands after ### is the window's fixed id: the title can change without losing its place on screen
    public MainWindow(Plugin plugin) : base("Tabletop Casino###TabletopCasinoRoulette")
    {
        this.plugin = plugin;
        Size = new Vector2(720, 510);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520, 300), MaximumSize = new Vector2(1600, 1200) };
    }

    public static string Money(long amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    public override void Draw()
    {
        if (Plugin.ObjectTable.LocalPlayer == null)
        {
            ImGui.TextUnformatted("Log in first.");
            return;
        }
        if (plugin.World.Failed)
            ImGui.TextColored(Warning, "The 3D table can't be drawn. Switch the add-on off and on in /xlplugins to try again.");
        if (plugin.Table.Game is { } game)
            DrawTable(plugin.Table, game);
        else
            DrawStart(plugin.Table);
    }

    private void DrawStart(RouletteTable table)
    {
        ImGui.TextWrapped("Roulette with play chips, for practice. Everyone starts with 10,000 chips, and nobody owes anything.");
        ImGui.Spacing();
        DrawConnection(table);
        if (table.State == LinkState.Online && table.Seat != null && !table.Elsewhere)
            ImGui.TextUnformatted("Going back to your table...");
        if (table is { Seat: not null, Elsewhere: true })
            ImGui.TextWrapped("Your table is in another place. It closes 5 minutes after you left it. If you open one here, you can't go back to it.");
        ImGui.BeginDisabled(!table.CanOpen || !WorldTables.Allowed);
        if (ImGui.Button("Open a roulette table in front of me") && FindSpot() is { } spot)
            table.Open(spot);
        ImGui.EndDisabled();
        if ((problem ?? table.Notice) is { } text)
            ImGui.TextColored(Warning, text);
    }

    private static void DrawConnection(RouletteTable table)
    {
        switch (table.State)
        {
            case LinkState.Offline:
                ImGui.TextColored(Warning, "The practice server isn't running.");
                ImGui.TextWrapped("Double-click \"Start practice server\" in the folder TabletopCasinoFFXIV and leave its window open. This window connects by itself.");
                break;
            case LinkState.Connecting:
                ImGui.TextUnformatted("Connecting...");
                break;
            case LinkState.NeedsUpdate:
                ImGui.TextColored(Warning, "Tabletop Casino and its server have different versions.");
                break;
            case LinkState.Off:
                ImGui.TextUnformatted("You can't play here.");
                break;
        }
    }

    private Spot? FindSpot()
    {
        var spot = Surroundings.FindSpot(Plugin.ObjectTable.LocalPlayer!);
        problem = spot.Problem;
        return problem == null ? spot : null;
    }

    private void DrawTable(RouletteTable table, RouletteGame game)
    {
        if (!table.Ready)
            DrawConnection(table);
        else
            DrawStatus(table, game);
        DrawLast(game);

        // As large as fits, with room for two rows below
        var room = ImGui.GetContentRegionAvail();
        var cloth = RouletteLayout.Printed;
        var width = MathF.Min(room.X, (room.Y - 3.4f * ImGui.GetFrameHeightWithSpacing()) * (cloth.Right - cloth.Left) / (cloth.Bottom - cloth.Top));
        width = MathF.Max(width, 300 * ImGuiHelpers.GlobalScale);
        var configuration = plugin.Configuration;
        if (RouletteField.Draw(width, table.Bets, table.CanBet, configuration.Chip, game.Phase == Phase.Paying ? game.Last[0] : null) is { } bet)
            table.Place(bet.Name, configuration.Chip);

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Chip:");
        foreach (var value in ChipStack.Values)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(Money(value), configuration.Chip == value))
            {
                configuration.Chip = (int)value;
                configuration.Save();
            }
        }
        ImGui.SameLine(0, 20 * ImGuiHelpers.GlobalScale);
        if (Button("Undo", table.CanUndo))
            table.Undo();
        ImGui.SameLine();
        if (Button("Clear", table.CanBet && table.Bets.Count > 0))
            table.Clear();
        ImGui.SameLine();
        if (Button("Repeat", table.CanRepeat))
            table.Repeat();

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"On the table: {Money(table.OnTable)}     Chips left: {Money(table.Free)}");
        if (table.Ready && table is { Free: 0, OnTable: 0 })
            ImGui.TextColored(Warning, "You are out of chips. Close the table and open a new one to get 10,000 again.");

        if (Button("Spin", table.CanSpin))
            table.Spin();
        ImGui.SameLine(0, 20 * ImGuiHelpers.GlobalScale);
        if (Button("Move it in front of me", table.CanSpin && WorldTables.Allowed) && FindSpot() is { } spot)
            table.Move(spot);
        ImGui.SameLine();
        if (ImGui.Button("Close table"))
            table.Close();
        if (problem != null)
        {
            ImGui.SameLine();
            ImGui.TextColored(Warning, problem);
        }
    }

    private static bool Button(string text, bool enabled)
    {
        ImGui.BeginDisabled(!enabled);
        var pressed = ImGui.Button(text);
        ImGui.EndDisabled();
        return pressed;
    }

    private static void DrawStatus(RouletteTable table, RouletteGame game)
    {
        switch (game.Phase)
        {
            case Phase.Closing:
                ImGui.TextColored(Gold, $"Last bets! {Math.Ceiling(Math.Max(0, RouletteTable.ClosingTime - (RouletteTable.Now - game.PhaseBegan)))}");
                return;
            case Phase.Rolling:
                ImGui.TextColored(Gold, "No more bets. The ball is rolling...");
                return;
        }
        if (table.Outcome is not var (number, net))
        {
            ImGui.TextColored(Gold, "Place your bets: click the field, then press Spin.");
            return;
        }
        var (name, color) = ColorOf(number);
        ImGui.TextColored(color, $"{number}, {name}.");
        ImGui.SameLine();
        ImGui.TextUnformatted(net > 0 ? $"You won {Money(net)}." : net < 0 ? $"You lost {Money(-net)}." : "You neither won nor lost.");
        if (game.Phase != Phase.Open)
            return;
        ImGui.SameLine();
        ImGui.TextColored(Gold, "Place your bets.");
    }

    private static void DrawLast(RouletteGame game)
    {
        ImGui.TextUnformatted("Last:");
        foreach (var number in game.Last)
        {
            ImGui.SameLine();
            ImGui.TextColored(ColorOf(number).Color, $"{number}");
        }
    }

    private static (string Name, Vector4 Color) ColorOf(int number) =>
        number == 0 ? ("green", Green) : RouletteLayout.IsRed(number) ? ("red", Red) : ("black", Light);
}
