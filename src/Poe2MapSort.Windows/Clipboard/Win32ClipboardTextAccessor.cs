using System.Runtime.InteropServices;
using Poe2MapSort.Core.Capture;
using Poe2MapSort.Windows.Interop;

namespace Poe2MapSort.Windows.Clipboard;

/// <summary>
/// Reads CF_UNICODETEXT with the Win32 clipboard API. OpenClipboard is retried because
/// clipboard managers and other applications can hold it briefly.
/// </summary>
public sealed class Win32ClipboardTextAccessor : IClipboardTextAccessor
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(12);

    public ClipboardReadResult TryRead()
    {
        string? lastError = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            if (!Win32Native.OpenClipboard(IntPtr.Zero))
            {
                lastError = Win32Native.FormatError("OpenClipboard failed.");
                if (attempt < MaxAttempts)
                {
                    Thread.Sleep(RetryDelay);
                }

                continue;
            }

            try
            {
                // Read the sequence while the clipboard is held open so version and text are
                // one consistent snapshot.
                var version = Win32Native.GetClipboardSequenceNumber();
                var handle = Win32Native.GetClipboardData(Win32Native.CfUnicodeText);
                if (handle == IntPtr.Zero)
                {
                    return ClipboardReadResult.Ok(version, null);
                }

                var pointer = Win32Native.GlobalLock(handle);
                if (pointer == IntPtr.Zero)
                {
                    lastError = Win32Native.FormatError("GlobalLock failed for clipboard text.");
                    continue;
                }

                try
                {
                    var text = Marshal.PtrToStringUni(pointer);
                    return ClipboardReadResult.Ok(version, text);
                }
                finally
                {
                    Win32Native.GlobalUnlock(handle);
                }
            }
            finally
            {
                Win32Native.CloseClipboard();
            }
        }

        return ClipboardReadResult.Failure(lastError ?? "Clipboard could not be read.");
    }
}
