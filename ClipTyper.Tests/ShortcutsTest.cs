using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>Changing ClipTyper's two global shortcuts, with real registrations in Windows.</summary>
    public class ShortcutsTest
    {
        // Together with keys that hardly any keyboard has, these are free on every PC
        private const GlobalHotkey.Modifiers AllModifiers =
            GlobalHotkey.Modifiers.Control | GlobalHotkey.Modifiers.Alt | GlobalHotkey.Modifiers.Shift | GlobalHotkey.Modifiers.Win;

        private static AppSettings Settings(Keys type, Keys overlay, bool overlayEnabled = true) => new()
        {
            HotkeyModifiers = (int)AllModifiers,
            HotkeyKey = (int)type,
            OverlayToggleModifiers = (int)AllModifiers,
            OverlayToggleKey = (int)overlay,
            OverlayToggleEnabled = overlayEnabled
        };

        /// <summary>Changes the shortcuts while another program holds one of its own.</summary>
        private static void Change(AppSettings current, AppSettings wanted, Keys takenByAnotherProgram, string[] expectedTexts)
        {
            StaThread.Run(() =>
            {
                using var window = new Form();
                using var otherWindow = new Form();
                using var other = new GlobalHotkey(otherWindow.Handle, 1);
                Assert.True(other.Register(AllModifiers, takenByAnotherProgram));
                using var shortcuts = new Shortcuts(window.Handle, current);

                var messages = shortcuts.Change(wanted, current);

                Assert.Equal(expectedTexts.Length, messages.Count);
                foreach (var (expected, message) in expectedTexts.Zip(messages))
                {
                    Assert.EndsWith(expected, message.Text, StringComparison.Ordinal);
                }
                // What is registered is what will be stored
                Assert.Equal((Keys)wanted.HotkeyKey != takenByAnotherProgram,
                    shortcuts.TypeClipboard.Holds(AllModifiers, (Keys)wanted.HotkeyKey));
                Assert.Equal(wanted.OverlayToggleEnabled,
                    shortcuts.ToggleOverlay.Holds(AllModifiers, (Keys)wanted.OverlayToggleKey));
            });
        }

        [Fact]
        public void Swapped_BothAreAccepted()
        {
            var wanted = Settings(Keys.F14, Keys.F13);
            Change(Settings(Keys.F13, Keys.F14), wanted, Keys.F15, expectedTexts: []);
            Assert.Equal(((int)Keys.F14, (int)Keys.F13), (wanted.HotkeyKey, wanted.OverlayToggleKey));
        }

        [Fact]
        public void SwitchedOff_TheOverlayShortcutIsReleased()
        {
            var wanted = Settings(Keys.F14, Keys.F14, overlayEnabled: false);
            Change(Settings(Keys.F13, Keys.F14), wanted, Keys.F15, expectedTexts: []);
            Assert.Equal((int)Keys.F14, wanted.HotkeyKey);
        }

        [Fact]
        public void TakenHotkey_KeepsTheOldOne_AndTheOtherShortcutStillChanges()
        {
            var wanted = Settings(Keys.F15, Keys.F16);
            Change(Settings(Keys.F13, Keys.F14), wanted, Keys.F15,
                ["F15 is probably used by another application. The previous one is still active."]);
            Assert.Equal(((int)Keys.F13, (int)Keys.F16), (wanted.HotkeyKey, wanted.OverlayToggleKey));
        }

        [Fact]
        public void TakenOverlayShortcut_ThatWasOffBefore_StaysOff()
        {
            var wanted = Settings(Keys.F13, Keys.F15);
            Change(Settings(Keys.F13, Keys.F14, overlayEnabled: false), wanted, Keys.F15,
                ["F15 is probably used by another application."]);
            Assert.False(wanted.OverlayToggleEnabled);
            Assert.Equal((int)Keys.F14, wanted.OverlayToggleKey);
        }

        [Fact]
        public void SameShortcutForBoth_IsNotStored()
        {
            var wanted = Settings(Keys.F16, Keys.F16);
            Change(Settings(Keys.F13, Keys.F14), wanted, Keys.F15,
                ["F16 already types the clipboard. The previous one is still active."]);
            Assert.Equal(((int)Keys.F16, (int)Keys.F14), (wanted.HotkeyKey, wanted.OverlayToggleKey));
        }

        [Theory]
        [InlineData(Keys.F15, Keys.F13)]
        [InlineData(Keys.F14, Keys.F15)]
        public void KeptShortcutThatTheOtherOneWasChangedTo_KeepsBoth(Keys type, Keys overlay)
        {
            var wanted = Settings(type, overlay);
            Change(Settings(Keys.F13, Keys.F14), wanted, Keys.F15,
                ["F15 is probably used by another application. Both shortcuts stay as they were."]);
            Assert.Equal(((int)Keys.F13, (int)Keys.F14), (wanted.HotkeyKey, wanted.OverlayToggleKey));
        }

        [Fact]
        public void HotkeyTakenSinceTheStart_DoesNotStandInTheWayOfTheOverlayShortcut()
        {
            var wanted = Settings(Keys.F15, Keys.F16);
            Change(Settings(Keys.F15, Keys.F14), wanted, Keys.F15,
                ["F15 is probably used by another application."]);
            Assert.Equal(((int)Keys.F15, (int)Keys.F16), (wanted.HotkeyKey, wanted.OverlayToggleKey));
        }
    }
}
