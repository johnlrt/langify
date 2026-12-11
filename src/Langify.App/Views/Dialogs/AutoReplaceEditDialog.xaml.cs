using System.Windows;
using Langify.Core.AutoReplace;

namespace Langify.App.Views.Dialogs;

public partial class AutoReplaceEditDialog : Window
{
    public AutoReplaceItem ResultItem { get; private set; }

    public AutoReplaceEditDialog(AutoReplaceItem? existing = null)
    {
        InitializeComponent();
        ResultItem = existing != null
            ? new AutoReplaceItem
            {
                Trigger = existing.Trigger,
                Replacement = existing.Replacement,
                RememberCursorPosition = existing.RememberCursorPosition
            }
            : new AutoReplaceItem();

        TriggerBox.Text = ResultItem.Trigger;
        ReplacementBox.Text = ResultItem.Replacement;
        CursorCheck.IsChecked = ResultItem.RememberCursorPosition;
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        string trig = TriggerBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(trig))
        {
            MessageBox.Show("Заполните поле «Что заменять».", "Автозамена", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        ResultItem.Trigger = trig;
        ResultItem.Replacement = ReplacementBox.Text ?? "";
        ResultItem.RememberCursorPosition = CursorCheck.IsChecked == true;
        DialogResult = true;
    }
}
