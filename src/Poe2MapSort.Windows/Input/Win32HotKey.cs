using Poe2MapSort.Windows.Interop;

namespace Poe2MapSort.Windows.Input;

/// <summary>
/// A thread-scoped global hotkey registered with a null window handle. Register and wait for
/// it on the same thread. The hotkey is consumed by this process rather than sent to the game.
/// </summary>
public sealed class Win32HotKey : IDisposable
{
    private readonly int _id;
    private bool _registered = true;

    private Win32HotKey(int id)
    {
        _id = id;
    }

    public static bool TryRegister(
        int id,
        uint modifiers,
        uint virtualKey,
        out Win32HotKey? hotKey,
        out string? error)
    {
        if (Win32Native.RegisterHotKey(IntPtr.Zero, id, modifiers, virtualKey))
        {
            hotKey = new Win32HotKey(id);
            error = null;
            return true;
        }

        hotKey = null;
        error = Win32Native.FormatError($"RegisterHotKey failed for hotkey id {id}.");
        return false;
    }

    /// <summary>
    /// Blocks the calling thread's message loop until WM_HOTKEY for this id arrives.
    /// Returns false if the message loop ends or GetMessage fails.
    /// </summary>
    public static bool WaitForHotKey(int id, out string? error)
    {
        while (true)
        {
            var result = Win32Native.GetMessage(out var message, IntPtr.Zero, 0, 0);
            if (result == 0)
            {
                error = "The message loop ended.";
                return false;
            }

            if (result == -1)
            {
                error = Win32Native.FormatError("GetMessage failed.");
                return false;
            }

            if (message.message == Win32Native.WmHotKey &&
                message.wParam.ToUInt64() == (ulong)id)
            {
                error = null;
                return true;
            }
        }
    }

    public void Dispose()
    {
        if (!_registered)
        {
            return;
        }

        Win32Native.UnregisterHotKey(IntPtr.Zero, _id);
        _registered = false;
    }
}
