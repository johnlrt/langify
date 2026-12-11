using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using Langify.App.Interop;
using Langify.Core.Models;

namespace Langify.App.Services;

public sealed record KeyTypedArgs(
    uint VirtualKey,
    string ProducedText,
    bool IsBackspace,
    bool IsWordSeparator,
    bool IsResetNavigationKey,
    bool IsEnterOrTab,
    bool IsSpace);

public sealed class KeyboardHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Func<AppSettings> _getSettings;
    private readonly Func<bool> _isInjecting;
    private readonly Func<HotkeyModifiers, int, bool> _tryHandleHotkey;
    private readonly Func<KeyTypedArgs, bool> _tryProcessKeySync;
    private readonly Action? _onBufferResetSync;

    private NativeMethods.LowLevelHookProc? _kbdProc;
    private NativeMethods.LowLevelHookProc? _mouseProc;
    private IntPtr _kbdHookId = IntPtr.Zero;
    private IntPtr _mouseHookId = IntPtr.Zero;

    private uint _pendingModifierVk;
    private bool _modifierDirtied;

    private DateTime _lastMouseClickUtc = DateTime.MinValue;
    private NativeMethods.POINT _lastMousePt;

    public event Action<LayoutSwitchKeyMode, uint>? SingleKeySwitchTriggered;
    public event Action? MouseClicked;
    public event Action? DoubleClickDetected;

    public bool IsHooked => _kbdHookId != IntPtr.Zero;

    public KeyboardHookService(
        Dispatcher dispatcher,
        Func<AppSettings> getSettings,
        Func<bool> isInjecting,
        Func<HotkeyModifiers, int, bool> tryHandleHotkey,
        Func<KeyTypedArgs, bool> tryProcessKeySync,
        Action? onBufferResetSync = null)
    {
        _dispatcher = dispatcher;
        _getSettings = getSettings;
        _isInjecting = isInjecting;
        _tryHandleHotkey = tryHandleHotkey;
        _tryProcessKeySync = tryProcessKeySync;
        _onBufferResetSync = onBufferResetSync;
    }

    public void InstallHooks()
    {
        if (_kbdHookId != IntPtr.Zero) return;
        _kbdProc = KeyboardCallback;
        _mouseProc = MouseCallback;

        using var curProc = Process.GetCurrentProcess();
        using var curMod = curProc.MainModule!;
        IntPtr hMod = NativeMethods.GetModuleHandle(curMod.ModuleName);

        _kbdHookId = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _kbdProc, hMod, 0);
        _mouseHookId = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, hMod, 0);
    }

    public void UninstallHooks()
    {
        if (_kbdHookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_kbdHookId);
            _kbdHookId = IntPtr.Zero;
        }
        if (_mouseHookId != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHookId);
            _mouseHookId = IntPtr.Zero;
        }
    }

    private IntPtr KeyboardCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var kbd = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            if ((kbd.flags & NativeMethods.LLKHF_INJECTED) != 0 || _isInjecting())
                return NativeMethods.CallNextHookEx(_kbdHookId, nCode, wParam, lParam);

            int msg = wParam.ToInt32();
            bool isKeyDown = msg == NativeMethods.WM_KEYDOWN || msg == NativeMethods.WM_SYSKEYDOWN;
            bool isKeyUp = msg == NativeMethods.WM_KEYUP || msg == NativeMethods.WM_SYSKEYUP;
            uint vk = kbd.vkCode;
            var settings = _getSettings();

            if (vk == NativeMethods.VK_CAPITAL && settings.DisableCapsLock)
                return (IntPtr)1;

            if (vk == NativeMethods.VK_SCROLL && settings.ScrollAsCaps)
            {
                if (isKeyDown)
                    _dispatcher.BeginInvoke(() => TextReplacementService.SendVirtualKey(NativeMethods.VK_CAPITAL));
                return (IntPtr)1;
            }

            if (IsTrackableModifier(vk))
            {
                if (isKeyDown)
                {
                    if (_pendingModifierVk == 0)
                    {
                        _pendingModifierVk = vk;
                        _modifierDirtied = false;
                    }
                    else if (_pendingModifierVk != vk)
                    {
                        _modifierDirtied = true;
                    }
                }
                else if (isKeyUp)
                {
                    if (_pendingModifierVk == vk && !_modifierDirtied)
                    {
                        var mode = settings.LayoutSwitchKey;
                        if (MatchesSingleModifier(mode, vk))
                        {
                            _pendingModifierVk = 0;
                            _dispatcher.BeginInvoke(() => SingleKeySwitchTriggered?.Invoke(mode, vk));
                        }
                        else if (MatchesSingleModifier(settings.SecondaryLayoutSwitchKey, vk))
                        {
                            var sec = settings.SecondaryLayoutSwitchKey;
                            _pendingModifierVk = 0;
                            _dispatcher.BeginInvoke(() => SingleKeySwitchTriggered?.Invoke(sec, vk));
                        }
                    }
                    _pendingModifierVk = 0;
                    _modifierDirtied = false;
                }
                return NativeMethods.CallNextHookEx(_kbdHookId, nCode, wParam, lParam);
            }

            if (isKeyDown)
            {
                _modifierDirtied = true;
                var mods = GetCurrentModifiers();

                if (vk == NativeMethods.VK_SPACE)
                {
                    var comboMode = MatchSpaceCombo(settings.LayoutSwitchKey, mods)
                                    ?? MatchSpaceCombo(settings.SecondaryLayoutSwitchKey, mods);
                    if (comboMode != null)
                    {
                        _dispatcher.BeginInvoke(() => SingleKeySwitchTriggered?.Invoke(comboMode.Value, vk));
                        return (IntPtr)1;
                    }
                }

                if (vk == NativeMethods.VK_CAPITAL && mods == HotkeyModifiers.None &&
                    (settings.LayoutSwitchKey == LayoutSwitchKeyMode.CapsLock ||
                     settings.SecondaryLayoutSwitchKey == LayoutSwitchKeyMode.CapsLock))
                {
                    _dispatcher.BeginInvoke(() => SingleKeySwitchTriggered?.Invoke(LayoutSwitchKeyMode.CapsLock, vk));
                    return (IntPtr)1;
                }

                if (_tryHandleHotkey(mods, (int)vk))
                    return (IntPtr)1;

                if (!mods.HasFlag(HotkeyModifiers.Control) &&
                    !mods.HasFlag(HotkeyModifiers.Alt) &&
                    !mods.HasFlag(HotkeyModifiers.Win))
                {
                    var args = BuildKeyTypedArgs(vk, kbd.scanCode);
                    if (args != null && _tryProcessKeySync(args))
                        return (IntPtr)1; // Swallowed trigger keystroke so atomic replacement has zero race!
                }
                else
                {
                    // Shortcuts like Ctrl+A, Ctrl+V, Ctrl+X, Ctrl+Z, Ctrl+Backspace, Alt+Tab invalidate current word buffer
                    _onBufferResetSync?.Invoke();
                }
            }
        }
        return NativeMethods.CallNextHookEx(_kbdHookId, nCode, wParam, lParam);
    }

    private IntPtr MouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam.ToInt32() == NativeMethods.WM_LBUTTONDOWN)
        {
            _onBufferResetSync?.Invoke();
            var ms = Marshal.PtrToStructure<NativeMethods.MSLLHOOKSTRUCT>(lParam);
            var now = DateTime.UtcNow;
            uint dblMs = NativeMethods.GetDoubleClickTime();
            if ((now - _lastMouseClickUtc).TotalMilliseconds <= dblMs &&
                Math.Abs(ms.pt.X - _lastMousePt.X) <= 6 &&
                Math.Abs(ms.pt.Y - _lastMousePt.Y) <= 6)
            {
                _lastMouseClickUtc = DateTime.MinValue;
                _dispatcher.BeginInvoke(() => DoubleClickDetected?.Invoke());
            }
            else
            {
                _lastMouseClickUtc = now;
                _lastMousePt = ms.pt;
                _dispatcher.BeginInvoke(() => MouseClicked?.Invoke());
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
    }

    private static KeyTypedArgs? BuildKeyTypedArgs(uint vk, uint scanCode)
    {
        bool isBack = vk == NativeMethods.VK_BACK;
        bool isNav = vk is NativeMethods.VK_LEFT or NativeMethods.VK_RIGHT or NativeMethods.VK_UP or
            NativeMethods.VK_DOWN or NativeMethods.VK_DELETE or 0x24 or 0x23 or 0x21 or 0x22;
        bool isEnterOrTab = vk is NativeMethods.VK_RETURN or NativeMethods.VK_TAB;
        bool isSpace = vk == NativeMethods.VK_SPACE;

        if (isBack || isNav)
            return new KeyTypedArgs(vk, string.Empty, isBack, false, isNav, false, false);

        if (isEnterOrTab || isSpace)
        {
            string ch = isSpace ? " " : (vk == NativeMethods.VK_TAB ? "\t" : "\n");
            return new KeyTypedArgs(vk, ch, false, true, false, isEnterOrTab, isSpace);
        }

        IntPtr hkl = LayoutService.GetFocusedThreadHkl();

        // Build clean key-state array from live async shift & toggle CapsLock state
        byte[] kbdState = new byte[256];
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0 ||
            (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LSHIFT) & 0x8000) != 0 ||
            (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RSHIFT) & 0x8000) != 0)
        {
            kbdState[NativeMethods.VK_SHIFT] = 0x80;
        }
        if ((NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0)
            kbdState[NativeMethods.VK_CAPITAL] = 0x01;

        var sb = new StringBuilder(8);
        // wFlags = 0x04 preserves dead-key keyboard buffer state on Windows 10/11
        int rc = NativeMethods.ToUnicodeEx(vk, scanCode, kbdState, sb, sb.Capacity, 0x04, hkl);
        if (rc <= 0) return null;

        string text = sb.ToString();
        bool isSep = text.Length == 1 && (char.IsWhiteSpace(text[0]) || text[0] is '!' or '?' or '(' or ')' or '-' or '=' or '+');
        return new KeyTypedArgs(vk, text, false, isSep, false, false, false);
    }

    private static HotkeyModifiers GetCurrentModifiers()
    {
        var m = HotkeyModifiers.None;
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0) m |= HotkeyModifiers.Control;
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0) m |= HotkeyModifiers.Alt;
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0) m |= HotkeyModifiers.Shift;
        if (((NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) | NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN)) & 0x8000) != 0)
            m |= HotkeyModifiers.Win;
        return m;
    }

    private static bool IsTrackableModifier(uint vk) => vk is
        NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL or
        NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT;

    private static bool MatchesSingleModifier(LayoutSwitchKeyMode mode, uint vk) => mode switch
    {
        LayoutSwitchKeyMode.RightCtrl => vk == NativeMethods.VK_RCONTROL,
        LayoutSwitchKeyMode.LeftCtrl => vk == NativeMethods.VK_LCONTROL,
        LayoutSwitchKeyMode.RightShift => vk == NativeMethods.VK_RSHIFT,
        LayoutSwitchKeyMode.LeftShift => vk == NativeMethods.VK_LSHIFT,
        LayoutSwitchKeyMode.EitherCtrl => vk is NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL,
        LayoutSwitchKeyMode.EitherShift => vk is NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT,
        LayoutSwitchKeyMode.LeftShiftRuRightShiftEn => vk is NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT,
        LayoutSwitchKeyMode.LeftShiftEnRightShiftRu => vk is NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT,
        LayoutSwitchKeyMode.LeftCtrlEnRightCtrlRu => vk is NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL,
        LayoutSwitchKeyMode.LeftCtrlRuRightCtrlEn => vk is NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL,
        LayoutSwitchKeyMode.LeftShiftEnLeftCtrlRu => vk is NativeMethods.VK_LSHIFT or NativeMethods.VK_LCONTROL,
        LayoutSwitchKeyMode.RightShiftEnRightCtrlRu => vk is NativeMethods.VK_RSHIFT or NativeMethods.VK_RCONTROL,
        _ => false
    };

    private static LayoutSwitchKeyMode? MatchSpaceCombo(LayoutSwitchKeyMode mode, HotkeyModifiers mods) => (mode, mods) switch
    {
        (LayoutSwitchKeyMode.AltSpace, HotkeyModifiers.Alt) => mode,
        (LayoutSwitchKeyMode.CtrlSpace, HotkeyModifiers.Control) => mode,
        (LayoutSwitchKeyMode.WinSpace, HotkeyModifiers.Win) => mode,
        _ => null
    };

    public void Dispose() => UninstallHooks();
}
