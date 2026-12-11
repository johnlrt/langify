using System.Diagnostics;
using System.Text;
using System.Windows;
using Langify.App.Interop;

namespace Langify.App.Services;

public sealed record ForegroundWindowInfo(
    IntPtr Handle,
    uint ProcessId,
    uint ThreadId,
    string ExePath,
    string ProcessName,
    string Title,
    string ClassName,
    bool IsPasswordFocus);

public static class WindowHelper
{
    public static ForegroundWindowInfo GetForegroundInfo()
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return new ForegroundWindowInfo(IntPtr.Zero, 0, 0, "", "", "", "", false);

        uint tid = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        string exePath = GetProcessExePath(pid);
        string procName = string.IsNullOrEmpty(exePath) ? "" : Path.GetFileName(exePath);

        var titleSb = new StringBuilder(512);
        NativeMethods.GetWindowText(hwnd, titleSb, titleSb.Capacity);

        var clsSb = new StringBuilder(256);
        NativeMethods.GetClassName(hwnd, clsSb, clsSb.Capacity);

        bool isPwd = CheckFocusIsPassword(tid);

        return new ForegroundWindowInfo(
            hwnd, pid, tid, exePath, procName,
            titleSb.ToString(), clsSb.ToString(), isPwd);
    }

    public static string GetProcessExePath(uint pid)
    {
        if (pid == 0) return string.Empty;
        IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc == IntPtr.Zero) return string.Empty;
        try
        {
            var sb = new StringBuilder(1024);
            uint sz = (uint)sb.Capacity;
            return NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref sz) ? sb.ToString() : string.Empty;
        }
        finally
        {
            NativeMethods.CloseHandle(hProc);
        }
    }

    public static bool CheckFocusIsPassword(uint threadId)
    {
        if (threadId == 0) return false;
        var gti = new NativeMethods.GUITHREADINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (!NativeMethods.GetGUIThreadInfo(threadId, ref gti)) return false;
        IntPtr focus = gti.hwndFocus;
        if (focus == IntPtr.Zero) return false;
        int style = NativeMethods.GetWindowLong(focus, NativeMethods.GWL_STYLE);
        return (style & NativeMethods.ES_PASSWORD) != 0;
    }

    public static System.Windows.Point? TryGetCaretOrCursorScreenPoint()
    {
        IntPtr fg = NativeMethods.GetForegroundWindow();
        if (fg != IntPtr.Zero)
        {
            uint tid = NativeMethods.GetWindowThreadProcessId(fg, out _);
            var gti = new NativeMethods.GUITHREADINFO { cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
            if (NativeMethods.GetGUIThreadInfo(tid, ref gti))
            {
                IntPtr caretWnd = gti.hwndCaret != IntPtr.Zero ? gti.hwndCaret : gti.hwndFocus;
                if (caretWnd != IntPtr.Zero && (gti.rcCaret.Right > 0 || gti.rcCaret.Bottom > 0))
                {
                    var pt = new NativeMethods.POINT { X = gti.rcCaret.Right, Y = gti.rcCaret.Bottom };
                    if (NativeMethods.ClientToScreen(caretWnd, ref pt))
                        return new System.Windows.Point(pt.X, pt.Y);
                }
            }
        }
        if (NativeMethods.GetCursorPos(out var cur))
            return new System.Windows.Point(cur.X, cur.Y);
        return null;
    }

    public static IReadOnlyList<(string ProcessName, string ExePath, string Title)> GetRunningUserApps()
    {
        var list = new List<(string, string, string)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle == IntPtr.Zero) continue;
                string title = p.MainWindowTitle;
                if (string.IsNullOrWhiteSpace(title)) continue;
                string exe = GetProcessExePath((uint)p.Id);
                string name = string.IsNullOrEmpty(exe) ? p.ProcessName + ".exe" : Path.GetFileName(exe);
                if (seen.Add(name))
                    list.Add((name, exe, title));
            }
            catch { /* access denied */ }
            finally { p.Dispose(); }
        }
        return list.OrderBy(x => x.Item1).ToList();
    }
}
