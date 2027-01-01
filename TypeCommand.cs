using System;
using System.Linq;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// "ClipTyper.exe --type" types the text from standard input, for example a password from the command
    /// line tool of a password manager. It runs in a process of its own beside the ClipTyper in the tray:
    /// that one offers no interface other programs could use, and the text never leaves this process.
    /// </summary>
    internal static class TypeCommand
    {
        public const string Argument = "--type";

        public const int ExitTyped = 0;
        public const int ExitNotTyped = 1;  // cancelled, stopped, no usable text or target
        public const int ExitNotAllowed = 2; // switched off, or called in the wrong way

        private const string Example = "op read \"op://Vault/Server/password\" | ClipTyper.exe --type";

        public static bool IsRequested(string[] args) =>
            args.Any(a => string.Equals(a, Argument, StringComparison.OrdinalIgnoreCase));

        /// <summary>Why the command does not run, or null if it may.</summary>
        internal static (string Heading, string Text)? FindObstacle(string[] args, AppSettings settings, bool isInputRedirected)
        {
            if (!settings.AllowTypeCommand)
            {
                return ("The --type command is switched off",
                    "Another program wants to hand over text for typing. If that was you, turn it on in " +
                    "ClipTyper under Settings > Credentials and try again.");
            }
            if (args.Length != 1)
            {
                // Never repeat or log the arguments: one of them may be a password
                return ("--type takes no other arguments",
                    "Other programs can see the arguments of a command, so never put a password there. " +
                    $"Pass the text through a pipe instead:\n\n{Example}");
            }
            if (!isInputRedirected)
            {
                return ("No text was handed over", $"Pass the text through a pipe:\n\n{Example}");
            }
            return null;
        }

        /// <summary>Runs the command and returns the exit code.</summary>
        public static int Run(string[] args)
        {
            SettingsManager.Load(readOnly: true); // the file belongs to the ClipTyper in the tray
            var settings = SettingsManager.Current;
            Theme.Apply(settings.Theme);
            settings.CredentialAutoClearClipboard = false; // the text does not come from there

            if (FindObstacle(args, settings, Console.IsInputRedirected) is var (heading, text))
            {
                Logger.LogWarning($"Type command refused: {heading}.");
                ShowProblem(heading, text);
                return ExitNotAllowed;
            }

            Logger.LogInfo("Type command started.");
            using var form = new TypeCommandForm(Console.OpenStandardInput());
            Application.Run(form);
            if (form.Problem != null)
            {
                Logger.LogWarning($"Type command: {form.Problem}");
                ShowProblem("Nothing was typed", form.Problem);
            }
            return form.Typed ? ExitTyped : ExitNotTyped;
        }

        private static void ShowProblem(string heading, string text)
        {
            using var owner = Dialogs.CreateTopMostOwner();
            Dialogs.Show(owner, TaskDialogIcon.Warning, heading, text);
        }
    }

    /// <summary>
    /// Finds the window the text is for. When the command starts, the window in front is the one it was
    /// started from, usually a terminal. It only counts once the user has been in another window.
    /// </summary>
    internal sealed class TargetPicker
    {
        private readonly IntPtr _startWindow;
        private bool _hasLeftStartWindow;

        public TargetPicker(IntPtr startWindow)
        {
            _startWindow = startWindow;
        }

        /// <summary>The chosen window; zero while there is none.</summary>
        public IntPtr Target { get; private set; }

        /// <param name="foreground">The active window right now.</param>
        /// <param name="isOwn">It belongs to ClipTyper. Then the target stays as it is.</param>
        public void Update(IntPtr foreground, bool isOwn)
        {
            if (foreground == IntPtr.Zero || isOwn) return;
            if (foreground != _startWindow) _hasLeftStartWindow = true;
            if (_hasLeftStartWindow) Target = foreground;
        }
    }
}
