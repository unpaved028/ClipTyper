using System;
using System.Threading;

namespace ClipTyper
{
    /// <summary>
    /// Only one ClipTyper runs per Windows session. A second start does not open another one: it asks
    /// the running ClipTyper to show its settings, or takes its place if it was started as administrator.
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
        /// True when this process was started as administrator and the running ClipTyper was not, so only
        /// this one could type into administrator windows. Windows does not say it for a process of
        /// another user; then the running one counts as a normal one.
        /// </summary>
        public static bool HasMoreRightsThanRunningInstance(string windowTitle = MessageWindowTitle)
        {
            if (!Environment.IsPrivilegedProcess) return false;

            IntPtr window = NativeMethods.FindWindowW(null, windowTitle);
            if (window == IntPtr.Zero) return false;
            _ = NativeMethods.GetWindowThreadProcessId(window, out uint processId);
            return NativeMethods.IsProcessElevated(processId) != true;
        }

        public static ConfirmationRequest ReplaceQuestion() => new(
            Caption: "ClipTyper",
            Heading: "Restart ClipTyper as administrator?",
            Text: "ClipTyper is already running, but without administrator rights. Windows does not let it type into " +
                  "administrator windows that way.",
            ConfirmButtonText: "Restart",
            IsWarning: false);

        /// <summary>
        /// Asks the running ClipTyper to end and takes its place. Returns null when it has not ended in time.
        /// </summary>
        public static Mutex? ReplaceRunningInstance(string windowTitle = MessageWindowTitle, int timeoutMs = 5000)
        {
            IntPtr window = NativeMethods.FindWindowW(null, windowTitle);
            if (window != IntPtr.Zero)
            {
                _ = NativeMethods.PostMessageW(window, ShutdownMessages.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }

            long giveUpAt = Environment.TickCount64 + timeoutMs;
            while (true)
            {
                if (TryAcquire() is Mutex mutex) return mutex;
                if (Environment.TickCount64 >= giveUpAt) return null;
                Thread.Sleep(100);
            }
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
