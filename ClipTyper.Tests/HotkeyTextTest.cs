using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    [Collection("SettingsState")]
    public class HotkeyTextTest
    {
        private const GlobalHotkey.Modifiers Ctrl = GlobalHotkey.Modifiers.Control;
        private const GlobalHotkey.Modifiers Alt = GlobalHotkey.Modifiers.Alt;
        private const GlobalHotkey.Modifiers Shift = GlobalHotkey.Modifiers.Shift;
        private const GlobalHotkey.Modifiers Win = GlobalHotkey.Modifiers.Win;

        // ── Key names ───────────────────────────────────────────────

        [Theory]
        [InlineData(Keys.V, "V")]
        [InlineData(Keys.F12, "F12")]
        [InlineData(Keys.D5, "5")]
        [InlineData(Keys.NumPad5, "Num 5")]
        [InlineData(Keys.Add, "Num +")]
        [InlineData(Keys.PageDown, "Page Down")]
        [InlineData(Keys.Prior, "Page Up")]
        [InlineData(Keys.Enter, "Enter")]
        [InlineData(Keys.Back, "Backspace")]
        [InlineData(Keys.PrintScreen, "Print Screen")]
        [InlineData(Keys.Cancel, "Break")]
        [InlineData(Keys.Space, "Space")]
        public void KeyNames_AreTheOnesOnTheKeyboard(Keys key, string expected)
        {
            Assert.Equal(expected, KeyNames.Get(key, _ => 0));
        }

        [Theory]
        [InlineData(Keys.OemSemicolon, 'ü', "Ü")]                    // German keyboard
        [InlineData(Keys.OemSemicolon, ';', ";")]                    // US keyboard
        [InlineData(Keys.Oemcomma, ',', ",")]
        [InlineData(Keys.OemBackslash, '<', "<")]
        [InlineData(Keys.Oem6, 0x80000000 | '´', "´")]               // dead key: the top bit is not part of the character
        public void KeyNames_OfLayoutKeys_FollowTheKeyboardLayout(Keys key, uint mapped, string expected)
        {
            Assert.Equal(expected, KeyNames.Get(key, _ => mapped));
        }

        [Fact]
        public void KeyNames_OfLayoutKeys_WithoutACharacter_StillHaveAName()
        {
            Assert.NotEmpty(KeyNames.Get(Keys.Oem8, _ => 0));
        }

        [Fact]
        public void FormatHotkey_JoinsModifiersAndKeyName()
        {
            Assert.Equal("Ctrl + Alt + V", SettingsForm.FormatHotkey(Ctrl | Alt, Keys.V));
            Assert.Equal("Shift + Win + 1", SettingsForm.FormatHotkey(Shift | Win, Keys.D1));
            Assert.Equal("None", SettingsForm.FormatHotkey(GlobalHotkey.Modifiers.None, Keys.None));
        }

        // ── Warnings ────────────────────────────────────────────────

        private static string? NoAltGr(Keys key, bool shift) => null;

        [Theory]
        [InlineData(Ctrl | Alt, Keys.V, "Microsoft Office")]
        [InlineData(Ctrl | Shift, Keys.V, "without formatting")]
        [InlineData(Ctrl | Shift, Keys.T, "closed tab")]
        [InlineData(Ctrl, Keys.Insert, "copy")]
        [InlineData(Shift, Keys.Insert, "paste")]
        [InlineData(Shift, Keys.A, "normal typing")]
        [InlineData(Shift, Keys.Oemcomma, "normal typing")]
        [InlineData(Ctrl, Keys.S, "many programs")]
        [InlineData(Ctrl, Keys.D1, "many programs")]
        public void HotkeyConflicts_NamesWhatStopsWorking(GlobalHotkey.Modifiers mods, Keys key, string expected)
        {
            string? warning = HotkeyConflicts.Find(mods, key, NoAltGr);

            Assert.NotNull(warning);
            Assert.Contains(expected, warning, StringComparison.Ordinal);
            Assert.EndsWith(".", warning, StringComparison.Ordinal);
            // The status line has room for two lines
            Assert.InRange($"Available, but {warning}".Length, 20, 90);
        }

        [Theory]
        [InlineData(Ctrl | Alt, Keys.J)]
        [InlineData(Ctrl | Shift, Keys.H)]          // default for showing the overlay
        [InlineData(Ctrl | Shift | Alt, Keys.V)]
        [InlineData(Ctrl, Keys.F9)]
        [InlineData(Shift, Keys.F9)]
        [InlineData(Win, Keys.F9)]
        public void HotkeyConflicts_IsSilentOtherwise(GlobalHotkey.Modifiers mods, Keys key)
        {
            Assert.Null(HotkeyConflicts.Find(mods, key, NoAltGr));
        }

        [Fact]
        public void HotkeyConflicts_CtrlAlt_WarnsWhenAltGrTypesACharacterThere()
        {
            static string? German(Keys key, bool shift) => (key, shift) switch
            {
                (Keys.Q, false) => "@",
                (Keys.E, false) => "€",
                _ => null
            };

            Assert.Equal("AltGr + Q no longer types @ then.", HotkeyConflicts.Find(Ctrl | Alt, Keys.Q, German));
            Assert.Null(HotkeyConflicts.Find(Ctrl | Alt | Shift, Keys.Q, German));
            Assert.Null(HotkeyConflicts.Find(Ctrl | Shift, Keys.Q, German)); // AltGr needs both Ctrl and Alt

            // It matters more than the clash with Office
            static string? Czech(Keys key, bool shift) => key == Keys.V ? "@" : null;
            Assert.Equal("AltGr + V no longer types @ then.", HotkeyConflicts.Find(Ctrl | Alt, Keys.V, Czech));
            Assert.Equal("Shift + AltGr + V no longer types @ then.", HotkeyConflicts.Find(Ctrl | Alt | Shift, Keys.V, Czech));
        }

        // ── Recorder in the Settings dialog ─────────────────────────

        private sealed class FocusSimulator : Control
        {
            public void GotFocusOn(Control control) => InvokeGotFocus(control, EventArgs.Empty);
            public void LostFocusOn(Control control) => InvokeLostFocus(control, EventArgs.Empty);
            public void ClickOn(Control control) => InvokeOnClick(control, EventArgs.Empty);
        }

        /// <summary>The dialog with its hotkey box, as if the user had just clicked the box.</summary>
        private static void WithRecorder(
            Action<SettingsForm, TextBox, FocusSimulator, Func<string, bool>> test,
            Func<GlobalHotkey.Modifiers, Keys, bool>? isOwnShortcut = null)
        {
            StaThread.Run(() =>
            {
                using var form = new SettingsForm(isOwnShortcut);
                form.CreateControl();
                var page = form.Controls.OfType<TabControl>().Single().TabPages[0];
                var box = page.Controls.OfType<TextBox>().Single(t => t.AccessibleName == "Hotkey to type the clipboard");
                using var focus = new FocusSimulator();
                focus.GotFocusOn(box);
                test(form, box, focus, status => page.Controls.OfType<Label>().Any(l => l.Text == status));
            });
        }

        private static bool Press(SettingsForm form, Keys keys)
        {
            object[] arguments = { new Message(), keys };
            return (bool)ProcessCmdKey.Invoke(form, arguments)!;
        }

        private static readonly System.Reflection.MethodInfo ProcessCmdKey =
            typeof(SettingsForm).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        [Theory]
        [InlineData(Keys.Control | Keys.Alt | Keys.Shift | Keys.F11, "Ctrl + Alt + Shift + F11", "Ctrl + Alt + Shift + F11 is available.")]
        [InlineData(Keys.Control | Keys.Shift | Keys.T, "Ctrl + Shift + T", "Available, but Edge uses it to reopen a closed tab.")]
        [InlineData(Keys.Control | Keys.C, null, "Ctrl + C is reserved and cannot be used.")]
        [InlineData(Keys.F5, null, "Use Ctrl, Alt, Shift or Win together with a key.")]
        [InlineData(Keys.LWin, null, "Press the new shortcut. Esc cancels.")]
        [InlineData(Keys.Packet, null, "Press the new shortcut. Esc cancels.")]
        [InlineData(Keys.Control | Keys.ProcessKey, null, "Press the new shortcut. Esc cancels.")]
        public void Recorder_ShowsTheShortcutAndWhatToKnowAboutIt(Keys pressed, string? expectedBox, string expectedStatus)
        {
            WithRecorder((form, box, _, showsStatus) =>
            {
                Assert.True(Press(form, pressed));

                Assert.True(showsStatus(expectedStatus));
                Assert.Equal(expectedBox ?? "Press the new shortcut…", box.Text);
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern nint SendMessageW(IntPtr hWnd, int msg, nint wParam, nint lParam);

        [Fact]
        public void Recorder_NoticesPrintScreen_AlthoughOnlyItsReleaseIsReported()
        {
            WithRecorder((_, box, _, showsStatus) =>
            {
                const int WM_KEYUP = 0x0101;
                _ = SendMessageW(box.Handle, WM_KEYUP, (int)Keys.PrintScreen, 0);
                Assert.True(showsStatus("Use Ctrl, Alt, Shift or Win together with a key."));
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Recorder_TellsItsOwnShortcutsFromThoseOfOthers(bool isOwn)
        {
            WithRecorder((form, _, _, showsStatus) =>
            {
                using var window = new Form();
                using var hotkey = new GlobalHotkey(window.Handle, 1);
                Assert.True(hotkey.Register(Ctrl | Alt | Shift, Keys.F13));

                Press(form, Keys.Control | Keys.Alt | Keys.Shift | Keys.F13);

                Assert.True(showsStatus(isOwn
                    ? "Ctrl + Alt + Shift + F13 is available."
                    : "Ctrl + Alt + Shift + F13 is already used by another app or by the other ClipTyper shortcut."));
            }, isOwnShortcut: (_, _) => isOwn);
        }

        [Theory]
        [InlineData(true, "Ctrl + Shift + F14 is already used by another app or by the other ClipTyper shortcut.")]
        [InlineData(false, "Ctrl + Shift + F14 is available.")]
        public void Recorder_IgnoresTheOverlayShortcut_WhenItIsSwitchedOff(bool enabled, string expectedStatus)
        {
            var before = SettingsManager.Current.Clone();
            try
            {
                SettingsManager.Current.OverlayToggleModifiers = (int)(Ctrl | Shift);
                SettingsManager.Current.OverlayToggleKey = (int)Keys.F14;
                SettingsManager.Current.OverlayToggleEnabled = enabled;

                WithRecorder((form, _, _, showsStatus) =>
                {
                    Press(form, Keys.Control | Keys.Shift | Keys.F14);
                    Assert.True(showsStatus(expectedStatus));
                });
            }
            finally
            {
                SettingsManager.Current.CopyFrom(before);
            }
        }

        [Fact]
        public void Recorder_ForgetsAClash_OnceTheOtherShortcutHasChanged()
        {
            var before = SettingsManager.Current.Clone();
            try
            {
                SettingsManager.Current.HotkeyModifiers = (int)(Ctrl | Alt | Shift);
                SettingsManager.Current.HotkeyKey = (int)Keys.F13;
                SettingsManager.Current.OverlayToggleModifiers = (int)(Ctrl | Shift);
                SettingsManager.Current.OverlayToggleKey = (int)Keys.F14;
                SettingsManager.Current.OverlayToggleEnabled = true;

                WithRecorder((form, box, focus, showsStatus) =>
                {
                    var overlayPage = form.Controls.OfType<TabControl>().Single().TabPages[3];
                    var overlayBox = overlayPage.Controls.OfType<TextBox>().Single();
                    bool overlayShows(string status) => overlayPage.Controls.OfType<Label>().Any(l => l.Text == status);

                    // The user swaps the two shortcuts, one after the other
                    focus.LostFocusOn(box);
                    focus.GotFocusOn(overlayBox);
                    Press(form, Keys.Control | Keys.Alt | Keys.Shift | Keys.F13);
                    Assert.True(overlayShows("Ctrl + Alt + Shift + F13 is already used by another app or by the other ClipTyper shortcut."));
                    focus.GotFocusOn(box);
                    Press(form, Keys.Control | Keys.Shift | Keys.F14);
                    Assert.True(showsStatus("Ctrl + Shift + F14 is available."));
                    Assert.True(overlayShows("Ctrl + Alt + Shift + F13 is available."));

                    // Switching the overlay shortcut off solves it too
                    focus.GotFocusOn(box);
                    Press(form, Keys.Control | Keys.Alt | Keys.Shift | Keys.F13);
                    Assert.True(showsStatus("Ctrl + Alt + Shift + F13 is already used by another app or by the other ClipTyper shortcut."));
                    overlayPage.Controls.OfType<CheckBox>().Single(c => c.Text.EndsWith("shortcut", StringComparison.Ordinal)).Checked = false;
                    Assert.True(showsStatus("Ctrl + Alt + Shift + F13 is available."));
                });
            }
            finally
            {
                SettingsManager.Current.CopyFrom(before);
            }
        }

        [Fact]
        public void Recorder_LeavesTheKeysToAnotherField_WhenThatIsClicked()
        {
            WithRecorder((form, box, focus, _) =>
            {
                string current = SettingsForm.FormatHotkey(
                    (GlobalHotkey.Modifiers)SettingsManager.Current.HotkeyModifiers, (Keys)SettingsManager.Current.HotkeyKey);

                focus.LostFocusOn(box);

                Assert.Equal(current, box.Text);
                Assert.False(Press(form, Keys.D7)); // reaches the field that has the focus now
            });
        }

        [Fact]
        public void Recorder_StartsAgain_WhenTheBoxIsClickedAfterEsc()
        {
            WithRecorder((form, box, focus, _) =>
            {
                Assert.True(Press(form, Keys.Escape));
                Assert.NotEqual("Press the new shortcut…", box.Text);

                focus.ClickOn(box); // it still has the focus: no new focus event

                Assert.Equal("Press the new shortcut…", box.Text);
            });
        }

        [Fact]
        public void Recorder_TakesTheShortcutThatClipTyperUsesItself()
        {
            WithRecorder((form, box, focus, showsStatus) =>
            {
                var mods = (GlobalHotkey.Modifiers)SettingsManager.Current.HotkeyModifiers;
                var key = (Keys)SettingsManager.Current.HotkeyKey;

                Assert.True(form.RecordRegisteredShortcut(mods, key));
                Assert.Equal(SettingsForm.FormatHotkey(mods, key), box.Text);

                // Not waiting any more: the shortcut does its normal work
                Assert.False(form.RecordRegisteredShortcut(mods, key));

                // The other ClipTyper shortcut is recognised instead of toggling the overlay
                focus.GotFocusOn(box);
                var toggleMods = (GlobalHotkey.Modifiers)SettingsManager.Current.OverlayToggleModifiers;
                var toggleKey = (Keys)SettingsManager.Current.OverlayToggleKey;
                Assert.True(form.RecordRegisteredShortcut(toggleMods, toggleKey));
                Assert.True(showsStatus($"{SettingsForm.FormatHotkey(toggleMods, toggleKey)} is already used by another app or by the other ClipTyper shortcut."));
            });
        }
    }
}
