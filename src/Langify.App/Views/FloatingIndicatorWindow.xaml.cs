using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Langify.App.Interop;
using Langify.App.Services;

namespace Langify.App.Views;

public partial class FloatingIndicatorWindow : Window
{
    private readonly AppOrchestrator _orchestrator;

    public event Action? SettingsRequested;

    public FloatingIndicatorWindow(AppOrchestrator orchestrator)
    {
        InitializeComponent();
        _orchestrator = orchestrator;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE,
                ex | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
        };
    }

    public void UpdateIndicator(string langCode, bool visible, System.Windows.Point? caretScreenPt)
    {
        if (!visible)
        {
            if (IsVisible) Hide();
            return;
        }

        var s = _orchestrator.Settings;
        Opacity = Math.Clamp(s.FloatingIndicatorOpacity, 0.2, 1.0);
        FixMenuItem.IsChecked = s.FixFloatingIndicator;
        CodeText.Text = langCode;
        bool activeColor = s.AutoSwitchEnabled || s.ShowTrayFlagsAlwaysInColor;
        FlagImage.Source = FlagIconRenderer.CreateWpfImage(24, langCode, s.ShowTrayFlags, activeColor);

        if (s.FixFloatingIndicator && s.FloatingIndicatorX >= 0 && s.FloatingIndicatorY >= 0)
        {
            Left = s.FloatingIndicatorX;
            Top = s.FloatingIndicatorY;
        }
        else if (caretScreenPt.HasValue)
        {
            var pt = caretScreenPt.Value;
            double maxW = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 90;
            double maxH = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40;
            Left = Math.Min(pt.X + 12, maxW);
            Top = Math.Min(pt.Y + 18, maxH);
        }
        else if (Left <= 0 && Top <= 0)
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - 96;
            Top = wa.Bottom - 46;
        }

        if (!IsVisible) Show();
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
                _orchestrator.Settings.FixFloatingIndicator = true;
                _orchestrator.Settings.FloatingIndicatorX = Left;
                _orchestrator.Settings.FloatingIndicatorY = Top;
                _orchestrator.SaveSettings(_orchestrator.Settings);
            }
            catch { /* ignore */ }
        }
    }

    private void OnToggleFixClick(object sender, RoutedEventArgs e)
    {
        _orchestrator.Settings.FixFloatingIndicator = FixMenuItem.IsChecked;
        _orchestrator.Settings.FloatingIndicatorX = Left;
        _orchestrator.Settings.FloatingIndicatorY = Top;
        _orchestrator.SaveSettings(_orchestrator.Settings);
    }

    private void OnHideClick(object sender, RoutedEventArgs e)
    {
        _orchestrator.Settings.ShowFloatingIndicator = false;
        _orchestrator.SaveSettings(_orchestrator.Settings);
        Hide();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        SettingsRequested?.Invoke();
    }
}
