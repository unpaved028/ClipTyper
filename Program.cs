using System;
using System.Threading;
using System.Windows.Forms;

namespace ClipTyper
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Crisp UI on scaled displays (125 %, 150 %, ...) instead of bitmap-stretched windows
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            // Before the first window: task dialogs need visual styles (Common Controls 6)
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (TypeCommand.IsRequested(args))
            {
                InstallExceptionHandlers();
                return TypeCommand.Run(args);
            }

            Mutex? singleInstance = SingleInstance.TryAcquire() ?? HandleSecondStart();
            if (singleInstance == null) return 0;

            InstallExceptionHandlers();

            try
            {
                // Before the first log line: the user may have switched the log off
                SettingsManager.Load();
                Logger.LogInfo("ClipTyper started.");
                Application.Run(new ClipTyperContext());
                Logger.LogInfo("ClipTyper stopped.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Fatal error in Application.Run", ex);
            }
            finally
            {
                singleInstance.ReleaseMutex();
                singleInstance.Dispose();
            }
            return 0;
        }

        private static void InstallExceptionHandlers()
        {
            // Set unhandled exception mode to catch UI thread exceptions
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                Logger.LogError("Unhandled AppDomain Exception", e.ExceptionObject as Exception);
            };

            Application.ThreadException += (s, e) =>
            {
                Logger.LogError("Unhandled Application Thread Exception", e.Exception);
                Dialogs.Show(
                    null,
                    TaskDialogIcon.Error,
                    "Something went wrong",
                    $"{e.Exception.Message}\n\nDetails were written to clip-typer.log (Settings > General > Open folder).");
            };
        }

        /// <summary>
        /// ClipTyper is running already. Returns the mutex if this process takes its place, otherwise null.
        /// </summary>
        private static Mutex? HandleSecondStart()
        {
            if (SingleInstance.HasMoreRightsThanRunningInstance())
            {
                if (!Dialogs.Confirm(null, SingleInstance.ReplaceQuestion())) return null;
                if (SingleInstance.ReplaceRunningInstance() is Mutex mutex) return mutex;
            }
            else if (SingleInstance.ShowSettingsOfRunningInstance())
            {
                return null;
            }

            Dialogs.Show(
                null,
                TaskDialogIcon.Information,
                "ClipTyper is already running",
                "Look for the ClipTyper icon in the notification area of the taskbar. Double-click it for settings, or right-click it for the menu.");
            return null;
        }
    }
}
