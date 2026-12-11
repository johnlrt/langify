using System.Windows;

namespace Langify.App.Views;

public partial class AboutWindow : Window
{
    public AboutWindow() => InitializeComponent();
    private void OnOkClick(object sender, RoutedEventArgs e) => Close();
}
