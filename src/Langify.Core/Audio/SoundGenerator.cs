using System.Text;

namespace Langify.Core.Audio;

/// <summary>
/// Clean-room PCM WAV synthesizer for Langify sound effects.
/// Produces subtle, non-fatiguing tactile tones without copying any third-party audio.
/// </summary>
public static class SoundGenerator
{
    private const int SampleRate = 22050;
    private const string SoundPackMarkerFile = ".langify-soundpack";
    private const string SoundPackVersion = "meow-v1";

    public static void EnsureDefaultSounds(string soundsDirectory)
    {
        Directory.CreateDirectory(soundsDirectory);

        string markerPath = Path.Combine(soundsDirectory, SoundPackMarkerFile);
        bool refreshMeowPack = !File.Exists(markerPath) ||
                               !string.Equals(File.ReadAllText(markerPath, Encoding.UTF8).Trim(), SoundPackVersion, StringComparison.Ordinal);

        WriteIfMissing(Path.Combine(soundsDirectory, "typeeng.wav"), GenerateClick(980, 26, 0.22));
        WriteIfMissing(Path.Combine(soundsDirectory, "typerus.wav"), GenerateClick(740, 28, 0.22));
        WriteIfMissing(Path.Combine(soundsDirectory, "misprint.wav"), GenerateTwoTone(440.0, 349.23, 80, 110, 0.25));
        WriteIfMissing(Path.Combine(soundsDirectory, "replace.wav"), GenerateTwoTone(659.25, 987.77, 45, 65, 0.24));

        WriteSound(Path.Combine(soundsDirectory, "switch.wav"), GenerateMeow(540, 880, 470, 210, 0.42), refreshMeowPack);
        WriteSound(Path.Combine(soundsDirectory, "ru.wav"), GenerateMeow(470, 720, 410, 190, 0.40), refreshMeowPack);
        WriteSound(Path.Combine(soundsDirectory, "en.wav"), GenerateMeow(600, 930, 540, 185, 0.40), refreshMeowPack);
        WriteSound(Path.Combine(soundsDirectory, "reverse.wav"), GenerateMeow(490, 660, 820, 190, 0.40, peakPosition: 0.72), refreshMeowPack);

        if (refreshMeowPack)
            File.WriteAllText(markerPath, SoundPackVersion, Encoding.UTF8);
    }

    private static void WriteIfMissing(string path, short[] samples)
    {
        if (!File.Exists(path))
            WritePcmWav(path, samples);
    }

    private static void WriteSound(string path, short[] samples, bool overwrite)
    {
        if (overwrite || !File.Exists(path))
            WritePcmWav(path, samples);
    }

    /// <summary>
    /// Synthesizes a short, expressive cat meow using a harmonic glottal source
    /// passed through three time-varying resonant vocal-tract bandpass formants.
    /// </summary>
    public static short[] GenerateMeow(
        double fStartHz,
        double fPeakHz,
        double fEndHz,
        int durationMs,
        double amplitude,
        double peakPosition = 0.36)
    {
        int count = Math.Max(1, SampleRate * durationMs / 1000);
        var raw = new double[count];
        var rng = new Random(42);
        var f1Filter = new BiquadBandpass();
        var f2Filter = new BiquadBandpass();
        var f3Filter = new BiquadBandpass();

        double phase = 0.0;
        double clampedPeakPos = Math.Clamp(peakPosition, 0.15, 0.85);
        double maxAbs = 0.0;

        for (int i = 0; i < count; i++)
        {
            double u = count > 1 ? (double)i / (count - 1) : 0.0;
            double t = (double)i / SampleRate;

            // Smooth cosine-interpolated pitch arch + subtle feline vibrato
            double f0;
            if (u <= clampedPeakPos)
            {
                double k = u / clampedPeakPos;
                f0 = fStartHz + (fPeakHz - fStartHz) * (0.5 - 0.5 * Math.Cos(Math.PI * k));
            }
            else
            {
                double k = (u - clampedPeakPos) / (1.0 - clampedPeakPos);
                f0 = fPeakHz + (fEndHz - fPeakHz) * (0.5 - 0.5 * Math.Cos(Math.PI * k));
            }

            f0 *= 1.0 + 0.015 * Math.Sin(2.0 * Math.PI * 18.0 * t);
            phase += 2.0 * Math.PI * f0 / SampleRate;

            // Harmonic glottal pulse source + light breathy noise texture
            double glottal = 0.0;
            for (int h = 1; h <= 7; h++)
                glottal += Math.Sin(phase * h) / Math.Pow(h, 0.85);
            glottal += (rng.NextDouble() * 2.0 - 1.0) * 0.06;

            // Vowel formant glide: closed /m/ -> open /e-a/ -> rounded /u-w/
            double open = Math.Sin(Math.PI * Math.Pow(u, 0.82));
            double f1Hz = u < 0.5
                ? 450.0 + (1050.0 - 450.0) * open
                : 520.0 + (1050.0 - 520.0) * open;
            double f2Hz = u < 0.5
                ? 1400.0 + (2350.0 - 1400.0) * open
                : 1250.0 + (2350.0 - 1250.0) * open;
            double f3Hz = u < 0.5
                ? 2900.0 + (3400.0 - 2900.0) * open
                : 2600.0 + (3400.0 - 2600.0) * open;

            double filtered =
                f1Filter.Step(glottal, f1Hz, 5.5) * 1.00 +
                f2Filter.Step(glottal, f2Hz, 7.0) * 0.75 +
                f3Filter.Step(glottal, f3Hz, 8.0) * 0.30;

            // Smooth attack and release envelope
            double env = 1.0;
            if (u < 0.12) env = Math.Sin(0.5 * Math.PI * (u / 0.12));
            else if (u > 0.76) env = Math.Cos(0.5 * Math.PI * ((u - 0.76) / 0.24));

            double val = filtered * env;
            raw[i] = val;
            double abs = Math.Abs(val);
            if (abs > maxAbs) maxAbs = abs;
        }

        var samples = new short[count];
        double scale = maxAbs > 1e-9 ? Math.Clamp(amplitude, 0.0, 0.98) / maxAbs : 0.0;
        for (int i = 0; i < count; i++)
        {
            samples[i] = (short)Math.Clamp(raw[i] * scale * short.MaxValue, short.MinValue, short.MaxValue);
        }
        return samples;
    }

    private struct BiquadBandpass
    {
        private double _x1, _x2, _y1, _y2;

        public double Step(double x, double centerHz, double q)
        {
            double fc = Math.Clamp(centerHz, 120.0, SampleRate * 0.42);
            double w0 = 2.0 * Math.PI * fc / SampleRate;
            double sinW0 = Math.Sin(w0);
            double cosW0 = Math.Cos(w0);
            double alpha = sinW0 / (2.0 * q);

            double b0 = alpha;
            double b2 = -alpha;
            double a0 = 1.0 + alpha;
            double a1 = -2.0 * cosW0;
            double a2 = 1.0 - alpha;

            double y = (b0 * x + b2 * _x2 - a1 * _y1 - a2 * _y2) / a0;
            _x2 = _x1;
            _x1 = x;
            _y2 = _y1;
            _y1 = y;
            return y;
        }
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
