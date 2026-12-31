using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClipTyper
{
    /// <summary>
    /// Abstraction for clipboard operations, allowing test isolation without touching the OS clipboard.
    /// </summary>
    public interface IClipboardReader
    {
        /// <summary>
        /// Reads the plain text. Returns false when the clipboard could not be read, usually because
        /// another program holds it open. A clipboard without text is an empty text, not a failure.
        /// </summary>
        bool TryReadText(out string text);

        /// <summary>
        /// Empties the clipboard. Returns false when that did not work, usually because another program
        /// holds it open.
        /// </summary>
        bool TryClear();
    }

    /// <summary>
    /// The Windows clipboard. It is called directly because Windows Forms does not tell a clipboard that
    /// is in use from an empty one in every case, and throws an exception in the others.
    /// </summary>
    public class WindowsClipboardReader : IClipboardReader
    {
        private const uint CF_UNICODETEXT = 13;

        // Clipboard managers and remote sessions open the clipboard after every change, but only briefly
        private const int OpenTimeoutMs = 2000;
        private const int OpenRetryMs = 50;

        // Text is often only delivered when somebody asks for it, and that program may not respond
        private const int AnswerTimeoutMs = 5000;

        /// <summary>
        /// Formatted content (RTF, HTML) is never read. Windows converts ANSI text to Unicode by itself.
        /// </summary>
        public bool TryReadText(out string text)
        {
            string? content = null;
            bool done = WithOpenClipboard(() => (content = ReadUnicodeText()) != null);
            text = done ? content! : string.Empty;
            return done;
        }

        public bool TryClear() => WithOpenClipboard(EmptyClipboard);

        /// <summary>Null when a text is there, but the program that offers it does not deliver it.</summary>
        private static string? ReadUnicodeText()
        {
            if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return string.Empty;

            IntPtr data = GetClipboardData(CF_UNICODETEXT);
            IntPtr characters = data == IntPtr.Zero ? IntPtr.Zero : GlobalLock(data);
            if (characters == IntPtr.Zero) return null;
            try
            {
                // The memory is often larger than the text, which ends at the first null character
                string text = Marshal.PtrToStringUni(characters, (int)(GlobalSize(data) / sizeof(char)));
                int end = text.IndexOf('\0');
                return end < 0 ? text : text[..end];
            }
            finally
            {
                GlobalUnlock(data);
            }
        }

        /// <summary>
        /// Opens the clipboard, runs the action and closes it again. All of it on a thread of its own:
        /// the clipboard belongs to the thread that opened it, and a program that does not respond must
        /// not block ClipTyper. Returns what the action returns, or false when it was not possible.
        /// </summary>
        private static bool WithOpenClipboard(Func<bool> action)
        {
            bool succeeded = false;
            var thread = new Thread(() =>
            {
                try
                {
                    if (!WaitUntilOpened()) return;
                    try
                    {
                        succeeded = action();
                    }
                    finally
                    {
                        CloseClipboard();
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("Clipboard access failed", ex);
                }
            })
            {
                IsBackground = true
            };
            thread.Start();
            return thread.Join(AnswerTimeoutMs) && succeeded;
        }

        private static bool WaitUntilOpened()
        {
            long giveUpAt = Environment.TickCount64 + OpenTimeoutMs;
            while (!OpenClipboard(IntPtr.Zero))
            {
                if (Environment.TickCount64 >= giveUpAt) return false;
                Thread.Sleep(OpenRetryMs);
            }
            return true;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll")]
        private static extern IntPtr GetClipboardData(uint format);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GlobalLock(IntPtr memory);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalUnlock(IntPtr memory);

        [DllImport("kernel32.dll")]
        private static extern nuint GlobalSize(IntPtr memory);
    }
}
