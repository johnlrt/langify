using System.Windows;
using System.Windows.Threading;

namespace Langify.App.Views;

public partial class NotificationToastWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private Action? _onAction;

    public NotificationToastWindow()
    {
        InitializeComponent();
        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            Close();
        };
    }

    public void ShowMessage(string message, string? actionLabel = null, Action? onAction = null)
    {
        MessageText.Text = message;
        _onAction = onAction;
        if (!string.IsNullOrEmpty(actionLabel) && onAction != null)
        {
            ActionButton.Content = actionLabel;
            ActionPanel.Visibility = Visibility.Visible;
        }
        else
        {
            ActionPanel.Visibility = Visibility.Collapsed;
        }

        Show();
        UpdateLayout();
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - ActualWidth - 16;
        Top = wa.Bottom - ActualHeight - 16;
        _autoCloseTimer.Start();
    }

    private void OnActionClick(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        _onAction?.Invoke();
        Close();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        _autoCloseTimer.Stop();
        Close();
    }
}
