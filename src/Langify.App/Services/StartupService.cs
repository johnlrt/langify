using System.Diagnostics;
using Microsoft.Win32;

namespace Langify.App.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "Langify";
    private const string TaskName = "LangifyElevatedAutostart";

    public static void ApplyAutostart(bool runAtStartup, bool elevated)
    {
        string exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";
        if (string.IsNullOrEmpty(exePath)) return;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key != null)
            {
                if (runAtStartup && !elevated)
                    key.SetValue(AppValueName, $"\"{exePath}\"");
                else
                    key.DeleteValue(AppValueName, throwOnMissingValue: false);
            }
        }
        catch { /* ignore registry failure */ }

        if (runAtStartup && elevated)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe",
                    $"/Create /F /SC ONLOGON /RL HIGHEST /TN \"{TaskName}\" /TR \"\\\"{exePath}\\\"\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(3000);
            }
            catch { /* ignore if not admin */ }
        }
        else
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks.exe", $"/Delete /F /TN \"{TaskName}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                Process.Start(psi)?.WaitForExit(2000);
            }
            catch { /* ignore */ }
        }
    }
}
