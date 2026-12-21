using System.Runtime.InteropServices;
using CypherOverlay.Native;

namespace CypherOverlay.Services;

/// <summary>
/// Types text into the currently focused window via Win32 SendInput (Unicode).
/// Supports modifier release, foreground-window focus guard, atomic surrogate pairs,
/// and immediate ESC emergency stop.
/// </summary>
public static class AutoTypeService
{
    public sealed record AutoTypeResult(
        bool Completed,
        bool StoppedByEscape,
        bool StoppedByFocusChange,
        int CharactersSent);

    public static async Task<AutoTypeResult> TypeTextAsync(
        string text,
        int delayMs,
        CancellationToken cancellationToken,
        int initialDelayMs = 350)
    {
        if (string.IsNullOrEmpty(text))
            return new AutoTypeResult(true, false, false, 0);

        int safeDelay = Math.Clamp(delayMs, 0, 200);
        int sent = 0;

        // Wait for user to release hotkey modifiers (e.g. Alt+Shift+T), up to 1 second
        int waited = 0;
        while (Win32Interop.AreModifiersDown() && waited < 1000)
        {
            if (cancellationToken.IsCancellationRequested || Win32Interop.IsEscapePressed())
                return new AutoTypeResult(false, true, false, 0);

            await Task.Delay(30, cancellationToken);
            waited += 30;
        }

        if (initialDelayMs > 0)
        {
            await Task.Delay(initialDelayMs, cancellationToken);
        }

        // Explicitly release modifiers so none stick in the target window
        Win32Interop.ReleaseModifierKeys();

        nint targetHwnd = Win32Interop.GetForegroundWindow();

        // Normalize CRLF -> LF so we only emit one Enter per newline
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        int inputSize = Marshal.SizeOf<Win32Interop.INPUT>();

        try
        {
            for (int i = 0; i < normalized.Length; i++)
            {
                if (cancellationToken.IsCancellationRequested || Win32Interop.IsEscapePressed())
                    return new AutoTypeResult(false, true, false, sent);

                if (targetHwnd != nint.Zero && Win32Interop.GetForegroundWindow() != targetHwnd)
                    return new AutoTypeResult(false, false, true, sent);

                char ch = normalized[i];
                if (ch == '\n')
                {
                    SendVirtualKey(Win32Interop.VK_RETURN, inputSize);
                }
                else if (ch == '\t')
                {
                    SendVirtualKey(Win32Interop.VK_TAB, inputSize);
                }
                else if (char.IsHighSurrogate(ch) && i + 1 < normalized.Length && char.IsLowSurrogate(normalized[i + 1]))
                {
                    SendUnicodePair(ch, normalized[i + 1], inputSize);
                    i++;
                    sent++;
                }
                else
                {
                    SendUnicodeChar(ch, inputSize);
                }

                sent++;
                if (safeDelay > 0)
                {
                    await Task.Delay(safeDelay, cancellationToken);
                }
            }

            return new AutoTypeResult(true, false, false, sent);
        }
        finally
        {
            // Ensure no modifier remains stuck on exit or abort
            Win32Interop.ReleaseModifierKeys();
        }
    }

    private static void SendVirtualKey(ushort vk, int inputSize)
    {
        var inputs = new Win32Interop.INPUT[2];

        inputs[0].type = Win32Interop.INPUT_KEYBOARD;
        inputs[0].U.ki = new Win32Interop.KEYBDINPUT { wVk = vk };

        inputs[1].type = Win32Interop.INPUT_KEYBOARD;
        inputs[1].U.ki = new Win32Interop.KEYBDINPUT
        {
            wVk = vk,
            dwFlags = Win32Interop.KEYEVENTF_KEYUP
        };

        Win32Interop.SendInput((uint)inputs.Length, inputs, inputSize);
    }

    private static void SendUnicodeChar(char ch, int inputSize)
    {
        var inputs = new Win32Interop.INPUT[2];

        inputs[0].type = Win32Interop.INPUT_KEYBOARD;
        inputs[0].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = ch,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE
        };

        inputs[1].type = Win32Interop.INPUT_KEYBOARD;
        inputs[1].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = ch,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE | Win32Interop.KEYEVENTF_KEYUP
        };

        Win32Interop.SendInput((uint)inputs.Length, inputs, inputSize);
    }

    private static void SendUnicodePair(char highSurrogate, char lowSurrogate, int inputSize)
    {
        var inputs = new Win32Interop.INPUT[4];

        inputs[0].type = Win32Interop.INPUT_KEYBOARD;
        inputs[0].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = highSurrogate,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE
        };
        inputs[1].type = Win32Interop.INPUT_KEYBOARD;
        inputs[1].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = lowSurrogate,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE
        };
        inputs[2].type = Win32Interop.INPUT_KEYBOARD;
        inputs[2].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = highSurrogate,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE | Win32Interop.KEYEVENTF_KEYUP
        };
        inputs[3].type = Win32Interop.INPUT_KEYBOARD;
        inputs[3].U.ki = new Win32Interop.KEYBDINPUT
        {
            wScan = lowSurrogate,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE | Win32Interop.KEYEVENTF_KEYUP
        };

        Win32Interop.SendInput((uint)inputs.Length, inputs, inputSize);
    }
}
