using System;
using System.Globalization;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// Names of keys as they are printed on a keyboard: "5" instead of "D5", "Page Down" instead of
    /// "Next", and for keys that differ between keyboards the character of the current layout.
    /// </summary>
    internal static class KeyNames
    {
        private const uint MAPVK_VK_TO_CHAR = 2;

        public static string Get(Keys key) => Get(key, k => NativeMethods.MapVirtualKeyW((uint)k, MAPVK_VK_TO_CHAR));

        /// <param name="mapToCharacter">
        /// The unshifted character of a key on the current layout (0 = none; the top bit marks a dead key).
        /// </param>
        internal static string Get(Keys key, Func<Keys, uint> mapToCharacter)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
            {
                return ((char)('0' + (key - Keys.D0))).ToString();
            }
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            {
                return "Num " + (char)('0' + (key - Keys.NumPad0));
            }

            switch (key)
            {
                case Keys.Add: return "Num +";
                case Keys.Subtract: return "Num -";
                case Keys.Multiply: return "Num *";
                case Keys.Divide: return "Num /";
                case Keys.Decimal: return "Num Decimal";
                case Keys.PageUp: return "Page Up";
                case Keys.PageDown: return "Page Down";
                case Keys.Enter: return "Enter";
                case Keys.Back: return "Backspace";
                case Keys.Escape: return "Esc";
                case Keys.PrintScreen: return "Print Screen";
                case Keys.CapsLock: return "Caps Lock";
                case Keys.Scroll: return "Scroll Lock";
                case Keys.NumLock: return "Num Lock";
                case Keys.Apps: return "Menu key";
                case Keys.Cancel: return "Break"; // Ctrl+Pause
            }

            if (IsLayoutKey(key))
            {
                char character = (char)(mapToCharacter(key) & 0xFFFF);
                if (character > ' ' && !char.IsControl(character))
                {
                    return char.ToUpper(character, CultureInfo.InvariantCulture).ToString();
                }
            }
            return key.ToString();
        }

        /// <summary>Keys whose character depends on the keyboard layout (ö, ü, comma, &lt; ...).</summary>
        internal static bool IsLayoutKey(Keys key) =>
            (key >= Keys.OemSemicolon && key <= Keys.Oemtilde) ||       // VK 0xBA-0xC0
            (key >= Keys.OemOpenBrackets && key <= Keys.Oem8) ||        // VK 0xDB-0xDF
            key == Keys.OemBackslash;                                   // VK 0xE2
    }
}
