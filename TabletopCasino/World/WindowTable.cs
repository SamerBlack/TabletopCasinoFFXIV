using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Dalamud.Bindings.ImGui;
using TabletopCasino.Core;
using TerraFX.Interop.DirectX;

namespace TabletopCasino.World;

// The window's picture of the table I sit at: the same table as in the world, from above and always in daylight
public sealed unsafe class WindowTable(Task<TableRenderer.Prepared> prepared) : IDisposable
{
    // shortcut: a second renderer, about 100 MB of graphics memory. Share models and prints when that is too much.
    private TableRenderer? renderer;
    private ID3D11ShaderResourceView* chips;
    private bool failed;

    public readonly record struct Pictures(ImTextureID Table, ImTextureID Chips);

    // Null when there is no picture (yet). Valid until the next call.
    public Pictures? Draw(CasinoGame game, IReadOnlyList<ChipStack> stacks, IReadOnlyList<CardPose> cards, TopView view, int width, int height)
    {
        if (failed || !prepared.IsCompleted)
            return null;
        try
        {
            if (renderer == null)
            {
                renderer = new TableRenderer((ID3D11Device*)Plugin.PluginInterface.UiBuilder.DeviceHandle, prepared.Result);
                renderer.Draw(TopView.Chips.Scene(TopView.ChipsWide, TopView.ChipsHigh), [TopView.OneOfEach()]);
                chips = renderer.Keep();
            }
            BallSpot? ball = game.Spin is { } spin ? WheelSpin.At(CasinoTable.Now - spin.Start, spin.Result) : null;
            var table = renderer.Draw(view.Scene(width, height), [new PlacedTable(Vector3.Zero, 0, ball, Chips: stacks, HighRoller: game.HighRoller, Blackjack: game.Blackjack, Cards: cards)]);
            return new Pictures(new ImTextureID(table), new ImTextureID(chips));
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log.Error(e, "The table could not be drawn in the window, so it shows a simple one.");
            return null;
        }
    }

    public void Dispose() => renderer?.Dispose();
}
