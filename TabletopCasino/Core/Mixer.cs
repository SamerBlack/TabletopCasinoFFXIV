using System;
using System.Collections.Generic;

namespace TabletopCasino.Core;

// Puts any number of sounds together for two speakers. Can be used from several threads.
public sealed class Mixer
{
    private sealed class Voice
    {
        public required float[] Samples;
        public required int At; // less than 0: still waiting
        public required object? Key;
        public required (float Left, float Right) Wanted, Now;
    }

    private const int Most = 40; // at the same time
    private readonly List<Voice> voices = [];

    // loud: 0 to 1. side: -1 is left, 1 is right. seconds: how far into the sound to start, or less than 0 to wait. key: to find it again
    public void Play(float[] samples, float loud, float side, double seconds = 0, object? key = null)
    {
        lock (voices)
            if (voices.Count < Most && (loud > 0 || key != null))
                voices.Add(new Voice { Samples = samples, At = (int)(seconds * SoundMaker.Rate), Key = key, Wanted = Gains(loud, side), Now = Gains(loud, side) });
    }

    // For a sound that goes on while the listener moves
    public void Move(object key, float loud, float side)
    {
        lock (voices)
            foreach (var voice in voices)
                if (key.Equals(voice.Key))
                    voice.Wanted = Gains(loud, side);
    }

    public void Stop(Predicate<object?> which)
    {
        lock (voices)
            voices.RemoveAll(v => which(v.Key));
    }

    public bool Busy
    {
        get
        {
            lock (voices)
                return voices.Count > 0;
        }
    }

    // The next moment, left and right by turns
    public void Fill(Span<short> output)
    {
        Span<float> sum = stackalloc float[output.Length];
        sum.Clear();
        lock (voices)
        {
            foreach (var voice in voices)
            {
                var (left, right) = voice.Now;
                // Gently, because a jump in loudness clicks
                var (toLeft, toRight) = ((voice.Wanted.Left - left) * 2 / output.Length, (voice.Wanted.Right - right) * 2 / output.Length);
                for (var i = 0; i < output.Length; i += 2, voice.At++, left += toLeft, right += toRight)
                {
                    if (voice.At < 0 || voice.At >= voice.Samples.Length)
                        continue;
                    sum[i] += voice.Samples[voice.At] * left;
                    sum[i + 1] += voice.Samples[voice.At] * right;
                }
                voice.Now = voice.Wanted;
            }
            voices.RemoveAll(v => v.At >= v.Samples.Length);
        }
        // Many at once get squeezed instead of crackling
        for (var i = 0; i < output.Length; i++)
            output[i] = (short)(32000 * MathF.Tanh(sum[i]));
    }

    private static (float, float) Gains(float loud, float side)
    {
        var (sin, cos) = MathF.SinCos((Math.Clamp(side, -1, 1) + 1) * MathF.PI / 4);
        return (loud * cos, loud * sin);
    }
}
