namespace Langify.Core.Models;

public sealed class HotkeyBinding
{
    public HotkeyModifiers Modifiers { get; set; }
    public int VirtualKey { get; set; }
    public bool Enabled { get; set; } = true;

    public HotkeyBinding() { }

    public HotkeyBinding(HotkeyModifiers modifiers, int virtualKey, bool enabled = true)
    {
        Modifiers = modifiers;
        VirtualKey = virtualKey;
        Enabled = enabled;
    }

    public string FormatDisplay()
    {
        if (!Enabled || VirtualKey == 0)
            return string.Empty;

        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(FormatVirtualKey(VirtualKey));
        return string.Join(" + ", parts);
    }

    public static string FormatVirtualKey(int vk) => vk switch
    {
        0x03 => "Break",
        0x13 => "Break",
        0x14 => "Caps Lock",
        0x91 => "Scroll Lock",
        0x20 => "Space",
        0x0D => "Enter",
        0x09 => "Tab",
        0x1B => "Esc",
        0x2D => "Insert",
        0x2E => "Delete",
        0x24 => "Home",
        0x23 => "End",
        0x21 => "Page Up",
        0x22 => "Page Down",
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        _ => $"VK_{vk:X2}"
    };
}

public sealed class SoundEventConfig
{
    public bool Enabled { get; set; } = true;
    public string FileName { get; set; } = string.Empty;
}

public sealed class AppSettings
{
    // General
    public bool RunAtStartup { get; set; } = false;
    public bool RunAtStartupElevated { get; set; } = false;
    public bool AutoSwitchEnabled { get; set; } = true;
    public bool ShowTooltips { get; set; } = true;
    public string UiLanguage { get; set; } = "ru";
    public bool CheckDoubleClickSearch { get; set; } = false;
    public string SearchEngineUrl { get; set; } = "https://yandex.ru/search/?text={0}";

    // Indicator & Tray
    public bool ShowFloatingIndicator { get; set; } = false;
    public bool HideIndicatorAfterLayoutChange { get; set; } = false;
    public bool FixFloatingIndicator { get; set; } = false;
    public double FloatingIndicatorX { get; set; } = -1;
    public double FloatingIndicatorY { get; set; } = -1;
    public double FloatingIndicatorOpacity { get; set; } = 0.90;
    public bool ShowTrayFlags { get; set; } = true;
    public bool ShowTrayFlagsAlwaysInColor { get; set; } = false;
    public bool ShowLayoutInWindowIcon { get; set; } = false;

    // Typing Corrections
    public bool FixTwoUpperLetters { get; set; } = true;
    public bool FixInvertedCase { get; set; } = true;
    public bool FixAbbreviations { get; set; } = true;
    public bool DontConvertCapitals { get; set; } = true;
    public bool DisableCapsLock { get; set; } = false;
    public bool ScrollAsCaps { get; set; } = false;
    public bool DoubleSpaceComma { get; set; } = false;
    public bool DisableHotKeysWhenTurnedOff { get; set; } = false;
    public bool FullUnhookWhenDisabled { get; set; } = false;
    public bool DetectPasswords { get; set; } = true;

    // Layout Switching Keys
    public LayoutSwitchKeyMode LayoutSwitchKey { get; set; } = LayoutSwitchKeyMode.None;
    public LayoutSwitchKeyMode SecondaryLayoutSwitchKey { get; set; } = LayoutSwitchKeyMode.None;
    public bool OnlyRusEng { get; set; } = true;
    public bool SingleLayout { get; set; } = false;
    public uint RusLayoutAlias { get; set; } = 0x04190419;
    public uint EngLayoutAlias { get; set; } = 0x04090409;

    // Auto-Replace
    public bool AutoReplaceAlways { get; set; } = true;
    public bool ReplaceOnEnterAndTab { get; set; } = true;
    public bool ReplaceOnSpace { get; set; } = true;
    public bool ShowAutoReplaceInTrayMenu { get; set; } = false;
    public double AutoReplaceWindowOpacity { get; set; } = 0.95;

    // Clipboard
    public bool EnableClipboardHistory { get; set; } = true;
    public bool PersistentClipboardHistory { get; set; } = true;
    public int MaxClipboardHistoryItems { get; set; } = 50;
    public bool ShowClipboardConvertResultDialog { get; set; } = false;

    // Diary
    public bool EnableDiary { get; set; } = false;
    public int MinDiaryRecordWords { get; set; } = 4;
    public bool DiaryRetentionEnabled { get; set; } = false;
    public int DiarySaveDays { get; set; } = 30;
    public bool DiaryInExcludedApps { get; set; } = false;
    public bool AutoSaveClipboardToDiary { get; set; } = false;
    public bool AutoSaveClipboardToDiaryInExcludedApps { get; set; } = false;
    public string DiaryPasswordSalt { get; set; } = string.Empty;
    public string DiaryPasswordHash { get; set; } = string.Empty;

    // Troubleshooting
    public bool RestrictAfterBackspace { get; set; } = true;
    public bool RestrictAfterLeftArrow { get; set; } = true;
    public bool RestrictAfterRightArrow { get; set; } = true;
    public bool RestrictAfterUpArrow { get; set; } = true;
    public bool RestrictAfterDownArrow { get; set; } = true;
    public bool RestrictAfterDelete { get; set; } = true;
    public bool RestrictAfterManualLayoutChange { get; set; } = true;
    public bool OnlyTrackRusEngInput { get; set; } = true;
    public bool AutoSwitchRusEng { get; set; } = true;
    public bool DontSwitchOnTabAndEnter { get; set; } = false;
    public bool DontInteractWithExcludedApps { get; set; } = false;
    public bool StoreUserDataInAppFolder { get; set; } = false;

    // Rules
    public bool SuggestRuleAfterUndos { get; set; } = true;
    public int SuggestRuleUndoCount { get; set; } = 3;

    // Sounds
    public bool AllSoundsEnabled { get; set; } = true;
    public Dictionary<SoundEventType, SoundEventConfig> SoundEvents { get; set; } = CreateDefaultSounds();

    // Hotkeys
    public Dictionary<HotkeyAction, HotkeyBinding> Hotkeys { get; set; } = CreateDefaultHotkeys();

    public static Dictionary<SoundEventType, SoundEventConfig> CreateDefaultSounds() => new()
    {
        [SoundEventType.TypeRussian] = new() { Enabled = false, FileName = "typerus.wav" },
        [SoundEventType.TypeEnglish] = new() { Enabled = false, FileName = "typeeng.wav" },
        [SoundEventType.AutoSwitch] = new() { Enabled = true, FileName = "switch.wav" },
        [SoundEventType.Misprint] = new() { Enabled = true, FileName = "misprint.wav" },
        [SoundEventType.SwitchToRussian] = new() { Enabled = false, FileName = "ru.wav" },
        [SoundEventType.SwitchToEnglish] = new() { Enabled = false, FileName = "en.wav" },
        [SoundEventType.UndoOrConvert] = new() { Enabled = true, FileName = "reverse.wav" },
        [SoundEventType.ConvertSelection] = new() { Enabled = true, FileName = "reverse.wav" },
        [SoundEventType.ConvertClipboard] = new() { Enabled = true, FileName = "reverse.wav" },
        [SoundEventType.FixTwoUpperLetters] = new() { Enabled = true, FileName = "misprint.wav" },
        [SoundEventType.FixInvertedCase] = new() { Enabled = true, FileName = "misprint.wav" },
        [SoundEventType.ChangeCaseSelection] = new() { Enabled = true, FileName = "reverse.wav" },
        [SoundEventType.AutoReplace] = new() { Enabled = true, FileName = "replace.wav" },
        [SoundEventType.TransliterateSelection] = new() { Enabled = true, FileName = "reverse.wav" },
        [SoundEventType.Backspace] = new() { Enabled = false, FileName = "typeeng.wav" },
        [SoundEventType.AutoReplaceAvailable] = new() { Enabled = false, FileName = "replace.wav" }
    };

    public static Dictionary<HotkeyAction, HotkeyBinding> CreateDefaultHotkeys() => new()
    {
        [HotkeyAction.UndoOrConvertLastWord] = new(HotkeyModifiers.None, 0x13), // Pause / Break
        [HotkeyAction.ConvertSelection] = new(HotkeyModifiers.Shift, 0x13), // Shift + Break
        [HotkeyAction.SwitchLayout] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.TransliterateSelection] = new(HotkeyModifiers.Alt, 0x13), // Alt + Break
        [HotkeyAction.ChangeCaseSelection] = new(HotkeyModifiers.Alt, 0x91), // Alt + ScrollLock
        [HotkeyAction.NumberToText] = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x4E, false),
        [HotkeyAction.ToggleAutoSwitch] = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x50, false),
        [HotkeyAction.ToggleSounds] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.PasteUnformatted] = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x56, false),
        [HotkeyAction.ShowAutoReplaceList] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.ShowAutoReplacePopupMenu] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.AddSelectionToAutoReplace] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.ShowClipboardHistory] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.ConvertClipboard] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.TransliterateClipboard] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.OpenDiary] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SaveClipboardToDiary] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SaveSelectionToDiary] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.MinimizeActiveWindow] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.MaximizeRestoreActiveWindow] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SearchYandex] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SearchGoogle] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SearchWikipediaRu] = new(HotkeyModifiers.None, 0, false),
        [HotkeyAction.SearchWikipediaEn] = new(HotkeyModifiers.None, 0, false)
    };
}
