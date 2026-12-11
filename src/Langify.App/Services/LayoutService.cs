using System.Globalization;
using Langify.App.Interop;
using Langify.Core.Models;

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
            uint layoutId = (uint)hkl.ToInt64();
            string shortCode = GetShortCode(langId);
            string displayName = GetLayoutDisplayName(langId, layoutId);
            result.Add(new KeyboardLayoutInfo(hkl, layoutId, langId, shortCode, displayName));
        }
        return result;
    }

    public KeyboardLayoutInfo GetForegroundLayout(AppSettings settings)
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        uint threadId = hwnd != IntPtr.Zero ? NativeMethods.GetWindowThreadProcessId(hwnd, out _) : 0;
        IntPtr hkl = NativeMethods.GetKeyboardLayout(threadId);
        if (hkl == IntPtr.Zero) hkl = NativeMethods.GetKeyboardLayout(0);

        ushort langId = (ushort)(hkl.ToInt64() & 0xFFFF);
        uint layoutId = (uint)hkl.ToInt64();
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

    public void SwitchForegroundToLanguage(InputLanguage target, AppSettings settings, bool viaSystemHotkey = false)
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return;

        var layouts = GetInstalledLayouts();
        KeyboardLayoutInfo? match = target switch
        {
            InputLanguage.Russian => layouts.FirstOrDefault(l => l.LayoutId == settings.RusLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => l.LangId == 0x0419),
            InputLanguage.English => layouts.FirstOrDefault(l => l.LayoutId == settings.EngLayoutAlias)
                                     ?? layouts.FirstOrDefault(l => (l.LangId & 0xFF) == 0x09),
            _ => null
        };

        if (match != null)
        {
            if (viaSystemHotkey)
            {
                SendSystemLayoutToggleHotkey();
                return;
            }
            NativeMethods.PostMessage(hwnd, NativeMethods.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, match.Hkl);
        }
    }

    public void CycleForegroundLayout(AppSettings settings)
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return;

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
        NativeMethods.PostMessage(hwnd, NativeMethods.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, next.Hkl);
    }

    public static void SendSystemLayoutToggleHotkey()
    {
        // Sends Alt+Shift brief press as fallback for apps requiring system layout hotkey
        var inputs = new[]
        {
            MakeKeyInput(NativeMethods.VK_LMENU, false),
            MakeKeyInput(NativeMethods.VK_LSHIFT, false),
            MakeKeyInput(NativeMethods.VK_LSHIFT, true),
            MakeKeyInput(NativeMethods.VK_LMENU, true)
        };
        NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.INPUT>());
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
