using System.Diagnostics;
using System.Text;
using System.Windows;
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

    private bool _wordRestricted;
    private bool _lastWasSpace;
    private bool _isUnhookedForExcludedApp;
    private IntPtr _lastHwnd;
    private string _lastLangCode = "EN";
    private InputLanguage _lastLang = InputLanguage.English;
    private ForegroundWindowInfo _lastFg = new(IntPtr.Zero, 0, 0, "", "", "", "", false);

    // Undo state
    private string? _lastAutoOriginal;
    private string? _lastAutoConverted;
    private string _lastAutoTrailing = "";
    private InputLanguage _lastAutoOrigLang;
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
            TryHandleHotkey);

        HookService.KeyTyped += OnKeyTyped;
        HookService.SingleKeySwitchTriggered += OnSingleKeySwitch;
        HookService.MouseClicked += OnMouseClicked;
        HookService.DoubleClickDetected += OnDoubleClick;

        ClipboardMonitor.ClipboardTextChanged += OnClipboardTextChanged;

        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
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

    private void PollForegroundState(bool forceUpdate = false)
    {
        var fg = WindowHelper.GetForegroundInfo();
        var layoutInfo = LayoutService.GetForegroundLayout(Settings);
        var lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);

        bool windowChanged = fg.Handle != _lastHwnd;
        bool langChanged = layoutInfo.ShortCode != _lastLangCode;

        if (windowChanged)
        {
            FlushDiaryBuffer();
            _wordBuffer.Clear();
            _wordRestricted = false;
            _lastWasSpace = false;

            if (Settings.SingleLayout && _lastLang is InputLanguage.Russian or InputLanguage.English)
            {
                if (lang != _lastLang)
                    LayoutService.SwitchForegroundToLanguage(_lastLang, Settings);
            }

            var strat = ExclusionManager.GetStrategy(fg.ExePath);
            bool excluded = ExclusionManager.IsExcluded(fg.ExePath, fg.Title);
            if ((strat.Unhook || (excluded && Settings.DontInteractWithExcludedApps)) && !_isUnhookedForExcludedApp)
            {
                _isUnhookedForExcludedApp = true;
            }
            else if (!strat.Unhook && !(excluded && Settings.DontInteractWithExcludedApps) && _isUnhookedForExcludedApp)
            {
                _isUnhookedForExcludedApp = false;
            }
        }
        else if (langChanged && Settings.RestrictAfterManualLayoutChange)
        {
            _wordRestricted = true;
        }

        _lastFg = fg;
        _lastHwnd = fg.Handle;
        _lastLangCode = layoutInfo.ShortCode;
        _lastLang = lang;

        if (windowChanged || langChanged || forceUpdate)
        {
            TrayService?.UpdateState(Settings, layoutInfo.ShortCode, AutoReplaceEngine.Items);
        }

        var caretPt = Settings.FixFloatingIndicator ? null : WindowHelper.TryGetCaretOrCursorScreenPoint();
        IndicatorStateChanged?.Invoke(layoutInfo.ShortCode, lang, Settings.ShowFloatingIndicator && !fg.IsPasswordFocus, caretPt);
    }

    private void OnKeyTyped(KeyTypedArgs e)
    {
        var fg = WindowHelper.GetForegroundInfo();
        _lastFg = fg;

        if (_isUnhookedForExcludedApp || fg.IsPasswordFocus)
        {
            _wordBuffer.Clear();
            return;
        }

        bool isExcluded = ExclusionManager.IsExcluded(fg.ExePath, fg.Title);
        if (isExcluded && Settings.DontInteractWithExcludedApps)
            return;

        // Diary typing capture
        if (Settings.EnableDiary && DiaryStore.IsUnlocked && (!isExcluded || Settings.DiaryInExcludedApps))
        {
            if (e.IsBackspace && _diaryBuffer.Length > 0)
                _diaryBuffer.Length--;
            else if (!string.IsNullOrEmpty(e.ProducedText))
                _diaryBuffer.Append(e.ProducedText);

            if (e.IsEnterOrTab || _diaryBuffer.Length >= 512)
                FlushDiaryBuffer();
        }

        if (e.IsBackspace)
        {
            SoundService.PlayEvent(Settings, SoundEventType.Backspace);
            if (_wordBuffer.Length > 0) _wordBuffer.Length--;
            if (Settings.RestrictAfterBackspace) _wordRestricted = true;
            _lastWasSpace = false;
            return;
        }

        if (e.IsResetNavigationKey)
        {
            _wordBuffer.Clear();
            _wordRestricted = true;
            _lastWasSpace = false;
            return;
        }

        if (!string.IsNullOrEmpty(e.ProducedText) && !e.IsWordSeparator)
        {
            var layoutInfo = LayoutService.GetForegroundLayout(Settings);
            var lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);
            SoundService.PlayEvent(Settings, lang == InputLanguage.Russian ? SoundEventType.TypeRussian : SoundEventType.TypeEnglish);

            _wordBuffer.Append(e.ProducedText);
            _lastWasSpace = false;

            if (Settings.AutoSwitchEnabled && !isExcluded && !_wordRestricted)
            {
                string currentWord = _wordBuffer.ToString();
                var imm = SwitchEngine.EvaluateWord(
                    currentWord, lang, isWordBoundary: false,
                    Settings.DontConvertCapitals, Settings.DetectPasswords, Settings.OnlyTrackRusEngInput);
                if (imm.ShouldSwitch)
                {
                    ExecuteWordSwitch(currentWord, imm, trailingChar: "", lang);
                    return;
                }
            }
            return;
        }

        // Word separator (Space / Enter / Tab / Punctuation)
        if (e.IsWordSeparator)
        {
            // Double-space comma
            if (Settings.DoubleSpaceComma && e.IsSpace && _lastWasSpace && _wordBuffer.Length == 0 && !isExcluded)
            {
                TextService.ReplaceLastWord(2, ", ", null, Settings, ExclusionManager.GetStrategy(fg.ExePath));
                _lastWasSpace = false;
                return;
            }

            string word = _wordBuffer.ToString();
            _wordBuffer.Clear();
            bool wasRestricted = _wordRestricted;
            _wordRestricted = false;
            _lastWasSpace = e.IsSpace;

            if (string.IsNullOrEmpty(word) || isExcluded)
                return;

            var layoutInfo = LayoutService.GetForegroundLayout(Settings);
            var lang = LayoutService.ClassifyLanguage(layoutInfo, Settings);
            var strat = ExclusionManager.GetStrategy(fg.ExePath);

            // 1. Check Auto-Replace first
            var repKey = e.IsSpace ? AutoReplaceTriggerKey.Space : AutoReplaceTriggerKey.EnterOrTab;
            if (e.IsSpace || e.IsEnterOrTab)
            {
                var rep = AutoReplaceEngine.TryMatch(
                    word, repKey, Settings.ReplaceOnSpace, Settings.ReplaceOnEnterAndTab, Settings.AutoReplaceAlways);
                if (rep != null)
                {
                    string trailing = e.IsSpace ? " " : (e.VirtualKey == NativeMethods.VK_TAB ? "\t" : "\r\n");
                    int extraStep = rep.CursorLeftSteps > 0 ? trailing.Length : 0;
                    TextService.ReplaceLastWord(
                        word.Length + 1,
                        rep.ExpandedText,
                        null,
                        Settings,
                        strat,
                        trailingChar: trailing,
                        cursorLeftSteps: rep.CursorLeftSteps + extraStep);
                    SoundService.PlayEvent(Settings, SoundEventType.AutoReplace);
                    return;
                }
            }

            if (wasRestricted) return;
            if (Settings.DontSwitchOnTabAndEnter && e.IsEnterOrTab) return;

            // 2. Auto-Switch evaluation
            if (Settings.AutoSwitchEnabled && (!Settings.AutoSwitchRusEng || lang is InputLanguage.Russian or InputLanguage.English))
            {
                var dec = SwitchEngine.EvaluateWord(
                    word, lang, isWordBoundary: true,
                    Settings.DontConvertCapitals, Settings.DetectPasswords, Settings.OnlyTrackRusEngInput);
                if (dec.ShouldSwitch)
                {
                    ExecuteWordSwitch(word, dec, e.ProducedText == "\n" ? "\r\n" : e.ProducedText, lang);
                    return;
                }
            }

            // 3. Typing corrections: Two Leading Capitals ("ПРивет" -> "Привет")
            if (Settings.FixTwoUpperLetters)
            {
                string? fixedTwo = CorrectionEngine.TryFixTwoUpperLetters(word);
                if (fixedTwo != null)
                {
                    string tr = e.ProducedText == "\n" ? "\r\n" : e.ProducedText;
                    TextService.ReplaceLastWord(word.Length + 1, fixedTwo, null, Settings, strat, tr);
                    SoundService.PlayEvent(Settings, SoundEventType.FixTwoUpperLetters);
                    return;
                }
            }

            // 4. Typing corrections: Accidental CapsLock ("пРИВЕТ" -> "Привет")
            if (Settings.FixInvertedCase)
            {
                string? fixedInv = CorrectionEngine.TryFixInvertedCase(word);
                if (fixedInv != null)
                {
                    if ((NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0)
                        TextReplacementService.SendVirtualKey(NativeMethods.VK_CAPITAL);

                    string tr = e.ProducedText == "\n" ? "\r\n" : e.ProducedText;
                    TextService.ReplaceLastWord(word.Length + 1, fixedInv, null, Settings, strat, tr);
                    SoundService.PlayEvent(Settings, SoundEventType.FixInvertedCase);
                }
            }
        }
    }

    private void ExecuteWordSwitch(string originalWord, SwitchDecision dec, string trailingChar, InputLanguage origLang)
    {
        var strat = ExclusionManager.GetStrategy(_lastFg.ExePath);
        int deleteCount = originalWord.Length + (string.IsNullOrEmpty(trailingChar) ? 0 : 1);
        TextService.ReplaceLastWord(deleteCount, dec.ConvertedText, dec.TargetLanguage, Settings, strat, trailingChar);

        _lastAutoOriginal = originalWord;
        _lastAutoConverted = dec.ConvertedText;
        _lastAutoTrailing = trailingChar;
        _lastAutoOrigLang = origLang;
        _consecutiveUndos = 0;

        _wordBuffer.Clear();
        SoundService.PlayEvent(Settings, SoundEventType.AutoSwitch);
        PollForegroundState(forceUpdate: true);
    }

    private void OnSingleKeySwitch(LayoutSwitchKeyMode mode, uint vk)
    {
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

    private void OnMouseClicked()
    {
        _wordBuffer.Clear();
        _wordRestricted = false;
        _lastWasSpace = false;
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
            // Normalize Ctrl+Break (VK_CANCEL=0x03) and Pause (0x13)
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
                    LayoutService.SwitchForegroundToLanguage(tgt, Settings);
                    return res;
                }, SoundEventType.ConvertSelection);
                break;
            case HotkeyAction.SwitchLayout:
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
        var strat = ExclusionManager.GetStrategy(_lastFg.ExePath);

        if (_lastAutoOriginal != null && _lastAutoConverted != null && _wordBuffer.Length == 0)
        {
            int del = _lastAutoConverted.Length + (string.IsNullOrEmpty(_lastAutoTrailing) ? 0 : 1);
            TextService.ReplaceLastWord(del, _lastAutoOriginal, _lastAutoOrigLang, Settings, strat, _lastAutoTrailing);
            SoundService.PlayEvent(Settings, SoundEventType.UndoOrConvert);

            string undoneWord = _lastAutoOriginal;
            _lastAutoOriginal = null;
            _lastAutoConverted = null;
            _consecutiveUndos++;

            if (Settings.SuggestRuleAfterUndos && _consecutiveUndos >= Settings.SuggestRuleUndoCount)
            {
                _consecutiveUndos = 0;
                RuleSuggestionRequested?.Invoke(undoneWord);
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
            ProcessName = _lastFg.ProcessName,
            WindowTitle = _lastFg.Title,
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
            ProcessName = _lastFg.ProcessName,
            WindowTitle = _lastFg.Title,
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
            bool excluded = ExclusionManager.IsExcluded(_lastFg.ExePath, _lastFg.Title);
            if (!excluded || Settings.AutoSaveClipboardToDiaryInExcludedApps)
            {
                DiaryStore.AppendEntry(new DiaryEntry
                {
                    Timestamp = DateTime.Now,
                    ProcessName = _lastFg.ProcessName,
                    WindowTitle = _lastFg.Title,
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
            DiaryStore.TryAppendKeyboardText(txt, _lastFg.ProcessName, _lastFg.Title, Settings.MinDiaryRecordWords);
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
