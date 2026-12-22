using System.Runtime.InteropServices;
using Poe2MapSort.Core.Capture;
using Poe2MapSort.Windows.Interop;

namespace Poe2MapSort.Windows.Input;

public enum CopyInputMode
{
    ScanCode,
    VirtualKey
}

/// <summary>
/// Sends Ctrl+C to the foreground window through SendInput. Scan-code mode is the default
/// for games; virtual-key mode exists so real-game compatibility can be diagnosed.
/// </summary>
public sealed class Win32CopyCommandSender : ICopyCommandSender
{
    private static readonly TimeSpan HoldTime = TimeSpan.FromMilliseconds(40);
    private readonly CopyInputMode _mode;

    public Win32CopyCommandSender(CopyInputMode mode = CopyInputMode.ScanCode)
    {
        _mode = mode;
    }

    public CopyCommandSendResult SendCopy()
    {
        KeyInput controlDown;
        KeyInput cDown;
        KeyInput cUp;
        KeyInput controlUp;

        if (_mode == CopyInputMode.ScanCode)
        {
            var controlScan = Win32Native.MapVirtualKey(Win32Native.VkControl, Win32Native.MapVkToVsc);
            var cScan = Win32Native.MapVirtualKey(Win32Native.VkC, Win32Native.MapVkToVsc);
            if (controlScan == 0 || cScan == 0)
            {
                return CopyCommandSendResult.Failure("MapVirtualKey could not map Ctrl/C to scan codes.");
            }

            controlDown = KeyInput.ScanCode((ushort)controlScan, keyUp: false);
            cDown = KeyInput.ScanCode((ushort)cScan, keyUp: false);
            cUp = KeyInput.ScanCode((ushort)cScan, keyUp: true);
            controlUp = KeyInput.ScanCode((ushort)controlScan, keyUp: true);
        }
        else
        {
            controlDown = KeyInput.VirtualKey((ushort)Win32Native.VkControl, keyUp: false);
            cDown = KeyInput.VirtualKey((ushort)Win32Native.VkC, keyUp: false);
            cUp = KeyInput.VirtualKey((ushort)Win32Native.VkC, keyUp: true);
            controlUp = KeyInput.VirtualKey((ushort)Win32Native.VkControl, keyUp: true);
        }

        var inputs = new[] { controlDown.Input, cDown.Input, cUp.Input, controlUp.Input };
        var inputSize = Marshal.SizeOf<INPUT>();
        var downSent = Win32Native.SendInput(2, inputs[..2], inputSize);
        if (downSent != 2)
        {
            var error = Win32Native.FormatError($"SendInput sent only {downSent} of 2 key-down events.");
            ReleaseKeys(cUp.Input, controlUp.Input, inputs, inputSize);
            return CopyCommandSendResult.Failure(error);
        }

        var keysReleased = false;
        try
        {
            Thread.Sleep(HoldTime);
            var upSent = Win32Native.SendInput(2, inputs[2..], inputSize);
            if (upSent != 2)
            {
                var error = Win32Native.FormatError($"SendInput sent only {upSent} of 2 key-up events.");
                ReleaseKeys(cUp.Input, controlUp.Input, inputs, inputSize);
                keysReleased = true;
                return CopyCommandSendResult.Failure(error);
            }

            keysReleased = true;
            return CopyCommandSendResult.Ok();
        }
        finally
        {
            if (!keysReleased)
            {
                // Protect the user's keyboard if an exception occurs between the down and up
                // calls. On the normal and handled-failure paths keys are already released.
                ReleaseKeys(cUp.Input, controlUp.Input, inputs, inputSize);
            }
        }
    }

    private static void ReleaseKeys(
        INPUT cUp,
        INPUT controlUp,
        INPUT[] scratch,
        int inputSize)
    {
        scratch[0] = cUp;
        scratch[1] = controlUp;
        Win32Native.SendInput(2, scratch, inputSize);
    }

    private readonly struct KeyInput
    {
        private KeyInput(INPUT input)
        {
            Input = input;
        }

        public INPUT Input { get; }

        public static KeyInput ScanCode(ushort scanCode, bool keyUp) =>
            new(new INPUT
            {
                type = Win32Native.InputKeyboard,
                u = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wScan = scanCode,
                        dwFlags = Win32Native.KeyEventfScanCode |
                                  (keyUp ? Win32Native.KeyEventfKeyUp : 0)
                    }
                }
            });

        public static KeyInput VirtualKey(ushort virtualKey, bool keyUp) =>
            new(new INPUT
            {
                type = Win32Native.InputKeyboard,
                u = new INPUTUNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = virtualKey,
                        dwFlags = keyUp ? Win32Native.KeyEventfKeyUp : 0
                    }
                }
            });
    }
}
