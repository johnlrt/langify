using System.Diagnostics;
using Langify.Core.AutoReplace;
using Langify.Core.Models;
using WinForms = System.Windows.Forms;

namespace Langify.App.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;
    private readonly WinForms.ContextMenuStrip _menu;
    private readonly WinForms.ToolStripMenuItem _autoSwitchItem;
    private readonly WinForms.ToolStripMenuItem _soundsItem;
    private readonly WinForms.ToolStripMenuItem _diaryItem;
    private readonly WinForms.ToolStripMenuItem _fixIndicatorItem;
    private readonly WinForms.ToolStripMenuItem _quickReplaceMenu;
    private System.Drawing.Icon? _currentIcon;

    public event Action? ToggleAutoSwitchRequested;
    public event Action? ToggleSoundsRequested;
    public event Action? ToggleDiaryRequested;
    public event Action? OpenDiaryRequested;
    public event Action? ShowClipboardHistoryRequested;
    public event Action? ConvertClipboardRequested;
    public event Action? TransliterateClipboardRequested;
    public event Action? PasteUnformattedRequested;
    public event Action? ShowAutoReplaceListRequested;
    public event Action<AutoReplaceItem>? InsertAutoReplaceRequested;
    public event Action? ToggleFixIndicatorRequested;
    public event Action? OpenSettingsRequested;
    public event Action? OpenLayoutsRequested;
    public event Action? OpenAboutRequested;
    public event Action? ExitRequested;
    public event Action? LeftClickSwitchRequested;

    public TrayIconService()
    {
        _menu = new WinForms.ContextMenuStrip();
        _autoSwitchItem = new WinForms.ToolStripMenuItem("Автопереключение") { CheckOnClick = false };
        _autoSwitchItem.Click += (_, _) => ToggleAutoSwitchRequested?.Invoke();

        _soundsItem = new WinForms.ToolStripMenuItem("Звуковые эффекты") { CheckOnClick = false };
        _soundsItem.Click += (_, _) => ToggleSoundsRequested?.Invoke();

        _diaryItem = new WinForms.ToolStripMenuItem("Вести дневник") { CheckOnClick = false };
        _diaryItem.Click += (_, _) => ToggleDiaryRequested?.Invoke();

        var openDiaryItem = new WinForms.ToolStripMenuItem("Открыть дневник...");
        openDiaryItem.Click += (_, _) => OpenDiaryRequested?.Invoke();

        var clipSub = new WinForms.ToolStripMenuItem("Буфер обмена");
        var clipHist = new WinForms.ToolStripMenuItem("Посмотреть историю...");
        clipHist.Click += (_, _) => ShowClipboardHistoryRequested?.Invoke();
        var clipConv = new WinForms.ToolStripMenuItem("Изменить раскладку");
        clipConv.Click += (_, _) => ConvertClipboardRequested?.Invoke();
        var clipTr = new WinForms.ToolStripMenuItem("Транслитерировать");
        clipTr.Click += (_, _) => TransliterateClipboardRequested?.Invoke();
        var clipPlain = new WinForms.ToolStripMenuItem("Вставить текст без форматирования");
        clipPlain.Click += (_, _) => PasteUnformattedRequested?.Invoke();
        clipSub.DropDownItems.AddRange(new WinForms.ToolStripItem[] { clipHist, clipConv, clipTr, clipPlain });

        var autoRepItem = new WinForms.ToolStripMenuItem("Список автозамены...");
        autoRepItem.Click += (_, _) => ShowAutoReplaceListRequested?.Invoke();

        _quickReplaceMenu = new WinForms.ToolStripMenuItem("Вставить автозамену");

        _fixIndicatorItem = new WinForms.ToolStripMenuItem("Закрепить индикатор") { CheckOnClick = false };
        _fixIndicatorItem.Click += (_, _) => ToggleFixIndicatorRequested?.Invoke();

        var settingsItem = new WinForms.ToolStripMenuItem("Настройки...");
        settingsItem.Font = new System.Drawing.Font(settingsItem.Font, System.Drawing.FontStyle.Bold);
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();

        var extraSub = new WinForms.ToolStripMenuItem("Дополнительно");
        var layoutAliasesItem = new WinForms.ToolStripMenuItem("Настройка раскладок...");
        layoutAliasesItem.Click += (_, _) => OpenLayoutsRequested?.Invoke();
        var winLangItem = new WinForms.ToolStripMenuItem("Настройки языка Windows");
        winLangItem.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("ms-settings:regionlanguage") { UseShellExecute = true }); }
            catch { /* ignore */ }
        };
        extraSub.DropDownItems.AddRange(new WinForms.ToolStripItem[] { layoutAliasesItem, winLangItem });

        var aboutItem = new WinForms.ToolStripMenuItem("О Langify");
        aboutItem.Click += (_, _) => OpenAboutRequested?.Invoke();

        var exitItem = new WinForms.ToolStripMenuItem("Выйти");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        _menu.Items.AddRange(new WinForms.ToolStripItem[]
        {
            _autoSwitchItem,
            _soundsItem,
            new WinForms.ToolStripSeparator(),
            _diaryItem,
            openDiaryItem,
            clipSub,
            autoRepItem,
            _quickReplaceMenu,
            _fixIndicatorItem,
            new WinForms.ToolStripSeparator(),
            settingsItem,
            extraSub,
            aboutItem,
            new WinForms.ToolStripSeparator(),
            exitItem
        });

        _notifyIcon = new WinForms.NotifyIcon
        {
            Visible = true,
            Text = "Langify — переключатель раскладки",
            ContextMenuStrip = _menu
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
                LeftClickSwitchRequested?.Invoke();
        };
        _notifyIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left)
                OpenSettingsRequested?.Invoke();
        };
    }

    public void UpdateState(AppSettings settings, string langCode, IReadOnlyList<AutoReplaceItem> replaceItems)
    {
        _autoSwitchItem.Checked = settings.AutoSwitchEnabled;
        _soundsItem.Checked = settings.AllSoundsEnabled;
        _diaryItem.Checked = settings.EnableDiary;
        _fixIndicatorItem.Checked = settings.FixFloatingIndicator;

        _quickReplaceMenu.Visible = settings.ShowAutoReplaceInTrayMenu;
        if (settings.ShowAutoReplaceInTrayMenu)
        {
            _quickReplaceMenu.DropDownItems.Clear();
            if (replaceItems.Count == 0)
            {
                _quickReplaceMenu.DropDownItems.Add(new WinForms.ToolStripMenuItem("Пусто") { Enabled = false });
            }
            else
            {
                foreach (var it in replaceItems.Take(25))
                {
                    var itemCopy = it;
                    var mi = new WinForms.ToolStripMenuItem($"{it.Trigger} → {it.Replacement.Replace("\n", " ")}");
                    mi.Click += (_, _) => InsertAutoReplaceRequested?.Invoke(itemCopy);
                    _quickReplaceMenu.DropDownItems.Add(mi);
                }
            }
        }

        bool activeColor = settings.AutoSwitchEnabled || settings.ShowTrayFlagsAlwaysInColor;
        var nextIcon = FlagIconRenderer.CreateTrayIcon(langCode, settings.ShowTrayFlags, activeColor);
        var prev = _currentIcon;
        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;
        prev?.Dispose();

        string stateText = settings.AutoSwitchEnabled ? "Вкл" : "Выкл";
        string tip = $"Langify [{langCode}] — Автопереключение: {stateText}";
        _notifyIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
        _menu.Dispose();
    }
}
