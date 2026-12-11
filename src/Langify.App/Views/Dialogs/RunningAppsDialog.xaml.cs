using System.Windows;
using Langify.App.Services;

namespace Langify.App.Views.Dialogs;

public partial class RunningAppsDialog : Window
{
    public sealed record AppRow(string ProcessName, string ExePath, string Title);
    public string SelectedExe { get; private set; } = string.Empty;

    public RunningAppsDialog()
    {
        InitializeComponent();
        AppsGrid.ItemsSource = WindowHelper.GetRunningUserApps()
            .Select(x => new AppRow(x.ProcessName, x.ExePath, x.Title))
            .ToList();
    }

    private void OnBrowseClick(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "Программы (*.exe)|*.exe|Все файлы (*.*)|*.*" };
        if (ofd.ShowDialog() == true)
        {
            SelectedExe = Path.GetFileName(ofd.FileName);
            DialogResult = true;
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (AppsGrid.SelectedItem is AppRow row)
        {
            SelectedExe = row.ProcessName;
            DialogResult = true;
        }
    }
}
