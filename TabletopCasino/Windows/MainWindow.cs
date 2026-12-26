using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace TabletopCasino.Windows;

public sealed class MainWindow : Window
{
    private readonly Plugin plugin;

    // What stands after ### is the window's fixed id: the title can change without losing its place on screen
    public MainWindow(Plugin plugin) : base("Tabletop Casino###TabletopCasinoMain")
    {
        this.plugin = plugin;
        Size = new Vector2(400, 300);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() => ImGui.TextWrapped("Roulette and blackjack with other players at 3D tables.");
}
