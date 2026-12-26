using System;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// The messages that ask ClipTyper to end, handled in one place for the windows that live as long
    /// as the app (hidden message window and overlay). They come from Windows on sign-out and shutdown,
    /// from Setup before it replaces the EXE, and from tools such as taskkill.
    /// </summary>
    internal static class ShutdownMessages
    {
        internal const int WM_CLOSE = 0x0010;
        internal const int WM_QUERYENDSESSION = 0x0011;
        internal const int WM_ENDSESSION = 0x0016;

        /// <summary>
        /// Calls <paramref name="requestExit"/> when ClipTyper has to end. Returns true when the message
        /// is answered; the window must not pass it on then, because the default handling closes it.
        /// </summary>
        public static bool Handle(ref Message m, Action requestExit)
        {
            switch (m.Msg)
            {
                case WM_QUERYENDSESSION:
                    // Only a question: another program can still cancel the sign-out, so keep running
                    m.Result = (IntPtr)1;
                    return true;

                case WM_ENDSESSION:
                    if (m.WParam != IntPtr.Zero) // zero: the sign-out was cancelled
                    {
                        requestExit();
                    }
                    m.Result = IntPtr.Zero;
                    return true;

                case WM_CLOSE:
                    requestExit();
                    m.Result = IntPtr.Zero;
                    return true;

                default:
                    return false;
            }
        }
    }
}
