using System.Text;
using System.Windows;
using System.Windows.Input;
using Langify.App.Services;
using Langify.App.Views.Dialogs;
using Langify.Core.Diary;

namespace Langify.App.Views;

public partial class DiaryWindow : Window
{
    private readonly AppOrchestrator _orchestrator;
    private IReadOnlyList<DiaryEntry> _currentEntries = Array.Empty<DiaryEntry>();
    private bool _suppressDateEvents;

    public DiaryWindow(AppOrchestrator orchestrator)
    {
        InitializeComponent();
        _orchestrator = orchestrator;

        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => OnSaveAsClick(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Find, (_, _) => SearchBox.Focus()));
        CommandBindings.Add(new CommandBinding(NavigationCommands.PreviousPage, (_, _) => OnPrevDateClick(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(NavigationCommands.NextPage, (_, _) => OnNextDateClick(this, new RoutedEventArgs())));
        CommandBindings.Add(new CommandBinding(NavigationCommands.BrowseHome, (_, _) => FromDatePicker.Focus()));
        CommandBindings.Add(new CommandBinding(NavigationCommands.Refresh, (_, _) => RenderEntries()));

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_orchestrator.DiaryStore.IsPasswordProtected && !_orchestrator.DiaryStore.IsUnlocked)
        {
            var dlg = new DiaryPasswordDialog(isVerifyOnly: true) { Owner = this };
            if (dlg.ShowDialog() != true || !_orchestrator.DiaryStore.Unlock(dlg.EnteredPassword, _orchestrator.Settings))
            {
                MessageBox.Show("Неверный пароль или доступ отменён.", "Дневник Langify", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }
        }

        _suppressDateEvents = true;
        FromDatePicker.SelectedDate = DateTime.Today;
        ToDatePicker.SelectedDate = DateTime.Today;
        _suppressDateEvents = false;
        RenderEntries();
    }

    private void RenderEntries()
    {
        string q = SearchBox.Text?.Trim() ?? "";
        IReadOnlyList<DiaryEntry> source;
        if (!string.IsNullOrEmpty(q))
        {
            source = _orchestrator.DiaryStore.Search(q);
        }
        else if (FromDatePicker.SelectedDate.HasValue && ToDatePicker.SelectedDate.HasValue)
        {
            source = _orchestrator.DiaryStore.QueryByDateRange(FromDatePicker.SelectedDate.Value, ToDatePicker.SelectedDate.Value);
        }
        else
        {
            source = _orchestrator.DiaryStore.GetAll();
        }

        _currentEntries = source;
        if (source.Count == 0)
        {
            DiaryTextBox.Text = "Записи отсутствуют.";
            StatusText.Text = "Записей: 0";
            return;
        }

        var sb = new StringBuilder();
        foreach (var group in source.GroupBy(x => x.Timestamp.Date))
        {
            sb.AppendLine($"================ {group.Key:dd.MM.yyyy} ================");
            foreach (var entry in group)
            {
                string srcTag = entry.Source == DiaryEntrySource.Clipboard ? "[Буфер] " : "";
                sb.AppendLine($"[{entry.Timestamp:HH:mm:ss}] {srcTag}{entry.ProcessName} — {entry.WindowTitle}");
                sb.AppendLine(entry.Text);
                sb.AppendLine();
            }
        }

        DiaryTextBox.Text = sb.ToString();
        StatusText.Text = $"Показано записей: {source.Count}";
    }

    private void OnDateFilterChanged(object? sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!_suppressDateEvents) RenderEntries();
    }

    private void OnSearchChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RenderEntries();

    private void OnPrevDateClick(object sender, RoutedEventArgs e)
    {
        DateTime cur = FromDatePicker.SelectedDate ?? DateTime.Today;
        _suppressDateEvents = true;
        FromDatePicker.SelectedDate = cur.AddDays(-1);
        ToDatePicker.SelectedDate = cur.AddDays(-1);
        _suppressDateEvents = false;
        RenderEntries();
    }

    private void OnNextDateClick(object sender, RoutedEventArgs e)
    {
        DateTime cur = ToDatePicker.SelectedDate ?? DateTime.Today;
        _suppressDateEvents = true;
        FromDatePicker.SelectedDate = cur.AddDays(1);
        ToDatePicker.SelectedDate = cur.AddDays(1);
        _suppressDateEvents = false;
        RenderEntries();
    }

    private void OnShowAllClick(object sender, RoutedEventArgs e)
    {
        _suppressDateEvents = true;
        FromDatePicker.SelectedDate = null;
        ToDatePicker.SelectedDate = null;
        _suppressDateEvents = false;
        RenderEntries();
    }

    private void OnRefreshClick(object sender, RoutedEventArgs e) => RenderEntries();

    private void OnCopyAllClick(object sender, RoutedEventArgs e)
    {
        _orchestrator.ClipboardMonitor.SuppressBriefly(350);
        TextReplacementService.SafeSetClipboardText(DiaryTextBox.Text);
    }

    private void OnDeleteShownClick(object sender, RoutedEventArgs e)
    {
        if (FromDatePicker.SelectedDate.HasValue && ToDatePicker.SelectedDate.HasValue)
        {
            if (MessageBox.Show("Удалить записи за выбранный период?", "Дневник", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _orchestrator.DiaryStore.DeleteByDateRange(FromDatePicker.SelectedDate.Value, ToDatePicker.SelectedDate.Value);
                RenderEntries();
            }
        }
        else
        {
            OnClearAllClick(sender, e);
        }
    }

    private void OnClearAllClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Вы действительно хотите удалить все записи дневника?", "Дневник", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            _orchestrator.DiaryStore.ClearAll();
            RenderEntries();
        }
    }

    private void OnSaveAsClick(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog
        {
            Filter = "Текст в формате RTF (*.rtf)|*.rtf|HTML документ (*.html)|*.html|Текстовый файл (*.txt)|*.txt",
            FileName = $"diary_{DateTime.Now:yyyyMMdd}"
        };
        if (sfd.ShowDialog() != true) return;

        string ext = Path.GetExtension(sfd.FileName).ToLowerInvariant();
        string content = ext switch
        {
            ".rtf" => DiaryStore.ExportToRtf(_currentEntries),
            ".html" => DiaryStore.ExportToHtml(_currentEntries),
            _ => DiaryTextBox.Text
        };
        File.WriteAllText(sfd.FileName, content, Encoding.UTF8);
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnFocusPeriodClick(object sender, RoutedEventArgs e) => FromDatePicker.Focus();

    private void OnToggleViewBars(object sender, RoutedEventArgs e)
    {
        MainToolBarTray.Visibility = MenuToolbar.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        MainStatusBar.Visibility = MenuStatusBar.IsChecked ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAboutClick(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
}
