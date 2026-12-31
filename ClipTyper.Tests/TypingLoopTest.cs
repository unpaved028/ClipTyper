using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>
    /// Records what the typing loop sends and answers its questions about focus and keys.
    /// Time only passes when the loop pauses, so tests are exact and need no waiting.
    /// </summary>
    internal sealed class FakeInputBackend : IInputBackend
    {
        public static readonly IntPtr Target = new(1234);

        public List<KeyboardSimulator.INPUT[]> Sent { get; } = new();
        public List<int> Pauses { get; } = new();
        public HashSet<int> KeysDown { get; } = new();
        public IntPtr Foreground { get; set; } = Target;
        public bool CapsLock { get; set; }

        /// <summary>Called before each event batch with the number of batches sent so far; false refuses it.</summary>
        public Func<int, bool> Accept { get; set; } = _ => true;

        /// <summary>Called before each abort check with the number of batches sent so far.</summary>
        public Func<int, bool> AbortKey { get; set; } = _ => false;

        /// <summary>Called after each pause with the clock, e.g. to release a key.</summary>
        public Action<long>? OnTime { get; set; }

        public long TickCount { get; private set; }

        public bool Send(KeyboardSimulator.INPUT[] inputs)
        {
            if (!Accept(Sent.Count)) return false;
            Sent.Add(inputs);
            foreach (var input in inputs)
            {
                if (input.U.ki.wVk == 0x14 && IsDown(input)) CapsLock = !CapsLock;
                if (input.U.ki.wVk != 0)
                {
                    if (IsDown(input)) KeysDown.Add(input.U.ki.wVk);
                    else KeysDown.Remove(input.U.ki.wVk);
                }
            }
            return true;
        }

        public void Sleep(int milliseconds)
        {
            Pauses.Add(milliseconds);
            TickCount += milliseconds;
            OnTime?.Invoke(TickCount);
        }

        /// <summary>Like Windows: Shift, Ctrl and Alt are also down when the left or the right one is.</summary>
        public bool IsKeyDown(int vk) => KeysDown.Contains(vk) || vk switch
        {
            0x10 => KeysDown.Contains(0xA0) || KeysDown.Contains(0xA1),
            0x11 => KeysDown.Contains(0xA2) || KeysDown.Contains(0xA3),
            0x12 => KeysDown.Contains(0xA4) || KeysDown.Contains(0xA5),
            _ => false
        };

        public bool IsAbortKeyPressed() => AbortKey(Sent.Count);

        public IntPtr GetForegroundWindow() => Foreground;

        public bool IsCapsLockOn(IntPtr targetHWnd) => CapsLock;

        private static bool IsDown(KeyboardSimulator.INPUT input) =>
            (input.U.ki.dwFlags & KeyboardSimulator.KEYEVENTF_KEYUP) == 0;

        /// <summary>
        /// All events in order, e.g. "+0D/1C -0D/1C" for Enter (virtual key/scan code, + down, - up),
        /// "e" marks extended keys, "U+0061" is a Unicode character.
        /// </summary>
        public string Script => string.Join(" ", Sent.SelectMany(batch => batch).Select(Describe));

        private static string Describe(KeyboardSimulator.INPUT input)
        {
            var key = input.U.ki;
            string direction = IsDown(input) ? "+" : "-";
            if ((key.dwFlags & KeyboardSimulator.KEYEVENTF_UNICODE) != 0)
            {
                Assert.Equal(0, key.wVk);
                return $"{direction}U+{key.wScan:X4}";
            }
            string extended = (key.dwFlags & KeyboardSimulator.KEYEVENTF_EXTENDEDKEY) != 0 ? "e" : "";
            return $"{direction}{key.wVk:X2}/{key.wScan:X2}{extended}";
        }
    }

    /// <summary>
    /// The typing loop itself: which key events a text produces and when the loop stops.
    /// </summary>
    public class TypingLoopTest
    {
        private const string EnterKey = "+0D/1C -0D/1C";
        private const string TabKey = "+09/0F -09/0F";
        private const string CapsLockKey = "+14/3A -14/3A";

        private static string Type(string text, NewlineMode newlineMode = NewlineMode.Enter, KeyboardLayoutMapper? layout = null)
        {
            var input = new FakeInputBackend();
            var result = KeyboardSimulator.SendText(input, text, targetHWnd: FakeInputBackend.Target, vkLayout: layout, newlineMode: newlineMode);
            Assert.Equal(TypeResult.Completed, result);
            Assert.Empty(input.KeysDown); // no key may stay pressed
            return input.Script;
        }

        private static KeyboardLayoutMapper German() => new(FakeKeyboardLayout.GermanExcerpt());

        [Fact]
        public void UnicodeMode_SendsCharactersWithoutKeys()
        {
            Assert.Equal("+U+0061 -U+0061 +U+20AC -U+20AC", Type("a€"));
        }

        [Theory]
        [InlineData(NewlineMode.Enter, EnterKey)]
        [InlineData(NewlineMode.ShiftEnter, "+10/2A " + EnterKey + " -10/2A")]
        [InlineData(NewlineMode.Space, "+U+0020 -U+0020")]
        [InlineData(NewlineMode.Ignore, "")]
        public void LineBreak_InUnicodeMode_FollowsTheSetting(NewlineMode mode, string expected)
        {
            Assert.Equal(expected, Type("\n", mode));
        }

        [Theory]
        [InlineData(NewlineMode.Enter, EnterKey)]
        [InlineData(NewlineMode.ShiftEnter, "+10/2A " + EnterKey + " -10/2A")]
        [InlineData(NewlineMode.Space, "+20/39 -20/39")] // the space key, not a Unicode space (GitHub issue #4)
        [InlineData(NewlineMode.Ignore, "")]
        public void LineBreak_InVkMode_FollowsTheSetting(NewlineMode mode, string expected)
        {
            Assert.Equal(expected, Type("\n", mode, German()));
        }

        [Theory]
        [InlineData("\r\n", 1)]
        [InlineData("\r", 1)]
        [InlineData("\n", 1)]
        [InlineData("\r\n\r\n", 2)]
        [InlineData("\n\r", 2)]
        [InlineData("\r\r\n", 2)]
        public void LineBreaks_AreCountedOnce(string text, int expected)
        {
            Assert.Equal(string.Join(" ", Enumerable.Repeat(EnterKey, expected)), Type(text));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Tab_IsTheTabKeyInBothModes(bool vkMode)
        {
            Assert.Equal(TabKey, Type("\t", layout: vkMode ? German() : null));
        }

        [Fact]
        public void Tab_NeedsNoKeyOnTheTargetLayout()
        {
            var layout = FakeKeyboardLayout.Basic();
            layout.Keys.Remove('\t');
            var mapper = new KeyboardLayoutMapper(layout);

            Assert.Empty(mapper.FindUnmappable("a\tb"));
            Assert.Equal(TabKey, Type("\t", layout: mapper));
        }

        [Fact]
        public void ControlCharacters_AreSkippedButCountedAsDone()
        {
            var input = new FakeInputBackend();
            var progress = new List<(int, int)>();

            var result = KeyboardSimulator.SendText(input, "a\u001B\u0003\u009Bb", targetHWnd: FakeInputBackend.Target,
                sanitize: false, onProgress: (done, total) => progress.Add((done, total)));

            Assert.Equal(TypeResult.Completed, result);
            Assert.Equal("+U+0061 -U+0061 +U+0062 -U+0062", input.Script);
            Assert.Equal(new[] { (1, 5), (2, 5), (3, 5), (4, 5), (5, 5) }, progress);
        }

        [Fact]
        public void SurrogatePair_IsSentInOneBatch()
        {
            var input = new FakeInputBackend();
            var progress = new List<int>();

            KeyboardSimulator.SendText(input, "\U0001F600", targetHWnd: FakeInputBackend.Target, onProgress: (done, _) => progress.Add(done));

            Assert.Equal("+U+D83D -U+D83D +U+DE00 -U+DE00", input.Script);
            Assert.Single(input.Sent);
            Assert.Equal(new[] { 2 }, progress);
        }

        [Fact]
        public void VkMode_PressesTheKeysOfTheTargetLayout()
        {
            Assert.Equal(
                "+41/10 -41/10 " +                                       // a
                "+10/2A +42/11 -42/11 -10/2A " +                         // B
                "+12/38e +51/20 -51/20 -12/38e " +                       // @ = AltGr + Q, only Right Alt on a foreign layout
                "+DC/29 -DC/29 +20/39 -20/39",                           // ^ is a dead key: Space completes it
                Type("aB@^", layout: German()));
        }

        [Fact]
        public void VkMode_FallsBackToUnicodeForCharactersWithoutAKey()
        {
            Assert.Equal("+41/10 -41/10 +U+20AC -U+20AC", Type("a€", layout: German()));
        }

        [Fact]
        public void Sanitize_RemovesInvisibleCharactersBeforeTyping()
        {
            Assert.Equal("+U+0061 -U+0061 +U+0062 -U+0062", Type("\uFEFFa\u200B\u202Eb"));
        }

        [Fact]
        public void EscapeBetweenCharacters_StopsBeforeTheNextOne()
        {
            var input = new FakeInputBackend { AbortKey = sent => sent >= 2 }; // after "a" down/up

            var result = KeyboardSimulator.SendText(input, "abc", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.AbortedByEscape, result);
            Assert.Equal("+U+0061 -U+0061", input.Script);
        }

        [Fact]
        public void CancelRequest_StopsLikeEscape()
        {
            var input = new FakeInputBackend();

            var result = KeyboardSimulator.SendText(input, "abc", targetHWnd: FakeInputBackend.Target,
                isCancelRequested: () => input.Sent.Count >= 4);

            Assert.Equal(TypeResult.AbortedByEscape, result);
            Assert.Equal("+U+0061 -U+0061 +U+0062 -U+0062", input.Script);
        }

        [Fact]
        public void LosingTheFocus_StopsBeforeTheNextCharacter()
        {
            var input = new FakeInputBackend();
            input.OnTime = _ => { if (input.Sent.Count >= 2) input.Foreground = new IntPtr(99); };

            var result = KeyboardSimulator.SendText(input, "abc", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.FocusLost, result);
            Assert.Equal("+U+0061 -U+0061", input.Script);
        }

        [Fact]
        public void BlockedInput_IsReportedAndStops()
        {
            var input = new FakeInputBackend { Accept = sent => sent < 2 };
            var progress = new List<int>();

            var result = KeyboardSimulator.SendText(input, "abc", targetHWnd: FakeInputBackend.Target, onProgress: (done, _) => progress.Add(done));

            Assert.Equal(TypeResult.InputBlocked, result);
            Assert.Equal("+U+0061 -U+0061", input.Script);
            Assert.Equal(new[] { 1 }, progress);
        }

        [Fact]
        public void BlockedKeyBetweenModifiers_LeavesNoModifierPressed()
        {
            int calls = 0;
            var input = new FakeInputBackend { Accept = _ => ++calls != 2 }; // Shift down is accepted, "B" down is not

            var result = KeyboardSimulator.SendText(input, "Bc", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal(TypeResult.InputBlocked, result);
            Assert.Empty(input.KeysDown);
        }

        [Fact]
        public void HeldHotkey_IsWaitedForBeforeTyping()
        {
            var input = new FakeInputBackend();
            input.KeysDown.UnionWith(new[] { 0x11, 0x12, 0x56 }); // Ctrl+Alt+V
            input.OnTime = now => { if (now >= 300) input.KeysDown.Clear(); };

            KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target);

            Assert.Equal("+U+0061 -U+0061", input.Script);
            Assert.InRange(input.TickCount, 300, 500);
        }

        [Fact]
        public void KeyHeldForever_IsNotWaitedForForever_AndModifiersAreReleased()
        {
            var input = new FakeInputBackend();
            input.KeysDown.UnionWith(new[] { 0xA2, 0xA4, 0x56 });

            var result = KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.Completed, result);
            Assert.StartsWith("-A2/1D -A4/38 ", input.Script, StringComparison.Ordinal);
            Assert.InRange(input.TickCount, 1500, 1700);
        }

        [Theory]
        [InlineData(0xA0, "-A0/2A")]    // left Shift
        [InlineData(0xA1, "-A1/36")]    // right Shift
        [InlineData(0xA2, "-A2/1D")]    // left Ctrl
        [InlineData(0xA3, "-A3/1De")]   // right Ctrl
        [InlineData(0xA4, "-A4/38")]    // left Alt
        [InlineData(0xA5, "-A5/38e")]   // AltGr
        [InlineData(0x5B, "-5B/5Be")]   // left Windows key
        [InlineData(0x5C, "-5C/5Ce")]   // right Windows key
        public void StuckModifier_IsReleasedAsTheKeyItIs(int vk, string expected)
        {
            var input = new FakeInputBackend();
            input.KeysDown.Add(vk);

            var result = KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.Completed, result);
            Assert.Equal($"{expected} +U+0061 -U+0061", input.Script);
        }

        [Theory]
        [InlineData(0x10)] // Shift: capitals, Shift+Tab
        [InlineData(0x11)] // Ctrl: Ctrl+C, Ctrl+Enter
        [InlineData(0x12)] // Alt: menus
        [InlineData(0x5B)] // Windows key: Start menu
        public void ModifierPressedWhileTyping_PausesUntilItIsReleased(int vk)
        {
            var input = new FakeInputBackend();
            long releaseAt = long.MaxValue;
            input.OnTime = now =>
            {
                if (input.Sent.Count == 2 && releaseAt == long.MaxValue)
                {
                    input.KeysDown.Add(vk); // in the pause after the first character
                    releaseAt = now + 2000;
                }
                if (now >= releaseAt) input.KeysDown.Remove(vk);
            };

            var result = KeyboardSimulator.SendText(input, "ab", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.Completed, result);
            Assert.Equal("+U+0061 -U+0061 +U+0062 -U+0062", input.Script); // the key itself is not touched
            Assert.InRange(input.TickCount, 2000, 2300);
        }

        [Fact]
        public void ModifierHeldForever_StopsWithItsOwnResult()
        {
            var input = new FakeInputBackend();
            input.OnTime = _ => { if (input.Sent.Count >= 2) input.KeysDown.Add(0x11); };

            var result = KeyboardSimulator.SendText(input, "ab", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.ModifierHeld, result);
            Assert.Equal("+U+0061 -U+0061", input.Script);
            Assert.InRange(input.TickCount, 5000, 5300);
        }

        [Fact]
        public void SwitchingTheWindowWithAltTab_LeavesAltAlone()
        {
            var input = new FakeInputBackend();
            input.OnTime = _ =>
            {
                if (input.Sent.Count < 2) return;
                input.KeysDown.Add(0xA4);
                input.Foreground = new IntPtr(99); // the task switcher
            };

            var result = KeyboardSimulator.SendText(input, "ab", targetHWnd: FakeInputBackend.Target);

            Assert.Equal(TypeResult.FocusLost, result);
            Assert.Equal("+U+0061 -U+0061", input.Script); // releasing Alt would end the choice of a window
        }

        [Fact]
        public void EscapeWhileTheHotkeyIsHeld_StopsBeforeAnything()
        {
            var input = new FakeInputBackend { CapsLock = true, AbortKey = _ => true };
            input.KeysDown.UnionWith(new[] { 0xA2, 0xA4, 0x56 });

            var result = KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal(TypeResult.AbortedByEscape, result);
            Assert.Empty(input.Sent);
        }

        [Fact]
        public void LosingTheFocusWhileTheHotkeyIsHeld_TouchesNoKeyOfTheOtherWindow()
        {
            var input = new FakeInputBackend { CapsLock = true };
            input.KeysDown.UnionWith(new[] { 0xA2, 0xA4, 0x56 });
            input.OnTime = _ => input.Foreground = new IntPtr(99);

            var result = KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal(TypeResult.FocusLost, result);
            Assert.Empty(input.Sent);
        }

        // ── The single key between username and password ────────────

        [Fact]
        public void VirtualKey_IsSentToTheTarget()
        {
            var input = new FakeInputBackend();

            Assert.Equal(TypeResult.Completed, KeyboardSimulator.SendVirtualKey(input, 0x09, false, FakeInputBackend.Target));
            Assert.Equal(TypeResult.Completed, KeyboardSimulator.SendVirtualKey(input, 0x0D, true, FakeInputBackend.Target));

            Assert.Equal($"{TabKey} +10/2A {EnterKey} -10/2A", input.Script);
        }

        [Fact]
        public void VirtualKey_IsNotSentWhenTypingHasToStop()
        {
            var escape = new FakeInputBackend { AbortKey = _ => true };
            var otherWindow = new FakeInputBackend { Foreground = new IntPtr(99) };
            var heldKey = new FakeInputBackend();
            heldKey.KeysDown.Add(0xA0); // Shift+Tab would go back to the field before
            var blocked = new FakeInputBackend { Accept = _ => false };

            Assert.Equal(TypeResult.AbortedByEscape, KeyboardSimulator.SendVirtualKey(escape, 0x09, false, FakeInputBackend.Target));
            Assert.Equal(TypeResult.FocusLost, KeyboardSimulator.SendVirtualKey(otherWindow, 0x09, false, FakeInputBackend.Target));
            Assert.Equal(TypeResult.ModifierHeld, KeyboardSimulator.SendVirtualKey(heldKey, 0x09, false, FakeInputBackend.Target));
            Assert.Equal(TypeResult.InputBlocked, KeyboardSimulator.SendVirtualKey(blocked, 0x09, false, FakeInputBackend.Target));
            Assert.Equal(TypeResult.AbortedByEscape,
                KeyboardSimulator.SendVirtualKey(new FakeInputBackend(), 0x09, false, FakeInputBackend.Target, isCancelRequested: () => true));

            Assert.All(new[] { escape, otherWindow, heldKey, blocked }, input => Assert.Empty(input.Sent));
        }

        [Fact]
        public void CapsLock_IsTurnedOffForVkModeAndRestored()
        {
            var input = new FakeInputBackend { CapsLock = true };

            KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal($"{CapsLockKey} +41/10 -41/10 {CapsLockKey}", input.Script);
            Assert.True(input.CapsLock);
        }

        [Fact]
        public void CapsLock_IsRestoredAfterAnAbort()
        {
            var input = new FakeInputBackend { CapsLock = true, AbortKey = sent => sent >= 4 }; // after Caps Lock and "a"

            var result = KeyboardSimulator.SendText(input, "abc", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal(TypeResult.AbortedByEscape, result);
            Assert.Equal($"{CapsLockKey} +41/10 -41/10 {CapsLockKey}", input.Script);
            Assert.True(input.CapsLock);
        }

        [Fact]
        public void CapsLock_ThatCannotBeTurnedOff_StopsBeforeTyping()
        {
            var input = new FakeInputBackend { CapsLock = true, Accept = _ => false };

            var result = KeyboardSimulator.SendText(input, "Secret", targetHWnd: FakeInputBackend.Target, vkLayout: German());

            Assert.Equal(TypeResult.InputBlocked, result);
            Assert.Empty(input.Sent);
        }

        [Fact]
        public void CapsLock_DoesNotMatterInUnicodeMode()
        {
            var input = new FakeInputBackend { CapsLock = true };

            KeyboardSimulator.SendText(input, "a", targetHWnd: FakeInputBackend.Target);

            Assert.Equal("+U+0061 -U+0061", input.Script);
        }

        [Fact]
        public void Delay_FollowsEveryTypedCharacterButNoSkippedOne()
        {
            var input = new FakeInputBackend();

            KeyboardSimulator.SendText(input, "a\u0003\nb", delayMs: 40, targetHWnd: FakeInputBackend.Target,
                sanitize: false, newlineMode: NewlineMode.Ignore);

            Assert.Equal(new[] { 50, 5, 40, 5, 40 }, input.Pauses); // 50 ms after releasing the modifiers
        }

        [Fact]
        public void Jitter_StaysInItsRange()
        {
            var input = new FakeInputBackend();

            KeyboardSimulator.SendText(input, new string('a', 200), delayMs: 3, targetHWnd: FakeInputBackend.Target,
                enableJitter: true, jitterRangeMs: 10);

            var delays = input.Pauses.Skip(1).Where((_, i) => i % 2 == 1).ToList();
            Assert.Equal(200, delays.Count);
            Assert.All(delays, ms => Assert.InRange(ms, 1, 13));
            Assert.True(delays.Distinct().Count() > 1);
        }

        [Theory]
        [InlineData("aaaa", 25, false, 0, 120)]            // 4 x (5 + 25) without rounding
        [InlineData("aaaa", 25, false, 15.625, 187.5)]     // 4 x (1 + 2) timer ticks
        [InlineData("aaaa", 25, true, 15.625, 250)]        // key up adds a pause in VK mode
        [InlineData("AAAA", 25, true, 15.625, 375)]        // and so do Shift down and up
        [InlineData("a\r\nb", 25, false, 15.625, 140.625)] // CRLF is one key
        [InlineData("aaaa", 25, false, 1, 120)]
        public void EstimateTypingTime_CountsTheRealPauses(string text, int delayMs, bool vkMode, double tickMs, double expectedMs)
        {
            Assert.Equal(expectedMs, KeyboardSimulator.EstimateTypingTime(text, delayMs, vkMode, tickMs).TotalMilliseconds, precision: 3);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void EstimateTypingTime_MatchesThePausesOfTheLoop(bool vkMode)
        {
            const string text = "Hello World\r\nnext line";
            var input = new FakeInputBackend();
            KeyboardSimulator.SendText(input, text, delayMs: 25, targetHWnd: FakeInputBackend.Target,
                vkLayout: vkMode ? German() : null);

            double estimate = KeyboardSimulator.EstimateTypingTime(text, 25, vkMode, timerTickMs: 1).TotalMilliseconds;

            // The loop starts with 50 ms after releasing the modifiers; Enter has no pause after key up
            Assert.InRange(estimate, input.TickCount - 50, input.TickCount - 50 + 2);
        }

        [Fact]
        public void MeasureTimerTick_IsPlausible()
        {
            Assert.InRange(KeyboardSimulator.MeasureTimerTickMs(), 0.5, 200);
        }
    }
}
