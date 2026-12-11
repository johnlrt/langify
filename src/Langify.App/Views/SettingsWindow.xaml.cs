using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using Langify.App.Services;
using Langify.App.Views.Dialogs;
using Langify.Core.AutoReplace;
using Langify.Core.Models;
using Langify.Core.Switching;
using Langify.Core.Translit;
using WinForms = System.Windows.Forms;

namespace Langify.App.Views;

public partial class SettingsWindow : Window
{
    public sealed class HotkeyRow
    {
        public HotkeyAction Action { get; init; }
        public string DisplayName { get; init; } = "";
        public HotkeyBinding Binding { get; set; } = new();
        public string ComboDisplay => Binding.Enabled && Binding.VirtualKey != 0 ? Binding.FormatDisplay() : "(Не назначено)";
    }

    public sealed class SoundRow
    {
        public SoundEventType EventType { get; init; }
        public string DisplayName { get; init; } = "";
        public bool Enabled { get; set; }
        public string FileName { get; set; } = "";
    }

    public sealed record SwitchKeyOption(LayoutSwitchKeyMode Mode, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly AppOrchestrator _orchestrator;
    private readonly ObservableCollection<SwitchRule> _rules = new();
    private readonly ObservableCollection<AutoReplaceItem> _replaceItems = new();
    private readonly ObservableCollection<HotkeyRow> _hotkeys = new();
    private readonly ObservableCollection<TranslitRule> _translitEn = new();
    private readonly ObservableCollection<TranslitRule> _translitRu = new();
    private readonly ObservableCollection<SoundRow> _sounds = new();
    private bool _allSoundsEnabled;

    public SettingsWindow(AppOrchestrator orchestrator, string? initialSection = null)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        PopulateSwitchKeyCombos();
        LoadFromOrchestrator();

        if (!string.IsNullOrEmpty(initialSection))
            SelectSection(initialSection);
    }

    public void SelectSection(string tag)
    {
        foreach (TreeViewItem item in NavTree.Items)
        {
            if (string.Equals(item.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                item.IsSelected = true;
                break;
            }
        }
    }

    private void PopulateSwitchKeyCombos()
    {
        var opts = Enum.GetValues<LayoutSwitchKeyMode>()
            .Where(m => m != LayoutSwitchKeyMode.None)
            .Select(m => new SwitchKeyOption(m, LocalizationService.GetSwitchKeyDisplayName(m, true)))
            .ToList();
        CmbPrimarySwitch.ItemsSource = opts;
        CmbSecondarySwitch.ItemsSource = opts;
    }

    private void LoadFromOrchestrator()
    {
        var s = _orchestrator.Settings;

        // General
        ChkRunAtStartup.IsChecked = s.RunAtStartup;
        ChkRunElevated.IsChecked = s.RunAtStartupElevated;
        ChkAutoSwitch.IsChecked = s.AutoSwitchEnabled;
        ChkShowTooltips.IsChecked = s.ShowTooltips;
        ChkFloatingIndicator.IsChecked = s.ShowFloatingIndicator;
        ChkHideIndicator.IsChecked = s.HideIndicatorAfterLayoutChange;
        ChkTrayFlags.IsChecked = s.ShowTrayFlags;
        ChkFlagsColor.IsChecked = s.ShowTrayFlagsAlwaysInColor;
        ChkFixAbbrev.IsChecked = s.FixAbbreviations;
        ChkFixTwoUpper.IsChecked = s.FixTwoUpperLetters;
        ChkFixInverted.IsChecked = s.FixInvertedCase;
        ChkDisableCaps.IsChecked = s.DisableCapsLock;
        ChkScrollAsCaps.IsChecked = s.ScrollAsCaps;
        ChkDoubleSpaceComma.IsChecked = s.DoubleSpaceComma;
        ChkDetectPasswords.IsChecked = s.DetectPasswords;
        ChkClipHistory.IsChecked = s.EnableClipboardHistory;
        ChkClipPersist.IsChecked = s.PersistentClipboardHistory;
        ChkClipResultDlg.IsChecked = s.ShowClipboardConvertResultDialog;
        ChkDisableHotkeysOffGeneral.IsChecked = s.DisableHotKeysWhenTurnedOff;
        ChkDisableHotkeysOff.IsChecked = s.DisableHotKeysWhenTurnedOff;

        // Switch keys (on General bottom panel)
        var opts = (List<SwitchKeyOption>)CmbPrimarySwitch.ItemsSource;
        ChkPrimarySwitchEnabled.IsChecked = s.LayoutSwitchKey != LayoutSwitchKeyMode.None;
        CmbPrimarySwitch.SelectedItem = s.LayoutSwitchKey != LayoutSwitchKeyMode.None
            ? opts.FirstOrDefault(x => x.Mode == s.LayoutSwitchKey)
            : opts.FirstOrDefault(x => x.Mode == LayoutSwitchKeyMode.RightCtrl);
        CmbPrimarySwitch.IsEnabled = ChkPrimarySwitchEnabled.IsChecked == true;

        ChkSecondarySwitchEnabled.IsChecked = s.SecondaryLayoutSwitchKey != LayoutSwitchKeyMode.None;
        CmbSecondarySwitch.SelectedItem = s.SecondaryLayoutSwitchKey != LayoutSwitchKeyMode.None
            ? opts.FirstOrDefault(x => x.Mode == s.SecondaryLayoutSwitchKey)
            : opts.FirstOrDefault(x => x.Mode == LayoutSwitchKeyMode.AltSpace);
        CmbSecondarySwitch.IsEnabled = ChkSecondarySwitchEnabled.IsChecked == true;

        ChkOnlyRusEng.IsChecked = s.OnlyRusEng;
        ChkSingleLayout.IsChecked = s.SingleLayout;

        // Rules
        _rules.Clear();
        foreach (var r in _orchestrator.SwitchEngine.UserRules)
            _rules.Add(new SwitchRule { Pattern = r.Pattern, MatchType = r.MatchType, CaseSensitive = r.CaseSensitive, Action = r.Action, IsUserRule = true });
        RulesGrid.ItemsSource = _rules;
        ChkSuggestRule.IsChecked = s.SuggestRuleAfterUndos;
        TxtSuggestUndoCount.Text = s.SuggestRuleUndoCount.ToString();

        // AutoReplace
        _replaceItems.Clear();
        foreach (var it in _orchestrator.AutoReplaceEngine.Items)
            _replaceItems.Add(new AutoReplaceItem { Trigger = it.Trigger, Replacement = it.Replacement, RememberCursorPosition = it.RememberCursorPosition });
        AutoReplaceGrid.ItemsSource = _replaceItems;
        ChkReplaceWrongLayout.IsChecked = s.AutoReplaceAlways;
        ChkReplaceTrayMenu.IsChecked = s.ShowAutoReplaceInTrayMenu;
        ChkReplaceEnterTab.IsChecked = s.ReplaceOnEnterAndTab;
        ChkReplaceSpace.IsChecked = s.ReplaceOnSpace;

        // Hotkeys
        _hotkeys.Clear();
        foreach (var act in Enum.GetValues<HotkeyAction>())
        {
            s.Hotkeys.TryGetValue(act, out var b);
            b ??= new HotkeyBinding(HotkeyModifiers.None, 0, false);
            _hotkeys.Add(new HotkeyRow
            {
                Action = act,
                DisplayName = LocalizationService.GetActionDisplayName(act, true),
                Binding = new HotkeyBinding(b.Modifiers, b.VirtualKey, b.Enabled)
            });
        }
        HotkeysGrid.ItemsSource = _hotkeys;

        // Translit
        _translitEn.Clear();
        foreach (var t in _orchestrator.TranslitEngine.EnToRuRules)
            _translitEn.Add(new TranslitRule { Source = t.Source, Target = t.Target });
        TranslitEnGrid.ItemsSource = _translitEn;

        _translitRu.Clear();
        foreach (var t in _orchestrator.TranslitEngine.RuToEnRules)
            _translitRu.Add(new TranslitRule { Source = t.Source, Target = t.Target });
        TranslitRuGrid.ItemsSource = _translitRu;

        // Exclusions
        ExclAppsList.Items.Clear();
        foreach (var a in _orchestrator.ExclusionManager.ExcludedApps) ExclAppsList.Items.Add(a);
        ExclFoldersList.Items.Clear();
        foreach (var f in _orchestrator.ExclusionManager.ExcludedFolders) ExclFoldersList.Items.Add(f);
        ExclTitlesList.Items.Clear();
        foreach (var t in _orchestrator.ExclusionManager.ExcludedTitles) ExclTitlesList.Items.Add(t);

        // Diary
        ChkEnableDiary.IsChecked = s.EnableDiary;
        TxtMinDiaryWords.Text = s.MinDiaryRecordWords.ToString();
        ChkDiaryRetention.IsChecked = s.DiaryRetentionEnabled;
        TxtDiaryDays.Text = s.DiarySaveDays.ToString();
        ChkDiaryInExcl.IsChecked = s.DiaryInExcludedApps;
        ChkAutoSaveClipDiary.IsChecked = s.AutoSaveClipboardToDiary;
        ChkAutoSaveClipDiaryExcl.IsChecked = s.AutoSaveClipboardToDiaryInExcludedApps;

        // Sounds
        _sounds.Clear();
        foreach (var ev in Enum.GetValues<SoundEventType>())
        {
            s.SoundEvents.TryGetValue(ev, out var cfg);
            cfg ??= new SoundEventConfig();
            _sounds.Add(new SoundRow
            {
                EventType = ev,
                DisplayName = LocalizationService.GetSoundDisplayName(ev, true),
                Enabled = cfg.Enabled,
                FileName = cfg.FileName
            });
        }
        SoundsGrid.ItemsSource = _sounds;
        _allSoundsEnabled = s.AllSoundsEnabled;
        BtnToggleAllSounds.Content = _allSoundsEnabled ? "Выключить все" : "Включить все";

        // Troubleshooting
        ChkRestrBackspace.IsChecked = s.RestrictAfterBackspace;
        ChkRestrLeft.IsChecked = s.RestrictAfterLeftArrow;
        ChkRestrRight.IsChecked = s.RestrictAfterRightArrow;
        ChkRestrUp.IsChecked = s.RestrictAfterUpArrow;
        ChkRestrDown.IsChecked = s.RestrictAfterDownArrow;
        ChkRestrDelete.IsChecked = s.RestrictAfterDelete;
        ChkRestrManualLang.IsChecked = s.RestrictAfterManualLayoutChange;
        ChkOnlyRusEngInput.IsChecked = s.OnlyTrackRusEngInput;
        ChkAutoSwitchRusEng.IsChecked = s.AutoSwitchRusEng;
        ChkDontSwitchTabEnter.IsChecked = s.DontSwitchOnTabAndEnter;
        ChkDontInteractExcl.IsChecked = s.DontInteractWithExcludedApps;
        ChkFullUnhook.IsChecked = s.FullUnhookWhenDisabled;
        ChkStoreLocal.IsChecked = s.StoreUserDataInAppFolder;

        // Search
        ChkDoubleClickSearch.IsChecked = s.CheckDoubleClickSearch;
        TxtSearchUrl.Text = s.SearchEngineUrl;
    }

    private void ApplyToOrchestrator()
    {
        var s = _orchestrator.Settings;

        s.RunAtStartup = ChkRunAtStartup.IsChecked == true;
        s.RunAtStartupElevated = ChkRunElevated.IsChecked == true;
        s.AutoSwitchEnabled = ChkAutoSwitch.IsChecked == true;
        s.ShowTooltips = ChkShowTooltips.IsChecked == true;
        s.ShowFloatingIndicator = ChkFloatingIndicator.IsChecked == true;
        s.HideIndicatorAfterLayoutChange = ChkHideIndicator.IsChecked == true;
        s.ShowTrayFlags = ChkTrayFlags.IsChecked == true;
        s.ShowTrayFlagsAlwaysInColor = ChkFlagsColor.IsChecked == true;
        s.FixAbbreviations = ChkFixAbbrev.IsChecked == true;
        s.DontConvertCapitals = !s.FixAbbreviations;
        s.FixTwoUpperLetters = ChkFixTwoUpper.IsChecked == true;
        s.FixInvertedCase = ChkFixInverted.IsChecked == true;
        s.DisableCapsLock = ChkDisableCaps.IsChecked == true;
        s.ScrollAsCaps = ChkScrollAsCaps.IsChecked == true;
        s.DoubleSpaceComma = ChkDoubleSpaceComma.IsChecked == true;
        s.DetectPasswords = ChkDetectPasswords.IsChecked == true;
        s.EnableClipboardHistory = ChkClipHistory.IsChecked == true;
        s.PersistentClipboardHistory = ChkClipPersist.IsChecked == true;
        s.ShowClipboardConvertResultDialog = ChkClipResultDlg.IsChecked == true;

        s.SuggestRuleAfterUndos = ChkSuggestRule.IsChecked == true;
        if (int.TryParse(TxtSuggestUndoCount.Text, out int undoN)) s.SuggestRuleUndoCount = Math.Clamp(undoN, 1, 20);

        s.AutoReplaceAlways = ChkReplaceWrongLayout.IsChecked == true;
        s.ShowAutoReplaceInTrayMenu = ChkReplaceTrayMenu.IsChecked == true;
        s.ReplaceOnEnterAndTab = ChkReplaceEnterTab.IsChecked == true;
        s.ReplaceOnSpace = ChkReplaceSpace.IsChecked == true;

        foreach (var row in _hotkeys)
            s.Hotkeys[row.Action] = row.Binding;
        s.DisableHotKeysWhenTurnedOff = (ChkDisableHotkeysOff.IsChecked == true) || (ChkDisableHotkeysOffGeneral.IsChecked == true);

        s.LayoutSwitchKey = (ChkPrimarySwitchEnabled.IsChecked == true && CmbPrimarySwitch.SelectedItem is SwitchKeyOption pOpt)
            ? pOpt.Mode : LayoutSwitchKeyMode.None;
        s.SecondaryLayoutSwitchKey = (ChkSecondarySwitchEnabled.IsChecked == true && CmbSecondarySwitch.SelectedItem is SwitchKeyOption sOpt)
            ? sOpt.Mode : LayoutSwitchKeyMode.None;
        s.OnlyRusEng = ChkOnlyRusEng.IsChecked == true;
        s.SingleLayout = ChkSingleLayout.IsChecked == true;

        s.EnableDiary = ChkEnableDiary.IsChecked == true;
        if (int.TryParse(TxtMinDiaryWords.Text, out int minW)) s.MinDiaryRecordWords = Math.Clamp(minW, 1, 100);
        s.DiaryRetentionEnabled = ChkDiaryRetention.IsChecked == true;
        if (int.TryParse(TxtDiaryDays.Text, out int days)) s.DiarySaveDays = Math.Clamp(days, 1, 3650);
        s.DiaryInExcludedApps = ChkDiaryInExcl.IsChecked == true;
        s.AutoSaveClipboardToDiary = ChkAutoSaveClipDiary.IsChecked == true;
        s.AutoSaveClipboardToDiaryInExcludedApps = ChkAutoSaveClipDiaryExcl.IsChecked == true;

        s.AllSoundsEnabled = _allSoundsEnabled;
        foreach (var sr in _sounds)
            s.SoundEvents[sr.EventType] = new SoundEventConfig { Enabled = sr.Enabled, FileName = sr.FileName };

        s.RestrictAfterBackspace = ChkRestrBackspace.IsChecked == true;
        s.RestrictAfterLeftArrow = ChkRestrLeft.IsChecked == true;
        s.RestrictAfterRightArrow = ChkRestrRight.IsChecked == true;
        s.RestrictAfterUpArrow = ChkRestrUp.IsChecked == true;
        s.RestrictAfterDownArrow = ChkRestrDown.IsChecked == true;
        s.RestrictAfterDelete = ChkRestrDelete.IsChecked == true;
        s.RestrictAfterManualLayoutChange = ChkRestrManualLang.IsChecked == true;
        s.OnlyTrackRusEngInput = ChkOnlyRusEngInput.IsChecked == true;
        s.AutoSwitchRusEng = ChkAutoSwitchRusEng.IsChecked == true;
        s.DontSwitchOnTabAndEnter = ChkDontSwitchTabEnter.IsChecked == true;
        s.DontInteractWithExcludedApps = ChkDontInteractExcl.IsChecked == true;
        s.FullUnhookWhenDisabled = ChkFullUnhook.IsChecked == true;
        s.StoreUserDataInAppFolder = ChkStoreLocal.IsChecked == true;

        s.CheckDoubleClickSearch = ChkDoubleClickSearch.IsChecked == true;
        s.SearchEngineUrl = string.IsNullOrWhiteSpace(TxtSearchUrl.Text)
            ? "https://yandex.ru/search/?text={0}"
            : TxtSearchUrl.Text.Trim();

        while (_orchestrator.SwitchEngine.UserRules.Count > 0)
            _orchestrator.SwitchEngine.RemoveUserRule(_orchestrator.SwitchEngine.UserRules[0]);
        foreach (var r in _rules) _orchestrator.SwitchEngine.AddOrUpdateUserRule(r);

        while (_orchestrator.AutoReplaceEngine.Items.Count > 0)
            _orchestrator.AutoReplaceEngine.Remove(_orchestrator.AutoReplaceEngine.Items[0]);
        foreach (var it in _replaceItems) _orchestrator.AutoReplaceEngine.AddOrUpdate(it);

        _orchestrator.TranslitEngine.EnToRuRules.Clear();
        _orchestrator.TranslitEngine.EnToRuRules.AddRange(_translitEn.Where(t => !string.IsNullOrEmpty(t.Source)));
        _orchestrator.TranslitEngine.RuToEnRules.Clear();
        _orchestrator.TranslitEngine.RuToEnRules.AddRange(_translitRu.Where(t => !string.IsNullOrEmpty(t.Source)));

        _orchestrator.ExclusionManager.ExcludedApps.Clear();
        foreach (string a in ExclAppsList.Items) _orchestrator.ExclusionManager.ExcludedApps.Add(a);
        _orchestrator.ExclusionManager.ExcludedFolders.Clear();
        foreach (string f in ExclFoldersList.Items) _orchestrator.ExclusionManager.ExcludedFolders.Add(f);
        _orchestrator.ExclusionManager.ExcludedTitles.Clear();
        foreach (string t in ExclTitlesList.Items) _orchestrator.ExclusionManager.ExcludedTitles.Add(t);

        _orchestrator.SaveSettings(s);
        _orchestrator.PersistUserDataFiles();
    }

    private void OnSwitchEnableChanged(object sender, RoutedEventArgs e)
    {
        if (CmbPrimarySwitch != null)
            CmbPrimarySwitch.IsEnabled = ChkPrimarySwitchEnabled.IsChecked == true;
        if (CmbSecondarySwitch != null)
            CmbSecondarySwitch.IsEnabled = ChkSecondarySwitchEnabled.IsChecked == true;
    }

    private void OnNavSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (NavTree.SelectedItem is not TreeViewItem item || item.Tag is not string tag) return;
        if (PageGeneral == null) return;

        PageGeneral.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        PageRules.Visibility = tag == "Rules" ? Visibility.Visible : Visibility.Collapsed;
        PageAutoReplace.Visibility = tag == "AutoReplace" ? Visibility.Visible : Visibility.Collapsed;
        PageHotkeys.Visibility = tag == "Hotkeys" ? Visibility.Visible : Visibility.Collapsed;
        PageTranslit.Visibility = tag == "Translit" ? Visibility.Visible : Visibility.Collapsed;
        PageExclusions.Visibility = tag == "Exclusions" ? Visibility.Visible : Visibility.Collapsed;
        PageDiary.Visibility = tag == "Diary" ? Visibility.Visible : Visibility.Collapsed;
        PageSounds.Visibility = tag == "Sounds" ? Visibility.Visible : Visibility.Collapsed;
        PageTroubleshooting.Visibility = tag == "Troubleshooting" ? Visibility.Visible : Visibility.Collapsed;
        PageSearch.Visibility = tag == "Search" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        ApplyToOrchestrator();
        Close();
    }

    private void OnApplyClick(object sender, RoutedEventArgs e) => ApplyToOrchestrator();

    private void OnJumpToHotkeysClick(object sender, RoutedEventArgs e) => SelectSection("Hotkeys");

    private void OnAddRuleClick(object sender, RoutedEventArgs e)
    {
        var dlg = new RuleEditDialog { Owner = this };
        if (dlg.ShowDialog() == true) _rules.Add(dlg.ResultRule);
    }

    private void OnEditRuleClick(object sender, RoutedEventArgs e)
    {
        if (RulesGrid.SelectedItem is not SwitchRule r) return;
        var dlg = new RuleEditDialog(r) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            int idx = _rules.IndexOf(r);
            if (idx >= 0) _rules[idx] = dlg.ResultRule;
        }
    }

    private void OnDeleteRuleClick(object sender, RoutedEventArgs e)
    {
        if (RulesGrid.SelectedItem is SwitchRule r) _rules.Remove(r);
    }

    private void OnAddReplaceClick(object sender, RoutedEventArgs e)
    {
        var dlg = new AutoReplaceEditDialog { Owner = this };
        if (dlg.ShowDialog() == true) _replaceItems.Add(dlg.ResultItem);
    }

    private void OnEditReplaceClick(object sender, RoutedEventArgs e)
    {
        if (AutoReplaceGrid.SelectedItem is not AutoReplaceItem it) return;
        var dlg = new AutoReplaceEditDialog(it) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            int idx = _replaceItems.IndexOf(it);
            if (idx >= 0) _replaceItems[idx] = dlg.ResultItem;
        }
    }

    private void OnDeleteReplaceClick(object sender, RoutedEventArgs e)
    {
        if (AutoReplaceGrid.SelectedItem is AutoReplaceItem it) _replaceItems.Remove(it);
    }

    private void OnAssignHotkeyClick(object sender, RoutedEventArgs e)
    {
        if (HotkeysGrid.SelectedItem is not HotkeyRow row) return;
        var dlg = new HotkeyCaptureDialog(row.DisplayName, row.Binding) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            row.Binding = dlg.ResultBinding;
            HotkeysGrid.Items.Refresh();
        }
    }

    private void OnAddTranslitEnClick(object sender, RoutedEventArgs e) => _translitEn.Add(new TranslitRule { Source = "src", Target = "рез" });
    private void OnDeleteTranslitEnClick(object sender, RoutedEventArgs e) { if (TranslitEnGrid.SelectedItem is TranslitRule r) _translitEn.Remove(r); }
    private void OnMoveUpTranslitEnClick(object sender, RoutedEventArgs e) => MoveItem(_translitEn, TranslitEnGrid, -1);
    private void OnMoveDownTranslitEnClick(object sender, RoutedEventArgs e) => MoveItem(_translitEn, TranslitEnGrid, 1);

    private void OnAddTranslitRuClick(object sender, RoutedEventArgs e) => _translitRu.Add(new TranslitRule { Source = "исх", Target = "res" });
    private void OnDeleteTranslitRuClick(object sender, RoutedEventArgs e) { if (TranslitRuGrid.SelectedItem is TranslitRule r) _translitRu.Remove(r); }
    private void OnMoveUpTranslitRuClick(object sender, RoutedEventArgs e) => MoveItem(_translitRu, TranslitRuGrid, -1);
    private void OnMoveDownTranslitRuClick(object sender, RoutedEventArgs e) => MoveItem(_translitRu, TranslitRuGrid, 1);

    private static void MoveItem<T>(ObservableCollection<T> list, DataGrid grid, int delta)
    {
        int idx = grid.SelectedIndex;
        int next = idx + delta;
        if (idx < 0 || next < 0 || next >= list.Count) return;
        list.Move(idx, next);
        grid.SelectedIndex = next;
    }

    private void OnAddExclusionClick(object sender, RoutedEventArgs e)
    {
        int tab = ExclusionsTabs.SelectedIndex;
        if (tab == 0)
        {
            var dlg = new RunningAppsDialog { Owner = this };
            if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.SelectedExe) && !ExclAppsList.Items.Contains(dlg.SelectedExe))
                ExclAppsList.Items.Add(dlg.SelectedExe);
        }
        else if (tab == 1)
        {
            using var fbd = new WinForms.FolderBrowserDialog { Description = "Выберите папку с программами" };
            if (fbd.ShowDialog() == WinForms.DialogResult.OK && !ExclFoldersList.Items.Contains(fbd.SelectedPath))
                ExclFoldersList.Items.Add(fbd.SelectedPath);
        }
        else
        {
            string? title = PromptText("Введите заголовок окна или его часть:", "Добавить исключение");
            if (!string.IsNullOrWhiteSpace(title) && !ExclTitlesList.Items.Contains(title))
                ExclTitlesList.Items.Add(title);
        }
    }

    private void OnEditExclusionClick(object sender, RoutedEventArgs e)
    {
        var lb = ExclusionsTabs.SelectedIndex switch
        {
            0 => ExclAppsList,
            1 => ExclFoldersList,
            _ => ExclTitlesList
        };
        if (lb.SelectedItem is not string cur) return;
        string? edited = PromptText("Изменить значение исключения:", "Изменить", cur);
        if (!string.IsNullOrWhiteSpace(edited))
            lb.Items[lb.SelectedIndex] = edited;
    }

    private void OnDeleteExclusionClick(object sender, RoutedEventArgs e)
    {
        var lb = ExclusionsTabs.SelectedIndex switch
        {
            0 => ExclAppsList,
            1 => ExclFoldersList,
            _ => ExclTitlesList
        };
        if (lb.SelectedItem != null) lb.Items.Remove(lb.SelectedItem);
    }

    private void OnSetDiaryPasswordClick(object sender, RoutedEventArgs e)
    {
        bool hasPwd = _orchestrator.DiaryStore.IsPasswordProtected;
        var dlg = new DiaryPasswordDialog(isVerifyOnly: false, hasExistingPassword: hasPwd) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        if (hasPwd && !_orchestrator.DiaryStore.Unlock(dlg.OldPassword, _orchestrator.Settings))
        {
            MessageBox.Show("Введён неверный текущий пароль.", "Дневник", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        _orchestrator.DiaryStore.SetPassword(dlg.EnteredPassword, _orchestrator.Settings);
        _orchestrator.SaveSettings(_orchestrator.Settings);
        MessageBox.Show(string.IsNullOrEmpty(dlg.EnteredPassword) ? "Пароль снят." : "Пароль установлен.",
            "Дневник", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnOpenDiaryClick(object sender, RoutedEventArgs e) => new DiaryWindow(_orchestrator).Show();

    private void OnClearDiaryClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Вы действительно хотите удалить все записи дневника?", "Дневник",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            _orchestrator.DiaryStore.ClearAll();
        }
    }

    private void OnBrowseSoundClick(object sender, RoutedEventArgs e)
    {
        if (SoundsGrid.SelectedItem is not SoundRow row) return;
        var ofd = new OpenFileDialog { Filter = "Звуковые файлы (*.wav)|*.wav|Все файлы (*.*)|*.*" };
        if (ofd.ShowDialog() == true)
        {
            row.FileName = ofd.FileName;
            SoundsGrid.Items.Refresh();
        }
    }

    private void OnPlaySoundClick(object sender, RoutedEventArgs e)
    {
        if (SoundsGrid.SelectedItem is SoundRow row)
            _orchestrator.SoundService.PlayFile(_orchestrator.SoundService.ResolveSoundPath(row.FileName));
    }

    private void OnResetSoundsClick(object sender, RoutedEventArgs e)
    {
        var defs = AppSettings.CreateDefaultSounds();
        foreach (var r in _sounds)
        {
            if (defs.TryGetValue(r.EventType, out var d))
            {
                r.Enabled = d.Enabled;
                r.FileName = d.FileName;
            }
        }
        SoundsGrid.Items.Refresh();
    }

    private void OnToggleAllSoundsClick(object sender, RoutedEventArgs e)
    {
        _allSoundsEnabled = !_allSoundsEnabled;
        foreach (var r in _sounds) r.Enabled = _allSoundsEnabled;
        BtnToggleAllSounds.Content = _allSoundsEnabled ? "Выключить все" : "Включить все";
        SoundsGrid.Items.Refresh();
    }

    private void OnOpenLayoutsClick(object sender, RoutedEventArgs e) => new LayoutsWindow(_orchestrator) { Owner = this }.ShowDialog();

    private static string? PromptText(string prompt, string title, string initialValue = "")
    {
        var win = new Window
        {
            Title = title, Width = 360, Height = 145,
            Background = System.Windows.Media.Brushes.WhiteSmoke,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize
        };
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6) });
        var tb = new System.Windows.Controls.TextBox { Text = initialValue, Padding = new Thickness(4), Margin = new Thickness(0, 0, 0, 10) };
        panel.Children.Add(tb);
        var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var ok = new System.Windows.Controls.Button { Content = "OK", Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        ok.Click += (_, _) => win.DialogResult = true;
        var cancel = new System.Windows.Controls.Button { Content = "Отмена", Width = 80, IsCancel = true };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        panel.Children.Add(btns);
        win.Content = panel;
        return win.ShowDialog() == true ? tb.Text?.Trim() : null;
    }
}
