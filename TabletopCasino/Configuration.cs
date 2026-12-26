using System;
using Dalamud.Configuration;

namespace TabletopCasino;

// Saved with Newtonsoft: a computed property added here needs [JsonIgnore]
[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
