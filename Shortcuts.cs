using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// ClipTyper's global shortcuts: one types the clipboard, the other one shows and hides the overlay
    /// and can be switched off.
    /// </summary>
    internal sealed class Shortcuts : IDisposable
    {
        public const int TypeClipboardId = 1;
        public const int ToggleOverlayId = 2;

        public GlobalHotkey TypeClipboard { get; }
        public GlobalHotkey ToggleOverlay { get; }

        /// <summary>Registers what the settings say; <see cref="GlobalHotkey.IsRegistered"/> tells whether it worked.</summary>
        public Shortcuts(IntPtr window, AppSettings settings)
        {
            TypeClipboard = new GlobalHotkey(window, TypeClipboardId);
            ToggleOverlay = new GlobalHotkey(window, ToggleOverlayId);
            Register(settings);
        }

        /// <summary>True when ClipTyper itself has registered this shortcut.</summary>
        public bool Holds(GlobalHotkey.Modifiers modifiers, Keys key) =>
            TypeClipboard.Holds(modifiers, key) || ToggleOverlay.Holds(modifiers, key);

        /// <summary>
        /// Switches to the shortcuts in <paramref name="wanted"/>. One that Windows refuses keeps its value
        /// from <paramref name="current"/>, which is put back into <paramref name="wanted"/>.
        /// </summary>
        /// <returns>What to tell the user about the refused ones.</returns>
        public IReadOnlyList<(string Heading, string Text)> Change(AppSettings wanted, AppSettings current)
        {
            var messages = new List<(string, string)>();

            Register(wanted);
            bool typeRefused = !TypeClipboard.IsRegistered;
            bool overlayRefused = wanted.OverlayToggleEnabled && !ToggleOverlay.IsRegistered;
            if (!typeRefused && !overlayRefused) return messages;

            string typeName = NameOfTypeClipboard(wanted);
            string overlayName = NameOfToggleOverlay(wanted);
            bool wereTheSame = AreTheSame(wanted);
            if (typeRefused) KeepTypeClipboard();
            if (overlayRefused) KeepToggleOverlay();

            // The one that is kept may be what the other one was changed to
            bool keepBoth = AreTheSame(wanted);
            if (keepBoth)
            {
                KeepTypeClipboard();
                KeepToggleOverlay();
            }
            Register(wanted);

            if (typeRefused)
            {
                messages.Add(("The hotkey could not be registered",
                    $"{typeName} is probably used by another application.{WhatIsActive(TypeClipboard)}"));
            }
            if (overlayRefused)
            {
                messages.Add(("The overlay shortcut could not be registered",
                    (wereTheSame ? $"{overlayName} already types the clipboard." : $"{overlayName} is probably used by another application.") +
                    WhatIsActive(ToggleOverlay)));
            }
            return messages;

            void KeepTypeClipboard()
            {
                wanted.HotkeyModifiers = current.HotkeyModifiers;
                wanted.HotkeyKey = current.HotkeyKey;
            }

            void KeepToggleOverlay()
            {
                wanted.OverlayToggleEnabled = current.OverlayToggleEnabled;
                wanted.OverlayToggleModifiers = current.OverlayToggleModifiers;
                wanted.OverlayToggleKey = current.OverlayToggleKey;
            }

            string WhatIsActive(GlobalHotkey hotkey) =>
                keepBoth ? " Both shortcuts stay as they were."
                : hotkey.IsRegistered ? " The previous one is still active."
                : "";
        }

        /// <summary>Both are released first: they may have been swapped.</summary>
        private void Register(AppSettings settings)
        {
            TypeClipboard.Unregister();
            ToggleOverlay.Unregister();
            TypeClipboard.Register((GlobalHotkey.Modifiers)settings.HotkeyModifiers, (Keys)settings.HotkeyKey);
            if (settings.OverlayToggleEnabled)
            {
                ToggleOverlay.Register((GlobalHotkey.Modifiers)settings.OverlayToggleModifiers, (Keys)settings.OverlayToggleKey);
            }
        }

        private static bool AreTheSame(AppSettings settings) =>
            settings.OverlayToggleEnabled &&
            settings.HotkeyModifiers == settings.OverlayToggleModifiers &&
            settings.HotkeyKey == settings.OverlayToggleKey;

        public static string NameOfTypeClipboard(AppSettings settings) =>
            SettingsForm.FormatHotkey((GlobalHotkey.Modifiers)settings.HotkeyModifiers, (Keys)settings.HotkeyKey);

        public static string NameOfToggleOverlay(AppSettings settings) =>
            SettingsForm.FormatHotkey((GlobalHotkey.Modifiers)settings.OverlayToggleModifiers, (Keys)settings.OverlayToggleKey);

        public void Dispose()
        {
            TypeClipboard.Dispose();
            ToggleOverlay.Dispose();
        }
    }
}
