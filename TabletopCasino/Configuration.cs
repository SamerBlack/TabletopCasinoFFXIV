using System;
using System.Collections.Generic;
using Dalamud.Configuration;
using TabletopCasino.Core;

namespace TabletopCasino;

// Saved with Newtonsoft: a computed property added here needs [JsonIgnore]
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    // The open table, so a crash doesn't lose it. Holds a key: never show or log it.
    public Seat? Seat { get; set; }

    public int Chip { get; set; } = 10; // the size chosen last
    public long GilChip { get; set; }
    public long HighRollerChip { get; set; }

    // For opening a table, as chosen last
    public bool OpenGil { get; set; }
    public int Low { get; set; } = 1000;
    public int High { get; set; } = 100_000;
    public bool HighRoller { get; set; }
    public int HighRollerLow { get; set; } = 10_000;
    public int HighRollerHigh { get; set; } = 1_000_000;
    public bool OthersCanWatch { get; set; } = true;

    public bool ShowTables { get; set; } = true; // other people's
    public bool ShowSigns { get; set; } = true;

    public bool Sounds { get; set; } = true;
    public float SoundVolume { get; set; } = 0.7f; // 0 to 1
    public bool OtherTableSounds { get; set; } = true;

    public List<Unpaid> Unpaid { get; set; } = [];

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
