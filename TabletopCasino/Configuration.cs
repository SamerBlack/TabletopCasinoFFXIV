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

    public long Chip { get; set; } = 1000; // the one chosen last

    // For opening a table, as chosen last
    public bool OpenBlackjack { get; set; }
    public bool OpenGil { get; set; }
    public long Low { get; set; } = 1000;
    public long Limit { get; set; } = CasinoGame.NoLimit; // the most one player may bet in a round
    public bool HighRoller { get; set; }
    public bool OthersCanWatch { get; set; } = true;

    public bool ShowTables { get; set; } = true; // other people's
    public bool ShowSigns { get; set; } = true;

    public bool Sounds { get; set; } = true;
    public float SoundVolume { get; set; } = 0.7f; // 0 to 1
    public bool OtherTableSounds { get; set; } = true;

    public bool PracticeServer { get; set; } // only used by the copy under Dev Tools

    public List<Unpaid> Unpaid { get; set; } = [];

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
