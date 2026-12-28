using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TabletopCasino.Core;

// The recordings in the Sounds folder. A missing sound still has the original fallback.
public sealed class SoundFiles
{
    public const string Roll = "ball-roll", Tick = "ball-tick", Bounce = "ball-bounce", Rest = "ball-rest";

    private static readonly Dictionary<CasinoSound, string> Names = new()
    {
        [CasinoSound.ChipOnCloth] = "chip-on-cloth", [CasinoSound.ChipOnChip] = "chip-on-chip", [CasinoSound.ChipUp] = "chip-up", [CasinoSound.Sweep] = "sweep",
        [CasinoSound.Payout] = "payout", [CasinoSound.Win] = "win", [CasinoSound.Bell] = "bell", [CasinoSound.Knock] = "knock",
        [CasinoSound.CardSlide] = "card-slide", [CasinoSound.CardFlip] = "card-flip", [CasinoSound.YourTurn] = "your-turn",
    };

    // Remember the actual recording, separately for each sound. Spins can be prepared on different threads.
    private sealed class Variations(float[][] takes)
    {
        private int last = -1;

        public float[] Next(Random random)
        {
            if (takes.Length == 1)
                return takes[0];
            lock (takes)
            {
                var pick = random.Next(last < 0 ? takes.Length : takes.Length - 1);
                if (last >= 0 && pick >= last)
                    pick++;
                last = pick;
                return takes[pick];
            }
        }
    }

    private readonly Dictionary<string, Variations> sounds = [];

    private SoundFiles() { }

    public List<string> Broken { get; } = [];

    public static SoundFiles Read(string folder)
    {
        var files = new SoundFiles();
        var read = new List<(string Name, float[] Samples)>();
        var byName = Names.ToDictionary(pair => pair.Value, pair => (CasinoSound?)pair.Key);
        var paths = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        foreach (var path in paths.Where(p => Path.GetExtension(p).ToLowerInvariant() is ".wav" or ".mp3" or ".flac" or ".m4a").Order())
            try
            {
                // "chip-up-2" is another "chip-up"
                var name = Path.GetFileNameWithoutExtension(path).TrimEnd("0123456789".ToCharArray()).TrimEnd('-');
                read.Add((name, Tidy(AudioFile.Read(path), name == Roll, byName.GetValueOrDefault(name))));
            }
            catch (Exception)
            {
                files.Broken.Add(Path.GetFileName(path));
            }
        var groups = read.ToLookup(r => r.Name, r => r.Samples);
        foreach (var (sound, name) in Names)
        {
            var takes = groups[name].ToArray();
            if (takes.Length == 0)
                takes = Enumerable.Range(0, SoundMaker.Takes).Select(i => SoundMaker.Make(sound, i)).ToArray();
            files.sounds[name] = new Variations(takes);
        }
        foreach (var name in new[] { Roll, Tick, Bounce, Rest })
            if (groups.Contains(name))
                files.sounds[name] = new Variations(groups[name].ToArray());
        return files;
    }

    public float[] Next(CasinoSound sound) => sounds[Names[sound]].Next(Random.Shared);

    public float[]? Any(string name, Random random) => sounds.GetValueOrDefault(name)?.Next(random);

    // Preserve the loop boundary and the very quiet brush before a chip pickup.
    private static float[] Tidy(float[] samples, bool loop, CasinoSound? sound)
    {
        var most = samples.Max(MathF.Abs);
        if (most < 0.001f)
            throw new InvalidDataException("silent");
        var start = loop ? 0 : Math.Max(0, Array.FindIndex(samples, s => MathF.Abs(s) > most * 0.001f) - SoundMaker.Rate / 1000);
        if (start > SoundMaker.Rate / 50)
            samples = samples[start..];
        var gain = (sound is { } cue ? SoundMaker.LoudnessOf(cue) : 1f) / most;
        // The card set was balanced together. Limit the boost to 6 dB so a soft hiss or bell
        // doesn't become much louder than the short, sharp peak of a flip.
        if (sound is CasinoSound.CardSlide or CasinoSound.CardFlip or CasinoSound.YourTurn)
            gain = Math.Min(gain, 2f);
        for (var i = 0; i < samples.Length; i++)
            samples[i] *= gain;
        return samples;
    }
}
