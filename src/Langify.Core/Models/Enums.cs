namespace Langify.Core.Models;

public enum InputLanguage
{
    Unknown = 0,
    English = 1,
    Russian = 2,
    Other = 3
}

public enum ScriptType
{
    Neutral = 0,
    English = 1,
    Russian = 2,
    Mixed = 3
}

/// <summary>
/// All 16 layout switching key modes observed in Punto Switcher.
/// </summary>
public enum LayoutSwitchKeyMode
{
    None = 0,
    RightCtrl = 1,
    LeftCtrl = 2,
    RightShift = 3,
    LeftShift = 4,
    CapsLock = 5,
    AltSpace = 6,
    CtrlSpace = 7,
    WinSpace = 8,
    EitherCtrl = 9,
    EitherShift = 10,
    LeftShiftRuRightShiftEn = 11,
    LeftShiftEnRightShiftRu = 12,
    LeftCtrlEnRightCtrlRu = 13,
    LeftCtrlRuRightCtrlEn = 14,
    LeftShiftEnLeftCtrlRu = 15,
    RightShiftEnRightCtrlRu = 16
}

public enum HotkeyAction
{
    UndoOrConvertLastWord,
    ConvertSelection,
    SwitchLayout,
    TransliterateSelection,
    ChangeCaseSelection,
    NumberToText,
    ToggleAutoSwitch,
    ToggleSounds,
    PasteUnformatted,
    ShowAutoReplaceList,
    ShowAutoReplacePopupMenu,
    AddSelectionToAutoReplace,
    ShowClipboardHistory,
    ConvertClipboard,
    TransliterateClipboard,
    OpenDiary,
    SaveClipboardToDiary,
    SaveSelectionToDiary,
    MinimizeActiveWindow,
    MaximizeRestoreActiveWindow,
    SearchYandex,
    SearchGoogle,
    SearchWikipediaRu,
    SearchWikipediaEn
}

public enum SoundEventType
{
    TypeRussian,
    TypeEnglish,
    AutoSwitch,
    Misprint,
    SwitchToRussian,
    SwitchToEnglish,
    UndoOrConvert,
    ConvertSelection,
    ConvertClipboard,
    FixTwoUpperLetters,
    FixInvertedCase,
    ChangeCaseSelection,
    AutoReplace,
    TransliterateSelection,
    Backspace,
    AutoReplaceAvailable
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8
}
