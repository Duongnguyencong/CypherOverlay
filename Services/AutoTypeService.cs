using System.Runtime.InteropServices;
using CypherOverlay.Native;

namespace CypherOverlay.Services;

/// <summary>
/// Types text into the currently focused window via Win32 SendInput (Unicode).
/// Supports immediate ESC emergency stop.
/// </summary>
public static class AutoTypeService
{
    public sealed record AutoTypeResult(bool Completed, bool StoppedByEscape, int CharactersSent);

    public static async Task<AutoTypeResult> TypeTextAsync(
        string text,
        int delayMs,
        CancellationToken cancellationToken,
        int initialDelayMs = 350)
    {
        if (string.IsNullOrEmpty(text))
            return new AutoTypeResult(true, false, 0);

        int safeDelay = Math.Clamp(delayMs, 0, 200);
        int sent = 0;

        // Give the user a moment to release hotkey modifiers (e.g. Alt+Shift+T)
        if (initialDelayMs > 0)
        {
            await Task.Delay(initialDelayMs, cancellationToken);
        }

        // Normalize CRLF -> LF so we only emit one Enter per newline
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        int inputSize = Marshal.SizeOf<Win32Interop.INPUT>();

        for (int i = 0; i < normalized.Length; i++)
        {
            if (cancellationToken.IsCancellationRequested || Win32Interop.IsEscapePressed())
                return new AutoTypeResult(false, true, sent);

            char ch = normalized[i];
            if (ch == '\n')
            {
                SendVirtualKey(Win32Interop.VK_RETURN, inputSize);
            }
            else if (ch == '\t')
            {
                SendVirtualKey(Win32Interop.VK_TAB, inputSize);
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

        return new AutoTypeResult(true, false, sent);
    }

    private static void SendVirtualKey(ushort vk, int inputSize)
    {
        var inputs = new Win32Interop.INPUT[2];

        inputs[0].type = Win32Interop.INPUT_KEYBOARD;
        inputs[0].U.ki = new Win32Interop.KEYBDINPUT
        {
            wVk = vk,
            wScan = 0,
            dwFlags = 0
        };

        inputs[1].type = Win32Interop.INPUT_KEYBOARD;
        inputs[1].U.ki = new Win32Interop.KEYBDINPUT
        {
            wVk = vk,
            wScan = 0,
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
            wVk = 0,
            wScan = ch,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE
        };

        inputs[1].type = Win32Interop.INPUT_KEYBOARD;
        inputs[1].U.ki = new Win32Interop.KEYBDINPUT
        {
            wVk = 0,
            wScan = ch,
            dwFlags = Win32Interop.KEYEVENTF_UNICODE | Win32Interop.KEYEVENTF_KEYUP
        };

        Win32Interop.SendInput((uint)inputs.Length, inputs, inputSize);
    }
}
