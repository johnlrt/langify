using System.Windows;

namespace Langify.App.Views.Dialogs;

public partial class DiaryPasswordDialog : Window
{
    private readonly bool _isVerifyOnly;
    public string OldPassword => OldBox.Password;
    public string EnteredPassword => _isVerifyOnly ? OldBox.Password : NewBox.Password;

    public DiaryPasswordDialog(bool isVerifyOnly, bool hasExistingPassword = true)
    {
        InitializeComponent();
        _isVerifyOnly = isVerifyOnly;

        if (isVerifyOnly)
        {
            OldLabel.Text = "Введите пароль:";
            NewLabel.Visibility = Visibility.Collapsed;
            NewBox.Visibility = Visibility.Collapsed;
            ConfirmLabel.Visibility = Visibility.Collapsed;
            ConfirmBox.Visibility = Visibility.Collapsed;
            Height = 145;
        }
        else if (!hasExistingPassword)
        {
            OldLabel.Visibility = Visibility.Collapsed;
            OldBox.Visibility = Visibility.Collapsed;
            Height = 195;
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (!_isVerifyOnly && NewBox.Password != ConfirmBox.Password)
        {
            MessageBox.Show("Пароли не совпадают!", "Дневник", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
    }
}
