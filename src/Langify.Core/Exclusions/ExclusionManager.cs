using System.Text;
using System.Text.Json;

namespace Langify.Core.Exclusions;

public enum DeactivateMenuMode
{
    Normal = 0,
    WithEscape = 1,
    Off = 2
}

public sealed record AppCompatibilityStrategy(
    bool UsePaste,
    bool Unhook,
    DeactivateMenuMode DeactivateMenu,
    int SpecialCopyPasteDelayMs,
    bool UseHotkeySwitching,
    int HotkeySwitchDelayMs);

public sealed class ExclusionManager
{
    private readonly List<string> _excludedApps = new();
    private readonly List<string> _excludedFolders = new();
    private readonly List<string> _excludedTitles = new();

    private readonly List<string> _usePasteApps = new();
    private readonly List<string> _unhookApps = new();
    private readonly List<(string Path, DeactivateMenuMode Mode)> _deactivateMenuApps = new();
    private readonly List<(string Path, int DelayMs)> _specialCopyPasteApps = new();
    private readonly List<(string Path, int DelayMs)> _hotkeySwitchApps = new();

    public IList<string> ExcludedApps => _excludedApps;
    public IList<string> ExcludedFolders => _excludedFolders;
    public IList<string> ExcludedTitles => _excludedTitles;

    public void LoadUserExclusions(string userDataDir)
    {
        LoadList(Path.Combine(userDataDir, "prog_ex.dat"), _excludedApps);
        LoadList(Path.Combine(userDataDir, "folders.dat"), _excludedFolders);
        LoadList(Path.Combine(userDataDir, "titles.dat"), _excludedTitles);
    }

    public void SaveUserExclusions(string userDataDir)
    {
        Directory.CreateDirectory(userDataDir);
        File.WriteAllLines(Path.Combine(userDataDir, "prog_ex.dat"), _excludedApps, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(userDataDir, "folders.dat"), _excludedFolders, Encoding.UTF8);
        File.WriteAllLines(Path.Combine(userDataDir, "titles.dat"), _excludedTitles, Encoding.UTF8);
    }

    private static void LoadList(string path, List<string> target)
    {
        target.Clear();
        if (!File.Exists(path)) return;
        foreach (var ln in File.ReadAllLines(path, Encoding.UTF8))
        {
            var t = ln.Trim();
            if (!string.IsNullOrEmpty(t)) target.Add(t);
        }
    }

    public void LoadCompatibilityConfig(string defaultConfJsonPath)
    {
        _usePasteApps.Clear();
        _unhookApps.Clear();
        _deactivateMenuApps.Clear();
        _specialCopyPasteApps.Clear();
        _hotkeySwitchApps.Clear();

        if (!File.Exists(defaultConfJsonPath)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(defaultConfJsonPath, Encoding.UTF8));
            if (!doc.RootElement.TryGetProperty("switcher", out var sw)) return;

            if (sw.TryGetProperty("use_paste", out var up))
            {
                foreach (var el in up.EnumerateArray())
                    if (el.GetString() is string s && !string.IsNullOrWhiteSpace(s))
                        _usePasteApps.Add(s);
            }

            if (sw.TryGetProperty("unhook", out var uh))
            {
                foreach (var el in uh.EnumerateArray())
                    if (el.GetString() is string s && !string.IsNullOrWhiteSpace(s))
                        _unhookApps.Add(s);
            }

            if (sw.TryGetProperty("deactivate_menu", out var dm))
            {
                foreach (var el in dm.EnumerateArray())
                {
                    string p = el.TryGetProperty("path", out var pv) ? pv.GetString() ?? "" : "";
                    string m = el.TryGetProperty("mode", out var mv) ? mv.GetString() ?? "" : "";
                    if (!string.IsNullOrEmpty(p))
                    {
                        var mode = m switch
                        {
                            "with_escape" => DeactivateMenuMode.WithEscape,
                            "off" => DeactivateMenuMode.Off,
                            _ => DeactivateMenuMode.Normal
                        };
                        _deactivateMenuApps.Add((p, mode));
                    }
                }
            }

            if (sw.TryGetProperty("use_special_copy_paste", out var sc))
            {
                foreach (var el in sc.EnumerateArray())
                {
                    string p = el.TryGetProperty("path", out var pv) ? pv.GetString() ?? "" : "";
                    int delay = el.TryGetProperty("delay", out var dv) ? dv.GetInt32() : 40;
                    if (!string.IsNullOrEmpty(p)) _specialCopyPasteApps.Add((p, delay));
                }
            }

            if (sw.TryGetProperty("use_hotkey_switching", out var hk) &&
                hk.TryGetProperty("win10", out var win10))
            {
                foreach (var el in win10.EnumerateArray())
                {
                    string p = el.TryGetProperty("path", out var pv) ? pv.GetString() ?? "" : "";
                    int delay = el.TryGetProperty("delay", out var dv) ? dv.GetInt32() : 0;
                    if (!string.IsNullOrEmpty(p)) _hotkeySwitchApps.Add((p, delay));
                }
            }
        }
        catch { /* ignore malformed defaultconf */ }
    }

    public bool IsExcluded(string exePath, string windowTitle)
    {
        if (!string.IsNullOrEmpty(exePath))
        {
            string fileName = Path.GetFileName(exePath);
            foreach (var app in _excludedApps)
            {
                if (string.Equals(fileName, app, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(exePath, app, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            foreach (var folder in _excludedFolders)
            {
                string normFolder = folder.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
                if (exePath.StartsWith(normFolder, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(Path.GetDirectoryName(exePath), folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        if (!string.IsNullOrEmpty(windowTitle))
        {
            foreach (var title in _excludedTitles)
            {
                if (windowTitle.Contains(title, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    public AppCompatibilityStrategy GetStrategy(string exePath)
    {
        if (string.IsNullOrEmpty(exePath))
            return new AppCompatibilityStrategy(false, false, DeactivateMenuMode.Normal, 0, false, 0);

        bool usePaste = _usePasteApps.Any(p => exePath.Contains(p, StringComparison.OrdinalIgnoreCase));
        bool unhook = _unhookApps.Any(p => exePath.Contains(p, StringComparison.OrdinalIgnoreCase));

        var dm = _deactivateMenuApps.FirstOrDefault(x => exePath.Contains(x.Path, StringComparison.OrdinalIgnoreCase));
        var sc = _specialCopyPasteApps.FirstOrDefault(x => exePath.Contains(x.Path, StringComparison.OrdinalIgnoreCase));
        var hk = _hotkeySwitchApps.FirstOrDefault(x => exePath.Contains(x.Path, StringComparison.OrdinalIgnoreCase));

        return new AppCompatibilityStrategy(
            UsePaste: usePaste || !string.IsNullOrEmpty(sc.Path),
            Unhook: unhook,
            DeactivateMenu: string.IsNullOrEmpty(dm.Path) ? DeactivateMenuMode.Normal : dm.Mode,
            SpecialCopyPasteDelayMs: sc.DelayMs,
            UseHotkeySwitching: !string.IsNullOrEmpty(hk.Path),
            HotkeySwitchDelayMs: hk.DelayMs);
    }
}
