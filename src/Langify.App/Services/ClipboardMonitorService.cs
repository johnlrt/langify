using System.Windows.Interop;
using Langify.App.Interop;

namespace Langify.App.Services;

public sealed class ClipboardMonitorService : IDisposable
{
    private HwndSource? _source;
    private DateTime _suppressUntilUtc = DateTime.MinValue;

    public event Action<string>? ClipboardTextChanged;

    public void Start()
    {
        if (_source != null) return;
        var p = new HwndSourceParameters("LangifyClipboardListener")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        NativeMethods.AddClipboardFormatListener(_source.Handle);
    }

    public void SuppressBriefly(int ms = 350)
    {
        _suppressUntilUtc = DateTime.UtcNow.AddMilliseconds(ms);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_CLIPBOARDUPDATE)
        {
            if (DateTime.UtcNow >= _suppressUntilUtc)
            {
                string? txt = TextReplacementService.SafeGetClipboardText();
                if (!string.IsNullOrWhiteSpace(txt))
                    ClipboardTextChanged?.Invoke(txt);
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_source != null)
        {
            NativeMethods.RemoveClipboardFormatListener(_source.Handle);
            _source.RemoveHook(WndProc);
            _source.Dispose();
            _source = null;
        }
    }
}
