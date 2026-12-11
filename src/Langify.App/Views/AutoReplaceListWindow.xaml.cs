using System.Windows;
using Langify.App.Interop;
using Langify.App.Services;
using Langify.Core.AutoReplace;

namespace Langify.App.Views;

public partial class AutoReplaceListWindow : Window
{
    private readonly AppOrchestrator _orchestrator;
    private readonly IntPtr _targetHwnd;
    private readonly Action _openReplaceSettings;

    public AutoReplaceListWindow(AppOrchestrator orchestrator, IntPtr targetHwnd, Action openReplaceSettings)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        _targetHwnd = targetHwnd;
        _openReplaceSettings = openReplaceSettings;
        OpacitySlider.Value = Math.Clamp(_orchestrator.Settings.AutoReplaceWindowOpacity, 0.3, 1.0);
        Opacity = OpacitySlider.Value;
        RefreshList();
    }

    private void RefreshList()
    {
        string q = FilterBox.Text?.Trim() ?? "";
        var items = _orchestrator.AutoReplaceEngine.Items;
        ReplaceGrid.ItemsSource = string.IsNullOrEmpty(q)
            ? items.ToList()
            : items.Where(i => i.Trigger.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                               i.Replacement.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void OnFilterChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => RefreshList();

    private void OnInsertClick(object sender, RoutedEventArgs e)
    {
        if (ReplaceGrid.SelectedItem is not AutoReplaceItem item) return;
        var res = AutoReplaceEngine.BuildResult(item);
        Close();
        if (_targetHwnd != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(_targetHwnd);
            Thread.Sleep(50);
        }
        _orchestrator.TextService.InsertTextAtCursor(res.ExpandedText, res.CursorLeftSteps);
    }

    private void OnEditSettingsClick(object sender, RoutedEventArgs e)
    {
        Close();
        _openReplaceSettings();
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Opacity = e.NewValue;
        _orchestrator.Settings.AutoReplaceWindowOpacity = e.NewValue;
        _orchestrator.SaveSettings(_orchestrator.Settings);
    }
}
