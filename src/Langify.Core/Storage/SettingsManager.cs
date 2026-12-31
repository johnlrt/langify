using System.Xml.Linq;
using Langify.Core.Models;

namespace Langify.Core.Storage;

/// <summary>
/// Persists AppSettings in preferences.xml (&lt;PuntoSwitcherSettings version="4.5"&gt;)
/// with atomic backup and userdata.local portable-mode detection.
/// </summary>
public sealed class SettingsManager
{
    public const string LocalMarkerFileName = "userdata.local";
    public const string PreferencesFileName = "preferences.xml";

    public string AppDirectory { get; }
    public string RoamingDataDirectory { get; }
    public string DataDirectory => File.Exists(Path.Combine(AppDirectory, LocalMarkerFileName))
        ? AppDirectory
        : RoamingDataDirectory;

    public string PreferencesPath => Path.Combine(DataDirectory, PreferencesFileName);

    public SettingsManager(string? appDirectory = null, string? roamingDirectory = null)
    {
        AppDirectory = appDirectory ?? AppContext.BaseDirectory;
        RoamingDataDirectory = roamingDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Langify");
    }

    public void EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
    }

    public void SetStoreInAppFolder(bool storeLocally)
    {
        var marker = Path.Combine(AppDirectory, LocalMarkerFileName);
        if (storeLocally)
        {
            File.WriteAllText(marker, "local");
        }
        else if (File.Exists(marker))
        {
            File.Delete(marker);
        }
    }

    public AppSettings Load()
    {
        var path = PreferencesPath;
        if (!File.Exists(path))
        {
            var def = new AppSettings
            {
                StoreUserDataInAppFolder = File.Exists(Path.Combine(AppDirectory, LocalMarkerFileName))
            };
            return def;
        }

        try
        {
            var doc = XDocument.Load(path);
            var root = doc.Root;
            if (root == null || root.Name != "PuntoSwitcherSettings")
                return new AppSettings();

            var s = new AppSettings
            {
                RunAtStartup = ReadBool(root, "RunAtStartup", false),
                RunAtStartupElevated = ReadBool(root, "RunAtStartupElevated", false),
                AutoSwitchEnabled = ReadBool(root, "AutoSwitchEnabled", true),
                ShowTooltips = ReadBool(root, "ShowTooltips", true),
                UiLanguage = ReadStr(root, "UiLanguage", "ru"),
                CheckDoubleClickSearch = ReadBool(root, "CheckDoubleClickSearch", false),
                SearchEngineUrl = ReadStr(root, "SearchEngineUrl", "https://yandex.ru/search/?text={0}"),

                ShowFloatingIndicator = ReadBool(root, "ShowFormsFiller", false),
                HideIndicatorAfterLayoutChange = ReadBool(root, "HidePopIndicAfterLayoutChange", false),
                FixFloatingIndicator = ReadBool(root, "FixPopupIndicator", false),
                FloatingIndicatorX = ReadDouble(root, "PopupIndicatorX", -1),
                FloatingIndicatorY = ReadDouble(root, "PopupIndicatorY", -1),
                FloatingIndicatorOpacity = ReadDouble(root, "FloatingIndicatorOpacity", 0.90),
                ShowTrayFlags = ReadBool(root, "ShowLayoutFlags", true),
                ShowTrayFlagsAlwaysInColor = ReadBool(root, "ShowLayoutFlagsAlwaysInColor", false),
                ShowLayoutInWindowIcon = ReadBool(root, "ShowCurLayoutInWndIcon", false),

                FixTwoUpperLetters = ReadBool(root, "FixTwoUpperLetters", true),
                FixInvertedCase = ReadBool(root, "FixInvertedCase", true),
                FixAbbreviations = ReadBool(root, "FixAbbreviations", false),
                DontConvertCapitals = ReadBool(root, "DontConvertCapitals", true),
                DisableCapsLock = ReadBool(root, "DisableCapsLock", false),
                ScrollAsCaps = ReadBool(root, "ScrollAsCaps", false),
                DoubleSpaceComma = ReadBool(root, "DoubleSpaceComma", false),
                DisableHotKeysWhenTurnedOff = ReadBool(root, "DisableHotKeysWhenTurnedOff", false),
                FullUnhookWhenDisabled = ReadBool(root, "FullUnhookWhenDisabled", false),
                DetectPasswords = ReadBool(root, "DetectPasswords", true),

                LayoutSwitchKey = ReadEnum(root, "LayoutSwitchKey", LayoutSwitchKeyMode.None),
                SecondaryLayoutSwitchKey = ReadEnum(root, "SecondaryLayoutSwitchKey", LayoutSwitchKeyMode.None),
                OnlyRusEng = ReadBool(root, "OnlyRusEng", true),
                SingleLayout = ReadBool(root, "SingleLayout", false),
                RusLayoutAlias = ReadUInt(root, "RusLayoutAlias", 0x04190419),
                EngLayoutAlias = ReadUInt(root, "EngLayoutAlias", 0x04090409),

                AutoReplaceAlways = ReadBool(root, "AutoReplaceAlways", true),
                ReplaceOnEnterAndTab = ReadBool(root, "ReplaceOnEnterAndTab", true),
                ReplaceOnSpace = ReadBool(root, "ReplaceOnSpace", true),
                ShowAutoReplaceInTrayMenu = ReadBool(root, "ShowQuickWordsListInLeftBtnMenu", false),
                AutoReplaceWindowOpacity = ReadDouble(root, "AutoReplaceWindowOpacity", 0.95),

                EnableClipboardHistory = ReadBool(root, "EnableClipboardHistory", true),
                PersistentClipboardHistory = ReadBool(root, "PersistentClipboardHistory", true),
                MaxClipboardHistoryItems = ReadInt(root, "MaxClipboardHistoryItems", 50),
                ShowClipboardConvertResultDialog = ReadBool(root, "ShowClipboardConvertResultDialog", false),

                EnableDiary = ReadBool(root, "EnableDiary", false),
                MinDiaryRecordWords = ReadInt(root, "MinDiaryRecordWords", 4),
                DiaryRetentionEnabled = ReadBool(root, "DiaryRetentionEnabled", false),
                DiarySaveDays = ReadInt(root, "DiarySaveDays", 30),
                DiaryInExcludedApps = !ReadBool(root, "TurnOffDiaryInProgExceptions", true),
                AutoSaveClipboardToDiary = ReadBool(root, "AutoSaveClipboardToDiary", false),
                AutoSaveClipboardToDiaryInExcludedApps = !ReadBool(root, "DisableAutoSaveClipboardToDiaryInProgExceptions", true),
                DiaryPasswordSalt = ReadStr(root, "DiaryPasswordSalt", string.Empty),
                DiaryPasswordHash = ReadStr(root, "DiaryPasswordHash", string.Empty),

                RestrictAfterBackspace = ReadBool(root, "RestrictAfterBackspace", true),
                RestrictAfterLeftArrow = ReadBool(root, "RestrictAfterLeftArrow", true),
                RestrictAfterRightArrow = ReadBool(root, "RestrictAfterRightArrow", true),
                RestrictAfterUpArrow = ReadBool(root, "RestrictAfterUpArrow", true),
                RestrictAfterDownArrow = ReadBool(root, "RestrictAfterDownArrow", true),
                RestrictAfterDelete = ReadBool(root, "RestrictAfterDelete", true),
                RestrictAfterManualLayoutChange = ReadBool(root, "RestrictAfterManualLayoutChange", true),
                OnlyTrackRusEngInput = ReadBool(root, "OnlyTrackRusEngInput", true),
                AutoSwitchRusEng = ReadBool(root, "AutoSwitchRusEng", true),
                DontSwitchOnTabAndEnter = ReadBool(root, "DontSwitchOnTabAndEnter", false),
                DontInteractWithExcludedApps = ReadBool(root, "DontInteractWithExcludedApps", false),
                StoreUserDataInAppFolder = File.Exists(Path.Combine(AppDirectory, LocalMarkerFileName)),

                SuggestRuleAfterUndos = ReadBool(root, "ShowPopupOnException", true),
                SuggestRuleUndoCount = Math.Clamp(ReadInt(root, "ExceptionCount", 3), 1, 20),

                AllSoundsEnabled = ReadBool(root, "AllSoundsEnabled", true)
            };

            var soundsEl = root.Element("Sounds");
            if (soundsEl != null)
            {
                foreach (var el in soundsEl.Elements("Sound"))
                {
                    if (Enum.TryParse<SoundEventType>(el.Attribute("event")?.Value, out var ev))
                    {
                        s.SoundEvents[ev] = new SoundEventConfig
                        {
                            Enabled = bool.TryParse(el.Attribute("enabled")?.Value, out var en) && en,
                            FileName = el.Attribute("file")?.Value ?? string.Empty
                        };
                    }
                }
            }

            var hotkeysEl = root.Element("PuntoHotkeys");
            if (hotkeysEl != null)
            {
                foreach (var el in hotkeysEl.Elements("Hotkey"))
                {
                    if (Enum.TryParse<HotkeyAction>(el.Attribute("action")?.Value, out var act))
                    {
                        s.Hotkeys[act] = new HotkeyBinding
                        {
                            Modifiers = Enum.TryParse<HotkeyModifiers>(el.Attribute("mod")?.Value, out var m) ? m : HotkeyModifiers.None,
                            VirtualKey = int.TryParse(el.Attribute("vk")?.Value, out var vk) ? vk : 0,
                            Enabled = !bool.TryParse(el.Attribute("enabled")?.Value, out var en) || en
                        };
                    }
                }
            }

            return s;
        }
        catch
        {
            var backup = path + ".bak";
            if (File.Exists(backup))
            {
                try
                {
                    File.Copy(backup, path, overwrite: true);
                    return LoadWithoutBackupFallback(path);
                }
                catch { /* ignore */ }
            }
            return new AppSettings();
        }
    }

    private AppSettings LoadWithoutBackupFallback(string path)
    {
        var doc = XDocument.Load(path);
        var root = doc.Root!;
        return new AppSettings
        {
            AutoSwitchEnabled = ReadBool(root, "AutoSwitchEnabled", true),
            UiLanguage = ReadStr(root, "UiLanguage", "ru")
        };
    }

    public void Save(AppSettings s)
    {
        EnsureDataDirectory();
        var root = new XElement("PuntoSwitcherSettings",
            new XAttribute("version", "4.5"),
            Elem("RunAtStartup", s.RunAtStartup),
            Elem("RunAtStartupElevated", s.RunAtStartupElevated),
            Elem("AutoSwitchEnabled", s.AutoSwitchEnabled),
            Elem("ShowTooltips", s.ShowTooltips),
            Elem("UiLanguage", s.UiLanguage),
            Elem("CheckDoubleClickSearch", s.CheckDoubleClickSearch),
            Elem("SearchEngineUrl", s.SearchEngineUrl),

            Elem("ShowFormsFiller", s.ShowFloatingIndicator),
            Elem("HidePopIndicAfterLayoutChange", s.HideIndicatorAfterLayoutChange),
            Elem("FixPopupIndicator", s.FixFloatingIndicator),
            Elem("PopupIndicatorX", s.FloatingIndicatorX),
            Elem("PopupIndicatorY", s.FloatingIndicatorY),
            Elem("FloatingIndicatorOpacity", s.FloatingIndicatorOpacity),
            Elem("ShowLayoutFlags", s.ShowTrayFlags),
            Elem("ShowLayoutFlagsAlwaysInColor", s.ShowTrayFlagsAlwaysInColor),
            Elem("ShowCurLayoutInWndIcon", s.ShowLayoutInWindowIcon),

            Elem("FixTwoUpperLetters", s.FixTwoUpperLetters),
            Elem("FixInvertedCase", s.FixInvertedCase),
            Elem("FixAbbreviations", s.FixAbbreviations),
            Elem("DontConvertCapitals", s.DontConvertCapitals),
            Elem("DisableCapsLock", s.DisableCapsLock),
            Elem("ScrollAsCaps", s.ScrollAsCaps),
            Elem("DoubleSpaceComma", s.DoubleSpaceComma),
            Elem("DisableHotKeysWhenTurnedOff", s.DisableHotKeysWhenTurnedOff),
            Elem("FullUnhookWhenDisabled", s.FullUnhookWhenDisabled),
            Elem("DetectPasswords", s.DetectPasswords),

            Elem("LayoutSwitchKey", s.LayoutSwitchKey),
            Elem("SecondaryLayoutSwitchKey", s.SecondaryLayoutSwitchKey),
            Elem("OnlyRusEng", s.OnlyRusEng),
            Elem("SingleLayout", s.SingleLayout),
            Elem("RusLayoutAlias", s.RusLayoutAlias),
            Elem("EngLayoutAlias", s.EngLayoutAlias),

            Elem("AutoReplaceAlways", s.AutoReplaceAlways),
            Elem("ReplaceOnEnterAndTab", s.ReplaceOnEnterAndTab),
            Elem("ReplaceOnSpace", s.ReplaceOnSpace),
            Elem("ShowQuickWordsListInLeftBtnMenu", s.ShowAutoReplaceInTrayMenu),
            Elem("AutoReplaceWindowOpacity", s.AutoReplaceWindowOpacity),

            Elem("EnableClipboardHistory", s.EnableClipboardHistory),
            Elem("PersistentClipboardHistory", s.PersistentClipboardHistory),
            Elem("MaxClipboardHistoryItems", s.MaxClipboardHistoryItems),
            Elem("ShowClipboardConvertResultDialog", s.ShowClipboardConvertResultDialog),

            Elem("EnableDiary", s.EnableDiary),
            Elem("MinDiaryRecordWords", s.MinDiaryRecordWords),
            Elem("DiaryRetentionEnabled", s.DiaryRetentionEnabled),
            Elem("DiarySaveDays", s.DiarySaveDays),
            Elem("TurnOffDiaryInProgExceptions", !s.DiaryInExcludedApps),
            Elem("AutoSaveClipboardToDiary", s.AutoSaveClipboardToDiary),
            Elem("DisableAutoSaveClipboardToDiaryInProgExceptions", !s.AutoSaveClipboardToDiaryInExcludedApps),
            Elem("DiaryPasswordSalt", s.DiaryPasswordSalt),
            Elem("DiaryPasswordHash", s.DiaryPasswordHash),

            Elem("RestrictAfterBackspace", s.RestrictAfterBackspace),
            Elem("RestrictAfterLeftArrow", s.RestrictAfterLeftArrow),
            Elem("RestrictAfterRightArrow", s.RestrictAfterRightArrow),
            Elem("RestrictAfterUpArrow", s.RestrictAfterUpArrow),
            Elem("RestrictAfterDownArrow", s.RestrictAfterDownArrow),
            Elem("RestrictAfterDelete", s.RestrictAfterDelete),
            Elem("RestrictAfterManualLayoutChange", s.RestrictAfterManualLayoutChange),
            Elem("OnlyTrackRusEngInput", s.OnlyTrackRusEngInput),
            Elem("AutoSwitchRusEng", s.AutoSwitchRusEng),
            Elem("DontSwitchOnTabAndEnter", s.DontSwitchOnTabAndEnter),
            Elem("DontInteractWithExcludedApps", s.DontInteractWithExcludedApps),

            Elem("ShowPopupOnException", s.SuggestRuleAfterUndos),
            Elem("ExceptionCount", s.SuggestRuleUndoCount),
            Elem("AllSoundsEnabled", s.AllSoundsEnabled),

            new XElement("Sounds",
                s.SoundEvents.Select(kv => new XElement("Sound",
                    new XAttribute("event", kv.Key.ToString()),
                    new XAttribute("enabled", kv.Value.Enabled),
                    new XAttribute("file", kv.Value.FileName)))),

            new XElement("PuntoHotkeys",
                s.Hotkeys.Select(kv => new XElement("Hotkey",
                    new XAttribute("action", kv.Key.ToString()),
                    new XAttribute("mod", kv.Value.Modifiers.ToString()),
                    new XAttribute("vk", kv.Value.VirtualKey),
                    new XAttribute("enabled", kv.Value.Enabled))))
        );

        var path = PreferencesPath;
        var tmp = path + ".tmp";
        var bak = path + ".bak";
        new XDocument(new XDeclaration("1.0", "utf-8", "yes"), root).Save(tmp);
        if (File.Exists(path))
            File.Copy(path, bak, overwrite: true);
        File.Move(tmp, path, overwrite: true);
    }

    private static XElement Elem(string name, object value) =>
        new(name, Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);

    private static string ReadStr(XElement root, string name, string fallback) =>
        root.Element(name)?.Value ?? fallback;

    private static bool ReadBool(XElement root, string name, bool fallback) =>
        bool.TryParse(root.Element(name)?.Value, out var v) ? v : fallback;

    private static int ReadInt(XElement root, string name, int fallback) =>
        int.TryParse(root.Element(name)?.Value, out var v) ? v : fallback;

    private static uint ReadUInt(XElement root, string name, uint fallback) =>
        uint.TryParse(root.Element(name)?.Value, out var v) ? v : fallback;

    private static double ReadDouble(XElement root, string name, double fallback) =>
        double.TryParse(root.Element(name)?.Value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static T ReadEnum<T>(XElement root, string name, T fallback) where T : struct, Enum =>
        Enum.TryParse<T>(root.Element(name)?.Value, out var v) ? v : fallback;
}
