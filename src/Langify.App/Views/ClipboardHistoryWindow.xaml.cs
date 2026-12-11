using System.Windows;
using System.Windows.Input;
using Langify.App.Services;
using Langify.Core.Clipboard;
using Langify.Core.Layout;

namespace Langify.App.Views;

public partial class ClipboardHistoryWindow : Window
{
    private readonly AppOrchestrator _orchestrator;

    public ClipboardHistoryWindow(AppOrchestrator orchestrator)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        RefreshList();
    }

    private void RefreshList()
    {
        string q = SearchBox.Text?.Trim() ?? "";
        var items = _orchestrator.ClipboardHistory.Items;
        HistoryGrid.ItemsSource = string.IsNullOrEmpty(q)
            ? items
            : items.Where(i => i.Text.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnSearchChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshList();

    private void OnCopySelectedClick(object sender, RoutedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is ClipboardHistoryItem item)
        {
            _orchestrator.ClipboardMonitor.SuppressBriefly(350);
            TextReplacementService.SafeSetClipboardText(item.Text);
        }
    }

    private void OnConvertSelectedClick(object sender, RoutedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is ClipboardHistoryItem item)
        {
            string conv = LayoutMapper.ConvertAuto(item.Text, out _);
            _orchestrator.ClipboardMonitor.SuppressBriefly(350);
            TextReplacementService.SafeSetClipboardText(conv);
            MessageBox.Show(conv, "Конвертация", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnTranslitSelectedClick(object sender, RoutedEventArgs e)
    {
        if (HistoryGrid.SelectedItem is ClipboardHistoryItem item)
        {
            string conv = _orchestrator.TranslitEngine.TransliterateAuto(item.Text);
            _orchestrator.ClipboardMonitor.SuppressBriefly(350);
            TextReplacementService.SafeSetClipboardText(conv);
            MessageBox.Show(conv, "Транслитерация", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _orchestrator.ClipboardHistory.Clear();
        _orchestrator.PersistUserDataFiles();
        RefreshList();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
