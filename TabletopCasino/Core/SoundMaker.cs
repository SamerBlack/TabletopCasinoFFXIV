using System;
using System.Linq;

namespace TabletopCasino.Core;

public enum CasinoSound { ChipOnCloth, ChipOnChip, ChipUp, Sweep, Payout, Win, Bell, Knock }

// Makes every sound out of nothing: things that are struck ring in a few tones that die away, things that rub or roll hiss.
// So there are no recordings, and nobody else's rights. One channel, samples between -1 and 1.
public static class SoundMaker
{
    public const int Rate = 44100;
    public const int Takes = 6; // of each sound, so that no two chips sound the same

    // Tones of a struck thing: how high (Hz), how long until it has nearly died away (seconds), how loud
    private static readonly (float Pitch, float Fade, float Gain)[]
        Clay = [(2750, 0.013f, 1), (4150, 0.010f, 0.8f), (5900, 0.007f, 0.65f), (7700, 0.005f, 0.4f), (9900, 0.004f, 0.25f)],
        OnCloth = [(190, 0.022f, 0.9f), (410, 0.012f, 0.5f), (1650, 0.007f, 0.35f), (3100, 0.005f, 0.22f)],
        Pocket = [(620, 0.030f, 0.5f), (1450, 0.018f, 0.6f), (2600, 0.014f, 1), (4300, 0.010f, 0.6f), (6800, 0.006f, 0.35f)],
        Metal = [(2350, 0.045f, 0.5f), (3900, 0.040f, 0.8f), (6100, 0.030f, 0.6f), (8300, 0.016f, 0.3f)],
        Wood = [(240, 0.045f, 1), (430, 0.034f, 0.7f), (910, 0.020f, 0.35f), (1600, 0.010f, 0.2f)],
        Brass = [(1244, 0.85f, 1), (2489, 0.60f, 0.55f), (3436, 0.42f, 0.35f), (5230, 0.25f, 0.22f), (6720, 0.14f, 0.12f)];

    public static float[] Make(CasinoSound sound, int take)
    {
        var random = new Random((int)sound * 1000 + take);
        var samples = new float[(int)(Rate * (sound switch { CasinoSound.Sweep => 1.1, CasinoSound.Payout => 1.2, CasinoSound.Win => 2, CasinoSound.Bell => 2.2, _ => 0.5 }))];
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        switch (sound)
        {
            case CasinoSound.ChipOnChip:
                Strike(samples, 0.002, Clay, 1, random);
                Settle(0.6f);
                break;
            case CasinoSound.ChipOnCloth:
                Strike(samples, 0.002, OnCloth, 1, random);
                Strike(samples, 0.004, Clay, 0.16f, random);
                Settle(0.12f);
                break;
            case CasinoSound.ChipUp:
                Rub(samples, 0, 0.09, 1800, 5500, 0.18f, random);
                Strike(samples, 0.012, Clay, 0.45f, random);
                Strike(samples, Between(0.06f, 0.085f), Clay, 0.7f, random);
                break;
            case CasinoSound.Sweep: // the rake pulls the losing chips in
                Rub(samples, 0, 0.75, 500, 2600, 0.5f, random);
                for (var i = 0; i < 26; i++)
                    Strike(samples, 0.08 + 0.7 * Math.Pow(random.NextDouble(), 0.8), Clay, Between(0.08f, 0.42f), random);
                break;
            case CasinoSound.Payout: // a stack is counted out, then pushed over
                for (var i = 0; i < 9; i++)
                    Strike(samples, 0.01 + i * 0.062 + Between(-0.008f, 0.008f), Clay, 0.5f + 0.05f * i, random);
                Rub(samples, 0.62, 0.3, 700, 3000, 0.28f, random);
                for (var i = 0; i < 6; i++)
                    Strike(samples, 0.88 + 0.018 * i * Between(0.7f, 1.3f), Clay, 0.5f - 0.06f * i, random);
                break;
            case CasinoSound.Win:
                foreach (var (i, pitch) in new[] { 1046.5f, 1318.5f, 1568f, 2093f }.Index())
                    Strike(samples, 0.01 + i * 0.11, [(pitch, 0.42f, 1), (pitch * 2.01f, 0.25f, 0.3f), (pitch * 3.9f, 0.08f, 0.14f)], 0.7f, null);
                break;
            case CasinoSound.Bell:
                Strike(samples, 0.002, Brass, 1, null);
                break;
            case CasinoSound.Knock:
                Strike(samples, 0.002, Wood, 1, random);
                Strike(samples, 0.17, Wood, 0.8f, random);
                break;
        }
        Room(samples, 0.22f);
        return Loud(samples, LoudnessOf(sound));

        // A chip never lands flat: it taps again a few times, faster and softer
        void Settle(float strength)
        {
            var (at, apart) = (0.002, (double)Between(0.022f, 0.045f));
            for (var i = 0; i < 4; i++)
            {
                at += apart;
                apart *= 0.6;
                strength *= 0.55f;
                Strike(samples, at, Clay, strength, random);
            }
        }
    }

    private static float LoudnessOf(CasinoSound sound) => sound switch
    {
        CasinoSound.Bell or CasinoSound.Win => 0.45f,
        CasinoSound.ChipOnCloth or CasinoSound.ChipUp => 0.6f,
        _ => 0.75f,
    };

    // From a recording if there is one. No two chips sound the same, but a bell always does.
    public static float[] Make(CasinoSound sound, int take, SoundFiles files)
    {
        if (files.Take(sound, take) is not { } recorded)
            return Make(sound, take);
        var speed = sound is CasinoSound.Bell or CasinoSound.Win ? 1 : 0.95f + 0.1f * new Random(take).NextSingle();
        return Loud([.. AtSpeed(recorded, speed)], LoudnessOf(sound));
    }

    // One whole spin, in time with WheelSpin: thrown in, rolling along the wood, past the gold pieces, over the pockets and to rest
    public static float[] Spin(int result, int take, SoundFiles? files = null)
    {
        const int step = 64;
        var random = new Random(take);
        var roll = files?.Any(SoundFiles.Roll, random);
        var played = 0.0; // how far into the recorded roll
        var samples = new float[(int)((WheelSpin.Stop + 0.6) * Rate)];
        var (low, body, bright, wheel) = (new Band(140, 0.9f), new Band(600, 1.1f), new Band(2200, 1.3f), new Band(210, 1.5f));
        const double instant = 0.001;
        for (var i = 0; i < samples.Length; i += step)
        {
            var t = i / (double)Rate;
            var (now, next) = (WheelSpin.At(t, result), WheelSpin.At(t + instant, result));
            var turning = Math.Abs(next.Rotor - now.Rotor) / instant;
            // Yalms per second along the wood
            var speed = (float)(Math.Abs(next.Angle - now.Angle) / instant * now.Radius);
            var rolls = now.Visible && t < WheelSpin.Land - WheelSpin.Bounces ? Math.Clamp((float)(t - WheelSpin.InHand) / 0.12f, 0, 1) : 0;
            // A little louder when it comes past the listener's side
            var loud = 2.7f * rolls * MathF.Pow(speed / 3.5f, 0.75f) * (1 + 0.3f * MathF.Sin(now.Angle));
            body.Tune(330 + 210 * speed, 1.1f);
            bright.Tune(1100 + 650 * speed, 1.3f);
            for (var j = i; j < Math.Min(i + step, samples.Length); j++)
            {
                var hiss = random.NextSingle() * 2 - 1;
                samples[j] += (float)turning * 0.012f * wheel.Next(hiss);
                if (roll == null)
                    samples[j] += loud * (0.5f * low.Next(hiss) + 0.42f * body.Next(hiss) + 0.2f * bright.Next(hiss));
                else // slower means lower
                    samples[j] += loud * 0.13f * Looped(roll, played += 0.7 + 0.1 * speed);
            }
            // Wood is never perfectly smooth
            if (roll == null && rolls > 0 && random.NextDouble() < speed * 26 * step / Rate)
                Strike(samples, t, Pocket, loud * (0.015f + 0.035f * random.NextSingle()), random);
        }
        Strike(samples, WheelSpin.InHand, Pocket, 0.35f, random);

        // Every time it passes a gold piece while it comes down
        for (var t = WheelSpin.Land - WheelSpin.LeavesTrack; t < WheelSpin.Land - WheelSpin.Bounces; t += instant)
        {
            var (now, next) = (WheelSpin.At(t, result), WheelSpin.At(t + instant, result));
            static double Piece(double angle) => Math.Floor(angle / (Math.Tau / 8) - 0.5);
            if (now.Radius is > 0.288f and < 0.322f && Piece(now.Angle) != Piece(next.Angle))
            {
                var strength = 0.34f + 0.2f * random.NextSingle();
                if (files?.Any(SoundFiles.Tick, random) is { } tick)
                    Lay(samples, t, tick, strength);
                else
                    Strike(samples, t, Metal, strength, random);
            }
        }
        // Each hop ends on the thin walls between the pockets, and it rattles
        for (var hop = 0; hop <= WheelSpin.Hops; hop++)
        {
            var at = WheelSpin.Land - WheelSpin.Bounces * (WheelSpin.Hops - hop) / WheelSpin.Hops;
            var strength = 0.95f - 0.6f * hop / WheelSpin.Hops;
            if (files?.Any(hop == WheelSpin.Hops ? SoundFiles.Rest : SoundFiles.Bounce, random) is { } recorded)
            {
                Lay(samples, at, AtSpeed(recorded, 0.95f + 0.1f * random.NextSingle()), strength);
                continue;
            }
            var apart = 0.03;
            for (var i = 0; i < 5; i++)
            {
                Strike(samples, at, Pocket, strength, random);
                at += apart * (0.8 + 0.5 * random.NextDouble());
                apart *= 0.85;
                strength *= 0.52f;
            }
        }
        Room(samples, 0.16f);
        return Loud(samples, 0.8f);
    }

    // Where the end of a recording meets its start, the two fade into each other
    private static float Looped(float[] roll, double at)
    {
        var fade = Math.Min(Rate / 4, roll.Length / 4);
        var length = roll.Length - fade;
        var i = (int)(at % length);
        return i >= fade ? roll[i] : roll[i] * MathF.Sqrt(i / (float)fade) + roll[length + i] * MathF.Sqrt(1 - i / (float)fade);
    }

    private static void Lay(float[] samples, double seconds, float[] sound, float strength)
    {
        var start = (int)(seconds * Rate);
        for (var i = 0; i < sound.Length && start + i < samples.Length; i++)
            samples[start + i] += strength * sound[i];
    }

    // Faster is higher too
    public static float[] AtSpeed(float[] samples, float speed)
    {
        if (speed == 1 || samples.Length == 0)
            return samples;
        var result = new float[(int)(samples.Length / speed)];
        for (var i = 0; i < result.Length; i++)
        {
            var at = i * (double)speed;
            var first = Math.Min((int)at, samples.Length - 1);
            result[i] = float.Lerp(samples[first], samples[Math.Min(first + 1, samples.Length - 1)], (float)(at - first));
        }
        return result;
    }

    // random: a little different every time. Null for things that are in tune.
    private static void Strike(float[] samples, double seconds, ReadOnlySpan<(float Pitch, float Fade, float Gain)> tones, float strength, Random? random)
    {
        var start = (int)(seconds * Rate);
        var bend = random == null ? 1 : 0.95f + 0.1f * random.NextSingle();
        foreach (var (pitch, fade, gain) in tones)
        {
            var turn = MathF.Tau * pitch * bend * (random == null ? 1 : 0.98f + 0.04f * random.NextSingle()) / Rate;
            var length = Math.Min((int)(fade * 6 * Rate), samples.Length - start);
            for (var i = 0; i < length; i++)
                samples[start + i] += strength * gain * MathF.Sin(turn * i) * MathF.Exp(-i / (fade * Rate)) * MathF.Min(1, i / 12f);
        }
        // The moment they touch
        for (var i = 0; random != null && i < 50 && start + i < samples.Length; i++)
            samples[start + i] += strength * 0.35f * (random.NextSingle() * 2 - 1) * (1 - i / 50f);
    }

    private static void Rub(float[] samples, double seconds, double length, float low, float high, float strength, Random random)
    {
        var (a, b) = (new Band(low, 0.8f), new Band(high, 0.8f));
        var (start, count) = ((int)(seconds * Rate), (int)(length * Rate));
        for (var i = 0; i < count && start + i < samples.Length; i++)
        {
            var hiss = random.NextSingle() * 2 - 1;
            var part = i / (float)count;
            samples[start + i] += strength * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(part, 0.7f)), 1.5f) * (a.Next(hiss) + 0.6f * b.Next(hiss));
        }
    }

    // The room answers softly, or everything sounds as if it was inside one's head
    private static void Room(float[] samples, float strength)
    {
        var wet = new float[samples.Length];
        foreach (var (delay, back) in (ReadOnlySpan<(int, float)>)[(1307, 0.70f), (1637, 0.67f), (1811, 0.65f), (1931, 0.63f)])
        {
            var (loop, dull) = (new float[delay], 0f);
            for (var i = 0; i < samples.Length; i++)
            {
                var heard = loop[i % delay];
                dull += 0.45f * (heard - dull); // walls swallow high tones first
                loop[i % delay] = samples[i] + dull * back;
                wet[i] += heard / 4;
            }
        }
        for (var i = 0; i < samples.Length; i++)
            samples[i] += wet[i] * strength;
    }

    // The loudest moment at the given strength, and a soft end
    private static float[] Loud(float[] samples, float strength)
    {
        var most = 0f;
        foreach (var s in samples)
            most = MathF.Max(most, MathF.Abs(s));
        const int end = Rate / 20;
        for (var i = 0; i < samples.Length; i++)
            samples[i] *= strength / most * MathF.Min(1, (samples.Length - 1 - i) / (float)end);
        return samples;
    }

    // Lets only tones around one pitch through
    private struct Band
    {
        private float b, a1, a2, x1, x2, y1, y2;

        public Band(float pitch, float narrow) => Tune(pitch, narrow);

        public void Tune(float pitch, float narrow)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * pitch / Rate);
            var alpha = sin / (2 * narrow);
            (b, a1, a2) = (alpha / (1 + alpha), -2 * cos / (1 + alpha), (1 - alpha) / (1 + alpha));
        }

        public float Next(float x)
        {
            var y = b * (x - x2) - a1 * y1 - a2 * y2;
            (x2, x1, y2, y1) = (x1, x, y1, y);
            return y;
        }
    }
}
