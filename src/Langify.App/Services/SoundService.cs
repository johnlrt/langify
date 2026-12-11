using Langify.App.Interop;
using Langify.Core.Audio;
using Langify.Core.Models;

namespace Langify.App.Services;

public sealed class SoundService
{
    private readonly string _soundsDirectory;

    public SoundService(string soundsDirectory)
    {
        _soundsDirectory = soundsDirectory;
        SoundGenerator.EnsureDefaultSounds(_soundsDirectory);
    }

    public string ResolveSoundPath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return string.Empty;
        return Path.IsPathRooted(fileName) ? fileName : Path.Combine(_soundsDirectory, fileName);
    }

    public void PlayEvent(AppSettings settings, SoundEventType ev)
    {
        if (!settings.AllSoundsEnabled) return;
        if (!settings.SoundEvents.TryGetValue(ev, out var cfg) || !cfg.Enabled) return;

        string path = ResolveSoundPath(cfg.FileName);
        PlayFile(path);
    }

    public void PlayFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
        try
        {
            NativeMethods.PlaySound(path, IntPtr.Zero,
                NativeMethods.SND_ASYNC | NativeMethods.SND_FILENAME | NativeMethods.SND_NODEFAULT);
        }
        catch { /* ignore audio errors */ }
    }
}
