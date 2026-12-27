using System;
using System.IO;
using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using static TerraFX.Interop.Windows.Windows;

namespace TabletopCasino.Core;

// Reads a sound file (WAV, MP3 and whatever else Windows knows) as one channel at SoundMaker.Rate
public static unsafe class AudioFile
{
    private const uint Audio = unchecked((uint)MF.MF_SOURCE_READER_FIRST_AUDIO_STREAM), EndOfStream = 2, Lite = 1;
    private const int LongestSeconds = 30;

    public static float[] Read(string path)
    {
        Check(MFStartup(MF.MF_VERSION, Lite));
        try
        {
            return Decode(path);
        }
        finally
        {
            MFShutdown();
        }
    }

    private static float[] Decode(string path)
    {
        using ComPtr<IMFSourceReader> reader = default;
        fixed (char* url = path)
            Check(MFCreateSourceReaderFromURL(url, null, reader.GetAddressOf()));

        using ComPtr<IMFMediaType> wanted = default;
        Check(MFCreateMediaType(wanted.GetAddressOf()));
        SetGuid(wanted.Get(), MF.MF_MT_MAJOR_TYPE, new Guid("73647561-0000-0010-8000-00AA00389B71")); // audio
        SetGuid(wanted.Get(), MF.MF_MT_SUBTYPE, MFAudioFormat.MFAudioFormat_PCM);
        SetNumber(wanted.Get(), MF.MF_MT_AUDIO_BITS_PER_SAMPLE, 16);
        Check(reader.Get()->SetCurrentMediaType(Audio, null, wanted.Get()));

        using ComPtr<IMFMediaType> format = default;
        Check(reader.Get()->GetCurrentMediaType(Audio, format.GetAddressOf()));
        var channels = (int)Number(format.Get(), MF.MF_MT_AUDIO_NUM_CHANNELS);
        var rate = (int)Number(format.Get(), MF.MF_MT_AUDIO_SAMPLES_PER_SECOND);

        var samples = new MemoryStream();
        while (samples.Length < (long)LongestSeconds * rate * channels * 2)
        {
            uint flags;
            using ComPtr<IMFSample> sample = default;
            Check(reader.Get()->ReadSample(Audio, 0, null, &flags, null, sample.GetAddressOf()));
            if ((flags & EndOfStream) != 0)
                break;
            if (sample.Get() == null)
                continue;
            using ComPtr<IMFMediaBuffer> buffer = default;
            Check(sample.Get()->ConvertToContiguousBuffer(buffer.GetAddressOf()));
            byte* data;
            uint length;
            Check(buffer.Get()->Lock(&data, null, &length));
            samples.Write(new ReadOnlySpan<byte>(data, (int)length));
            buffer.Get()->Unlock();
        }

        var heard = MemoryMarshal.Cast<byte, short>(samples.GetBuffer().AsSpan(0, (int)samples.Length));
        var mono = new float[heard.Length / channels];
        for (var i = 0; i < mono.Length * channels; i++)
            mono[i / channels] += heard[i] / 32768f / channels;
        return SoundMaker.AtSpeed(mono, rate / (double)SoundMaker.Rate);
    }

    private static void SetGuid(IMFMediaType* type, Guid key, Guid value) => Check(type->SetGUID(&key, &value));

    private static void SetNumber(IMFMediaType* type, Guid key, uint value) => Check(type->SetUINT32(&key, value));

    private static uint Number(IMFMediaType* type, Guid key)
    {
        uint value;
        Check(type->GetUINT32(&key, &value));
        return value;
    }

    private static void Check(HRESULT result) => Marshal.ThrowExceptionForHR(result);
}
