using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using TabletopCasino.Core;
using TabletopCasino.Windows;
using TabletopCasino.World;

namespace TabletopCasino;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/casino";

    public Configuration Configuration { get; }
    public WorldTables World { get; } = new();
    public WindowTable WindowTable { get; }
    public CasinoTable Table { get; }
    public WorldSounds Sounds { get; }
    // Pretend people, only on the practice server
    public List<PracticeGuest> Guests { get; } = [];

    private const float TablesReach = 60; // yalms
    private const int MostTables = 6; // of others, drawn at once

    private readonly Dictionary<string, ShownTable> shown = []; // by the table's id
    private readonly HashSet<string> asked = []; // whose requests opened the window already
    private CasinoGame? noted; // the newest state that the unpaid list knows
    private string? place;

    private readonly WindowSystem windows = new("TabletopCasino");
    private readonly MainWindow mainWindow;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        ServerAddress.CanPractice = PluginInterface.IsDev;
        WindowTable = new WindowTable(World.Prepared);
        Table = new CasinoTable(Configuration.Seat);
        Sounds = new WorldSounds(Configuration, Path.Combine(PluginInterface.AssemblyLocation.DirectoryName!, "Sounds"));
        Table.SeatChanged += () =>
        {
            Configuration.Seat = Table.Seat;
            Configuration.Save();
        };
        mainWindow = new MainWindow(this);
        windows.AddWindow(mainWindow);
        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand) { HelpMessage = "Opens Tabletop Casino." });
        // The table is part of the world, so it stays when the player hides the game's menus
        PluginInterface.UiBuilder.DisableUserUiHide = true;
        PluginInterface.UiBuilder.Draw += World.Draw;
        PluginInterface.UiBuilder.Draw += DrawWindows;
        PluginInterface.UiBuilder.OpenMainUi += mainWindow.Toggle;
        Framework.Update += OnUpdate;
        ClientState.TerritoryChanged += OnTerritoryChanged;
        ClientState.Logout += OnLogout;
    }

    private void OnCommand(string command, string arguments) => mainWindow.Toggle();

    private void OnUpdate(IFramework framework)
    {
        var practice = ServerAddress.CanPractice && Configuration.PracticeServer;
        if (practice != ServerAddress.IsThisPc)
            RemoveGuests();
        ServerAddress.IsThisPc = practice;
        // Only connected while there is something to do
        var show = Configuration.ShowTables || mainWindow.IsOpen || Table.Asking != null;
        if (Surroundings.Allowed && ObjectTable.LocalPlayer is { } me && (show || Table.Seat != null))
        {
            Surroundings.Look();
            var here = Surroundings.Place(me);
            if (here != place)
                RemoveGuests();
            place = here;
            Table.Connect(ServerAddress.Current, here, Surroundings.IdOf(me), show);
            foreach (var guest in Guests)
                guest.Update(ServerAddress.Current, here);
            foreach (var guest in Guests.Where(g => g.Done).ToList())
            {
                guest.Dispose();
                Guests.Remove(guest);
            }
        }
        else
        {
            Table.Disconnect();
            RemoveGuests();
        }
        Table.Update();
        NoteUnpaid();
        OpenForRequests();
        ShowTables();
        Sounds.Update(shown.Values, Table.Game?.Id, Table.Seat?.Player ?? "");
    }

    private void NoteUnpaid()
    {
        if (Table.Game is not { } game || Table.Seat is not { } seat || ReferenceEquals(game, noted))
            return;
        noted = game;
        if (UnpaidList.Update(Configuration.Unpaid, game, seat.Player, NameOf, DateTime.Now))
            Configuration.Save();
    }

    private void OpenForRequests()
    {
        var requests = Requests.ToList();
        asked.IntersectWith(requests);
        foreach (var player in requests)
            if (asked.Add(player))
            {
                mainWindow.IsOpen = true;
                Sounds.Play(CasinoSound.Knock);
            }
    }

    private void ShowTables()
    {
        var tables = new Dictionary<string, CasinoGame>();
        if (Configuration.ShowTables)
            foreach (var other in Nearby.Where(t => t.Visible).Take(MostTables))
                tables[other.Id] = other;
        if (Table.Game is { } mine)
            tables[mine.Id] = mine;
        foreach (var id in tables.Keys)
            shown.TryAdd(id, new ShownTable());
        World.Tables.Clear();
        foreach (var (id, table) in shown.ToList())
        {
            table.Update(tables.GetValueOrDefault(id), Table.Game?.Id == id ? Table.Seat?.Player ?? "" : "", Table.Bets);
            if (table.Now is { } placed)
                World.Tables.Add(placed);
            else
                shown.Remove(id);
        }
    }

    // The cards on my table as they are shown at this moment
    public MovingCards? Cards => Table.Game is { } game ? shown.GetValueOrDefault(game.Id)?.Cards : null;

    // Other people's tables, the nearest first
    public IEnumerable<CasinoGame> Nearby => ObjectTable.LocalPlayer is not { } me ? [] :
        Table.Others.Values.Where(t => Vector3.Distance(t.Position, me.Position) < TablesReach).OrderBy(t => Vector3.Distance(t.Position, me.Position));

    // Who asks for a seat at my table. Someone who isn't really here is left out: they may pretend to be somebody else.
    public IEnumerable<string> Requests => Table.Game?.Asks.Where(IsHere) ?? [];

    public bool IsHere(string id) => Surroundings.InSight(id) || Guests.Any(g => g.Id == id);
    public string? NameOf(string id) => Guests.FirstOrDefault(g => g.Id == id)?.Name ?? Surroundings.NameOf(id);

    private void RemoveGuests()
    {
        Guests.ForEach(g => g.Dispose());
        Guests.Clear();
    }

    private void DrawWindows()
    {
        if (GameGui.GameUiHidden)
            return;
        if (Configuration.ShowSigns && WorldTables.Allowed)
            TableSigns.Draw(shown.Values, NameOf);
        windows.Draw();
    }

    private void OnTerritoryChanged(uint territory) => ForgetPlace();

    private void OnLogout(int type, int code) => ForgetPlace();

    private void ForgetPlace()
    {
        shown.Clear();
        Surroundings.Forget();
    }

    // Undo everything the constructor did, or it keeps running after the add-on is switched off
    public void Dispose()
    {
        ClientState.Logout -= OnLogout;
        ClientState.TerritoryChanged -= OnTerritoryChanged;
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= DrawWindows;
        PluginInterface.UiBuilder.Draw -= World.Draw;
        RemoveGuests();
        Table.Dispose();
        Sounds.Dispose();
        CommandManager.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
        // Between frames, so the picture isn't taken away while it is being shown
        Framework.RunOnFrameworkThread(() =>
        {
            WindowTable.Dispose();
            World.Dispose();
        }).Wait(TimeSpan.FromSeconds(2));
    }
}
