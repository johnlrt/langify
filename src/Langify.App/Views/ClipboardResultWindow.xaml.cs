using System.Windows;
using Langify.App.Services;

namespace Langify.App.Views;

public partial class ClipboardResultWindow : Window
{
    private readonly AppOrchestrator _orchestrator;

    public ClipboardResultWindow(AppOrchestrator orchestrator, string resultText)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        ResultBox.Text = resultText;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        if (DontShowCheck.IsChecked == true)
        {
            _orchestrator.Settings.ShowClipboardConvertResultDialog = false;
            _orchestrator.SaveSettings(_orchestrator.Settings);
        }
        Close();
    }
}
