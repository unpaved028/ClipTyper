using System;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// Shortcuts that Windows lets ClipTyper take although they already have a purpose elsewhere. A
    /// global shortcut wins over every program, so the recorder says what stops working. Saving is
    /// still allowed: whoever does not use Office loses nothing with Ctrl+Alt+V.
    /// </summary>
    internal static class HotkeyConflicts
    {
        private const GlobalHotkey.Modifiers Ctrl = GlobalHotkey.Modifiers.Control;
        private const GlobalHotkey.Modifiers Alt = GlobalHotkey.Modifiers.Alt;
        private const GlobalHotkey.Modifiers Shift = GlobalHotkey.Modifiers.Shift;

        // Shortcuts as documented by Microsoft for Office, Edge and Windows
        private static readonly (GlobalHotkey.Modifiers Mods, Keys Key, string Text)[] Known =
        {
            (Ctrl | Alt, Keys.V, "Microsoft Office uses it for a paste command."),
            (Ctrl | Shift, Keys.V, "Word and Edge use it to paste without formatting."),
            (Ctrl | Shift, Keys.C, "PowerPoint uses it to copy formatting."),
            (Ctrl | Shift, Keys.T, "Edge uses it to reopen a closed tab."),
            (Ctrl | Shift, Keys.N, "Edge uses it for a new InPrivate window."),
            (Ctrl, Keys.Insert, "Windows also uses it to copy."),
            (Shift, Keys.Insert, "Windows also uses it to paste."),
            (Shift, Keys.Delete, "Windows also uses it to delete files for good."),
        };

        /// <summary>
        /// What the shortcut takes away, as the end of a sentence that starts with "Available, but", or
        /// null when nothing is known.
        /// </summary>
        /// <param name="mods">Modifiers of the shortcut.</param>
        /// <param name="key">Key of the shortcut.</param>
        /// <param name="altGrCharacter">
        /// The character that AltGr plus this key types on the current keyboard (the second argument
        /// says whether Shift is held as well), or null. Windows treats AltGr as Ctrl+Alt.
        /// </param>
        public static string? Find(GlobalHotkey.Modifiers mods, Keys key, Func<Keys, bool, string?> altGrCharacter)
        {
            if ((mods & ~Shift) == (Ctrl | Alt))
            {
                bool shift = mods.HasFlag(Shift);
                string? character = altGrCharacter(key, shift);
                if (character != null)
                {
                    return $"{(shift ? "Shift + " : "")}AltGr + {KeyNames.Get(key)} no longer types {character} then.";
                }
            }

            foreach (var known in Known)
            {
                if (mods == known.Mods && key == known.Key) return known.Text;
            }

            if (mods == Shift && IsTextKey(key))
            {
                return "you need it for normal typing.";
            }
            if (mods == Ctrl && IsTextKey(key))
            {
                return "many programs use it for a command of their own.";
            }
            return null;
        }

        private static bool IsTextKey(Keys key) =>
            (key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9) ||
            key == Keys.Space || KeyNames.IsLayoutKey(key);
    }
}
