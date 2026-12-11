using System.Runtime.InteropServices;
using Langify.App.Interop;
using Langify.Core.Exclusions;
using Langify.Core.Models;
using WinForms = System.Windows.Forms;

namespace Langify.App.Services;

public sealed class TextReplacementService
{
    private readonly LayoutService _layoutService;
    private volatile bool _isInjecting;

    public bool IsInjecting => _isInjecting;
    public event Action? InternalClipboardOperationStarted;

    public TextReplacementService(LayoutService layoutService)
    {
        _layoutService = layoutService;
    }

    public void ReplaceLastWord(
        int charsToDelete,
        string replacementText,
        InputLanguage? targetLanguage,
        AppSettings settings,
        AppCompatibilityStrategy strategy,
        string? trailingChar = null,
        int cursorLeftSteps = 0)
    {
        _isInjecting = true;
        try
        {
            if (strategy.DeactivateMenu == DeactivateMenuMode.WithEscape)
                SendVirtualKey(NativeMethods.VK_ESCAPE);

            string full = string.IsNullOrEmpty(trailingChar) ? replacementText : replacementText + trailingChar;

            if (!strategy.UseHotkeySwitching && !strategy.UsePaste)
            {
                // Post layout change non-blocking FIRST (0ms sleep) so text replacement happens instantaneously
                if (targetLanguage is InputLanguage.Russian or InputLanguage.English)
                    _layoutService.PostLayoutChangeNonBlocking(targetLanguage.Value, settings);

                // Single atomic SendInput batch: [Backspaces] + [Unicode chars] + [ArrowLefts]
                var inputs = new List<NativeMethods.INPUT>((charsToDelete + full.Length + cursorLeftSteps) * 2);

                // If Shift was physically held on the last character, release it briefly before Backspace/Unicode
                bool shiftDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
                if (shiftDown)
                    inputs.Add(KeyInput(NativeMethods.VK_SHIFT, true));

                for (int i = 0; i < charsToDelete; i++)
                {
                    inputs.Add(KeyInput(NativeMethods.VK_BACK, false));
                    inputs.Add(KeyInput(NativeMethods.VK_BACK, true));
                }

                foreach (char c in full)
                {
                    if (c == '\r') continue;
                    if (c == '\n')
                    {
                        inputs.Add(KeyInput(NativeMethods.VK_RETURN, false));
                        inputs.Add(KeyInput(NativeMethods.VK_RETURN, true));
                    }
                    else if (c == '\t')
                    {
                        inputs.Add(KeyInput(NativeMethods.VK_TAB, false));
                        inputs.Add(KeyInput(NativeMethods.VK_TAB, true));
                    }
                    else
                    {
                        inputs.Add(UnicodeInput(c, false));
                        inputs.Add(UnicodeInput(c, true));
                    }
                }

                for (int i = 0; i < cursorLeftSteps; i++)
                {
                    inputs.Add(KeyInput(NativeMethods.VK_LEFT, false, extended: true));
                    inputs.Add(KeyInput(NativeMethods.VK_LEFT, true, extended: true));
                }

                DispatchInputs(inputs.ToArray());

                // Confirm layout switched (only uses OS toggle hotkey fallback if app ignored WM_INPUTLANGCHANGEREQUEST)
                if (targetLanguage is InputLanguage.Russian or InputLanguage.English)
                    _layoutService.SwitchForegroundToLanguage(targetLanguage.Value, settings, viaSystemHotkey: false);
            }
            else
            {
                if (targetLanguage is InputLanguage.Russian or InputLanguage.English)
                    _layoutService.SwitchForegroundToLanguage(targetLanguage.Value, settings, strategy.UseHotkeySwitching);

                if (strategy.HotkeySwitchDelayMs > 0)
                    Thread.Sleep(strategy.HotkeySwitchDelayMs);

                if (strategy.UsePaste)
                {
                    if (charsToDelete > 0)
                        SendBackspaces(charsToDelete);
                    PasteViaClipboard(full, strategy.SpecialCopyPasteDelayMs);
                    if (cursorLeftSteps > 0)
                        SendArrowLefts(cursorLeftSteps);
                }
                else
                {
                    var inputs = new List<NativeMethods.INPUT>((charsToDelete + full.Length + cursorLeftSteps) * 2);

                    bool shiftDown = (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
                    if (shiftDown)
                        inputs.Add(KeyInput(NativeMethods.VK_SHIFT, true));

                    for (int i = 0; i < charsToDelete; i++)
                    {
                        inputs.Add(KeyInput(NativeMethods.VK_BACK, false));
                        inputs.Add(KeyInput(NativeMethods.VK_BACK, true));
                    }

                    foreach (char c in full)
                    {
                        if (c == '\r') continue;
                        if (c == '\n')
                        {
                            inputs.Add(KeyInput(NativeMethods.VK_RETURN, false));
                            inputs.Add(KeyInput(NativeMethods.VK_RETURN, true));
                        }
                        else if (c == '\t')
                        {
                            inputs.Add(KeyInput(NativeMethods.VK_TAB, false));
                            inputs.Add(KeyInput(NativeMethods.VK_TAB, true));
                        }
                        else
                        {
                            inputs.Add(UnicodeInput(c, false));
                            inputs.Add(UnicodeInput(c, true));
                        }
                    }

                    for (int i = 0; i < cursorLeftSteps; i++)
                    {
                        inputs.Add(KeyInput(NativeMethods.VK_LEFT, false, extended: true));
                        inputs.Add(KeyInput(NativeMethods.VK_LEFT, true, extended: true));
                    }

                    DispatchInputs(inputs.ToArray());
                }
            }
        }
        finally
        {
            _isInjecting = false;
        }
    }

    public string? CaptureSelectedText()
    {
        _isInjecting = true;
        try
        {
            InternalClipboardOperationStarted?.Invoke();
            var prevData = SafeGetClipboardText();
            SafeClearClipboard();
            SendCtrlCombo(0x43); // Ctrl+C
            Thread.Sleep(90);

            string? copied = SafeGetClipboardText();
            if (string.IsNullOrEmpty(copied))
            {
                Thread.Sleep(80);
                copied = SafeGetClipboardText();
            }

            if (string.IsNullOrEmpty(copied) && !string.IsNullOrEmpty(prevData))
                SafeSetClipboardText(prevData);

            return copied;
        }
        finally
        {
            _isInjecting = false;
        }
    }

    public void ReplaceSelectionWithText(string newText, int delayMs = 30)
    {
        _isInjecting = true;
        try
        {
            InternalClipboardOperationStarted?.Invoke();
            var prev = SafeGetClipboardText();
            SafeSetClipboardText(newText);
            if (delayMs > 0) Thread.Sleep(delayMs);
            SendCtrlCombo(0x56); // Ctrl+V
            Thread.Sleep(80);
            if (prev != null)
            {
                InternalClipboardOperationStarted?.Invoke();
                SafeSetClipboardText(prev);
            }
        }
        finally
        {
            _isInjecting = false;
        }
    }

    public void InsertTextAtCursor(string text, int cursorLeftSteps = 0)
    {
        _isInjecting = true;
        try
        {
            SendUnicodeText(text);
            if (cursorLeftSteps > 0)
                SendArrowLefts(cursorLeftSteps);
        }
        finally
        {
            _isInjecting = false;
        }
    }

    public void PasteUnformatted()
    {
        string? plain = SafeGetClipboardText();
        if (string.IsNullOrEmpty(plain)) return;
        _isInjecting = true;
        try
        {
            InternalClipboardOperationStarted?.Invoke();
            SafeSetClipboardText(plain);
            Thread.Sleep(25);
            SendCtrlCombo(0x56);
        }
        finally
        {
            _isInjecting = false;
        }
    }

    public void PasteViaClipboard(string text, int delayMs = 25)
    {
        InternalClipboardOperationStarted?.Invoke();
        string? prev = SafeGetClipboardText();
        SafeSetClipboardText(text);
        if (delayMs > 0) Thread.Sleep(delayMs);
        SendCtrlCombo(0x56);
        Thread.Sleep(70);
        if (prev != null)
        {
            InternalClipboardOperationStarted?.Invoke();
            SafeSetClipboardText(prev);
        }
    }

    public static void SendBackspaces(int count)
    {
        if (count <= 0) return;
        var inputs = new List<NativeMethods.INPUT>(count * 2);
        for (int i = 0; i < count; i++)
        {
            inputs.Add(KeyInput(NativeMethods.VK_BACK, false));
            inputs.Add(KeyInput(NativeMethods.VK_BACK, true));
        }
        DispatchInputs(inputs.ToArray());
    }

    public static void SendArrowLefts(int count)
    {
        if (count <= 0) return;
        var inputs = new List<NativeMethods.INPUT>(count * 2);
        for (int i = 0; i < count; i++)
        {
            inputs.Add(KeyInput(NativeMethods.VK_LEFT, false, extended: true));
            inputs.Add(KeyInput(NativeMethods.VK_LEFT, true, extended: true));
        }
        DispatchInputs(inputs.ToArray());
    }

    public static void SendUnicodeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var inputs = new List<NativeMethods.INPUT>(text.Length * 2);
        foreach (char c in text)
        {
            if (c == '\r') continue;
            if (c == '\n')
            {
                inputs.Add(KeyInput(NativeMethods.VK_RETURN, false));
                inputs.Add(KeyInput(NativeMethods.VK_RETURN, true));
                continue;
            }
            if (c == '\t')
            {
                inputs.Add(KeyInput(NativeMethods.VK_TAB, false));
                inputs.Add(KeyInput(NativeMethods.VK_TAB, true));
                continue;
            }
            inputs.Add(UnicodeInput(c, false));
            inputs.Add(UnicodeInput(c, true));
        }
        if (inputs.Count > 0)
            DispatchInputs(inputs.ToArray());
    }

    public static void SendVirtualKey(ushort vk) =>
        DispatchInputs(new[] { KeyInput(vk, false), KeyInput(vk, true) });

    public static void SendCtrlCombo(ushort vk)
    {
        var inputs = new List<NativeMethods.INPUT>();
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0)
            inputs.Add(KeyInput(NativeMethods.VK_SHIFT, true));
        if ((NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0)
            inputs.Add(KeyInput(NativeMethods.VK_MENU, true));

        inputs.Add(KeyInput(NativeMethods.VK_CONTROL, false));
        inputs.Add(KeyInput(vk, false));
        inputs.Add(KeyInput(vk, true));
        inputs.Add(KeyInput(NativeMethods.VK_CONTROL, true));
        DispatchInputs(inputs.ToArray());
    }

    private static NativeMethods.INPUT KeyInput(ushort vk, bool keyUp, bool extended = false) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                dwFlags = (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0) |
                          (extended ? NativeMethods.KEYEVENTF_EXTENDEDKEY : 0)
            }
        }
    };

    private static NativeMethods.INPUT UnicodeInput(char ch, bool keyUp) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = 0,
                wScan = ch,
                dwFlags = NativeMethods.KEYEVENTF_UNICODE | (keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0)
            }
        }
    };

    private static void DispatchInputs(NativeMethods.INPUT[] inputs)
    {
        if (inputs.Length == 0) return;
        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    public static string? SafeGetClipboardText()
    {
        for (int i = 0; i < 4; i++)
        {
            try
            {
                if (WinForms.Clipboard.ContainsText())
                    return WinForms.Clipboard.GetText();
                return null;
            }
            catch { Thread.Sleep(15); }
        }
        return null;
    }

    public static void SafeSetClipboardText(string text)
    {
        for (int i = 0; i < 4; i++)
        {
            try { WinForms.Clipboard.SetText(text); return; }
            catch { Thread.Sleep(15); }
        }
    }

    private static void SafeClearClipboard()
    {
        for (int i = 0; i < 3; i++)
        {
            try { WinForms.Clipboard.Clear(); return; }
            catch { Thread.Sleep(10); }
        }
    }
}
