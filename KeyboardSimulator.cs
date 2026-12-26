using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ClipTyper
{
    public enum TypeResult
    {
        Completed,
        FocusLost,
        AbortedByEscape,
        InputBlocked
    }

    public static class KeyboardSimulator
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public InputUnion U;
            public static int Size => Marshal.SizeOf<INPUT>();
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx; public int dy; public uint mouseData; 
            public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg; public ushort wParamL; public ushort wParamH;
        }

        public const int INPUT_KEYBOARD = 1;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_UNICODE = 0x0004;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        // Virtual key codes
        private const ushort VK_TAB      = 0x09;
        private const ushort VK_RETURN   = 0x0D;
        private const ushort VK_SHIFT    = 0x10;
        private const ushort VK_CONTROL  = 0x11;
        private const ushort VK_MENU     = 0x12;  // Alt
        private const ushort VK_CAPITAL  = 0x14;
        private const ushort VK_ESCAPE   = 0x1B;
        private const ushort VK_SPACE    = 0x20;
        private const ushort VK_LWIN     = 0x5B;
        private const ushort VK_RWIN     = 0x5C;

        // Scan codes of the keys that are at the same place on every layout
        private const ushort SC_TAB      = 0x0F;
        private const ushort SC_RETURN   = 0x1C;
        private const ushort SC_LSHIFT   = 0x2A;
        private const ushort SC_LCONTROL = 0x1D;
        private const ushort SC_ALT      = 0x38;  // Right Alt (AltGr) with the extended flag
        private const ushort SC_SPACE    = 0x39;
        private const ushort SC_CAPITAL  = 0x3A;

        private const uint MAPVK_VK_TO_VSC = 0;
        private const int KeyReleaseTimeoutMs = 1500;

        // Pauses inside one keystroke
        private const int KeyDownMs = 5;
        private const int MappedKeyUpMs = 2;
        private const int ModifierMs = 2;

        /// <summary>
        /// One SendInput call plus the pause that follows it.
        /// </summary>
        internal readonly record struct KeyStep(INPUT[] Inputs, int SleepAfterMs);

        /// <summary>
        /// The key events for one character. <paramref name="EndIndex"/> is the number of UTF-16 units
        /// of the text that are done afterwards. No steps: the character is not typed.
        /// </summary>
        internal readonly record struct TextStep(int EndIndex, IReadOnlyList<KeyStep> Keys);

        /// <summary>
        /// Sanitizes text by removing non-printable control characters, BOM, zero-width spaces, etc.
        /// </summary>
        public static string SanitizeText(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;

            StringBuilder sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                // Filter out BOM, zero-width spaces, null bytes, soft hyphens, directional marks
                if (c == '\uFEFF' || c == '\u200B' || c == '\u2060' || c == '\0' || c == '\u00AD' || c == '\u200E' || c == '\u200F')
                    continue;

                // Bidirectional embeddings, overrides and isolates make text look different from what is typed
                if ((c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069'))
                    continue;

                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// True when Escape is down or was pressed since the last call. The second part matters:
        /// a short tap between two characters would otherwise be missed.
        /// </summary>
        public static bool IsAbortKeyPressed() => WindowsInputBackend.Instance.IsAbortKeyPressed();

        /// <summary>
        /// Sends a standalone virtual key press (e.g. Tab, Enter, or Shift+Enter).
        /// Returns false when Windows did not accept it.
        /// </summary>
        public static bool SendVirtualKey(ushort vk, bool shift = false) =>
            SendSteps(WindowsInputBackend.Instance, BuildVirtualKeySteps(vk, shift));

        /// <summary>
        /// Simulates typing text into the target window.
        /// Performs focus checks, Escape emergency abort detection, and optional VK compatibility mode:
        /// with <paramref name="vkLayout"/> set, characters are sent as key presses of that keyboard
        /// layout (virtual key + scan code) instead of Unicode characters.
        /// </summary>
        public static TypeResult SendText(
            string text,
            int delayMs = 25,
            IntPtr targetHWnd = default,
            KeyboardLayoutMapper? vkLayout = null,
            bool sanitize = true,
            NewlineMode newlineMode = NewlineMode.Enter,
            bool enableJitter = false,
            int jitterRangeMs = 5,
            Action<int, int>? onProgress = null,
            Func<bool>? isCancelRequested = null)
        {
            return SendText(WindowsInputBackend.Instance, text, delayMs, targetHWnd, vkLayout, sanitize, newlineMode,
                enableJitter, jitterRangeMs, onProgress, isCancelRequested);
        }

        /// <summary>The typing loop, with everything it needs from Windows behind <paramref name="input"/>.</summary>
        internal static TypeResult SendText(
            IInputBackend input,
            string text,
            int delayMs = 25,
            IntPtr targetHWnd = default,
            KeyboardLayoutMapper? vkLayout = null,
            bool sanitize = true,
            NewlineMode newlineMode = NewlineMode.Enter,
            bool enableJitter = false,
            int jitterRangeMs = 5,
            Action<int, int>? onProgress = null,
            Func<bool>? isCancelRequested = null)
        {
            if (string.IsNullOrEmpty(text)) return TypeResult.Completed;

            if (sanitize)
            {
                text = SanitizeText(text);
            }

            // Without a known target window there is nothing the focus check could compare against
            if (targetHWnd == IntPtr.Zero) return TypeResult.FocusLost;

            WaitForKeysReleased(input, KeyReleaseTimeoutMs, isCancelRequested);
            ReleaseModifiers(input);
            input.Sleep(50); // Let OS process key releases

            // VK mode presses real keys, so an active Caps Lock would invert letters (passwords!).
            // Turn it off while typing and back on afterwards, as a person at the keyboard would.
            bool capsLockTurnedOff = false;
            if (vkLayout != null && input.IsCapsLockOn(targetHWnd))
            {
                if (!ToggleCapsLock(input)) return TypeResult.InputBlocked;
                capsLockTurnedOff = true;
            }

            try
            {
                foreach (var step in BuildTextSteps(text, vkLayout, newlineMode))
                {
                    // 1. Emergency Abort via Escape
                    if (input.IsAbortKeyPressed() || isCancelRequested?.Invoke() == true)
                    {
                        ReleaseModifiers(input);
                        return TypeResult.AbortedByEscape;
                    }

                    // 2. Focus-Loss Protection
                    if (input.GetForegroundWindow() != targetHWnd)
                    {
                        ReleaseModifiers(input);
                        return TypeResult.FocusLost;
                    }

                    // 3. Windows refused an event: stop instead of reporting incomplete text as typed
                    if (!SendSteps(input, step.Keys))
                    {
                        ReleaseModifiers(input);
                        return TypeResult.InputBlocked;
                    }

                    onProgress?.Invoke(step.EndIndex, text.Length);

                    if (delayMs > 0 && step.Keys.Count > 0)
                    {
                        int actualDelay = delayMs;
                        if (enableJitter && jitterRangeMs > 0)
                        {
                            actualDelay += Random.Shared.Next(-jitterRangeMs, jitterRangeMs + 1);
                            actualDelay = Math.Max(1, actualDelay);
                        }
                        input.Sleep(actualDelay);
                    }
                }

                return TypeResult.Completed;
            }
            finally
            {
                if (capsLockTurnedOff)
                {
                    _ = ToggleCapsLock(input);
                }
            }
        }

        /// <summary>
        /// Sends KeyUp events for all modifier keys that are down (Ctrl, Shift, Alt, Win).
        /// </summary>
        private static void ReleaseModifiers(IInputBackend input)
        {
            ushort[] modifiers = { VK_SHIFT, VK_CONTROL, VK_MENU, VK_LWIN, VK_RWIN };

            foreach (var vk in modifiers)
            {
                if (input.IsKeyDown(vk))
                {
                    _ = input.Send(new[] { Key(vk, 0, false, keyUp: true) });
                }
            }
        }

        /// <summary>
        /// Waits until the keys of the hotkey are physically released. While they are held, Windows
        /// repeats the last one, and those repeats would end up between the typed characters.
        /// </summary>
        private static void WaitForKeysReleased(IInputBackend input, int timeoutMs, Func<bool>? isCancelRequested)
        {
            long deadline = input.TickCount + timeoutMs;
            while (input.TickCount < deadline && isCancelRequested?.Invoke() != true && IsAnyKeyDown(input))
            {
                input.Sleep(10);
            }
        }

        private static bool IsAnyKeyDown(IInputBackend input)
        {
            // 0x01-0x07 are mouse buttons (the overlay is clicked). Escape is left to the abort check.
            for (int vk = 0x08; vk < 0xFF; vk++)
            {
                if (vk != VK_ESCAPE && input.IsKeyDown(vk)) return true;
            }
            return false;
        }

        /// <summary>
        /// Sends the steps of one character. All of them are tried even when Windows refuses one,
        /// so that no key stays pressed. Returns false when any was refused.
        /// </summary>
        private static bool SendSteps(IInputBackend input, IReadOnlyList<KeyStep> steps)
        {
            bool accepted = true;
            foreach (var step in steps)
            {
                accepted &= input.Send(step.Inputs);
                if (step.SleepAfterMs > 0) input.Sleep(step.SleepAfterMs);
            }
            return accepted;
        }

        private static bool ToggleCapsLock(IInputBackend input)
        {
            bool accepted = SendSteps(input, BuildVirtualKeySteps(VK_CAPITAL, shift: false));
            input.Sleep(30);
            return accepted;
        }

        /// <summary>
        /// Splits the text into characters and builds the key events for each of them. Contains no
        /// timing or window checks, so it can be tested without sending anything.
        /// </summary>
        internal static IEnumerable<TextStep> BuildTextSteps(string text, KeyboardLayoutMapper? vkLayout, NewlineMode newlineMode)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];

                // CRLF counts as one newline; a lone CR (classic Mac text) is a newline too (TD-56)
                if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') continue;
                    c = '\n';
                }

                // Control characters (ESC, backspace, U+0003 ...) could act as commands in the
                // target (e.g. Ctrl+C in a terminal), so they are never typed (TD-61)
                if (IsSkippedControlChar(c))
                {
                    yield return new TextStep(i + 1, Array.Empty<KeyStep>());
                }
                // Characters outside the Basic Multilingual Plane (emoji) are two UTF-16 units:
                // send both halves together so no delay or abort check can split them (TD-45)
                else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    var pair = BuildUnicodePairInputs(c, text[i + 1]);
                    i++;
                    yield return new TextStep(i + 1, new[] { new KeyStep(pair, 0) });
                }
                else
                {
                    yield return new TextStep(i + 1, BuildKeySteps(PlanKey(c, newlineMode, vkLayout), vkLayout));
                }
            }
        }

        /// <summary>
        /// Estimated typing time. Windows ends every pause at its next timer tick (usually every
        /// 15.6 ms), so each pause counts as whole ticks: at 25 ms delay one character takes about
        /// 47 ms, not 30.
        /// </summary>
        internal static TimeSpan EstimateTypingTime(string text, int delayMs, bool vkMode, double timerTickMs)
        {
            double Pause(int ms) => ms <= 0 ? 0 : timerTickMs > 0 ? Math.Ceiling(ms / timerTickMs) * timerTickMs : ms;

            double perCharacter = Pause(KeyDownMs) + Pause(delayMs) + (vkMode ? Pause(MappedKeyUpMs) : 0);
            double perCapital = vkMode ? 2 * Pause(ModifierMs) : 0; // Shift down and up

            double total = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') continue;
                total += perCharacter + (char.IsUpper(text[i]) ? perCapital : 0);
            }
            return TimeSpan.FromMilliseconds(total);
        }

        /// <summary>Length of a Windows timer tick for this process, measured with two short pauses.</summary>
        internal static double MeasureTimerTickMs()
        {
            Thread.Sleep(1); // start right after a tick
            long start = Stopwatch.GetTimestamp();
            Thread.Sleep(1);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        /// <summary>
        /// Decides how one character (after CRLF folding) is typed. A line break follows the newline
        /// setting; with "Space" it becomes a literal space and is typed exactly like one, so in VK mode
        /// it is a key press on the target layout and not a Unicode character (GitHub issue #4).
        /// A Tab is the Tab key in both modes, like Enter: as a character, forms and remote consoles
        /// ignore it or insert it instead of moving on.
        /// In VK mode Unicode is only the fallback for characters without a key on the target layout.
        /// </summary>
        internal static PlannedKey PlanKey(char c, NewlineMode newlineMode, KeyboardLayoutMapper? vkLayout)
        {
            if (c == '\t')
            {
                return PlannedKey.VirtualKey(VK_TAB, shift: false);
            }

            if (c == '\n')
            {
                switch (newlineMode)
                {
                    case NewlineMode.Enter:
                        return PlannedKey.VirtualKey(VK_RETURN, shift: false);
                    case NewlineMode.ShiftEnter:
                        return PlannedKey.VirtualKey(VK_RETURN, shift: true);
                    case NewlineMode.Space:
                        c = ' ';
                        break;
                    default:
                        return PlannedKey.None; // Ignore
                }
            }

            if (vkLayout != null && vkLayout.TryMap(c, out var mapping))
            {
                return PlannedKey.Mapped(c, mapping);
            }

            // Unicode mode, or VK mode without a key on the target layout (the user was warned before typing)
            return PlannedKey.Unicode(c);
        }

        private static IReadOnlyList<KeyStep> BuildKeySteps(PlannedKey key, KeyboardLayoutMapper? vkLayout)
        {
            return key.Kind switch
            {
                PlannedKeyKind.VirtualKey => BuildVirtualKeySteps(key.Vk, key.Shift),
                PlannedKeyKind.Mapped => BuildMappedKeySteps(key.Mapping, vkLayout!.AltGrWithLeftCtrl),
                PlannedKeyKind.Unicode => new[]
                {
                    new KeyStep(new[] { UnicodeKey(key.Char, keyUp: false) }, KeyDownMs),
                    new KeyStep(new[] { UnicodeKey(key.Char, keyUp: true) }, 0),
                },
                _ => Array.Empty<KeyStep>(),
            };
        }

        /// <summary>
        /// Key down/up of a key that does not depend on the layout (Enter, Tab), with its scan code
        /// for consoles that read scan codes; optionally with Shift held.
        /// </summary>
        private static List<KeyStep> BuildVirtualKeySteps(ushort vk, bool shift)
        {
            ushort scan = ScanCodeOf(vk);
            var steps = new List<KeyStep>();
            if (shift) steps.Add(new KeyStep(new[] { Key(VK_SHIFT, SC_LSHIFT, false, keyUp: false) }, ModifierMs));
            steps.Add(new KeyStep(new[] { Key(vk, scan, false, keyUp: false) }, KeyDownMs));
            steps.Add(new KeyStep(new[] { Key(vk, scan, false, keyUp: true) }, 0));
            if (shift) steps.Add(new KeyStep(new[] { Key(VK_SHIFT, SC_LSHIFT, false, keyUp: true) }, ModifierMs));
            return steps;
        }

        /// <summary>
        /// C0 and C1 control characters and DEL, except Tab and line breaks, are never typed.
        /// </summary>
        internal static bool IsSkippedControlChar(char c)
        {
            return (c < 0x20 && c != '\t' && c != '\n' && c != '\r') || (c >= '\u007F' && c <= '\u009F');
        }

        /// <summary>
        /// Key down/up for both halves of a surrogate pair, sent in one SendInput call.
        /// </summary>
        internal static INPUT[] BuildUnicodePairInputs(char high, char low)
        {
            return new[]
            {
                UnicodeKey(high, keyUp: false),
                UnicodeKey(high, keyUp: true),
                UnicodeKey(low, keyUp: false),
                UnicodeKey(low, keyUp: true),
            };
        }

        private static INPUT UnicodeKey(char c, bool keyUp)
        {
            var input = new INPUT { type = INPUT_KEYBOARD };
            input.U.ki.wScan = c;
            input.U.ki.dwFlags = KEYEVENTF_UNICODE | (keyUp ? KEYEVENTF_KEYUP : 0);
            return input;
        }

        /// <summary>
        /// Builds the key events for one mapped character: modifiers down, key down/up, modifiers up,
        /// and a Space after a dead key so the dead key's own character is produced.
        /// Every event carries its scan code, which position-based consoles (iLO, iDRAC, VMRC, KVM) read.
        /// </summary>
        internal static List<KeyStep> BuildMappedKeySteps(KeyMapping mapping, bool altGrWithLeftCtrl)
        {
            var steps = new List<KeyStep>();

            if (mapping.Shift)
            {
                steps.Add(new KeyStep(new[] { Key(VK_SHIFT, SC_LSHIFT, false, keyUp: false) }, ModifierMs));
            }
            if (mapping.AltGr)
            {
                // A physical AltGr press arrives as Left Ctrl + Right Alt in one go on AltGr layouts.
                steps.Add(new KeyStep(altGrWithLeftCtrl
                    ? new[] { Key(VK_CONTROL, SC_LCONTROL, false, keyUp: false), Key(VK_MENU, SC_ALT, true, keyUp: false) }
                    : new[] { Key(VK_MENU, SC_ALT, true, keyUp: false) }, ModifierMs));
            }

            steps.Add(new KeyStep(new[] { Key(mapping.Vk, mapping.Scan, mapping.Extended, keyUp: false) }, KeyDownMs));
            steps.Add(new KeyStep(new[] { Key(mapping.Vk, mapping.Scan, mapping.Extended, keyUp: true) }, MappedKeyUpMs));

            if (mapping.AltGr)
            {
                steps.Add(new KeyStep(altGrWithLeftCtrl
                    ? new[] { Key(VK_MENU, SC_ALT, true, keyUp: true), Key(VK_CONTROL, SC_LCONTROL, false, keyUp: true) }
                    : new[] { Key(VK_MENU, SC_ALT, true, keyUp: true) }, ModifierMs));
            }
            if (mapping.Shift)
            {
                steps.Add(new KeyStep(new[] { Key(VK_SHIFT, SC_LSHIFT, false, keyUp: true) }, ModifierMs));
            }

            if (mapping.IsDeadKey)
            {
                steps.Add(new KeyStep(new[] { Key(VK_SPACE, SC_SPACE, false, keyUp: false) }, KeyDownMs));
                steps.Add(new KeyStep(new[] { Key(VK_SPACE, SC_SPACE, false, keyUp: true) }, MappedKeyUpMs));
            }

            return steps;
        }

        private static INPUT Key(ushort vk, ushort scan, bool extended, bool keyUp)
        {
            var input = new INPUT { type = INPUT_KEYBOARD };
            input.U.ki.wVk = vk;
            input.U.ki.wScan = scan;
            input.U.ki.dwFlags = (extended ? KEYEVENTF_EXTENDEDKEY : 0) | (keyUp ? KEYEVENTF_KEYUP : 0);
            return input;
        }

        private static ushort ScanCodeOf(ushort vk) => vk switch
        {
            VK_TAB => SC_TAB,
            VK_RETURN => SC_RETURN,
            VK_SPACE => SC_SPACE,
            VK_CAPITAL => SC_CAPITAL,
            _ => (ushort)NativeMethods.MapVirtualKeyW(vk, MAPVK_VK_TO_VSC),
        };
    }

    internal enum PlannedKeyKind { None, VirtualKey, Mapped, Unicode }

    /// <summary>
    /// One planned keystroke for a character: nothing, a virtual key (Enter, Shift+Enter),
    /// a key on the target layout (VK mode) or a Unicode character.
    /// </summary>
    internal readonly record struct PlannedKey(PlannedKeyKind Kind, char Char, ushort Vk, bool Shift, KeyMapping Mapping)
    {
        public static PlannedKey None => default;
        public static PlannedKey VirtualKey(ushort vk, bool shift) => new(PlannedKeyKind.VirtualKey, '\0', vk, shift, default);
        public static PlannedKey Mapped(char c, KeyMapping mapping) => new(PlannedKeyKind.Mapped, c, mapping.Vk, mapping.Shift, mapping);
        public static PlannedKey Unicode(char c) => new(PlannedKeyKind.Unicode, c, 0, false, default);
    }
}
