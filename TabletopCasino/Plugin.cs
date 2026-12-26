using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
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
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/casino";

    public Configuration Configuration { get; }
    public WorldTables World { get; } = new();
    public ShownTable Table { get; } = new();

    private readonly WindowSystem windows = new("TabletopCasino");
    private readonly MainWindow mainWindow;

    public Plugin()
    {
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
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
        Table.Update();
        World.Tables.Clear();
        if (Table.Now is { } table)
            World.Tables.Add(table);
    }

    private void DrawWindows()
    {
        if (!GameGui.GameUiHidden)
            windows.Draw();
    }

    private void OnTerritoryChanged(uint territory) => Table.Clear();

    private void OnLogout(int type, int code) => Table.Clear();

    // Undo everything the constructor did, or it keeps running after the add-on is switched off
    public void Dispose()
    {
        ClientState.Logout -= OnLogout;
        ClientState.TerritoryChanged -= OnTerritoryChanged;
        Framework.Update -= OnUpdate;
        PluginInterface.UiBuilder.OpenMainUi -= mainWindow.Toggle;
        PluginInterface.UiBuilder.Draw -= DrawWindows;
        PluginInterface.UiBuilder.Draw -= World.Draw;
        CommandManager.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
        // Between frames, so the picture isn't taken away while it is being shown
        Framework.RunOnFrameworkThread(World.Dispose).Wait(TimeSpan.FromSeconds(2));
    }
}
