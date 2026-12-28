using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using TerraFX.Interop.DirectX;

namespace TabletopCasino.World;

// Shows tables in the game world. After an error it stays off until the plugin is loaded again.
public sealed unsafe class WorldTables : IDisposable
{
    public Task<TableRenderer.Prepared> Prepared => prepared;
    private readonly Task<TableRenderer.Prepared> prepared = Task.Run(() => new TableRenderer.Prepared());
    private TableRenderer? renderer;
    private GameScene? scene;

    public List<PlacedTable> Tables { get; } = [];
    public bool Failed { get; private set; }

    public static bool Allowed =>
        Plugin.ClientState is { IsLoggedIn: true, IsPvP: false, IsGPosing: false } && !Plugin.Condition.Any(
            ConditionFlag.InCombat, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51,
            ConditionFlag.DutyRecorderPlayback,
            ConditionFlag.OccupiedInCutSceneEvent, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78);

    public void Draw()
    {
        if (Failed || Tables.Count == 0 || !Allowed || !prepared.IsCompleted)
            return;
        try
        {
            var device = (ID3D11Device*)Plugin.PluginInterface.UiBuilder.DeviceHandle;
            renderer ??= new TableRenderer(device, prepared.Result);
            scene ??= new GameScene(device);
            if (!scene.TryRead(true, true, out var input))
                return;
            var picture = renderer.Draw(input, Tables);
            var screen = ImGui.GetMainViewport();
            ImGui.GetBackgroundDrawList(screen).AddImage(new ImTextureID(picture), screen.Pos, screen.Pos + screen.Size);
        }
        catch (Exception e)
        {
            Failed = true;
            Plugin.Log.Error(e, "The 3D table could not be drawn, so it is off until the plugin is loaded again.");
        }
    }

    public void Dispose()
    {
        renderer?.Dispose();
        scene?.Dispose();
    }
}
