using Poe2MapSort.Windows.Interop;

namespace Poe2MapSort.Windows.Windowing;

public static class Win32ForegroundWindow
{
    public static IntPtr GetHandle() => Win32Native.GetForegroundWindow();

    public static string GetTitle(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return string.Empty;
        }

        var length = Win32Native.GetWindowTextLength(handle);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new char[length + 1];
        var copied = Win32Native.GetWindowText(handle, buffer, buffer.Length);
        return copied <= 0 ? string.Empty : new string(buffer, 0, copied);
    }

    public static bool TitleContains(string expected)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expected);
        return GetTitle(GetHandle()).Contains(expected, StringComparison.OrdinalIgnoreCase);
    }
}
