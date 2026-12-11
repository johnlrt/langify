using System.Windows;
using Langify.App.Services;

namespace Langify.App.Views;

public partial class LayoutsWindow : Window
{
    private readonly AppOrchestrator _orchestrator;
    private readonly IReadOnlyList<KeyboardLayoutInfo> _installed;
    private uint _rusAlias;
    private uint _engAlias;

    public LayoutsWindow(AppOrchestrator orchestrator)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        _rusAlias = orchestrator.Settings.RusLayoutAlias;
        _engAlias = orchestrator.Settings.EngLayoutAlias;
        _installed = orchestrator.LayoutService.GetInstalledLayouts();

        foreach (var l in _installed)
            LayoutsList.Items.Add($"{l.ShortCode} — {l.DisplayName}");

        if (_installed.Count > 0)
            LayoutsList.SelectedIndex = 0;
    }

    private void OnLayoutSelected(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (LayoutsList.SelectedIndex < 0) return;
        var sel = _installed[LayoutsList.SelectedIndex];
        UseAsRussianRadio.IsChecked = sel.LayoutId == _rusAlias;
        UseAsEnglishRadio.IsChecked = sel.LayoutId == _engAlias;
        DoNotSwitchRadio.IsChecked = sel.LayoutId != _rusAlias && sel.LayoutId != _engAlias;
    }

    private void OnRoleChanged(object sender, RoutedEventArgs e)
    {
        if (LayoutsList.SelectedIndex < 0) return;
        var sel = _installed[LayoutsList.SelectedIndex];
        if (UseAsRussianRadio.IsChecked == true) _rusAlias = sel.LayoutId;
        else if (UseAsEnglishRadio.IsChecked == true) _engAlias = sel.LayoutId;
        else
        {
            if (_rusAlias == sel.LayoutId) _rusAlias = 0;
            if (_engAlias == sel.LayoutId) _engAlias = 0;
        }
    }

    private void OnApplyClick(object sender, RoutedEventArgs e)
    {
        _orchestrator.Settings.RusLayoutAlias = _rusAlias;
        _orchestrator.Settings.EngLayoutAlias = _engAlias;
        _orchestrator.SaveSettings(_orchestrator.Settings);
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => Close();
}
