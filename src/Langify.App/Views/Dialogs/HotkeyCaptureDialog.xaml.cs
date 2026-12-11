using System.Windows;
using System.Windows.Input;
using Langify.Core.Models;

namespace Langify.App.Views.Dialogs;

public partial class HotkeyCaptureDialog : Window
{
    public HotkeyBinding ResultBinding { get; private set; }
    private bool _suppressRadio;

    public HotkeyCaptureDialog(string actionName, HotkeyBinding current)
    {
        InitializeComponent();
        ActionNameText.Text = actionName;
        ResultBinding = new HotkeyBinding(current.Modifiers, current.VirtualKey, current.Enabled);

        _suppressRadio = true;
        if (current.Enabled && current.Modifiers == HotkeyModifiers.None && current.VirtualKey is 0x13 or 0x03)
            PresetBreakRadio.IsChecked = true;
        else if (current.Enabled && current.Modifiers == HotkeyModifiers.None && current.VirtualKey == 0x7B)
            PresetF12Radio.IsChecked = true;
        else
            PresetCustomRadio.IsChecked = true;
        _suppressRadio = false;

        RefreshDisplay();
    }

    private void RefreshDisplay()
    {
        ComboDisplayBox.Text = ResultBinding.Enabled && ResultBinding.VirtualKey != 0
            ? ResultBinding.FormatDisplay()
            : "(Не назначено)";
    }

    private void OnPresetChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressRadio) return;
        if (PresetBreakRadio.IsChecked == true)
        {
            ResultBinding = new HotkeyBinding(HotkeyModifiers.None, 0x13, enabled: true);
            RefreshDisplay();
        }
        else if (PresetF12Radio.IsChecked == true)
        {
            ResultBinding = new HotkeyBinding(HotkeyModifiers.None, 0x7B, enabled: true);
            RefreshDisplay();
        }
        else if (PresetCustomRadio.IsChecked == true)
        {
            ComboDisplayBox.Focus();
        }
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

        _suppressRadio = true;
        if (mods == HotkeyModifiers.None && vk is 0x13 or 0x03) PresetBreakRadio.IsChecked = true;
        else if (mods == HotkeyModifiers.None && vk == 0x7B) PresetF12Radio.IsChecked = true;
        else PresetCustomRadio.IsChecked = true;
        _suppressRadio = false;

        RefreshDisplay();
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        ResultBinding = new HotkeyBinding(HotkeyModifiers.None, 0, enabled: false);
        _suppressRadio = true;
        PresetCustomRadio.IsChecked = true;
        _suppressRadio = false;
        RefreshDisplay();
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
