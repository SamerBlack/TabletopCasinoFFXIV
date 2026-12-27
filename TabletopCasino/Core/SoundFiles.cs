using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TabletopCasino.Core;

// The recordings in the Sounds folder, by name. art/sounds.md says which there can be. Without one, SoundMaker makes the sound itself.
public sealed class SoundFiles
{
    public const string Roll = "ball-roll", Tick = "ball-tick", Bounce = "ball-bounce", Rest = "ball-rest";

    private static readonly Dictionary<CasinoSound, string> Names = new()
    {
        [CasinoSound.ChipOnCloth] = "chip-on-cloth", [CasinoSound.ChipOnChip] = "chip-on-chip", [CasinoSound.ChipUp] = "chip-up", [CasinoSound.Sweep] = "sweep",
        [CasinoSound.Payout] = "payout", [CasinoSound.Win] = "win", [CasinoSound.Bell] = "bell", [CasinoSound.Knock] = "knock",
    };

    private readonly Dictionary<string, float[][]> sounds = [];

    public List<string> Broken { get; } = [];

    public static SoundFiles Read(string folder)
    {
        var files = new SoundFiles();
        if (!Directory.Exists(folder))
            return files;
        var read = new List<(string Name, float[] Samples)>();
        foreach (var path in Directory.GetFiles(folder).Where(p => Path.GetExtension(p).ToLowerInvariant() is ".wav" or ".mp3" or ".flac" or ".m4a").Order())
            try
            {
                // "chip-up-2" is another "chip-up"
                read.Add((Path.GetFileNameWithoutExtension(path).TrimEnd("0123456789".ToCharArray()).TrimEnd('-'), Tidy(AudioFile.Read(path))));
            }
            catch (Exception)
            {
                files.Broken.Add(Path.GetFileName(path));
            }
        foreach (var same in read.GroupBy(r => r.Name))
            files.sounds[same.Key] = same.Select(r => r.Samples).ToArray();
        return files;
    }

    public float[]? Any(string name, Random random) => sounds.TryGetValue(name, out var all) ? all[random.Next(all.Length)] : null;

    public float[]? Take(CasinoSound sound, int take) => sounds.TryGetValue(Names[sound], out var all) ? all[take % all.Length] : null;

    // Starts at the first sound, so it is heard at the right moment, and its loudest moment is 1
    private static float[] Tidy(float[] samples)
    {
        var most = samples.Max(MathF.Abs);
        if (most < 0.001f)
            throw new InvalidDataException("silent");
        var start = Math.Max(0, Array.FindIndex(samples, s => MathF.Abs(s) > most * 0.03f) - 44);
        return samples[start..].Select(s => s / most).ToArray();
    }
}
