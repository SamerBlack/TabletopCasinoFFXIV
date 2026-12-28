using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Group;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using TabletopCasino.Core;

namespace TabletopCasino.World;

// Where the player is, read from the game. Adapted from Tabletop Chess.
public static class Surroundings
{
    private const double LookEvery = 0.5; // seconds

    private static readonly Dictionary<string, string> Ids = [];
    private static readonly Dictionary<string, string> Names = []; // by id, of everyone seen since the last change of zone
    private static readonly HashSet<string> Here = [];
    private static double lookedAt;

    // The plugin does nothing at all in PvP, or in a recording of a duty, where nobody is really there
    public static bool Allowed =>
        Plugin.ClientState is { IsLoggedIn: true, IsPvP: false } && !Plugin.Condition.Any(
            ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.DutyRecorderPlayback);

    private static bool InDuty => Plugin.Condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95);

    public static string IdOf(IPlayerCharacter player)
    {
        var (name, world) = (player.Name.TextValue, player.HomeWorld.Value.Name.ToString());
        if (Ids.TryGetValue($"{name}@{world}", out var id))
            return id;
        if (Ids.Count > 2000)
            Ids.Clear();
        return Ids[$"{name}@{world}"] = Scramble.Player(name, world);
    }

    // Who is in sight. Call every frame.
    public static void Look()
    {
        if (CasinoTable.Now - lookedAt < LookEvery)
            return;
        lookedAt = CasinoTable.Now;
        Here.Clear();
        foreach (var player in Plugin.ObjectTable.OfType<IPlayerCharacter>())
        {
            var id = IdOf(player);
            Here.Add(id);
            Names[id] = player.Name.TextValue;
        }
    }

    public static bool InSight(string id) => Here.Contains(id);
    public static string? NameOf(string id) => Names.GetValueOrDefault(id);

    public static void Forget()
    {
        Here.Clear();
        Names.Clear();
    }

    // Two players get the same answer exactly when they can see each other. In duties only the own party does.
    public static unsafe string Place(IPlayerCharacter me)
    {
        if (InDuty)
            return Scramble.Duty(Plugin.ClientState.TerritoryType, GroupManager.Instance()->MainGroup.PartyId, IdOf(me));
        var housing = HousingManager.Instance();
        string area;
        if (housing->IsInside())
            area = $"house {housing->GetCurrentIndoorHouseId().Id}";
        else if (housing->GetCurrentWard() is >= 0 and var ward)
            area = $"ward {ward}";
        else
            area = $"copy {Plugin.ClientState.Instance}";
        return Scramble.Place(me.CurrentWorld.RowId, Plugin.ClientState.TerritoryType, area);
    }

    // Room for a table in front of the player
    public static Spot FindSpot(IPlayerCharacter me, bool blackjack) => Placement.Find(me.Position, me.Rotation, Ground, Blocked, blackjack);

    private static float? Ground(Vector3 from, float reach) =>
        BGCollisionModule.RaycastMaterialFilter(from, -Vector3.UnitY, out var hit, reach) ? hit.Point.Y : null;

    private static bool Blocked(Vector3 from, Vector3 to)
    {
        var way = to - from;
        return BGCollisionModule.RaycastMaterialFilter(from, Vector3.Normalize(way), out _, way.Length());
    }
}
