using System.Text;

namespace Langify.Core.Audio;

/// <summary>
/// Clean-room PCM WAV synthesizer for Langify sound effects.
/// Produces subtle, non-fatiguing tactile tones without copying any third-party audio.
/// </summary>
public static class SoundGenerator
{
    private const int SampleRate = 22050;

    public static void EnsureDefaultSounds(string soundsDirectory)
    {
        Directory.CreateDirectory(soundsDirectory);

        WriteIfMissing(Path.Combine(soundsDirectory, "typeeng.wav"), GenerateClick(980, 26, 0.22));
        WriteIfMissing(Path.Combine(soundsDirectory, "typerus.wav"), GenerateClick(740, 28, 0.22));
        WriteIfMissing(Path.Combine(soundsDirectory, "switch.wav"), GenerateTwoTone(587.33, 880.0, 75, 95, 0.28));
        WriteIfMissing(Path.Combine(soundsDirectory, "misprint.wav"), GenerateTwoTone(440.0, 349.23, 80, 110, 0.25));
        WriteIfMissing(Path.Combine(soundsDirectory, "ru.wav"), GenerateTone(523.25, 70, 0.24));
        WriteIfMissing(Path.Combine(soundsDirectory, "en.wav"), GenerateTone(783.99, 70, 0.24));
        WriteIfMissing(Path.Combine(soundsDirectory, "reverse.wav"), GenerateTwoTone(783.99, 523.25, 70, 90, 0.26));
        WriteIfMissing(Path.Combine(soundsDirectory, "replace.wav"), GenerateTwoTone(659.25, 987.77, 45, 65, 0.24));
    }

    private static void WriteIfMissing(string path, short[] samples)
    {
        if (!File.Exists(path))
            WritePcmWav(path, samples);
    }

    public static short[] GenerateClick(double freqHz, int durationMs, double amplitude)
    {
        int count = SampleRate * durationMs / 1000;
        var samples = new short[count];
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double env = Math.Exp(-t * 140.0);
            double val = Math.Sin(2.0 * Math.PI * freqHz * t) * env * amplitude;
            samples[i] = (short)Math.Clamp(val * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return samples;
    }

    public static short[] GenerateTone(double freqHz, int durationMs, double amplitude)
    {
        int count = SampleRate * durationMs / 1000;
        var samples = new short[count];
        int attack = Math.Min(count / 8, 120);
        int release = Math.Min(count / 2, 600);
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double env = 1.0;
            if (i < attack) env = (double)i / attack;
            else if (i > count - release) env = (double)(count - i) / release;
            double val = Math.Sin(2.0 * Math.PI * freqHz * t) * env * amplitude;
            samples[i] = (short)Math.Clamp(val * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return samples;
    }

    public static short[] GenerateTwoTone(double f1, double f2, int ms1, int ms2, double amplitude)
    {
        var s1 = GenerateTone(f1, ms1, amplitude);
        var s2 = GenerateTone(f2, ms2, amplitude);
        var combined = new short[s1.Length + s2.Length];
        Array.Copy(s1, 0, combined, 0, s1.Length);
        Array.Copy(s2, 0, combined, s1.Length, s2.Length);
        return combined;
    }

    public static void WritePcmWav(string path, short[] samples)
    {
        int dataBytes = samples.Length * 2;
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.ASCII);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);               // PCM chunk size
        bw.Write((short)1);         // AudioFormat = PCM
        bw.Write((short)1);         // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);   // ByteRate
        bw.Write((short)2);         // BlockAlign
        bw.Write((short)16);        // BitsPerSample
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        foreach (short s in samples)
            bw.Write(s);
    }
}
