using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClipTyper
{
    public class GlobalHotkey : IDisposable
    {
        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public const int WM_HOTKEY = 0x0312;

        /// <summary>Holding the hotkey down must not start a second typing run. Never stored in the settings.</summary>
        private const uint MOD_NOREPEAT = 0x4000;

        [Flags]
        public enum Modifiers
        {
            None = 0x0000,
            Alt = 0x0001,
            Control = 0x0002,
            Shift = 0x0004,
            Win = 0x0008
        }

        private readonly IntPtr _hWnd;
        private readonly int _id;
        private bool _isRegistered;

        /// <summary>
        /// Gets whether the hotkey is currently registered with the operating system.
        /// </summary>
        public bool IsRegistered => _isRegistered;

        /// <summary>
        /// The currently registered modifier combination.
        /// </summary>
        public Modifiers CurrentModifier { get; private set; }

        /// <summary>
        /// The currently registered key.
        /// </summary>
        public Keys CurrentKey { get; private set; }

        /// <param name="hWnd">Window that receives <see cref="WM_HOTKEY"/>.</param>
        /// <param name="id">Identifies the hotkey in that message.</param>
        public GlobalHotkey(IntPtr hWnd, int id)
        {
            _hWnd = hWnd;
            _id = id;
        }

        /// <summary>True when this hotkey is registered with exactly this combination.</summary>
        public bool Holds(Modifiers modifier, Keys key) =>
            _isRegistered && CurrentModifier == modifier && CurrentKey == key;

        /// <summary>Returns false when Windows refuses the combination, usually because another program has it.</summary>
        public bool Register(Modifiers modifier, Keys key)
        {
            _isRegistered = RegisterHotKey(_hWnd, _id, (uint)modifier | MOD_NOREPEAT, (uint)key);
            if (_isRegistered)
            {
                CurrentModifier = modifier;
                CurrentKey = key;
            }
            return _isRegistered;
        }

        public void Unregister()
        {
            if (_isRegistered)
            {
                UnregisterHotKey(_hWnd, _id);
                _isRegistered = false;
            }
        }

        public void Dispose()
        {
            Unregister();
            GC.SuppressFinalize(this);
        }

        ~GlobalHotkey()
        {
            Unregister();
        }
    }
}
