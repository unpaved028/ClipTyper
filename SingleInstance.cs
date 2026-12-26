using System;
using System.Threading;

namespace ClipTyper
{
    /// <summary>
    /// Only one ClipTyper runs per Windows session. A second start does not open another one: it asks
    /// the running ClipTyper to show its settings.
    /// </summary>
    internal static class SingleInstance
    {
        // Setup checks the same name (setup.iss, ClipTyperMutex)
        private const string MutexName = @"Local\ClipTyper_SingleInstance_Mutex";

        /// <summary>Title of the hidden window that receives <see cref="ShowSettingsMessage"/>.</summary>
        public const string MessageWindowTitle = "ClipTyper message window";

        /// <summary>System-wide message number behind "ClipTyper.ShowSettings"; 0 if Windows has none left.</summary>
        public static int ShowSettingsMessage { get; } = (int)NativeMethods.RegisterWindowMessageW("ClipTyper.ShowSettings");

        /// <summary>
        /// Returns the mutex that marks this process as the running ClipTyper, or null when there
        /// already is one.
        /// </summary>
        public static Mutex? TryAcquire()
        {
            try
            {
                var mutex = new Mutex(true, MutexName, out bool createdNew);
                if (createdNew) return mutex;
                mutex.Dispose();
            }
            catch (UnauthorizedAccessException)
            {
                // The running ClipTyper was started as administrator and this one was not
            }
            return null;
        }

        /// <summary>
        /// Asks the running ClipTyper to open its settings. Returns false when it cannot be reached:
        /// an older version, one that runs as administrator, or one that is just starting.
        /// </summary>
        public static bool ShowSettingsOfRunningInstance(string windowTitle = MessageWindowTitle)
        {
            IntPtr window = NativeMethods.FindWindowW(null, windowTitle);
            if (window == IntPtr.Zero || ShowSettingsMessage == 0) return false;

            // The user has just started this process, so it may pass on the right to come to the front
            _ = NativeMethods.GetWindowThreadProcessId(window, out uint processId);
            _ = NativeMethods.AllowSetForegroundWindow(processId);

            return NativeMethods.PostMessageW(window, (uint)ShowSettingsMessage, IntPtr.Zero, IntPtr.Zero);
        }
    }
}
