using System.Globalization;
using System.Runtime.InteropServices;
using Langify.App.Interop;
using Langify.Core.Models;
using Microsoft.Win32;

namespace Langify.App.Services;

public sealed record KeyboardLayoutInfo(
    IntPtr Hkl,
    uint LayoutId,
    ushort LangId,
    string ShortCode,
    string DisplayName);

public sealed class LayoutService
{
    public IReadOnlyList<KeyboardLayoutInfo> GetInstalledLayouts()
    {
        int count = NativeMethods.GetKeyboardLayoutList(0, null);
        if (count <= 0) return Array.Empty<KeyboardLayoutInfo>();

        var hkls = new IntPtr[count];
        int actual = NativeMethods.GetKeyboardLayoutList(count, hkls);
        var result = new List<KeyboardLayoutInfo>(actual);
        for (int i = 0; i < actual; i++)
        {
            IntPtr hkl = hkls[i];
            ushort langId = (ushort)(hkl.ToInt64() & 0xFFFF);
            uint layoutId = (uint)(hkl.ToInt64() & 0xFFFFFFFF);
            string shortCode = GetShortCode(langId);
            string displayName = GetLayoutDisplayName(langId, layoutId);
            result.Add(new KeyboardLayoutInfo(hkl, layoutId, langId, shortCode, displayName));
        }
        return result;
    }

    public static IntPtr GetFocusedWindowHandle(out uint focusedThreadId)
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero)
        {
            focusedThreadId = 0;
            return IntPtr.Zero;
        }

        uint fgTid = NativeMethods.GetWindowThreadProcessId(fg, out _);
        var gti = new NativeMethods.GUITHREADINFO
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.GUITHREADINFO>()
        };
        if (NativeMethods.GetGUIThreadInfo(fgTid, ref gti) && gti.hwndFocus != IntPtr.Zero)
        {
            focusedThreadId = NativeMethods.GetWindowThreadProcessId(gti.hwndFocus, out _);
            if (focusedThreadId == 0) focusedThreadId = fgTid;
            return gti.hwndFocus;
        }

        focusedThreadId = fgTid;
        return fg;
    }

    public static IntPtr GetFocusedThreadHkl()
    {
        GetFocusedWindowHandle(out uint tid);
        IntPtr hkl = NativeMethods.GetKeyboardLayout(tid);
        if (hkl == IntPtr.Zero)
        {
            IntPtr fg = NativeMethods.GetForegroundWindow();
            uint fgTid = fg != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(fg, out _) : 0;
            hkl = NativeMethods.GetKeyboardLayout(fgTid);
        }
        if (hkl == IntPtr.Zero)
            hkl = NativeMethods.GetKeyboardLayout(0);
        return hkl;
    }

    public KeyboardLayoutInfo GetForegroundLayout(AppSettings settings)
    {
        IntPtr hkl = GetFocusedThreadHkl();
        ushort langId = (ushort)(hkl.ToInt64() & 0xFFFF);
        uint layoutId = (uint)(hkl.ToInt64() & 0xFFFFFFFF);
        return new KeyboardLayoutInfo(hkl, layoutId, langId, GetShortCode(langId), GetLayoutDisplayName(langId, layoutId));
    }

    public InputLanguage ClassifyLanguage(KeyboardLayoutInfo info, AppSettings settings)
    {
        if (info.LayoutId == settings.RussianLayoutIdOrDefault() || info.LangId == 0x0419)
            return InputLanguage.Russian;
        if (info.LayoutId == settings.EnglishLayoutIdOrDefault() || (info.LangId & 0xFF) == 0x09)
            return InputLanguage.English;
        return InputLanguage.Other;
    }

    public KeyboardLayoutInfo? FindMatchingLayout(InputLanguage target, AppSettings settings)
    {
        var layouts = GetInstalledLayouts();
        return target switch
        {
            InputLanguage.Russian => layouts.FirstOrDefault(l => l.LayoutId == settings.RusLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => l.LangId == 0x0419),
            InputLanguage.English => layouts.FirstOrDefault(l => l.LayoutId == settings.EngLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => (l.LangId & 0xFF) == 0x09),
            _ => null
        };
    }

    public void PostLayoutChangeNonBlocking(InputLanguage target, AppSettings settings)
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;

        var current = GetForegroundLayout(settings);
        if (ClassifyLanguage(current, settings) == target)
            return;

        var match = FindMatchingLayout(target, settings);
        if (match == null) return;

        IntPtr focused = GetFocusedWindowHandle(out _);
        if (focused != IntPtr.Zero)
            NativeMethods.PostMessage(focused, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, match.Hkl);
        if (fg != focused)
            NativeMethods.PostMessage(fg, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, match.Hkl);
    }

    public void SwitchForegroundToLanguage(InputLanguage target, AppSettings settings, bool viaSystemHotkey = false)
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;

        var current = GetForegroundLayout(settings);
        if (ClassifyLanguage(current, settings) == target)
            return;

        var layouts = GetInstalledLayouts();
        var match = target switch
        {
            InputLanguage.Russian => layouts.FirstOrDefault(l => l.LayoutId == settings.RusLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => l.LangId == 0x0419),
            InputLanguage.English => layouts.FirstOrDefault(l => l.LayoutId == settings.EngLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => (l.LangId & 0xFF) == 0x09),
            _ => null
        };

        if (match == null) return;

        if (!viaSystemHotkey)
        {
            IntPtr focused = GetFocusedWindowHandle(out _);
            // INPUTLANGCHANGE_SYSCHARSET (1) is required by many modern/Win32 controls
            if (focused != IntPtr.Zero)
                NativeMethods.PostMessage(focused, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, match.Hkl);
            if (fg != focused)
                NativeMethods.PostMessage(fg, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, match.Hkl);

            Thread.Sleep(12);
            var afterPost = GetForegroundLayout(settings);
            if (ClassifyLanguage(afterPost, settings) == target)
                return;
        }

        // Fallback: use Windows OS configured toggle hotkey (Alt+Shift, Ctrl+Shift, or Win+Space)
        int maxAttempts = Math.Min(Math.Max(layouts.Count, 2), 4);
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            SendSystemLayoutToggleHotkey();
            Thread.Sleep(18);
            var after = GetForegroundLayout(settings);
            if (ClassifyLanguage(after, settings) == target)
                return;
        }
    }

    public void CycleForegroundLayout(AppSettings settings)
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero) return;

        var layouts = GetInstalledLayouts();
        if (layouts.Count < 2) return;

        var current = GetForegroundLayout(settings);
        if (settings.OnlyRusEng)
        {
            var lang = ClassifyLanguage(current, settings);
            SwitchForegroundToLanguage(lang == InputLanguage.Russian ? InputLanguage.English : InputLanguage.Russian, settings);
            return;
        }

        int idx = -1;
        for (int i = 0; i < layouts.Count; i++)
        {
            if (layouts[i].Hkl == current.Hkl) { idx = i; break; }
        }
        var next = layouts[(idx + 1) % layouts.Count];
        IntPtr focused = GetFocusedWindowHandle(out _);
        if (focused != IntPtr.Zero)
            NativeMethods.PostMessage(focused, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, next.Hkl);
        if (fg != focused)
            NativeMethods.PostMessage(fg, NativeMethods.WM_INPUTLANGCHANGEREQUEST, (IntPtr)1, next.Hkl);
    }

    public static void SendSystemLayoutToggleHotkey()
    {
        // Read Windows layout switch hotkey from HKCU\Keyboard Layout\Toggle
        string hotkeyMode = "1";
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Toggle");
            hotkeyMode = (key?.GetValue("Hotkey") ?? key?.GetValue("Language Hotkey") ?? "1")?.ToString() ?? "1";
        }
        catch { /* fallback to Alt+Shift */ }

        NativeMethods.INPUT[] inputs = hotkeyMode switch
        {
            "2" => // Ctrl + Shift
            [
                MakeKeyInput(NativeMethods.VK_LCONTROL, false),
                MakeKeyInput(NativeMethods.VK_LSHIFT, false),
                MakeKeyInput(NativeMethods.VK_LSHIFT, true),
                MakeKeyInput(NativeMethods.VK_LCONTROL, true)
            ],
            "1" => // Alt + Shift
            [
                MakeKeyInput(NativeMethods.VK_LMENU, false),
                MakeKeyInput(NativeMethods.VK_LSHIFT, false),
                MakeKeyInput(NativeMethods.VK_LSHIFT, true),
                MakeKeyInput(NativeMethods.VK_LMENU, true)
            ],
            _ => // Win + Space (default Win10/11 when Alt+Shift / Ctrl+Shift disabled)
            [
                MakeKeyInput(NativeMethods.VK_LWIN, false),
                MakeKeyInput(NativeMethods.VK_SPACE, false),
                MakeKeyInput(NativeMethods.VK_SPACE, true),
                MakeKeyInput(NativeMethods.VK_LWIN, true)
            ]
        };
        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static NativeMethods.INPUT MakeKeyInput(ushort vk, bool keyUp) => new()
    {
        type = NativeMethods.INPUT_KEYBOARD,
        U = new NativeMethods.InputUnion
        {
            ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0
            }
        }
    };

    public static string GetShortCode(ushort langId) => (langId & 0xFF) switch
    {
        0x19 => "RU",
        0x09 => "EN",
        0x22 => "UK",
        0x23 => "BE",
        0x07 => "DE",
        0x0C => "FR",
        0x0A => "ES",
        0x10 => "IT",
        0x15 => "PL",
        0x3F => "KK",
        _ => GetCultureTwoLetter(langId)
    };

    private static string GetCultureTwoLetter(ushort langId)
    {
        try
        {
            return CultureInfo.GetCultureInfo(langId).TwoLetterISOLanguageName.ToUpperInvariant();
        }
        catch
        {
            return $"{langId:X4}";
        }
    }

    private static string GetLayoutDisplayName(ushort langId, uint layoutId)
    {
        try
        {
            var c = CultureInfo.GetCultureInfo(langId);
            return $"{c.DisplayName} (0x{layoutId:X8})";
        }
        catch
        {
            return $"Layout 0x{layoutId:X8}";
        }
    }
}

internal static class AppSettingsLayoutExtensions
{
    public static uint RussianLayoutIdOrDefault(this AppSettings s) => s.RusLayoutAlias != 0 ? s.RusLayoutAlias : 0x04190419;
    public static uint EnglishLayoutIdOrDefault(this AppSettings s) => s.EngLayoutAlias != 0 ? s.EngLayoutAlias : 0x04090409;
}
