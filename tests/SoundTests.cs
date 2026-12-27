using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using TabletopCasino.Core;

public class SoundTests
{
    private static float Strength(float[] samples, double from, double to) =>
        MathF.Sqrt(samples[(int)(from * SoundMaker.Rate)..(int)(to * SoundMaker.Rate)].Average(s => s * s));

    // Also saves them, to listen to
    private static void Save(string name, float[] samples)
    {
        using var file = new BinaryWriter(File.Create(name));
        file.Write("RIFF"u8); file.Write(36 + samples.Length * 2); file.Write("WAVEfmt "u8); file.Write(16); file.Write((short)1); file.Write((short)1);
        file.Write(SoundMaker.Rate); file.Write(SoundMaker.Rate * 2); file.Write((short)2); file.Write((short)16); file.Write("data"u8); file.Write(samples.Length * 2);
        file.Write(MemoryMarshal.AsBytes<short>(samples.Select(s => (short)(s * 32000)).ToArray()));
    }

    [Fact]
    public void Every_sound_is_whole()
    {
        foreach (var sound in Enum.GetValues<CasinoSound>())
            for (var take = 0; take < SoundMaker.Takes; take++)
            {
                var samples = SoundMaker.Make(sound, take);
                Assert.All(samples, s => Assert.InRange(s, -0.8f, 0.8f)); // also not NaN
                Assert.True(samples.Max(MathF.Abs) > 0.4f, $"{sound}");
                Assert.True(MathF.Abs(samples[^1]) < 0.001f, $"{sound}");
                Assert.True(Math.Abs(samples.Average()) < 0.01, $"{sound}");
                if (take == 0)
                    Save($"{sound}.wav", samples);
            }
    }

    [Fact]
    public void Spin_sounds_like_what_the_ball_does()
    {
        var clock = Stopwatch.StartNew();
        var spin = SoundMaker.Spin(17, 1);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"{clock.Elapsed}");
        Save("spin.wav", spin);
        Assert.All(spin, s => Assert.InRange(s, -0.81f, 0.81f));
        Assert.True(Strength(spin, 0, 0.35) < 0.1f * Strength(spin, 0.6, 1.2)); // still in the hand
        Assert.True(Strength(spin, 0.6, 1.2) > 1.5f * Strength(spin, 7, 7.6)); // it slows down
        // Each hop is heard as it lands, and then it lies still
        for (var hop = 0; hop < WheelSpin.Hops; hop++)
        {
            var at = WheelSpin.Land - WheelSpin.Bounces * (WheelSpin.Hops - hop) / WheelSpin.Hops;
            Assert.True(Strength(spin, at, at + 0.03) > 2 * Strength(spin, at - 0.05, at - 0.005), $"{hop}");
        }
        Assert.True(Strength(spin, WheelSpin.Land + 1, WheelSpin.Land + 2) < 0.05f * Strength(spin, WheelSpin.Land - 0.8, WheelSpin.Land - 0.7));
    }

    [Fact]
    public void Files_replace_what_is_made_in_code()
    {
        var folder = Directory.CreateTempSubdirectory("casino-sounds");
        try
        {
            // Half a second of nothing, then a tone
            var tone = Enumerable.Range(0, SoundMaker.Rate).Select(i => i < SoundMaker.Rate / 2 ? 0 : 0.2f * MathF.Sin(i * 0.05f)).ToArray();
            foreach (var name in new[] { "bell", "chip-up-1", "chip-up-2", "ball-roll", "ball-bounce-1", "ball-rest" })
                Save(Path.Combine(folder.FullName, name + ".wav"), tone);
            File.WriteAllText(Path.Combine(folder.FullName, "knock.wav"), "not a sound");
            var files = SoundFiles.Read(folder.FullName);
            Assert.Equal(["knock.wav"], files.Broken);

            var bell = SoundMaker.Make(CasinoSound.Bell, 0, files);
            Assert.InRange(bell.Length, SoundMaker.Rate * 0.49, SoundMaker.Rate * 0.51); // the silence is gone
            Assert.Equal(0.45f, bell.Max(MathF.Abs), 0.01f);
            Assert.Equal(bell, SoundMaker.Make(CasinoSound.Bell, 3, files));
            Assert.NotEqual(SoundMaker.Make(CasinoSound.ChipUp, 0, files).Length, SoundMaker.Make(CasinoSound.ChipUp, 1, files).Length);
            Assert.Equal(SoundMaker.Make(CasinoSound.Knock, 0), SoundMaker.Make(CasinoSound.Knock, 0, files));

            var spin = SoundMaker.Spin(17, 1, files);
            Assert.NotEqual(SoundMaker.Spin(17, 1), spin);
            Assert.All(spin, s => Assert.InRange(s, -0.81f, 0.81f));
            Assert.True(Strength(spin, 0.6, 1.2) > 1.5f * Strength(spin, 7, 7.6));
        }
        finally
        {
            folder.Delete(true);
        }
        Assert.Empty(SoundFiles.Read(folder.FullName).Broken); // no folder is fine
    }

    [Fact]
    public void Mixer_waits_moves_and_ends()
    {
        var mixer = new Mixer();
        var flat = Enumerable.Repeat(0.5f, 100).ToArray();
        mixer.Play(flat, 1, -1, -20.5 / SoundMaker.Rate, "key"); // in 20 samples, all left
        var output = new short[100];
        mixer.Fill(output);
        Assert.Equal((0, 0), (output[38], output[39]));
        Assert.True(output[42] > 10000 && output[43] == 0);
        mixer.Move("key", 1, 1);
        mixer.Fill(output);
        mixer.Fill(output);
        Assert.True(output[0] == 0 && output[1] > 10000);
        Assert.False(mixer.Busy);
        mixer.Play(flat, 0, 0);
        Assert.False(mixer.Busy); // nobody would hear it
        for (var i = 0; i < 100; i++)
            mixer.Play(flat, 1, 0);
        mixer.Fill(output);
        Assert.All(output, s => Assert.InRange(s, (short)0, (short)32000));
        mixer.Stop(_ => true);
        Assert.False(mixer.Busy);
    }

    // Silent, on this PC's own speakers. Without any there is nothing to test.
    [Fact]
    public void Speakers_keep_time()
    {
        var mixer = new Mixer();
        using var speakers = new Speakers(mixer);
        mixer.Play(new float[SoundMaker.Rate], 0, 0, 0, "silence");
        speakers.Wake();
        var clock = Stopwatch.StartNew();
        while (mixer.Busy && clock.Elapsed < TimeSpan.FromSeconds(4))
            Thread.Sleep(10);
        if (speakers.Sent > 0)
            Assert.InRange(clock.Elapsed.TotalSeconds, 0.7, 1.8);
    }

    [Fact]
    public void Tables_are_heard_when_something_changes()
    {
        static ChipStack Chips(string bet, int color, long amount, int below = 0) => new(RouletteBets.All[bet].X, RouletteBets.All[bet].Z, Pile.Of(amount * 1000), color, amount * 1000, below);
        PlayerAtTable me = new("me", 0, new() { ["red"] = Pile.Of(100_000) }, 0, null);
        RouletteGame open = new("table", "host", default, 0, default, Phase.Open, 0, null, [], [me], true, 1000, RouletteGame.NoLimit, true, new Dictionary<string, long>(), new Dictionary<string, Claim>(), []);
        CasinoSound[] Heard(RouletteGame before, ChipStack[] old, RouletteGame now, ChipStack[] chips) => TableSounds.Heard((before, old), now, chips, "me").Select(c => c.Sound).ToArray();

        Assert.Empty(TableSounds.Heard(null, open, [Chips("red", 0, 100)], "me"));
        Assert.Empty(Heard(open, [Chips("red", 0, 100)], open, [Chips("red", 0, 100)]));
        Assert.Equal([CasinoSound.ChipOnCloth], Heard(open, [], open, [Chips("red", 0, 100)]));
        Assert.Equal([CasinoSound.ChipOnChip], Heard(open, [Chips("red", 0, 100)], open, [Chips("red", 0, 200)]));
        Assert.Equal([CasinoSound.ChipOnChip], Heard(open, [Chips("red", 0, 100)], open, [Chips("red", 0, 100), Chips("red", 1, 100, 1)]));
        Assert.Equal([CasinoSound.ChipUp], Heard(open, [Chips("red", 0, 100), Chips("17", 0, 100)], open, []));
        Assert.Equal([CasinoSound.Bell], Heard(open, [], open with { Phase = Phase.Closing }, []));
        Assert.Equal(5, Heard(open, [], open, RouletteBets.All.Keys.Take(20).Select(b => Chips(b, 0, 10)).ToArray()).Length);

        var rolling = open with { Phase = Phase.Rolling };
        RouletteGame Paying(long back) => open with { Phase = Phase.Paying, Players = [me with { Won = new(back, back > 0 ? ["red"] : []) }] };
        Assert.Equal([CasinoSound.Sweep], Heard(rolling, [Chips("red", 0, 100)], Paying(0), []));
        Assert.Equal([CasinoSound.Payout, CasinoSound.Win], Heard(rolling, [Chips("red", 0, 100)], Paying(200_000), [Chips("red", 0, 100)]));
        Assert.Empty(Heard(rolling, [], Paying(0), []));
        Assert.Equal((1, 0), (TableSounds.LoudAt(1), TableSounds.LoudAt(20)));
    }
}
