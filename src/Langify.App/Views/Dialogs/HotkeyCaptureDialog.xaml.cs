using System.Windows;
using System.Windows.Input;
using Langify.Core.Models;

namespace Langify.App.Views.Dialogs;

public partial class HotkeyCaptureDialog : Window
{
    public HotkeyBinding ResultBinding { get; private set; }

    public HotkeyCaptureDialog(string actionName, HotkeyBinding current)
    {
        InitializeComponent();
        ActionNameText.Text = actionName;
        ResultBinding = new HotkeyBinding(current.Modifiers, current.VirtualKey, current.Enabled);
        ComboDisplayBox.Text = ResultBinding.FormatDisplay();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var mods = HotkeyModifiers.None;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mods |= HotkeyModifiers.Control;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= HotkeyModifiers.Alt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= HotkeyModifiers.Shift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= HotkeyModifiers.Win;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        ResultBinding = new HotkeyBinding(mods, vk, enabled: true);
        ComboDisplayBox.Text = ResultBinding.FormatDisplay();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        ResultBinding = new HotkeyBinding(HotkeyModifiers.None, 0, enabled: false);
        ComboDisplayBox.Text = "(Не назначено)";
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
