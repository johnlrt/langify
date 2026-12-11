using System.Diagnostics;
using System.Text;
using System.Windows.Threading;
using Langify.App.Interop;
using Langify.Core.AutoReplace;
using Langify.Core.Clipboard;
using Langify.Core.Corrections;
using Langify.Core.Diary;
using Langify.Core.Exclusions;
using Langify.Core.Layout;
using Langify.Core.Models;
using Langify.Core.Storage;
using Langify.Core.Switching;
using Langify.Core.Transforms;
using Langify.Core.Translit;

namespace Langify.App.Services;

public sealed class AppOrchestrator : IDisposable
{
    public SettingsManager SettingsManager { get; }
    public AppSettings Settings { get; private set; }
    public SwitchEngine SwitchEngine { get; } = new();
    public TypingCorrectionEngine CorrectionEngine { get; } = new();
    public TranslitEngine TranslitEngine { get; } = new();
    public AutoReplaceEngine AutoReplaceEngine { get; } = new();
    public ExclusionManager ExclusionManager { get; } = new();
    public DiaryStore DiaryStore { get; private set; }
    public ClipboardHistoryStore ClipboardHistory { get; } = new();
    public LayoutService LayoutService { get; } = new();
    public SoundService SoundService { get; }
    public TextReplacementService TextService { get; }
    public KeyboardHookService HookService { get; }
    public ClipboardMonitorService ClipboardMonitor { get; } = new();
    public TrayIconService? TrayService { get; private set; }

    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _pollTimer;
    private readonly StringBuilder _wordBuffer = new();
    private readonly StringBuilder _diaryBuffer = new();
    private readonly object _stateLock = new();

    private bool _wordRestricted;
    private bool _lastWasSpace;
    private bool _isUnhookedForExcludedApp;
    private IntPtr _lastHwnd;
    private IntPtr _cachedInfoHwnd;
    private IntPtr _lastPolledHwnd;
    private string _lastLangCode = "EN";
    private InputLanguage _lastLang = InputLanguage.English;
    private DateTime _ignoreLangChangeUntilUtc = DateTime.MinValue;

    // Cached foreground state (updated in PollForegroundState + window change so hook never runs slow OpenProcess)
    private ForegroundWindowInfo _cachedFg = new(IntPtr.Zero, 0, 0, "", "", "", "", false);
    private bool _cachedExcluded;
    private AppCompatibilityStrategy _cachedStrategy = new(false, false, DeactivateMenuMode.Normal, 0, false, 0);

    // Undo state (tracks full converted word even after mid-word switch + further typing)
    private string? _lastAutoOriginal;
    private string? _lastAutoConverted;
    private string _lastAutoTrailing = "";
    private InputLanguage _lastAutoOrigLang;
    private bool _currentWordWasAutoSwitched;
    private int _consecutiveUndos;

    // UI events
    public event Action<string, InputLanguage, bool, System.Windows.Point?>? IndicatorStateChanged;
    public event Action<string>? RuleSuggestionRequested;
    public event Action<string>? NotificationRequested;
    public event Action<string>? ClipboardConvertResultRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenDiaryRequested;
    public event Action? OpenAutoReplaceListRequested;
    public event Action? OpenClipboardHistoryRequested;
    public event Action? OpenLayoutsRequested;
    public event Action? OpenAboutRequested;
    public event Action? ExitRequested;

    public string AppDataDirectory => SettingsManager.DataDirectory;
    public string BuiltInDataDirectory { get; }

    public AppOrchestrator(Dispatcher dispatcher, bool headlessSmokeTest = false)
    {
        _dispatcher = dispatcher;
        BuiltInDataDirectory = Path.Combine(AppContext.BaseDirectory, "Data");
        SettingsManager = new SettingsManager();
        SettingsManager.EnsureDataDirectory();
        Settings = SettingsManager.Load();

        SoundService = new SoundService(Path.Combine(AppContext.BaseDirectory, "Sounds"));
        DiaryStore = new DiaryStore(Path.Combine(AppDataDirectory, "diary.dat"));
        DiaryStore.ConfigureProtection(Settings);
        DiaryStore.Load();
        if (Settings.DiaryRetentionEnabled)
            DiaryStore.PruneOlderThanDays(Settings.DiarySaveDays);

        LoadAllDataEngines();

        TextService = new TextReplacementService(LayoutService);
        TextService.InternalClipboardOperationStarted += () => ClipboardMonitor.SuppressBriefly(400);

        HookService = new KeyboardHookService(
            _dispatcher,
            () => Settings,
            () => TextService.IsInjecting,
            TryHandleHotkey,
            TryProcessKeySynchronously,
            ResetWordBufferSync);

        HookService.SingleKeySwitchTriggered += OnSingleKeySwitch;
        HookService.DoubleClickDetected += OnDoubleClick;

        ClipboardMonitor.ClipboardTextChanged += OnClipboardTextChanged;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _pollTimer.Tick += (_, _) => PollForegroundState();

        if (!headlessSmokeTest)
        {
            TrayService = new TrayIconService();
            WireTrayEvents();
        }
    }

    public void Start()
    {
        if (!Settings.FullUnhookWhenDisabled || Settings.AutoSwitchEnabled)
            HookService.InstallHooks();

        ClipboardMonitor.Start();
        _pollTimer.Start();
        PollForegroundState(forceUpdate: true);
    }

    public void LoadAllDataEngines()
    {
        SwitchEngine.LoadBuiltInData(BuiltInDataDirectory);
        SwitchEngine.LoadUserRules(Path.Combine(AppDataDirectory, "user.dic"));
        TranslitEngine.Load(BuiltInDataDirectory, AppDataDirectory);
        AutoReplaceEngine.Load(Path.Combine(AppDataDirectory, "replace.dat"));
        ExclusionManager.LoadCompatibilityConfig(Path.Combine(BuiltInDataDirectory, "defaultconf.json"));
        ExclusionManager.LoadUserExclusions(AppDataDirectory);

        string clipPath = Path.Combine(AppDataDirectory, "clipboard_history.dat");
        if (Settings.PersistentClipboardHistory)
            ClipboardHistory.Load(clipPath);
    }

    public void SaveSettings(AppSettings updated)
    {
        bool prevLocal = Settings.StoreUserDataInAppFolder;
        Settings = updated;

        if (prevLocal != updated.StoreUserDataInAppFolder)
            SettingsManager.SetStoreInAppFolder(updated.StoreUserDataInAppFolder);

        SettingsManager.Save(Settings);
        StartupService.ApplyAutostart(Settings.RunAtStartup, Settings.RunAtStartupElevated);

        if (Settings.FullUnhookWhenDisabled && !Settings.AutoSwitchEnabled)
            HookService.UninstallHooks();
        else if (!HookService.IsHooked)
            HookService.InstallHooks();

        PollForegroundState(forceUpdate: true);
    }

    public void PersistUserDataFiles()
    {
        SwitchEngine.SaveUserRules(Path.Combine(AppDataDirectory, "user.dic"));
        TranslitEngine.Save(AppDataDirectory);
        AutoReplaceEngine.Save(Path.Combine(AppDataDirectory, "replace.dat"));
        ExclusionManager.SaveUserExclusions(AppDataDirectory);
        if (Settings.PersistentClipboardHistory)
            ClipboardHistory.Save(Path.Combine(AppDataDirectory, "clipboard_history.dat"));
    }

    private void WireTrayEvents()
    {
        if (TrayService == null) return;
        TrayService.ToggleAutoSwitchRequested += ToggleAutoSwitch;
        TrayService.ToggleSoundsRequested += ToggleSounds;
        TrayService.ToggleDiaryRequested += ToggleDiary;
        TrayService.OpenDiaryRequested += () => OpenDiaryRequested?.Invoke();
        TrayService.ShowClipboardHistoryRequested += () => OpenClipboardHistoryRequested?.Invoke();
        TrayService.ConvertClipboardRequested += ConvertClipboard;
        TrayService.TransliterateClipboardRequested += TransliterateClipboard;
        TrayService.PasteUnformattedRequested += () => TextService.PasteUnformatted();
        TrayService.ShowAutoReplaceListRequested += () => OpenAutoReplaceListRequested?.Invoke();
        TrayService.InsertAutoReplaceRequested += InsertAutoReplaceDirectly;
        TrayService.ToggleFixIndicatorRequested += () =>
        {
            Settings.FixFloatingIndicator = !Settings.FixFloatingIndicator;
            SaveSettings(Settings);
        };
        TrayService.OpenSettingsRequested += () => OpenSettingsRequested?.Invoke();
        TrayService.OpenLayoutsRequested += () => OpenLayoutsRequested?.Invoke();
        TrayService.OpenAboutRequested += () => OpenAboutRequested?.Invoke();
        TrayService.ExitRequested += () => ExitRequested?.Invoke();
        TrayService.LeftClickSwitchRequested += () =>
        {
            if (Settings.ShowAutoReplaceInTrayMenu && AutoReplaceEngine.Items.Count > 0)
                OpenAutoReplaceListRequested?.Invoke();
            else
                ToggleAutoSwitch();
        };
    }

    private void RefreshCachedForegroundIfNeeded(IntPtr fgHwnd)
    {
        if (fgHwnd == _cachedInfoHwnd) return;
        _cachedInfoHwnd = fgHwnd;
        var fg = WindowHelper.GetForegroundInfo();
        _cachedFg = fg;
        _cachedExcluded = ExclusionManager.IsExcluded(fg.ExePath, fg.Title);
        _cachedStrategy = ExclusionManager.GetStrategy(fg.ExePath);
        _isUnhookedForExcludedApp = _cachedStrategy.Unhook || (_cachedExcluded && Settings.DontInteractWithExcludedApps);
    }

    private void PollForegroundState(bool forceUpdate = false)
    {
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        bool bufferWindowChanged = false;
        lock (_stateLock)
        {
            if (fgHwnd != _lastHwnd)
            {
                _lastHwnd = fgHwnd;
                _wordBuffer.Clear();
                _wordRestricted = false;
                _lastWasSpace = false;
                _currentWordWasAutoSwitched = false;
                bufferWindowChanged = true;
            }
        }

        bool windowChanged = bufferWindowChanged || fgHwnd != _lastPolledHwnd;
        _lastPolledHwnd = fgHwnd;
        if (windowChanged)
        {
            FlushDiaryBuffer();
            RefreshCachedForegroundIfNeeded(fgHwnd);
        }

        var layoutInfo = LayoutService.GetForegroundLayout(Settings);
        var lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);
        bool langChanged = layoutInfo.ShortCode != _lastLangCode;

        if (windowChanged && Settings.SingleLayout && _lastLang is InputLanguage.Russian or InputLanguage.English && lang != _lastLang)
        {
            _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
            LayoutService.SwitchForegroundToLanguage(_lastLang, Settings);
            layoutInfo = LayoutService.GetForegroundLayout(Settings);
            lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);
        }
        else if (!windowChanged && langChanged && DateTime.UtcNow > _ignoreLangChangeUntilUtc)
        {
            lock (_stateLock)
            {
                if (_wordBuffer.Length > 0 && Settings.RestrictAfterManualLayoutChange)
                    _wordRestricted = true;
            }
        }

        _lastLangCode = layoutInfo.ShortCode;
        _lastLang = lang;

        if (windowChanged || langChanged || forceUpdate)
            TrayService?.UpdateState(Settings, layoutInfo.ShortCode, AutoReplaceEngine.Items);

        bool isPwd = WindowHelper.CheckFocusIsPassword(_cachedFg.ThreadId);
        var caretPt = Settings.FixFloatingIndicator ? null : WindowHelper.TryGetCaretOrCursorScreenPoint();
        IndicatorStateChanged?.Invoke(layoutInfo.ShortCode, lang, Settings.ShowFloatingIndicator && !isPwd, caretPt);
    }

    /// <summary>
    /// Runs synchronously inside WH_KEYBOARD_LL (fast O(1) lookups only).
    /// Returns true when the triggering keystroke should be swallowed because an atomic replacement is queued.
    /// </summary>
    private bool TryProcessKeySynchronously(KeyTypedArgs e)
    {
        IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
        lock (_stateLock)
        {
            if (fgHwnd != _lastHwnd)
            {
                _lastHwnd = fgHwnd;
                _wordBuffer.Clear();
                _wordRestricted = false;
                _lastWasSpace = false;
                _currentWordWasAutoSwitched = false;
            }
        }

        if (fgHwnd != _cachedInfoHwnd)
        {
            _cachedExcluded = false;
            _isUnhookedForExcludedApp = false;
            _dispatcher.BeginInvoke(() => RefreshCachedForegroundIfNeeded(fgHwnd));
        }

        if (_isUnhookedForExcludedApp)
        {
            lock (_stateLock) _wordBuffer.Clear();
            return false;
        }

        if (_cachedExcluded && Settings.DontInteractWithExcludedApps)
            return false;

        uint fgTid = fgHwnd != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fgHwnd, out _) : 0;
        if (WindowHelper.CheckFocusIsPassword(fgTid))
        {
            lock (_stateLock) _wordBuffer.Clear();
            return false;
        }

        var layoutInfo = LayoutService.GetForegroundLayout(Settings);
        var lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);

        // Diary typing capture (dispatched asynchronously)
        if (Settings.EnableDiary && DiaryStore.IsUnlocked && (!_cachedExcluded || Settings.DiaryInExcludedApps))
        {
            _dispatcher.BeginInvoke(() => AppendDiaryKey(e));
        }

        lock (_stateLock)
        {
            if (e.IsBackspace)
            {
                if (_wordBuffer.Length > 0) _wordBuffer.Length--;
                if (_wordBuffer.Length == 0)
                {
                    _wordRestricted = false;
                    _currentWordWasAutoSwitched = false;
                }
                else if (Settings.RestrictAfterBackspace)
                {
                    _wordRestricted = true;
                }
                _lastWasSpace = false;
                _dispatcher.BeginInvoke(() => SoundService.PlayEvent(Settings, SoundEventType.Backspace));
                return false;
            }

            if (e.IsResetNavigationKey)
            {
                _wordBuffer.Clear();
                _wordRestricted = false;
                _lastWasSpace = false;
                _currentWordWasAutoSwitched = false;
                return false;
            }

            // Printable word character (not separator)
            if (!string.IsNullOrEmpty(e.ProducedText) && !e.IsWordSeparator)
            {
                _wordBuffer.Append(e.ProducedText);
                _lastWasSpace = false;
                string currentWord = _wordBuffer.ToString();

                _dispatcher.BeginInvoke(() =>
                    SoundService.PlayEvent(Settings, lang == InputLanguage.Russian ? SoundEventType.TypeRussian : SoundEventType.TypeEnglish));

                if (Settings.AutoSwitchEnabled && !_cachedExcluded && !_wordRestricted &&
                    (!Settings.AutoSwitchRusEng || lang is InputLanguage.Russian or InputLanguage.English))
                {
                    var dec = SwitchEngine.EvaluateWord(
                        currentWord,
                        lang,
                        isWordBoundary: false,
                        dontConvertCapitals: !Settings.FixAbbreviations,
                        detectPasswords: Settings.DetectPasswords,
                        onlyRusEng: Settings.OnlyTrackRusEngInput);

                    if (dec.ShouldSwitch)
                    {
                        // Delete the (len - 1) chars already in target app, swallow current triggering char,
                        // and emit the full converted word!
                        int charsAlreadyInApp = currentWord.Length - e.ProducedText.Length;
                        PrepareUndo(currentWord, dec.ConvertedText, "", lang);
                        _wordBuffer.Clear();
                        _wordBuffer.Append(dec.ConvertedText);
                        _currentWordWasAutoSwitched = true;
                        _wordRestricted = false;

                        var strat = _cachedStrategy;
                        _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(500);
                        LayoutService.PostLayoutChangeNonBlocking(dec.TargetLanguage, Settings);
                        _dispatcher.BeginInvoke(() =>
                        {
                            TextService.ReplaceLastWord(charsAlreadyInApp, dec.ConvertedText, dec.TargetLanguage, Settings, strat);
                            SoundService.PlayEvent(Settings, SoundEventType.AutoSwitch);
                            PollForegroundState(forceUpdate: true);
                        });
                        return true; // Swallow triggering keystroke!
                    }
                }
                return false;
            }

            // Word separator (Space, Enter, Tab, !, ?, etc.)
            if (e.IsWordSeparator)
            {
                if (Settings.DoubleSpaceComma && e.IsSpace && _lastWasSpace && _wordBuffer.Length == 0 && !_cachedExcluded)
                {
                    _lastWasSpace = false;
                    var stratComma = _cachedStrategy;
                    _dispatcher.BeginInvoke(() =>
                        TextService.ReplaceLastWord(1, ", ", null, Settings, stratComma));
                    return true; // Swallow 2nd space, delete 1st space, insert ", "
                }

                string word = _wordBuffer.ToString();
                bool wasSwitchedMidWord = _currentWordWasAutoSwitched;
                bool wasRestricted = _wordRestricted;

                _wordBuffer.Clear();
                _wordRestricted = false;
                _currentWordWasAutoSwitched = false;
                _lastWasSpace = e.IsSpace;

                if (string.IsNullOrEmpty(word) || _cachedExcluded)
                    return false;

                if (wasSwitchedMidWord)
                {
                    // Update trailing char on undo buffer so Break after Space reverts cleanly
                    _lastAutoTrailing = e.ProducedText == "\n" ? "\r\n" : e.ProducedText;
                    return false;
                }

                var strat = _cachedStrategy;
                string trailing = e.ProducedText == "\n" ? "\r\n" : e.ProducedText;

                // 1. Auto-Replace
                if (e.IsSpace || e.IsEnterOrTab)
                {
                    var repKey = e.IsSpace ? AutoReplaceTriggerKey.Space : AutoReplaceTriggerKey.EnterOrTab;
                    var rep = AutoReplaceEngine.TryMatch(
                        word, repKey, Settings.ReplaceOnSpace, Settings.ReplaceOnEnterAndTab, Settings.AutoReplaceAlways);
                    if (rep != null)
                    {
                        int extraStep = rep.CursorLeftSteps > 0 ? trailing.Length : 0;
                        _dispatcher.BeginInvoke(() =>
                        {
                            TextService.ReplaceLastWord(
                                word.Length, rep.ExpandedText, null, Settings, strat,
                                trailingChar: trailing, cursorLeftSteps: rep.CursorLeftSteps + extraStep);
                            SoundService.PlayEvent(Settings, SoundEventType.AutoReplace);
                        });
                        return true;
                    }
                }

                if (wasRestricted) return false;
                if (Settings.DontSwitchOnTabAndEnter && e.IsEnterOrTab) return false;

                // 2. Word-boundary Auto-Switch
                if (Settings.AutoSwitchEnabled && (!Settings.AutoSwitchRusEng || lang is InputLanguage.Russian or InputLanguage.English))
                {
                    var dec = SwitchEngine.EvaluateWord(
                        word,
                        lang,
                        isWordBoundary: true,
                        dontConvertCapitals: !Settings.FixAbbreviations,
                        detectPasswords: Settings.DetectPasswords,
                        onlyRusEng: Settings.OnlyTrackRusEngInput);

                    if (dec.ShouldSwitch)
                    {
                        PrepareUndo(word, dec.ConvertedText, trailing, lang);
                        _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(500);
                        LayoutService.PostLayoutChangeNonBlocking(dec.TargetLanguage, Settings);
                        _dispatcher.BeginInvoke(() =>
                        {
                            TextService.ReplaceLastWord(word.Length, dec.ConvertedText, dec.TargetLanguage, Settings, strat, trailing);
                            SoundService.PlayEvent(Settings, SoundEventType.AutoSwitch);
                            PollForegroundState(forceUpdate: true);
                        });
                        return true;
                    }
                }

                // 3. Fix two leading uppercase letters ("ПРивет" -> "Привет")
                if (Settings.FixTwoUpperLetters)
                {
                    string? fixedTwo = CorrectionEngine.TryFixTwoUpperLetters(word);
                    if (fixedTwo != null)
                    {
                        _dispatcher.BeginInvoke(() =>
                        {
                            TextService.ReplaceLastWord(word.Length, fixedTwo, null, Settings, strat, trailing);
                            SoundService.PlayEvent(Settings, SoundEventType.FixTwoUpperLetters);
                        });
                        return true;
                    }
                }

                // 4. Fix accidental CapsLock ("пРИВЕТ" -> "Привет")
                if (Settings.FixInvertedCase)
                {
                    string? fixedInv = CorrectionEngine.TryFixInvertedCase(word);
                    if (fixedInv != null)
                    {
                        _dispatcher.BeginInvoke(() =>
                        {
                            if ((NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0)
                                TextReplacementService.SendVirtualKey(NativeMethods.VK_CAPITAL);
                            TextService.ReplaceLastWord(word.Length, fixedInv, null, Settings, strat, trailing);
                            SoundService.PlayEvent(Settings, SoundEventType.FixInvertedCase);
                        });
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private void PrepareUndo(string original, string converted, string trailing, InputLanguage origLang)
    {
        _lastAutoOriginal = original;
        _lastAutoConverted = converted;
        _lastAutoTrailing = trailing;
        _lastAutoOrigLang = origLang;
        _consecutiveUndos = 0;
    }

    private void AppendDiaryKey(KeyTypedArgs e)
    {
        if (e.IsBackspace && _diaryBuffer.Length > 0)
            _diaryBuffer.Length--;
        else if (!string.IsNullOrEmpty(e.ProducedText))
            _diaryBuffer.Append(e.ProducedText);

        if (e.IsEnterOrTab || _diaryBuffer.Length >= 512)
            FlushDiaryBuffer();
    }

    private void OnSingleKeySwitch(LayoutSwitchKeyMode mode, uint vk)
    {
        _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
        InputLanguage? explicitTarget = mode switch
        {
            LayoutSwitchKeyMode.LeftShiftRuRightShiftEn => vk == NativeMethods.VK_LSHIFT ? InputLanguage.Russian : InputLanguage.English,
            LayoutSwitchKeyMode.LeftShiftEnRightShiftRu => vk == NativeMethods.VK_LSHIFT ? InputLanguage.English : InputLanguage.Russian,
            LayoutSwitchKeyMode.LeftCtrlEnRightCtrlRu => vk == NativeMethods.VK_LCONTROL ? InputLanguage.English : InputLanguage.Russian,
            LayoutSwitchKeyMode.LeftCtrlRuRightCtrlEn => vk == NativeMethods.VK_LCONTROL ? InputLanguage.Russian : InputLanguage.English,
            LayoutSwitchKeyMode.LeftShiftEnLeftCtrlRu => vk == NativeMethods.VK_LSHIFT ? InputLanguage.English : InputLanguage.Russian,
            LayoutSwitchKeyMode.RightShiftEnRightCtrlRu => vk == NativeMethods.VK_RSHIFT ? InputLanguage.English : InputLanguage.Russian,
            _ => null
        };

        if (explicitTarget.HasValue)
        {
            LayoutService.SwitchForegroundToLanguage(explicitTarget.Value, Settings);
            SoundService.PlayEvent(Settings, explicitTarget.Value == InputLanguage.Russian
                ? SoundEventType.SwitchToRussian
                : SoundEventType.SwitchToEnglish);
        }
        else
        {
            LayoutService.CycleForegroundLayout(Settings);
            var after = LayoutService.ClassifyLanguage(LayoutService.GetForegroundLayout(Settings), Settings);
            SoundService.PlayEvent(Settings, after == InputLanguage.Russian
                ? SoundEventType.SwitchToRussian
                : SoundEventType.SwitchToEnglish);
        }

        if (Settings.HideIndicatorAfterLayoutChange)
            IndicatorStateChanged?.Invoke(_lastLangCode, _lastLang, false, null);
        else
            PollForegroundState(forceUpdate: true);
    }

    private void ResetWordBufferSync()
    {
        lock (_stateLock)
        {
            _wordBuffer.Clear();
            _wordRestricted = false;
            _lastWasSpace = false;
            _currentWordWasAutoSwitched = false;
        }
    }

    private void OnDoubleClick()
    {
        if (!Settings.CheckDoubleClickSearch) return;
        string? sel = TextService.CaptureSelectedText();
        if (!string.IsNullOrWhiteSpace(sel))
            OpenSearchUrl(Settings.SearchEngineUrl, sel.Trim());
    }

    private bool TryHandleHotkey(HotkeyModifiers mods, int vk)
    {
        if (Settings.DisableHotKeysWhenTurnedOff && !Settings.AutoSwitchEnabled)
            return false;

        foreach (var (action, binding) in Settings.Hotkeys)
        {
            if (!binding.Enabled || binding.VirtualKey == 0) continue;
            bool vkMatch = binding.VirtualKey == vk || (binding.VirtualKey == 0x13 && vk == 0x03);
            if (vkMatch && binding.Modifiers == mods)
            {
                _dispatcher.BeginInvoke(() => ExecuteHotkeyAction(action));
                return true;
            }
        }
        return false;
    }

    public void ExecuteHotkeyAction(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.UndoOrConvertLastWord:
                UndoOrConvertLastWord();
                break;
            case HotkeyAction.ConvertSelection:
                TransformSelection(s =>
                {
                    string res = LayoutMapper.ConvertAuto(s, out var tgt);
                    _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
                    LayoutService.SwitchForegroundToLanguage(tgt, Settings);
                    return res;
                }, SoundEventType.ConvertSelection);
                break;
            case HotkeyAction.SwitchLayout:
                _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(400);
                LayoutService.CycleForegroundLayout(Settings);
                PollForegroundState(forceUpdate: true);
                break;
            case HotkeyAction.TransliterateSelection:
                TransformSelection(s => TranslitEngine.TransliterateAuto(s), SoundEventType.TransliterateSelection);
                break;
            case HotkeyAction.ChangeCaseSelection:
                TransformSelection(CaseConverter.CycleCase, SoundEventType.ChangeCaseSelection);
                break;
            case HotkeyAction.NumberToText:
                TransformSelection(s => NumberToTextConverter.TryConvert(s) ?? s, SoundEventType.ConvertSelection);
                break;
            case HotkeyAction.ToggleAutoSwitch:
                ToggleAutoSwitch();
                break;
            case HotkeyAction.ToggleSounds:
                ToggleSounds();
                break;
            case HotkeyAction.PasteUnformatted:
                TextService.PasteUnformatted();
                break;
            case HotkeyAction.ShowAutoReplaceList:
            case HotkeyAction.ShowAutoReplacePopupMenu:
                OpenAutoReplaceListRequested?.Invoke();
                break;
            case HotkeyAction.AddSelectionToAutoReplace:
                AddSelectionToAutoReplace();
                break;
            case HotkeyAction.ShowClipboardHistory:
                OpenClipboardHistoryRequested?.Invoke();
                break;
            case HotkeyAction.ConvertClipboard:
                ConvertClipboard();
                break;
            case HotkeyAction.TransliterateClipboard:
                TransliterateClipboard();
                break;
            case HotkeyAction.OpenDiary:
                OpenDiaryRequested?.Invoke();
                break;
            case HotkeyAction.SaveClipboardToDiary:
                SaveClipboardToDiary();
                break;
            case HotkeyAction.SaveSelectionToDiary:
                SaveSelectionToDiary();
                break;
            case HotkeyAction.MinimizeActiveWindow:
                var fgMin = NativeMethods.GetForegroundWindow();
                if (fgMin != IntPtr.Zero)
                    NativeMethods.PostMessage(fgMin, NativeMethods.WM_SYSCOMMAND, (IntPtr)NativeMethods.SC_MINIMIZE, IntPtr.Zero);
                break;
            case HotkeyAction.MaximizeRestoreActiveWindow:
                var fgMax = NativeMethods.GetForegroundWindow();
                if (fgMax != IntPtr.Zero)
                {
                    int cmd = NativeMethods.IsZoomed(fgMax) ? NativeMethods.SC_RESTORE : NativeMethods.SC_MAXIMIZE;
                    NativeMethods.PostMessage(fgMax, NativeMethods.WM_SYSCOMMAND, (IntPtr)cmd, IntPtr.Zero);
                }
                break;
            case HotkeyAction.SearchYandex:
                SearchSelection("https://yandex.ru/search/?text={0}");
                break;
            case HotkeyAction.SearchGoogle:
                SearchSelection("https://www.google.com/search?q={0}");
                break;
            case HotkeyAction.SearchWikipediaRu:
                SearchSelection("https://ru.wikipedia.org/wiki/{0}");
                break;
            case HotkeyAction.SearchWikipediaEn:
                SearchSelection("https://en.wikipedia.org/wiki/{0}");
                break;
        }
    }

    private void UndoOrConvertLastWord()
    {
        var strat = _cachedStrategy;
        _ignoreLangChangeUntilUtc = DateTime.UtcNow.AddMilliseconds(500);

        lock (_stateLock)
        {
            if (_currentWordWasAutoSwitched && _wordBuffer.Length > 0 && _lastAutoOriginal != null)
            {
                string currentTyped = _wordBuffer.ToString();
                string fullOriginal = _lastAutoOrigLang == InputLanguage.English
                    ? LayoutMapper.ConvertRuToEn(currentTyped)
                    : LayoutMapper.ConvertEnToRu(currentTyped);

                TextService.ReplaceLastWord(currentTyped.Length, fullOriginal, _lastAutoOrigLang, Settings, strat);
                SoundService.PlayEvent(Settings, SoundEventType.UndoOrConvert);

                _wordBuffer.Clear();
                _wordBuffer.Append(fullOriginal);
                _currentWordWasAutoSwitched = false;
                _wordRestricted = true;
                _lastAutoOriginal = null;
                _lastAutoConverted = null;
                _consecutiveUndos++;

                if (Settings.SuggestRuleAfterUndos && _consecutiveUndos >= Settings.SuggestRuleUndoCount)
                {
                    _consecutiveUndos = 0;
                    _dispatcher.BeginInvoke(() => RuleSuggestionRequested?.Invoke(fullOriginal));
                }
                PollForegroundState(forceUpdate: true);
                return;
            }

            if (_lastAutoOriginal != null && _lastAutoConverted != null)
            {
                int del = _lastAutoConverted.Length + (string.IsNullOrEmpty(_lastAutoTrailing) ? 0 : 1);
                TextService.ReplaceLastWord(del, _lastAutoOriginal, _lastAutoOrigLang, Settings, strat, _lastAutoTrailing);
                SoundService.PlayEvent(Settings, SoundEventType.UndoOrConvert);

                string undoneWord = _lastAutoOriginal;
                _lastAutoOriginal = null;
                _lastAutoConverted = null;
                _wordRestricted = true;
                _consecutiveUndos++;

                if (Settings.SuggestRuleAfterUndos && _consecutiveUndos >= Settings.SuggestRuleUndoCount)
                {
                    _consecutiveUndos = 0;
                    _dispatcher.BeginInvoke(() => RuleSuggestionRequested?.Invoke(undoneWord));
                }
                PollForegroundState(forceUpdate: true);
                return;
            }

            if (_wordBuffer.Length > 0)
            {
                string word = _wordBuffer.ToString();
                string conv = LayoutMapper.ConvertAuto(word, out var tgt);
                TextService.ReplaceLastWord(word.Length, conv, tgt, Settings, strat);
                _wordBuffer.Clear();
                _wordBuffer.Append(conv);
                SoundService.PlayEvent(Settings, SoundEventType.UndoOrConvert);
                PollForegroundState(forceUpdate: true);
            }
        }
    }

    private void TransformSelection(Func<string, string> transform, SoundEventType sound)
    {
        string? sel = TextService.CaptureSelectedText();
        if (string.IsNullOrEmpty(sel)) return;
        string converted = transform(sel);
        TextService.ReplaceSelectionWithText(converted);
        SoundService.PlayEvent(Settings, sound);
    }

    private void AddSelectionToAutoReplace()
    {
        string? sel = TextService.CaptureSelectedText();
        if (string.IsNullOrWhiteSpace(sel)) return;
        AutoReplaceEngine.AddOrUpdate(new AutoReplaceItem
        {
            Trigger = sel.Length > 12 ? sel[..12].Trim() : sel.Trim(),
            Replacement = sel
        });
        PersistUserDataFiles();
        NotificationRequested?.Invoke("Фрагмент добавлен в список автозамены.");
    }

    public void ConvertClipboard()
    {
        string? text = TextReplacementService.SafeGetClipboardText();
        if (string.IsNullOrEmpty(text)) return;
        string converted = LayoutMapper.ConvertAuto(text, out _);
        ClipboardMonitor.SuppressBriefly(350);
        TextReplacementService.SafeSetClipboardText(converted);
        SoundService.PlayEvent(Settings, SoundEventType.ConvertClipboard);
        if (Settings.ShowClipboardConvertResultDialog)
            ClipboardConvertResultRequested?.Invoke(converted);
    }

    public void TransliterateClipboard()
    {
        string? text = TextReplacementService.SafeGetClipboardText();
        if (string.IsNullOrEmpty(text)) return;
        string converted = TranslitEngine.TransliterateAuto(text);
        ClipboardMonitor.SuppressBriefly(350);
        TextReplacementService.SafeSetClipboardText(converted);
        SoundService.PlayEvent(Settings, SoundEventType.TransliterateSelection);
        if (Settings.ShowClipboardConvertResultDialog)
            ClipboardConvertResultRequested?.Invoke(converted);
    }

    private void SaveClipboardToDiary()
    {
        if (!DiaryStore.IsUnlocked) return;
        string? text = TextReplacementService.SafeGetClipboardText();
        if (string.IsNullOrWhiteSpace(text)) return;
        DiaryStore.AppendEntry(new DiaryEntry
        {
            Timestamp = DateTime.Now,
            ProcessName = _cachedFg.ProcessName,
            WindowTitle = _cachedFg.Title,
            Text = text,
            Source = DiaryEntrySource.Clipboard
        });
        NotificationRequested?.Invoke("Текст из буфера обмена сохранён в дневник.");
    }

    private void SaveSelectionToDiary()
    {
        if (!DiaryStore.IsUnlocked) return;
        string? sel = TextService.CaptureSelectedText();
        if (string.IsNullOrWhiteSpace(sel)) return;
        DiaryStore.AppendEntry(new DiaryEntry
        {
            Timestamp = DateTime.Now,
            ProcessName = _cachedFg.ProcessName,
            WindowTitle = _cachedFg.Title,
            Text = sel,
            Source = DiaryEntrySource.Keyboard
        });
        NotificationRequested?.Invoke("Выделенный текст сохранён в дневник.");
    }

    private void SearchSelection(string template)
    {
        string? sel = TextService.CaptureSelectedText();
        if (!string.IsNullOrWhiteSpace(sel))
            OpenSearchUrl(template, sel.Trim());
    }

    private static void OpenSearchUrl(string template, string query)
    {
        try
        {
            string url = string.Format(template, Uri.EscapeDataString(query));
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private void InsertAutoReplaceDirectly(AutoReplaceItem item)
    {
        var res = AutoReplaceEngine.BuildResult(item);
        if (_lastHwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(_lastHwnd);
            Thread.Sleep(40);
        }
        TextService.InsertTextAtCursor(res.ExpandedText, res.CursorLeftSteps);
        SoundService.PlayEvent(Settings, SoundEventType.AutoReplace);
    }

    private void OnClipboardTextChanged(string text)
    {
        if (Settings.EnableClipboardHistory)
        {
            ClipboardHistory.Add(text, Settings.MaxClipboardHistoryItems);
            if (Settings.PersistentClipboardHistory)
                ClipboardHistory.Save(Path.Combine(AppDataDirectory, "clipboard_history.dat"));
        }

        if (Settings.EnableDiary && Settings.AutoSaveClipboardToDiary && DiaryStore.IsUnlocked)
        {
            if (!_cachedExcluded || Settings.AutoSaveClipboardToDiaryInExcludedApps)
            {
                DiaryStore.AppendEntry(new DiaryEntry
                {
                    Timestamp = DateTime.Now,
                    ProcessName = _cachedFg.ProcessName,
                    WindowTitle = _cachedFg.Title,
                    Text = text,
                    Source = DiaryEntrySource.Clipboard
                });
            }
        }
    }

    public void FlushDiaryBuffer()
    {
        if (_diaryBuffer.Length == 0) return;
        string txt = _diaryBuffer.ToString();
        _diaryBuffer.Clear();
        if (Settings.EnableDiary && DiaryStore.IsUnlocked)
            DiaryStore.TryAppendKeyboardText(txt, _cachedFg.ProcessName, _cachedFg.Title, Settings.MinDiaryRecordWords);
    }

    public void ToggleAutoSwitch()
    {
        Settings.AutoSwitchEnabled = !Settings.AutoSwitchEnabled;
        SaveSettings(Settings);
    }

    public void ToggleSounds()
    {
        Settings.AllSoundsEnabled = !Settings.AllSoundsEnabled;
        SaveSettings(Settings);
    }

    public void ToggleDiary()
    {
        Settings.EnableDiary = !Settings.EnableDiary;
        SaveSettings(Settings);
    }

    public void Dispose()
    {
        FlushDiaryBuffer();
        _pollTimer.Stop();
        HookService.Dispose();
        ClipboardMonitor.Dispose();
        TrayService?.Dispose();
    }
}
