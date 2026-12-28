using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    private string? agreed; // the table for which the player ticked that bets are on trust
    private readonly Dictionary<string, (long Total, int Amount)> amounts = []; // typed next to Paid, by player

    // What stands after ### is the window's fixed id: the title can change without losing its place on screen
    public MainWindow(Plugin plugin) : base("Tabletop Casino###TabletopCasinoRoulette")
    {
        this.plugin = plugin;
        Size = new Vector2(820, 640);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520, 300), MaximumSize = new Vector2(1600, 1200) };
    }

    private const int MostInWindow = 12; // chips on one spot. From above a tower would cover the table, and its worth is written there.

    // Black, brown and gold, like the high roller table
    private static readonly (ImGuiCol Part, int Color, float Opacity)[] Paints =
    [
        (ImGuiCol.WindowBg, 0x15110e, 0.97f), (ImGuiCol.PopupBg, 0x15110e, 0.98f), (ImGuiCol.TitleBg, 0x0d0b09, 1), (ImGuiCol.TitleBgActive, 0x2c2113, 1), (ImGuiCol.TitleBgCollapsed, 0x0d0b09, 0.8f),
        (ImGuiCol.Border, 0xd6b069, 0.40f), (ImGuiCol.Separator, 0xd6b069, 0.35f), (ImGuiCol.CheckMark, 0xf0cd80, 1), (ImGuiCol.SliderGrab, 0xd6b069, 1), (ImGuiCol.SliderGrabActive, 0xf0cd80, 1),
        (ImGuiCol.Button, 0x2e2418, 1), (ImGuiCol.ButtonHovered, 0x4d3b22, 1), (ImGuiCol.ButtonActive, 0x6e532c, 1),
        (ImGuiCol.FrameBg, 0x241c14, 1), (ImGuiCol.FrameBgHovered, 0x3a2d1c, 1), (ImGuiCol.FrameBgActive, 0x4d3b22, 1),
        (ImGuiCol.Header, 0x4d3b22, 1), (ImGuiCol.HeaderHovered, 0x5e4829, 1), (ImGuiCol.HeaderActive, 0x6e532c, 1),
        (ImGuiCol.Tab, 0x1f1811, 1), (ImGuiCol.TabHovered, 0x6e532c, 1), (ImGuiCol.TabActive, 0x4d3b22, 1),
    ];

    public override void PreDraw()
    {
        foreach (var (part, color, opacity) in Paints)
            ImGui.PushStyleColor(part, TableShapes.Rgb(color) with { W = opacity });
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 8 * ImGuiHelpers.GlobalScale);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 4 * ImGuiHelpers.GlobalScale);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
    }

    public override void PostDraw()
    {
        ImGui.PopStyleVar(4);
        ImGui.PopStyleColor(Paints.Length);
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
        if (!ImGui.BeginTabBar("tabs"))
            return;
        if (ImGui.BeginTabItem("Table"))
        {
            if (plugin.Table.Game is { } game)
                DrawTable(plugin.Table, game);
            else
                DrawStart(plugin.Table);
            ImGui.EndTabItem();
        }
        var unpaid = plugin.Configuration.Unpaid;
        if (ImGui.BeginTabItem(unpaid.Count > 0 ? $"Unpaid ({unpaid.Count})###unpaid" : "Unpaid###unpaid"))
        {
            DrawUnpaid(unpaid);
            ImGui.EndTabItem();
        }
        if (ImGui.BeginTabItem("Settings"))
        {
            DrawSettings(plugin.Configuration);
            ImGui.EndTabItem();
        }
        ImGui.EndTabBar();
    }

    private void DrawStart(CasinoTable table)
    {
        DrawConnection(table);
        if (table.State == LinkState.Online && table.Seat != null && !table.Elsewhere)
            ImGui.TextUnformatted("Going back to your table...");
        if (table is { Seat: not null, Elsewhere: true })
            ImGui.TextWrapped("Your seat is at a table in another place. It is kept for 5 minutes after you left. If you sit down here, you can't go back to it.");
        if ((problem ?? table.Notice) is { } text)
            ImGui.TextColored(Warning, text);

        Header("Open a table");
        DrawOpen(table);
        Header("Tables nearby");
        DrawNearby(table);
        if (!Practice)
            return;
        Header("Try it alone");
        ImGui.TextWrapped("Practice guests are pretend people, only on this PC. They open a gil table and play at it, so you can watch and ask for a seat. They take the game and the table that you chose above.");
        if (plugin.Guests.Count > 0)
            DrawGuestsLeave();
        else if (Button("Let practice guests open a table in front of me", table.CanOpen && WorldTables.Allowed) && FindSpot(plugin.Configuration.OpenBlackjack) is { } spot)
            plugin.Guests.Add(new PracticeGuest(BankName) { Opens = spot, HighRoller = plugin.Configuration.HighRoller, Blackjack = plugin.Configuration.OpenBlackjack });
        // The second one can only ask when the table is there
        if (plugin.Guests is [{ Table: { } open, Opens: not null }])
            plugin.Guests.Add(new PracticeGuest(GuestName) { Wants = open });
    }

    private const string BankName = "Practice bank", GuestName = "Practice guest";
    private static bool Practice => ServerAddress.IsThisPc;

    private void DrawGuestsLeave()
    {
        if (ImGui.Button("Send the practice guests away"))
            plugin.Guests.ForEach(g => g.Leave());
    }

    private static void Header(string text)
    {
        ImGui.Spacing();
        ImGui.TextColored(Gold, text);
        ImGui.Separator();
    }

    private void DrawOpen(CasinoTable table)
    {
        var configuration = plugin.Configuration;
        var changed = false;
        if (ImGui.RadioButton("Roulette", !configuration.OpenBlackjack))
            (configuration.OpenBlackjack, changed) = (false, true);
        ImGui.SameLine();
        if (ImGui.RadioButton("Blackjack", configuration.OpenBlackjack))
            (configuration.OpenBlackjack, changed) = (true, true);
        var blackjack = configuration.OpenBlackjack;
        if (ImGui.RadioButton("Play chips", !configuration.OpenGil))
            (configuration.OpenGil, changed) = (false, true);
        ImGui.SameLine();
        if (ImGui.RadioButton("Gil", configuration.OpenGil))
            (configuration.OpenGil, changed) = (true, true);
        var roller = configuration.HighRoller;
        if (ImGui.RadioButton("Classic table", !roller))
            (configuration.HighRoller, changed) = (false, true);
        ImGui.SameLine();
        if (ImGui.RadioButton("High roller table", roller))
            (configuration.HighRoller, changed) = (true, true);
        roller = configuration.HighRoller;
        var lows = CasinoGame.Lows(roller);
        var low = lows.Contains(configuration.Low) ? configuration.Low : lows[0];
        long[] limits = [CasinoGame.NoLimit, .. lows.Where(v => v >= low)];
        var limit = limits.Contains(configuration.Limit) ? configuration.Limit : CasinoGame.NoLimit;
        if (configuration.OpenGil)
        {
            if (Choose("Smallest chip", ref low, lows))
                (configuration.Low, changed) = (low, true);
            if (Choose("Most per player in one round", ref limit, limits))
                (configuration.Limit, changed) = (limit, true);
            ImGui.TextWrapped("You are the bank and don't bet.");
            if (limit == CasinoGame.NoLimit)
                ImGui.TextColored(Warning, blackjack
                    ? "Without a limit you could owe more gil than you have: with 1,000,000, a split and two doubles win 4,000,000."
                    : "Without a limit you could owe more gil than you have: 1,000,000 on one number wins 35,000,000.");
            else
                ImGui.TextWrapped($"With {CasinoGame.SeatsAt(blackjack)} players, the most you could lose in one round is {Money(CasinoGame.SeatsAt(blackjack) * (blackjack ? 4 : 35) * limit)} gil.");
            ImGui.TextColored(Warning, Trust);
        }
        else
            ImGui.TextWrapped($"For practice. Everyone starts with {Money(roller ? CasinoGame.HighRollerChips : CasinoGame.ClassicChips)} in chips, you play too, and nobody owes anything.");
        if (blackjack)
            ImGui.TextWrapped("Blackjack pays 3 to 2. The dealer stands on 17, and the server deals from six decks that are shuffled for every round.");
        if (roller)
            ImGui.TextWrapped("Midnight blue velvet, black lacquer and gold. The smallest chip is 25,000.");
        var watch = configuration.OthersCanWatch;
        if (ImGui.Checkbox("Others nearby can watch", ref watch))
            (configuration.OthersCanWatch, changed) = (watch, true);
        if (changed)
            configuration.Save();
        if (Button($"Open a {(blackjack ? "blackjack" : "roulette")} table in front of me", table.CanOpen && WorldTables.Allowed) && FindSpot(blackjack) is { } spot)
            table.Open(spot, configuration.OpenGil, low, limit, configuration.OthersCanWatch, roller, blackjack);
    }

    private const string Trust = "Bets are on trust. The add-on can't make anyone pay.";

    private static bool Choose(string label, ref long value, IEnumerable<long> values)
    {
        static string Name(long value) => value == CasinoGame.NoLimit ? "No limit" : Money(value);
        ImGui.SetNextItemWidth(130 * ImGuiHelpers.GlobalScale);
        if (!ImGui.BeginCombo(label, Name(value)))
            return false;
        var chosen = false;
        foreach (var option in values)
            if (ImGui.Selectable(Name(option), option == value))
                (value, chosen) = (option, true);
        ImGui.EndCombo();
        return chosen;
    }

    public static string Limits(long low, long high) => high == CasinoGame.NoLimit ? $"from {Money(low)}, no limit" : $"{Money(low)} to {Money(high)} per round";

    private void DrawNearby(CasinoTable table)
    {
        var none = true;
        foreach (var other in plugin.Nearby)
        {
            none = false;
            ImGui.PushID(other.Id);
            var here = plugin.IsHere(other.Host);
            ImGui.TextUnformatted($"{(here ? plugin.NameOf(other.Host) : null) ?? UnpaidList.NoName}: {Rules(other)}");
            ImGui.TextDisabled(other.Visible ? $"{other.Players.Count} of {other.Seats} seats taken. Others can watch." : "Only players can see the game.");
            if (table.Asking?.Table == other.Id)
                ImGui.TextColored(Gold, $"You asked for a seat. Waiting for an answer... {Math.Ceiling(Math.Max(0, table.Asking.Until - CasinoTable.Now))}");
            else if (!here)
                ImGui.TextDisabled("The host isn't here right now.");
            else
            {
                var trusts = agreed == other.Id;
                if (other.Gil && ImGui.Checkbox(Trust, ref trusts))
                    agreed = trusts ? other.Id : null;
                if (Button("Ask for a seat", table.CanOpen && table.Asking == null && (trusts || !other.Gil)))
                    table.Join(other.Id);
            }
            ImGui.Spacing();
            ImGui.PopID();
        }
        if (none)
            ImGui.TextDisabled("None at the moment.");
    }

    public static string Rules(CasinoGame game) => $"{(game.HighRoller ? "high roller " : "")}{(game.Blackjack ? "blackjack" : "roulette")} {(game.Gil ? $"for gil, {Limits(game.Low, game.High)}" : "with play chips")}";

    private void DrawUnpaid(List<Unpaid> unpaid)
    {
        ImGui.TextWrapped("What isn't settled yet, saved only on this PC. At an open table, settle it with Paid. The rest you cross off yourself.");
        ImGui.Spacing();
        if (unpaid.Count == 0)
            ImGui.TextDisabled("Nothing.");
        Unpaid? crossed = null;
        foreach (var (index, entry) in unpaid.Index())
        {
            ImGui.PushID(index);
            if (Button("Cross off", entry.Table != plugin.Table.Seat?.Table))
                crossed = entry;
            ImGui.SameLine();
            ImGui.TextColored(entry.Amount > 0 ? Green : Red, entry.Amount > 0 ? $"{entry.Name} owes you {Money(entry.Amount)} gil" : $"You owe {entry.Name} {Money(-entry.Amount)} gil");
            ImGui.SameLine();
            ImGui.TextDisabled(entry.When.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture));
            ImGui.PopID();
        }
        if (crossed == null)
            return;
        unpaid.Remove(crossed);
        plugin.Configuration.Save();
    }

    private void DrawSettings(Configuration configuration)
    {
        var (sounds, others, volume) = (configuration.Sounds, configuration.OtherTableSounds, configuration.SoundVolume * 100);
        if (ImGui.Checkbox("Sounds", ref sounds))
        {
            configuration.Sounds = sounds;
            configuration.Save();
        }
        ImGui.BeginDisabled(!sounds);
        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        if (ImGui.SliderFloat("Volume", ref volume, 0, 100, "%.0f%%"))
            configuration.SoundVolume = Math.Clamp(volume / 100, 0, 1);
        // Heard and saved once it is let go
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            configuration.Save();
            plugin.Sounds.Play(CasinoSound.ChipOnChip);
        }
        if (ImGui.Checkbox("Hear other people's tables", ref others))
        {
            configuration.OtherTableSounds = others;
            configuration.Save();
        }
        ImGui.EndDisabled();
        ImGui.TextDisabled("They also follow the game's own volume for sound effects.");
        ImGui.Separator();
        var (tables, signs) = (configuration.ShowTables, configuration.ShowSigns);
        if (ImGui.Checkbox("Show other people's tables in the world", ref tables))
        {
            configuration.ShowTables = tables;
            configuration.Save();
        }
        if (ImGui.Checkbox("Show signs above tables", ref signs))
        {
            configuration.ShowSigns = signs;
            configuration.Save();
        }
        if (!ServerAddress.CanPractice)
            return;
        ImGui.Separator();
        var practice = configuration.PracticeServer;
        // Not at a table: it is only on the server where it was opened
        ImGui.BeginDisabled(plugin.Table.Seat != null);
        if (ImGui.Checkbox("Use the practice server on this PC", ref practice))
        {
            configuration.PracticeServer = practice;
            configuration.Save();
        }
        ImGui.EndDisabled();
        ImGui.TextDisabled("Only you see this, because this copy runs from Dev Tools.");
    }

    private static void DrawConnection(CasinoTable table)
    {
        switch (table.State)
        {
            case LinkState.Offline when !Practice:
                ImGui.TextColored(Warning, "The server can't be reached. Trying again...");
                break;
            case LinkState.Offline:
                ImGui.TextColored(Warning, "The practice server isn't running.");
                ImGui.TextWrapped("Double-click \"Practice server\" in the folder TabletopCasinoFFXIV and leave its window open. This window connects by itself.");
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

    private Spot? FindSpot(bool blackjack)
    {
        var spot = Surroundings.FindSpot(Plugin.ObjectTable.LocalPlayer!, blackjack);
        problem = spot.Problem;
        return problem == null ? spot : null;
    }

    private void DrawTable(CasinoTable table, CasinoGame game)
    {
        if (!table.Ready)
            DrawConnection(table);
        else
            DrawStatus(table, game);
        if (game.Blackjack)
            ImGui.TextDisabled("Blackjack pays 3 to 2. The dealer stands on 17.");
        else
            DrawLast(game);

        // As large as fits, with room for the rows below
        var room = ImGui.GetContentRegionAvail();
        var accounts = Accounts(game).ToList();
        var requests = plugin.Requests.ToList();
        var rows = (table.Betting ? 5.0f : 1.4f) + accounts.Count + requests.Count + (game.Gil ? 1 : 0) + (Practice && table.IsHost ? 1 : 0);
        var width = MathF.Min(room.X, (room.Y - rows * ImGui.GetFrameHeightWithSpacing()) * TopView.Aspect);
        width = MathF.Max(width, 300 * ImGuiHelpers.GlobalScale);
        var configuration = plugin.Configuration;
        var values = ChipStack.Values(game);
        var chip = values.Contains(configuration.Chip) ? configuration.Chip : values[0];
        var stacks = ChipStack.Of(game, table.Seat!.Player, table.Bets, MostInWindow);
        var size = new Vector2(MathF.Floor(width), MathF.Floor(width / TopView.Aspect));
        var view = TopView.At(game.Phase, CasinoTable.Now - game.PhaseBegan, game.Blackjack);
        var cards = plugin.Cards;
        var pictures = plugin.WindowTable.Draw(game, stacks, cards?.Poses(CasinoTable.Now) ?? [], view, (int)size.X, (int)size.Y);
        // In the middle when there is room at the sides
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, MathF.Floor((room.X - size.X) / 2)));
        if (game.Blackjack)
        {
            if (BlackjackField.Draw(pictures, view, size, stacks, game, cards, table.Me?.Seat, table.Bets.GetValueOrDefault(BlackjackLayout.Spot), table.CanBet, chip) is { } away)
            {
                if (away)
                    table.Take(BlackjackLayout.Spot, chip);
                else
                    table.Place(BlackjackLayout.Spot, chip);
            }
        }
        else if (RouletteField.Draw(pictures, view, size, stacks, table.Bets, table.CanBet, chip, table.Me?.Seat ?? 0, game.Phase == Phase.Paying ? game.Last[0] : null, game.HighRoller) is var (bet, take))
        {
            if (take)
                table.Take(bet.Name, chip);
            else
                table.Place(bet.Name, chip);
        }

        if (table.Betting && game.Phase is Phase.Dealing or Phase.Playing or Phase.Dealer)
            DrawChoices(table, game);
        else if (table.Betting)
            DrawBetting(table, game, pictures, values, chip);
        foreach (var player in requests)
            DrawRequest(table, player);
        if (game.Gil)
            ImGui.TextColored(Warning, "Pay by trading in the game, then press Paid. " + Trust);
        foreach (var player in accounts)
            DrawAccount(table, game, player);

        if (table.IsHost)
        {
            // The one that matters is golden
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.80f, 0.60f, 0.25f, 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.93f, 0.74f, 0.36f, 1));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.68f, 0.49f, 0.18f, 1));
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.10f, 0.07f, 0.03f, 1));
            ImGui.BeginDisabled(game.Blackjack ? !table.CanDeal : !table.CanStart);
            if (ImGui.Button(game.Blackjack ? "DEAL" : "SPIN", new Vector2(110 * ImGuiHelpers.GlobalScale, 0)))
                table.Start();
            ImGui.EndDisabled();
            ImGui.PopStyleColor(4);
            ImGui.SameLine(0, 20 * ImGuiHelpers.GlobalScale);
            if (Button("Move it in front of me", table.CanStart && WorldTables.Allowed) && FindSpot(game.Blackjack) is { } spot)
                table.Move(spot);
            ImGui.SameLine();
        }
        DrawGoing(table, game);
        if (problem != null)
        {
            ImGui.SameLine();
            ImGui.TextColored(Warning, problem);
        }
        if (Practice && table.IsHost)
            DrawGuests(table, game);
    }

    private void DrawBetting(CasinoTable table, CasinoGame game, WindowTable.Pictures? pictures, IReadOnlyList<long> values, long chip)
    {
        var configuration = plugin.Configuration;
        if (RouletteField.ChipTray(pictures, values, chip, table.Free) is { } picked)
        {
            configuration.Chip = picked;
            configuration.Save();
            plugin.Sounds.Play(CasinoSound.ChipUp);
        }
        if (Button("Undo", table.CanUndo))
            table.Undo();
        ImGui.SameLine();
        if (Button("Clear", table.CanBet && table.Bets.Count > 0))
            table.Clear();
        ImGui.SameLine();
        if (Button("Repeat", table.CanRepeat))
            table.Repeat();
        ImGui.SameLine(0, 20 * ImGuiHelpers.GlobalScale);
        ImGui.TextUnformatted($"On the table: {Money(table.OnTable)}{(game.High == CasinoGame.NoLimit ? "" : $"     {(game.Gil ? "You can still bet" : "Chips left")}: {Money(table.Free)}")}");
        if (!game.Gil && table.Ready && table.OnTable == 0 && table.Free < game.Low)
            ImGui.TextColored(Warning, $"You are out of chips. {(table.IsHost ? "Close the table and open a new one" : "Leave and ask for a seat again")} to get {Money(game.StartChips)} again.");
    }

    // Hit, stand, double and split, where the chips are between rounds
    private static void DrawChoices(CasinoTable table, CasinoGame game)
    {
        var (choices, gap, height) = (table.Choices, ImGui.GetStyle().ItemSpacing.X, ImGui.GetFrameHeight());
        var mine = game.Turn is { } now && now.Player == table.Seat!.Player ? table.Me?.Hands?.ElementAtOrDefault(now.Hand) : null;
        var size = new Vector2(MathF.Min(170 * ImGuiHelpers.GlobalScale, (ImGui.GetContentRegionAvail().X - 3 * gap) / 4), height * 2.9f);
        var more = mine == null ? "" : $"{Pile.Short(Pile.Amount(mine.Bet))} more";
        ReadOnlySpan<(string Choice, string About, int Color)> buttons =
            [("hit", "one more card", 0x1f7a4a), ("stand", "no more cards", 0x9c2430), ("double", mine == null ? "one last card" : $"{more}, one card", 0xb0802c), ("split", mine == null ? "two hands" : $"{more}, two hands", 0x3c4fa8)];
        foreach (var (choice, about, color) in buttons)
        {
            if (choice != "hit")
                ImGui.SameLine();
            var (from, enabled) = (ImGui.GetCursorScreenPos(), choices.Contains(choice));
            Vector4 Shade(float by) => (TableShapes.Rgb(color) * by) with { W = 1 };
            ImGui.PushStyleColor(ImGuiCol.Button, Shade(1));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Shade(1.3f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, Shade(0.8f));
            ImGui.BeginDisabled(!enabled);
            if (ImGui.Button($"##{choice}", size))
                table.Act(choice);
            ImGui.EndDisabled();
            ImGui.PopStyleColor(3);
            var (list, middle, ink) = (ImGui.GetWindowDrawList(), from + size / 2, ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(0xfbf6e6) with { W = enabled ? 1 : 0.4f }));
            RouletteField.Text(list, middle - new Vector2(0, height * 0.42f), height * 1.05f, ink, choice.ToUpperInvariant());
            RouletteField.Text(list, middle + new Vector2(0, height * 0.72f), MathF.Min(ImGui.GetFontSize() * 0.85f, size.X * 0.11f), ink, about);
        }
        // How long there is to decide
        if (mine == null)
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled($"Your bet: {Money(table.Me!.Staked)}");
            return;
        }
        var left = Math.Clamp(CasinoTable.TurnTime - (CasinoTable.Now - game.PhaseBegan), 0, CasinoTable.TurnTime);
        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, left < 8 ? Red : Gold);
        ImGui.ProgressBar((float)(left / CasinoTable.TurnTime), new Vector2(size.X * 4 + gap * 3, height), "");
        ImGui.PopStyleColor();
        RouletteField.Text(ImGui.GetWindowDrawList(), (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2, ImGui.GetFontSize(), ImGui.ColorConvertFloat4ToU32(left < 8 ? Light : TableShapes.Rgb(0x1a1206)), $"{Math.Ceiling(left)}");
    }

    private void DrawRequest(CasinoTable table, string player)
    {
        ImGui.PushID(player);
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Gold, $"{Name(player)} asks for a seat.");
        ImGui.SameLine();
        if (Button("Accept", table.Ready))
            table.Answer(player, true);
        ImGui.SameLine();
        if (Button("Decline", table.Ready))
            table.Answer(player, false);
        ImGui.PopID();
    }

    // At a gil table, from out of sight the saved name is still known
    private string Name(string player) => plugin.NameOf(player) ?? plugin.Configuration.Unpaid.FirstOrDefault(u => u.Other == player)?.Name ?? UnpaidList.NoName;

    // The players this one has something to do with. A host sees everyone, also those who left with a total.
    private IEnumerable<string> Accounts(CasinoGame game)
    {
        if (!plugin.Table.IsHost)
            return game.Gil ? [plugin.Table.Seat!.Player] : [];
        return game.Players.Select(p => p.Player).Where(p => p != game.Host).Union(game.Owed.Where(o => o.Value != 0).Select(o => o.Key));
    }

    private void DrawAccount(CasinoTable table, CasinoGame game, string player)
    {
        ImGui.PushID(player);
        var other = Name(table.IsHost ? player : game.Host);
        var seat = game.Players.FirstOrDefault(p => p.Player == player);
        // What the other one owes me
        var total = game.Owed.GetValueOrDefault(player) * (table.IsHost ? -1 : 1);
        ImGui.AlignTextToFramePadding();
        if (seat != null)
        {
            ImGui.ColorButton("##color", RouletteField.Paint(seat.Seat), ImGuiColorEditFlags.NoTooltip, new Vector2(ImGui.GetTextLineHeight()));
            ImGui.SameLine();
        }
        if (!game.Gil)
            ImGui.TextUnformatted(other);
        else if (total == 0)
            ImGui.TextUnformatted($"{other}: even");
        else
            ImGui.TextColored(total > 0 ? Green : Red, total > 0 ? $"{other} owes you {Money(total)}" : $"You owe {other} {Money(-total)}");
        if (seat == null)
        {
            ImGui.SameLine();
            ImGui.TextDisabled("Not at the table. You can settle it here when they sit down again.");
        }
        else if (game.Gil)
            DrawPaid(table, game, player, other, total);
        if (table.IsHost && seat != null)
        {
            ImGui.SameLine(0, 20 * ImGuiHelpers.GlobalScale);
            if (Button("Remove", table.BetweenRounds))
                table.Remove(player);
        }
        ImGui.PopID();
    }

    private void DrawPaid(CasinoTable table, CasinoGame game, string player, string other, long total)
    {
        if (game.Claims.TryGetValue(player, out var claim))
        {
            ImGui.SameLine();
            if (claim.By == table.Seat!.Player)
            {
                ImGui.TextUnformatted($"Waiting for {other} to confirm {Money(claim.Amount)}.");
                ImGui.SameLine();
                if (Button("Take back", table.Ready))
                    table.Confirm(player, claim.Amount, false);
                return;
            }
            ImGui.TextColored(Gold, $"{other} says {Money(claim.Amount)} was paid. Is that right?");
            ImGui.SameLine();
            if (Button("Yes", table.Ready))
                table.Confirm(player, claim.Amount, true);
            ImGui.SameLine();
            if (Button("No", table.Ready))
                table.Confirm(player, claim.Amount, false);
            return;
        }
        if (total == 0)
            return;
        // All of it, until something else is typed
        var most = (int)Math.Min(Math.Abs(total), CasinoTable.MostAtOnce);
        var amount = amounts.TryGetValue(player, out var typed) && typed.Total == total ? typed.Amount : most;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(110 * ImGuiHelpers.GlobalScale);
        if (ImGui.InputInt("##amount", ref amount, 0, 0))
            amounts[player] = (total, amount = Math.Clamp(amount, 1, most));
        ImGui.SameLine();
        if (Button("Paid", table.Ready))
            table.Paid(player, amount);
    }

    private void DrawGoing(CasinoTable table, CasinoGame game)
    {
        var unsettled = game.Owed.Values.Any(o => o != 0);
        // Without a connection it is only forgotten here
        if (Button(table.IsHost ? "Close table" : "Leave", table.BetweenRounds || !table.Ready))
        {
            if (unsettled)
                ImGui.OpenPopup("unsettled");
            else
                Go(table);
        }
        if (!ImGui.BeginPopup("unsettled"))
            return;
        ImGui.TextUnformatted("Not everything is paid. It stays in your Unpaid list.");
        if (ImGui.Button(table.IsHost ? "Close it anyway" : "Leave anyway"))
        {
            Go(table);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button("Stay"))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private static void Go(CasinoTable table)
    {
        if (table.IsHost || !table.Ready)
            table.Close();
        else
            table.Leave();
    }

    private void DrawGuests(CasinoTable table, CasinoGame game)
    {
        if (Button("Let a practice guest ask for a seat", table.Ready && plugin.Guests.Count < 3))
            plugin.Guests.Add(new PracticeGuest($"{GuestName} {Enumerable.Range(1, 3).First(n => plugin.Guests.All(g => g.Name != $"{GuestName} {n}"))}") { Wants = game.Id });
        if (plugin.Guests.Count == 0)
            return;
        if (game.Gil)
        {
            ImGui.SameLine();
            if (ImGui.Button("Guests say they paid"))
                plugin.Guests.ForEach(g => g.SayPaid());
        }
        ImGui.SameLine();
        DrawGuestsLeave();
    }

    private static bool Button(string text, bool enabled)
    {
        ImGui.BeginDisabled(!enabled);
        var pressed = ImGui.Button(text);
        ImGui.EndDisabled();
        return pressed;
    }

    private static void DrawStatus(CasinoTable table, CasinoGame game)
    {
        switch (game.Phase)
        {
            case Phase.Closing:
                ImGui.TextColored(Gold, $"Last bets! {Math.Ceiling(Math.Max(0, CasinoTable.ClosingTime - (CasinoTable.Now - game.PhaseBegan)))}");
                return;
            case Phase.Rolling:
                ImGui.TextColored(Gold, "No more bets. The ball is rolling...");
                return;
            case Phase.Dealing:
                ImGui.TextColored(Gold, "No more bets. The cards are dealt...");
                return;
            case Phase.Playing when game.Turn is { } turn && game.Players.FirstOrDefault(p => p.Player == turn.Player) is { } playing:
                if (playing == table.Me)
                    ImGui.TextColored(Green, playing.Hands is { Count: > 1 } ? $"Your turn, {(turn.Hand == 0 ? "left" : "right")} hand." : "Your turn.");
                else
                {
                    ImGui.TextColored(Gold, "Another player decides:");
                    ImGui.SameLine();
                    ImGui.ColorButton("##turn", RouletteField.Paint(playing.Seat), ImGuiColorEditFlags.NoTooltip, new Vector2(ImGui.GetTextLineHeight()));
                }
                return;
            case Phase.Paying when table.Outcome == null:
                ImGui.TextColored(Gold, "The round is over.");
                return;
            case Phase.Playing or Phase.Dealer:
                ImGui.TextColored(Gold, "The dealer's turn...");
                return;
        }
        if (table.Outcome is not var (number, net))
        {
            ImGui.TextColored(Gold, table switch
            {
                { Betting: false } when game.Blackjack => "Wait for the bets, then press Deal.",
                { IsHost: true } when game.Blackjack => "Place your bet: click your golden circle, right-click takes a chip away. Then press Deal.",
                _ when game.Blackjack => "Place your bet: click your golden circle, right-click takes a chip away. The host starts.",
                { Betting: false } => "Wait for the bets, then press Spin.",
                { IsHost: true } => "Place your bets: click the field, right-click takes a chip away. Then press Spin.",
                _ => "Place your bets: click the field, right-click takes a chip away. The host spins the wheel.",
            });
            return;
        }
        if (number is { } ball)
        {
            var (name, color) = ColorOf(ball);
            ImGui.TextColored(color, $"{ball}, {name}.");
            ImGui.SameLine();
        }
        ImGui.TextUnformatted(net > 0 ? $"You won {Money(net)}." : net < 0 ? $"You lost {Money(-net)}." : "You neither won nor lost.");
        if (game.Phase != Phase.Open)
            return;
        ImGui.SameLine();
        ImGui.TextColored(Gold, table.Betting ? "Place your bets." : "Bets are open.");
    }

    private static void DrawLast(CasinoGame game)
    {
        ImGui.TextDisabled("Last numbers");
        var (list, height) = (ImGui.GetWindowDrawList(), ImGui.GetTextLineHeight());
        foreach (var number in game.Last)
        {
            ImGui.SameLine(0, height * 0.35f);
            var (from, wide) = (ImGui.GetCursorScreenPos(), new Vector2(height * 1.7f, height));
            var paint = number == 0 ? 0x0f7a45 : RouletteLayout.IsRed(number) ? 0xa3161b : 0x101013;
            list.AddRectFilled(from, from + wide, ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(paint)), height * 0.25f);
            list.AddRect(from, from + wide, ImGui.ColorConvertFloat4ToU32(Gold with { W = 0.7f }), height * 0.25f);
            list.AddText(from + (wide - ImGui.CalcTextSize($"{number}")) / 2, ImGui.ColorConvertFloat4ToU32(TableShapes.Rgb(0xf6f0de)), $"{number}");
            ImGui.Dummy(wide);
        }
    }

    public static (string Name, Vector4 Color) ColorOf(int number) =>
        number == 0 ? ("green", Green) : RouletteLayout.IsRed(number) ? ("red", Red) : ("black", Light);
}
