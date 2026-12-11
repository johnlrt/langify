using System.Windows;
using Langify.App.Interop;
using Langify.App.Services;
using Langify.App.Views;
using Langify.App.Views.Dialogs;
using Langify.Core.Switching;

namespace Langify.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private AppOrchestrator? _orchestrator;
    private FloatingIndicatorWindow? _indicator;
    private SettingsWindow? _settingsWindow;
    private DiaryWindow? _diaryWindow;
    private ClipboardHistoryWindow? _clipHistoryWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase))
        {
            RunSmokeTest();
            return;
        }

        _singleInstanceMutex = new Mutex(true, @"Local\Langify_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Langify уже запущен. Ищите значок в области уведомлений (трее).",
                "Langify", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(0);
            return;
        }

        _orchestrator = new AppOrchestrator(Dispatcher, headlessSmokeTest: false);
        _indicator = new FloatingIndicatorWindow(_orchestrator);
        _indicator.SettingsRequested += () => OpenSettings();

        _orchestrator.IndicatorStateChanged += (code, _, visible, pt) =>
            _indicator?.UpdateIndicator(code, visible, pt);

        _orchestrator.RuleSuggestionRequested += word =>
        {
            var toast = new NotificationToastWindow();
            toast.ShowMessage(
                $"Langify предлагает добавить правило для слова «{word}» после нескольких отмен подряд.",
                "Создать правило",
                () =>
                {
                    var dlg = new RuleEditDialog(new SwitchRule
                    {
                        Pattern = word,
                        MatchType = RuleMatchType.Exact,
                        Action = RuleAction.DoNotSwitch,
                        IsUserRule = true
                    });
                    if (dlg.ShowDialog() == true)
                    {
                        _orchestrator.SwitchEngine.AddOrUpdateUserRule(dlg.ResultRule);
                        _orchestrator.PersistUserDataFiles();
                    }
                });
        };

        _orchestrator.NotificationRequested += msg =>
        {
            if (_orchestrator.Settings.ShowTooltips)
                new NotificationToastWindow().ShowMessage(msg);
        };

        _orchestrator.ClipboardConvertResultRequested += txt =>
            new ClipboardResultWindow(_orchestrator, txt).Show();

        _orchestrator.OpenSettingsRequested += () => OpenSettings();
        _orchestrator.OpenDiaryRequested += OpenDiary;
        _orchestrator.OpenAutoReplaceListRequested += OpenAutoReplaceList;
        _orchestrator.OpenClipboardHistoryRequested += OpenClipboardHistory;
        _orchestrator.OpenLayoutsRequested += () => new LayoutsWindow(_orchestrator).ShowDialog();
        _orchestrator.OpenAboutRequested += () => new AboutWindow().ShowDialog();
        _orchestrator.ExitRequested += () => Shutdown();

        _orchestrator.Start();
    }

    private void OpenSettings(string? section = null)
    {
        if (_orchestrator == null) return;
        if (_settingsWindow == null || !_settingsWindow.IsLoaded)
        {
            _settingsWindow = new SettingsWindow(_orchestrator, section);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        else
        {
            if (!string.IsNullOrEmpty(section)) _settingsWindow.SelectSection(section);
            _settingsWindow.Activate();
        }
    }

    private void OpenDiary()
    {
        if (_orchestrator == null) return;
        if (_diaryWindow == null || !_diaryWindow.IsLoaded)
        {
            _diaryWindow = new DiaryWindow(_orchestrator);
            _diaryWindow.Closed += (_, _) => _diaryWindow = null;
            _diaryWindow.Show();
        }
        else
        {
            _diaryWindow.Activate();
        }
    }

    private void OpenAutoReplaceList()
    {
        if (_orchestrator == null) return;
        IntPtr targetHwnd = NativeMethods.GetForegroundWindow();
        var win = new AutoReplaceListWindow(_orchestrator, targetHwnd, () => OpenSettings("AutoReplace"));
        win.Show();
    }

    private void OpenClipboardHistory()
    {
        if (_orchestrator == null) return;
        if (_clipHistoryWindow == null || !_clipHistoryWindow.IsLoaded)
        {
            _clipHistoryWindow = new ClipboardHistoryWindow(_orchestrator);
            _clipHistoryWindow.Closed += (_, _) => _clipHistoryWindow = null;
            _clipHistoryWindow.Show();
        }
        else
        {
            _clipHistoryWindow.Activate();
        }
    }

    private void RunSmokeTest()
    {
        try
        {
            using var orch = new AppOrchestrator(Dispatcher, headlessSmokeTest: true);
            var settingsWin = new SettingsWindow(orch);
            settingsWin.Show();
            settingsWin.Close();

            var aboutWin = new AboutWindow();
            aboutWin.Show();
            aboutWin.Close();

            var ind = new FloatingIndicatorWindow(orch);
            ind.UpdateIndicator("RU", visible: true, caretScreenPt: new System.Windows.Point(100, 100));
            ind.Close();

            Console.WriteLine($"SMOKE_TEST_OK rules={orch.SwitchEngine.BuiltInRuleCount} translitEn={orch.TranslitEngine.EnToRuRules.Count} translitRu={orch.TranslitEngine.RuToEnRules.Count}");
            Shutdown(0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SMOKE_TEST_FAILED: " + ex);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _indicator?.Close();
        _orchestrator?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
