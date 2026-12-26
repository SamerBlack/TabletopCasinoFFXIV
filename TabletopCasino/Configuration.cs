using System;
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

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
