using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace ClipTyper
{
    /// <summary>
    /// What this copy of ClipTyper does with its entries in Windows when it starts.
    /// </summary>
    /// <param name="AskFirst">Ask the user; nothing is added until there is an answer.</param>
    /// <param name="Shortcut">Create the Start menu shortcut, or let it point to this EXE.</param>
    /// <param name="AutoStart">Write (true) or remove (false) the autostart entry; null leaves it alone.</param>
    internal readonly record struct StartupEntries(bool AskFirst, bool Shortcut, bool? AutoStart);

    /// <summary>
    /// ClipTyper's entries in Windows: Start menu shortcut and autostart (HKCU\...\Run).
    /// Setup's copy keeps them up to date, the portable versions never add any, and the plain
    /// ClipTyper.exe that somebody has just downloaded asks once.
    /// All operations are user-space only — no admin required.
    /// </summary>
    public static class InstallHelper
    {
        private const string AppName = "ClipTyper";
        private const string AutostartRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        // Written by Setup: AppId from setup.iss plus "_is1"
        private const string UninstallRegKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8B8EE0F4-FE28-44A7-8E3B-2A0CE67BCBEF}_is1";

        private static readonly string ExePath =
            Environment.ProcessPath
            ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName
            ?? Path.Combine(AppContext.BaseDirectory, "ClipTyper.exe");

        private static readonly string ShortcutPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs",
            $"{AppName}.lnk");

        // ── What this copy may add ──────────────────────────────────

        /// <summary>True when this EXE is the one that Setup (also via WinGet or Chocolatey) installed.</summary>
        public static bool IsSetupCopy { get; } = IsInFolder(ExePath, GetSetupFolder());

        internal static StartupEntries DecideStartupEntries(AppSettings settings)
        {
            string? setupFolder = GetSetupFolder();
            return DecideStartupEntries(
                SettingsManager.IsPortable,
                IsSetupCopy,
                setupCopyElsewhere: !IsSetupCopy && setupFolder != null && File.Exists(Path.Combine(setupFolder, $"{AppName}.exe")),
                entriesPointHere: IsAutoStartPointingHere() || IsShortcutPointingHere(),
                settings.StartupEntriesAllowed,
                settings.AutoStartEnabled);
        }

        /// <param name="isPortable">Portable or Slim version.</param>
        /// <param name="isSetupCopy">This EXE was installed by Setup.</param>
        /// <param name="setupCopyElsewhere">Another EXE was installed by Setup: the entries belong to that one.</param>
        /// <param name="entriesPointHere">An entry for this EXE exists already (versions before v1.8.2 did not ask).</param>
        /// <param name="answer">What the user answered earlier; null = not asked yet.</param>
        /// <param name="autoStartEnabled">Setting "Start ClipTyper with Windows".</param>
        internal static StartupEntries DecideStartupEntries(
            bool isPortable,
            bool isSetupCopy,
            bool setupCopyElsewhere,
            bool entriesPointHere,
            bool? answer,
            bool autoStartEnabled)
        {
            var nothing = new StartupEntries(AskFirst: false, Shortcut: false, AutoStart: null);
            var both = new StartupEntries(AskFirst: false, Shortcut: true, AutoStart: autoStartEnabled);

            if (isPortable) return nothing;
            if (isSetupCopy) return both;
            if (setupCopyElsewhere) return nothing;

            return answer switch
            {
                true => both,
                // "No" also switched the setting off. If it is on, the user has turned it on in Settings since.
                false => autoStartEnabled ? nothing with { AutoStart = true } : nothing,
                null => entriesPointHere ? both : nothing with { AskFirst = true }
            };
        }

        internal static void Apply(StartupEntries entries)
        {
            if (entries.Shortcut)
            {
                EnsureShortcut();
            }
            if (entries.AutoStart is bool enabled)
            {
                SetAutoStart(enabled);
            }
        }

        /// <summary>The one-time question of the plain ClipTyper.exe.</summary>
        internal static ConfirmationRequest StartupQuestion() => new(
            Caption: AppName,
            Heading: "Start ClipTyper with Windows?",
            Text: "ClipTyper can add itself to the Start menu and start when you sign in. It would run from here:\n\n" +
                  $"{ExePath}\n\n" +
                  "If you choose Yes, leave the file in this folder. You can change the automatic start at any time in Settings > General.",
            ConfirmButtonText: "Yes",
            CancelButtonText: "No",
            IsWarning: false);

        /// <summary>The folder Setup installed ClipTyper to for this user, or null.</summary>
        private static string? GetSetupFolder()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallRegKey);
                return key?.GetValue("InstallLocation") as string;
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not read the installation folder: {ex.Message}");
                return null;
            }
        }

        internal static bool IsInFolder(string filePath, string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return false;
            try
            {
                string actual = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? "";
                string expected = Path.GetFullPath(folder.Trim().Trim('"'));
                return string.Equals(
                    Path.TrimEndingDirectorySeparator(actual),
                    Path.TrimEndingDirectorySeparator(expected),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return false;
            }
        }

        // ── Start Menu Shortcut ─────────────────────────────────────

        /// <summary>
        /// Creates or updates the Start Menu shortcut if it doesn't exist
        /// or points to a different EXE path (e.g., after winget update).
        /// </summary>
        public static void EnsureShortcut()
        {
            try
            {
                if (IsShortcutPointingHere())
                {
                    return; // Already up to date
                }

                CreateShortcut(ShortcutPath, ExePath);
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Failed to create Start Menu shortcut: {ex.Message}");
            }
        }

        private static bool IsShortcutPointingHere() =>
            File.Exists(ShortcutPath) &&
            string.Equals(ReadShortcutTarget(ShortcutPath), ExePath, StringComparison.OrdinalIgnoreCase);

        // ── Autostart ───────────────────────────────────────────────

        /// <summary>
        /// Sets or removes the autostart registry entry based on the enabled flag.
        /// Uses HKCU (user-level, no admin required).
        /// </summary>
        public static void SetAutoStart(bool enabled)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AutostartRegKey, writable: true);
                if (key == null) return;

                if (enabled)
                {
                    key.SetValue(AppName, $"\"{ExePath}\"");
                }
                else
                {
                    key.DeleteValue(AppName, throwOnMissingValue: false);
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Failed to set autostart: {ex.Message}");
            }
        }

        /// <summary>True when Windows starts this EXE at the sign-in.</summary>
        internal static bool IsAutoStartPointingHere()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(AutostartRegKey);
                return key?.GetValue(AppName) is string command &&
                       string.Equals(command.Trim().Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not read the autostart entry: {ex.Message}");
                return false;
            }
        }

        // ── COM Interop for .lnk Shortcut Creation ─────────────────

        /// <summary>
        /// Creates a .lnk shortcut file using the COM IShellLink interface.
        /// </summary>
        private static void CreateShortcut(string shortcutPath, string targetPath)
        {
            var shellLink = (IShellLink)new ShellLink();

            shellLink.SetPath(targetPath);
            shellLink.SetWorkingDirectory(Path.GetDirectoryName(targetPath) ?? "");
            shellLink.SetDescription("ClipTyper — Type clipboard contents via simulated keystrokes");
            shellLink.SetIconLocation(targetPath, 0);

            var persistFile = (IPersistFile)shellLink;

            // Ensure parent directory exists
            string? dir = Path.GetDirectoryName(shortcutPath);
            if (dir != null && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            persistFile.Save(shortcutPath, false);

            Marshal.ReleaseComObject(shellLink);
        }

        /// <summary>
        /// Reads the target path from an existing .lnk shortcut file.
        /// </summary>
        private static string? ReadShortcutTarget(string shortcutPath)
        {
            try
            {
                var shellLink = (IShellLink)new ShellLink();
                var persistFile = (IPersistFile)shellLink;
                persistFile.Load(shortcutPath, 0); // STGM_READ

                var sb = new StringBuilder(260);
                shellLink.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);

                Marshal.ReleaseComObject(shellLink);
                return sb.ToString();
            }
            catch
            {
                return null;
            }
        }

        // ── COM Declarations for IShellLink ─────────────────────────

        // CLSID_ShellLink: 00021401-0000-0000-C000-000000000046
        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLink { }

        // IShellLink interface (Unicode version)
        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile,
                int cchMaxPath, IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName,
                int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir,
                int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs,
                int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath,
                int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
