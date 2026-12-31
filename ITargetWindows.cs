using System;

namespace ClipTyper
{
    /// <summary>
    /// What a typing run needs to know about the windows on the screen. Tests replace it, so that they
    /// do not depend on the window that happens to be active.
    /// </summary>
    public interface ITargetWindows
    {
        /// <summary>The window the user works in; zero when none is active.</summary>
        IntPtr GetForegroundWindow();

        /// <summary>Settings, About, a question or a menu of ClipTyper: never a place to type into.</summary>
        bool IsOwnWindow(IntPtr hWnd);

        /// <summary>True when Windows does not let ClipTyper type into this window (it runs as administrator).</summary>
        bool IsInputBlocked(IntPtr hWnd);

        /// <summary>Tries to make the window the active one again.</summary>
        void BringToFront(IntPtr hWnd);

        /// <summary>Name of the program for the log, or null if it cannot be read.</summary>
        string? GetProcessName(IntPtr hWnd);
    }

    /// <summary>
    /// Default Windows API implementation calling <see cref="NativeMethods"/>.
    /// </summary>
    public class WindowsTargetWindows : ITargetWindows
    {
        public IntPtr GetForegroundWindow() => NativeMethods.GetForegroundWindow();

        public bool IsOwnWindow(IntPtr hWnd) => NativeMethods.IsOwnWindow(hWnd);

        public bool IsInputBlocked(IntPtr hWnd) => NativeMethods.IsTargetWindowElevated(hWnd);

        public void BringToFront(IntPtr hWnd) => NativeMethods.ForceForegroundWindow(hWnd);

        public string? GetProcessName(IntPtr hWnd) => NativeMethods.TryGetProcessName(hWnd);
    }
}
