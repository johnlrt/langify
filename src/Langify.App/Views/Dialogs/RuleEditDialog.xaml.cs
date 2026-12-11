using System.Windows;
using Langify.Core.Switching;

namespace Langify.App.Views.Dialogs;

public partial class RuleEditDialog : Window
{
    public SwitchRule ResultRule { get; private set; }

    public RuleEditDialog(SwitchRule? existing = null)
    {
        InitializeComponent();
        ResultRule = existing != null
            ? new SwitchRule
            {
                Pattern = existing.Pattern,
                MatchType = existing.MatchType,
                CaseSensitive = existing.CaseSensitive,
                Action = existing.Action,
                IsUserRule = true
            }
            : new SwitchRule { IsUserRule = true };

        PatternBox.Text = ResultRule.Pattern;
        ContainsRadio.IsChecked = ResultRule.MatchType == RuleMatchType.Contains;
        StartsWithRadio.IsChecked = ResultRule.MatchType == RuleMatchType.StartsWith;
        ExactRadio.IsChecked = ResultRule.MatchType == RuleMatchType.Exact;
        CaseCheck.IsChecked = ResultRule.CaseSensitive;
        SwitchRadio.IsChecked = ResultRule.Action == RuleAction.Switch;
        DoNotSwitchRadio.IsChecked = ResultRule.Action == RuleAction.DoNotSwitch;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        string pat = PatternBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(pat) || pat.Contains(' '))
        {
            MessageBox.Show("Введите буквосочетание без пробелов.", "Правило", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ResultRule.Pattern = pat;
        ResultRule.MatchType = ExactRadio.IsChecked == true ? RuleMatchType.Exact
            : StartsWithRadio.IsChecked == true ? RuleMatchType.StartsWith
            : RuleMatchType.Contains;
        ResultRule.CaseSensitive = CaseCheck.IsChecked == true;
        ResultRule.Action = DoNotSwitchRadio.IsChecked == true ? RuleAction.DoNotSwitch : RuleAction.Switch;
        DialogResult = true;
    }
}
