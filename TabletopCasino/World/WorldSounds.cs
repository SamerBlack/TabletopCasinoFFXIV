using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Dalamud.Game.Config;
using TabletopCasino.Core;

namespace TabletopCasino.World;

// Lets tables be heard from where they stand, as loud as the game's own sound effects
public sealed partial class WorldSounds(Configuration configuration, string folder) : IDisposable
{
    private const float WhilePlaying = 0.45f; // other tables, while this player sits at one
    private const float Own = 0.55f; // at least, for what this player does at their own table
    private const double LookEvery = 0.5; // seconds

    // A ball that rolls at one table. Start tells one spin from the next.
    private sealed record Rolling(string Table, double Start);

    private sealed class Heard
    {
        public required RouletteGame Game;
        public required IReadOnlyList<ChipStack> Chips;
        public Rolling? Spin;
    }

    private readonly Mixer mixer = new();
    private Speakers? speakers;
    private readonly Dictionary<string, Heard> tables = [];
    private readonly Task<SoundFiles> files = Task.Run(() => ReadFiles(folder));
    private Task<float[][][]>? making;
    private int last;
    private float gameVolume;
    private double looked;

    private float Volume => configuration.Sounds ? configuration.SoundVolume * gameVolume : 0;

    private static SoundFiles ReadFiles(string folder)
    {
        var files = SoundFiles.Read(folder);
        foreach (var name in files.Broken)
            Plugin.Log.Warning($"Can't read the sound {name}");
        return files;
    }

    private Task<float[][][]> Library => making ??= files.ContinueWith(read =>
        Enum.GetValues<CasinoSound>().Select(sound => Enumerable.Range(0, SoundMaker.Takes).Select(take => SoundMaker.Make(sound, take, read.Result)).ToArray()).ToArray());

    // Call every frame. mine: the table where this player sits
    public void Update(IEnumerable<ShownTable> shown, string? mine, string me)
    {
        LookAtGame();
        _ = Library; // so that it is ready in time
        var here = new HashSet<string>();
        if (WorldTables.Allowed && Plugin.ObjectTable.LocalPlayer is { } player)
            foreach (var table in shown)
            {
                if (table.Game is not { } game || (game.Id != mine && !configuration.OtherTableSounds))
                    continue;
                here.Add(game.Id);
                Listen(game, table.Chips, player.Position, mine, me);
            }
        foreach (var gone in tables.Keys.Where(id => !here.Contains(id)).ToList())
        {
            tables.Remove(gone);
            mixer.Stop(key => key is Rolling rolling && rolling.Table == gone);
        }
    }

    private void Listen(RouletteGame game, IReadOnlyList<ChipStack> chips, Vector3 player, string? mine, string me)
    {
        var loud = Volume * TableSounds.LoudAt(Vector3.Distance(player, game.Position));
        if (game.Id == mine)
            loud = MathF.Max(loud, Own * Volume);
        else if (mine != null)
            loud *= WhilePlaying;

        if (!tables.TryGetValue(game.Id, out var heard))
            tables[game.Id] = heard = new Heard { Game = game, Chips = chips };
        else
            foreach (var cue in TableSounds.Heard((heard.Game, heard.Chips), game, chips, game.Id == mine ? me : ""))
                Play(cue.Sound, loud, SideOf(At(game, cue.X, cue.Z)), cue.Wait);
        (heard.Game, heard.Chips) = (game, chips);

        if (game.Spin is not { } spin || RouletteTable.Now - spin.Start > WheelSpin.Stop)
            return;
        var side = SideOf(At(game, RouletteLayout.WheelX, 0));
        var rolling = new Rolling(game.Id, spin.Start);
        if (heard.Spin == rolling)
        {
            mixer.Move(rolling, loud, side);
            return;
        }
        heard.Spin = rolling;
        // Made for this one spin, in a moment. It then starts as far in as the ball is.
        Task.Run(() =>
        {
            var samples = SoundMaker.Spin(spin.Result, (int)(spin.Start * 1000), files.Result);
            mixer.Play(samples, loud, side, RouletteTable.Now - spin.Start, rolling);
            Wake();
        });
    }

    // For this player alone, from no place in particular
    public void Play(CasinoSound sound) => Play(sound, Volume, 0);

    private void Play(CasinoSound sound, float loud, float side, double wait = 0)
    {
        if (loud <= 0.001f || !Library.IsCompletedSuccessfully)
            return;
        // Never the same take twice in a row
        last = (last + Random.Shared.Next(1, SoundMaker.Takes)) % SoundMaker.Takes;
        mixer.Play(Library.Result[(int)sound][last], loud, side, -wait);
        Wake();
    }

    private void Wake()
    {
        lock (mixer)
        {
            if (disposed)
                return;
            speakers ??= new Speakers(mixer);
            speakers.Wake();
        }
    }

    private static Vector3 At(RouletteGame game, float x, float z) =>
        game.Position + Vector3.Transform(new Vector3(x, RouletteLayout.TopY, z), Matrix4x4.CreateRotationY(game.Rotation));

    // Left or right, from where it is on the screen
    private static float SideOf(Vector3 at)
    {
        if (!Plugin.GameGui.WorldToScreen(at, out var on))
            return 0;
        var screen = Dalamud.Interface.Utility.ImGuiHelpers.MainViewport;
        return Math.Clamp((on.X - screen.Pos.X) / screen.Size.X * 2 - 1, -1, 1) * 0.7f;
    }

    // Quiet when the game is quiet: its master volume, its sound effects, and when its window isn't in front
    private void LookAtGame()
    {
        if (RouletteTable.Now - looked < LookEvery)
            return;
        looked = RouletteTable.Now;
        var system = Plugin.GameConfig.System;
        uint Of(string name, uint usual) => system.TryGet(name, out uint value) ? value : usual;
        bool On(string name) => Of(name, 0) != 0;
        var muted = On(nameof(SystemConfigOption.IsSndMaster)) || On(nameof(SystemConfigOption.IsSndSe))
                    || (!InFront() && !(On(nameof(SystemConfigOption.IsSoundAlways)) && On(nameof(SystemConfigOption.IsSoundSeAlways))));
        gameVolume = muted ? 0 : Math.Min(Of(nameof(SystemConfigOption.SoundMaster), 100), 100) * Math.Min(Of(nameof(SystemConfigOption.SoundSe), 100), 100) / 10_000f;
    }

    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    private static bool InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var process);
        return process == Environment.ProcessId;
    }

    private bool disposed;

    public void Dispose()
    {
        lock (mixer)
            disposed = true;
        speakers?.Dispose();
    }
}
