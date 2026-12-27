using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace TabletopCasino.Core;

// Sends what the mixer makes to the speakers, on its own thread. The sound device is only open while there is something to hear.
public sealed unsafe partial class Speakers : IDisposable
{
    private const int Buffers = 4, Frames = 660; // 15 milliseconds each
    private const uint DefaultDevice = uint.MaxValue, CallbackEvent = 0x50000, Done = 1;
    private const int QuietTime = 3000, RetryTime = 5000; // milliseconds

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format
    {
        public ushort Kind, Channels;
        public uint Rate, BytesPerSecond;
        public ushort Block, Bits, Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public byte* Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags, Loops;
        public nint Next, Reserved;
    }

    [LibraryImport("winmm.dll")] private static partial int waveOutOpen(out nint device, uint which, in Format format, nint callback, nint instance, uint flags);
    [LibraryImport("winmm.dll")] private static partial int waveOutPrepareHeader(nint device, Header* header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutUnprepareHeader(nint device, Header* header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutWrite(nint device, Header* header, int size);
    [LibraryImport("winmm.dll")] private static partial int waveOutReset(nint device);
    [LibraryImport("winmm.dll")] private static partial int waveOutClose(nint device);

    private readonly Mixer mixer;
    private readonly AutoResetEvent wake = new(false);
    private readonly Thread thread;
    private volatile bool stopping;

    // How many moments have been sent, for the tests
    public long Sent { get; private set; }

    public Speakers(Mixer mixer)
    {
        this.mixer = mixer;
        thread = new Thread(Run) { IsBackground = true, Name = "Tabletop Casino sounds", Priority = ThreadPriority.AboveNormal };
        thread.Start();
    }

    // Call after Mixer.Play
    public void Wake() => wake.Set();

    private void Run()
    {
        while (!stopping)
        {
            wake.WaitOne();
            if (stopping || !mixer.Busy || PlayUntilQuiet())
                continue;
            // No speakers, or they were unplugged. What was waiting is too late by now.
            mixer.Stop(_ => true);
            Thread.Sleep(TimeSpan.FromMilliseconds(stopping ? 0 : 200));
        }
    }

    // False when the device doesn't work
    private bool PlayUntilQuiet()
    {
        var format = new Format { Kind = 1, Channels = 2, Rate = SoundMaker.Rate, BytesPerSecond = SoundMaker.Rate * 4, Block = 4, Bits = 16 };
        if (waveOutOpen(out var device, DefaultDevice, format, wake.SafeWaitHandle.DangerousGetHandle(), 0, CallbackEvent) != 0)
            return false;
        const int bytes = Frames * 4;
        var headers = (Header*)NativeMemory.AllocZeroed(Buffers, (nuint)sizeof(Header));
        var data = (byte*)NativeMemory.AllocZeroed(Buffers, bytes);
        var works = true;
        try
        {
            for (var i = 0; i < Buffers; i++)
            {
                headers[i] = new Header { Data = data + i * bytes, Length = bytes };
                works &= waveOutPrepareHeader(device, headers + i, sizeof(Header)) == 0;
                headers[i].Flags |= Done;
            }
            var (heard, moved) = (Environment.TickCount64, Environment.TickCount64);
            while (works && !stopping && Environment.TickCount64 - heard < QuietTime)
            {
                for (var i = 0; i < Buffers && works; i++)
                {
                    if ((Volatile.Read(ref headers[i].Flags) & Done) == 0)
                        continue;
                    if (mixer.Busy)
                        heard = Environment.TickCount64;
                    mixer.Fill(new Span<short>(headers[i].Data, Frames * 2));
                    headers[i].Flags &= ~Done;
                    works = waveOutWrite(device, headers + i, sizeof(Header)) == 0;
                    moved = Environment.TickCount64;
                    Sent++;
                }
                works &= Environment.TickCount64 - moved < RetryTime;
                wake.WaitOne(50);
            }
        }
        finally
        {
            waveOutReset(device);
            for (var i = 0; i < Buffers; i++)
                waveOutUnprepareHeader(device, headers + i, sizeof(Header));
            waveOutClose(device);
            NativeMemory.Free(headers);
            NativeMemory.Free(data);
        }
        return works;
    }

    public void Dispose()
    {
        stopping = true;
        wake.Set();
        if (thread.Join(TimeSpan.FromSeconds(2)))
            wake.Dispose();
    }
}
