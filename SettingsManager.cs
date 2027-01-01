using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace ClipTyper
{
    public enum NewlineMode
    {
        Enter = 0,
        ShiftEnter = 1,
        Space = 2,
        Ignore = 3
    }

    public enum CredentialMode
    {
        Off = 0,
        AutoDetect = 1,
        TabOnly = 2,
        EnterOnly = 3,
        Custom = 4
    }

    /// <summary>
    /// Application settings persisted to settings.json.
    /// Location depends on deployment mode:
    ///   Portable/Slim → next to the EXE
    ///   Winget        → %AppData%\ClipTyper\
    /// </summary>
    public class AppSettings
    {
        // Overlay
        public bool OverlayEnabled { get; set; }
        public string OverlaySize { get; set; } = "Small";   // "Small" | "Medium" | "Large" (Deprecated, kept for compatibility)
        public int OverlayScalePercent { get; set; } = 100;
        public int OverlayMonitorIndex { get; set; } = -1;   // -1 = none stored yet: the primary monitor
        // Identifies the physical monitor (see Monitors.GetId), because the index changes when
        // monitors are added or removed. "" = not known, use the index (settings from before v1.8.2).
        public string OverlayMonitorId { get; set; } = "";
        public int OverlayX { get; set; } = -1;              // -1 = default (right edge)
        public int OverlayY { get; set; } = -1;              // -1 = default (vertically centered)
        // false: OverlayX/Y were saved by a DPI-unaware version (logical pixels) and are migrated
        // once when the overlay is shown; stays false until then, so a save in between keeps it.
        public bool OverlayPositionDpiAware { get; set; } = true;

        // Typing
        public int KeystrokeDelayMs { get; set; } = 25;
        public bool SanitizeInput { get; set; } = true;
        public int MaxTextLengthThreshold { get; set; } = 5000; // 0 = disabled
        public bool EnableVkCompatibilityMode { get; set; }
        public string TargetKeyboardLayout { get; set; } = KeyboardLayouts.SameAsThisPc; // KLID used in VK mode, "" = same as this PC
        public bool SoundFeedbackEnabled { get; set; }

        // Newline handling (v1.6.0)
        public NewlineMode NewlineHandling { get; set; } = NewlineMode.Enter;

        // Credential Auto-Type (v1.6.0 / v1.6.1)
        public CredentialMode CredentialAutoTypeMode { get; set; }
        public string CredentialCustomDelimiter { get; set; } = "";
        public ushort CredentialCustomTransitionKey { get; set; } = 0x09; // 0x09 = Tab, 0x0D = Enter (TD-23)
        public int CredentialStageDelayMs { get; set; } = 200;
        public bool CredentialAutoClearClipboard { get; set; }
        public int CredentialAutoClearDelaySeconds { get; set; } = 5;

        // "ClipTyper.exe --type" may type text from standard input (v1.9.0)
        public bool AllowTypeCommand { get; set; }

        // Humanized Typing Jitter (v1.6.0)
        public bool EnableTypingJitter { get; set; }
        public int TypingJitterRangeMs { get; set; } = 5;

        // Hotkey  (defaults: Ctrl+Alt = 0x0003, V = 0x56). Up to v1.7.0 the default was
        // Ctrl+Shift+T; existing settings.json files keep whatever they have stored.
        public int HotkeyModifiers { get; set; } = 0x0003;
        public int HotkeyKey { get; set; } = 0x56;

        // Overlay Toggle Hotkey (defaults: Ctrl+Shift = 0x0006, H = 0x48)
        public int OverlayToggleModifiers { get; set; } = 0x0006;
        public int OverlayToggleKey { get; set; } = 0x48;
        public bool OverlayToggleEnabled { get; set; } = true;

        // Autostart (only used in Winget/installed mode)
        public bool AutoStartEnabled { get; set; } = true;

        // The plain ClipTyper.exe without Setup asks once whether it may add its Start menu shortcut and
        // autostart entry (v1.8.2). null = not asked yet.
        public bool? StartupEntriesAllowed { get; set; }

        // Automatic Update Check (v1.4.1+)
        public bool AutoUpdateCheckEnabled { get; set; } = true;
        public DateTime? LastUpdateCheckUtc { get; set; }

        // Diagnostic Logging (v1.6.1 / TD-78)
        public bool EnableDiagnosticLogging { get; set; } = true;

        // Appearance (v1.8.0): follow Windows, or always light / dark
        public AppTheme Theme { get; set; } = AppTheme.System;

        // Version that last ran with these settings (v1.8.0), for the one-time "what's new" notice
        public string? LastRunVersion { get; set; }

        /// <summary>
        /// Creates a shallow clone of the current settings.
        /// </summary>
        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }

        /// <summary>
        /// Copies all properties from the specified source instance.
        /// </summary>
        public void CopyFrom(AppSettings source)
        {
            CopyDialogFieldsFrom(source);

            OverlaySize = source.OverlaySize;
            OverlayX = source.OverlayX;
            OverlayY = source.OverlayY;
            OverlayPositionDpiAware = source.OverlayPositionDpiAware;

            StartupEntriesAllowed = source.StartupEntriesAllowed;
            LastUpdateCheckUtc = source.LastUpdateCheckUtc;
            LastRunVersion = source.LastRunVersion;
        }

        /// <summary>
        /// Copies only what the user edits in the Settings dialog. The rest (overlay position, time of the
        /// last update check, ...) can change while the dialog is open and must not be set back.
        /// </summary>
        public void CopyDialogFieldsFrom(AppSettings source)
        {
            OverlayEnabled = source.OverlayEnabled;
            OverlayScalePercent = source.OverlayScalePercent;
            OverlayMonitorIndex = source.OverlayMonitorIndex;
            OverlayMonitorId = source.OverlayMonitorId;

            KeystrokeDelayMs = source.KeystrokeDelayMs;
            SanitizeInput = source.SanitizeInput;
            MaxTextLengthThreshold = source.MaxTextLengthThreshold;
            EnableVkCompatibilityMode = source.EnableVkCompatibilityMode;
            TargetKeyboardLayout = source.TargetKeyboardLayout;
            SoundFeedbackEnabled = source.SoundFeedbackEnabled;

            NewlineHandling = source.NewlineHandling;

            CredentialAutoTypeMode = source.CredentialAutoTypeMode;
            CredentialCustomDelimiter = source.CredentialCustomDelimiter;
            CredentialCustomTransitionKey = source.CredentialCustomTransitionKey;
            CredentialStageDelayMs = source.CredentialStageDelayMs;
            CredentialAutoClearClipboard = source.CredentialAutoClearClipboard;
            CredentialAutoClearDelaySeconds = source.CredentialAutoClearDelaySeconds;
            AllowTypeCommand = source.AllowTypeCommand;

            EnableTypingJitter = source.EnableTypingJitter;
            TypingJitterRangeMs = source.TypingJitterRangeMs;

            HotkeyModifiers = source.HotkeyModifiers;
            HotkeyKey = source.HotkeyKey;

            OverlayToggleModifiers = source.OverlayToggleModifiers;
            OverlayToggleKey = source.OverlayToggleKey;
            OverlayToggleEnabled = source.OverlayToggleEnabled;

            AutoStartEnabled = source.AutoStartEnabled;
            AutoUpdateCheckEnabled = source.AutoUpdateCheckEnabled;

            EnableDiagnosticLogging = source.EnableDiagnosticLogging;

            Theme = source.Theme;
        }
    }

    /// <summary>
    /// Source-generated JSON serialization context for AppSettings.
    /// Required when PublishTrimmed is enabled, because reflection-based
    /// serialization is disabled by the IL linker.
    /// </summary>
    [JsonSerializable(typeof(AppSettings))]
    [JsonSourceGenerationOptions(WriteIndented = true)]
    internal partial class AppSettingsJsonContext : JsonSerializerContext { }

    /// <summary>What was wrong with the settings file when ClipTyper started.</summary>
    public enum SettingsProblem
    {
        None,

        /// <summary>It could not be read. ClipTyper runs with defaults and leaves the file alone.</summary>
        Unreadable,

        /// <summary>It made no sense. ClipTyper starts anew with defaults and keeps a copy of the file.</summary>
        Damaged
    }

    /// <summary>
    /// Manages loading and saving of <see cref="AppSettings"/> to a JSON file.
    /// Detects portable vs. installed mode via a marker file (portable.marker)
    /// next to the executable.
    /// Thread-safe via a static synchronization lock (TD-38).
    /// </summary>
    public static class SettingsManager
    {
        private static readonly object _fileLock = new();
        public static string ExeDir { get; }
        public static string SettingsDir { get; }
        public static bool IsPortableFallbackToAppData { get; }
        private static string? _customSettingsFileForTesting;
        private static readonly string DefaultSettingsFile;

        /// <summary>
        /// Gets the active path to settings.json.
        /// </summary>
        public static string SettingsFile => _customSettingsFileForTesting ?? DefaultSettingsFile;

        /// <summary>
        /// Redirects the settings file to a custom path (e.g. a temp folder) during tests (TD-72).
        /// </summary>
        internal static void SetSettingsFileForTesting(string? customFile)
        {
            lock (_fileLock)
            {
                _customSettingsFileForTesting = customFile;
            }
        }

        /// <summary>
        /// True when running in portable mode (portable.marker exists next to EXE).
        /// In portable mode, settings are stored next to the executable.
        /// </summary>
        public static bool IsPortable { get; }

        /// <summary>
        /// The current in-memory settings instance.
        /// </summary>
        public static AppSettings Current { get; private set; } = new();

        /// <summary>
        /// True when the last <see cref="Load"/> found no settings yet (first start of this installation).
        /// </summary>
        public static bool IsFirstRun { get; private set; }

        /// <summary>What was wrong with the settings file at the last <see cref="Load"/>.</summary>
        public static SettingsProblem Problem { get; private set; }

        /// <summary>Copy of a settings file that ClipTyper could not use.</summary>
        public static string BackupFile => SettingsFile + ".bak";

        // The file holds settings that were never read. Only the user may decide to replace them.
        private static bool _isFileUnread;

        // This process only looks at the file; another ClipTyper looks after it
        private static bool _isReadOnly;

        // Backup and sync programs open a file for a moment, often right after the sign-in
        private const int ReadTimeoutMs = 1500;
        private const int WriteTimeoutMs = 500;

        static SettingsManager()
        {
            // For single-file published apps, AppContext.BaseDirectory may point
            // to a temp extraction directory. Environment.ProcessPath gives us the
            // actual EXE location, which is what we need for portable mode.
            string exePath = Environment.ProcessPath
                ?? System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName
                ?? AppContext.BaseDirectory;
            ExeDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;

            // Portable when the marker file exists, or when this is one of the
            // release EXEs that are downloaded on their own without the marker.
            string markerPath = Path.Combine(ExeDir, "portable.marker");
            IsPortable = File.Exists(markerPath) || IsPortableExeName(exePath);

            if (IsPortable)
            {
                // Portable / Slim: check if directory is writable (TD-77)
                if (CheckDirectoryWritable(ExeDir))
                {
                    SettingsDir = ExeDir;
                }
                else
                {
                    // Fall back to %LocalAppData%\ClipTyper when directory is read-only
                    IsPortableFallbackToAppData = true;
                    SettingsDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "ClipTyper");
                }
            }
            else
            {
                // Winget / installed: store settings in %AppData%\ClipTyper
                SettingsDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ClipTyper");
            }

            DefaultSettingsFile = Path.Combine(SettingsDir, "settings.json");
        }

        /// <summary>
        /// True for the Portable and Slim release assets (ClipTyper-Portable.exe,
        /// ClipTyper-Slim.exe), including browser-renamed copies such as
        /// "ClipTyper-Portable (1).exe".
        /// </summary>
        internal static bool IsPortableExeName(string exePath)
        {
            string name = Path.GetFileNameWithoutExtension(exePath);
            return name.StartsWith("ClipTyper-Portable", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("ClipTyper-Slim", StringComparison.OrdinalIgnoreCase);
        }

        private static bool CheckDirectoryWritable(string dir)
        {
            try
            {
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string testFile = Path.Combine(dir, $".writetest_{Guid.NewGuid():N}.tmp");
                File.WriteAllText(testFile, "1");
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Loads the settings, or starts with defaults when there are none yet or the file is unusable
        /// (see <see cref="Problem"/>).
        /// </summary>
        /// <param name="readOnly">Never write or copy the file, now or later in this process.</param>
        public static AppSettings Load(bool readOnly = false)
        {
            lock (_fileLock)
            {
                _isReadOnly = readOnly;
                IsFirstRun = false;
                Problem = SettingsProblem.None;
                _isFileUnread = false;

                string json = "";
                try
                {
                    Retry(() => json = File.ReadAllText(SettingsFile), ReadTimeoutMs);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    IsFirstRun = true;
                    return StartWithDefaults();
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"The settings file cannot be read: {ex.Message} ClipTyper runs with default settings and does not overwrite it.");
                    return LeaveFileAlone();
                }

                try
                {
                    Current = Parse(json, out bool isEmpty);
                    IsFirstRun = isEmpty; // Scoop creates the file with "{}"
                    return Current;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"The settings file is damaged: {ex.Message} ClipTyper starts with default settings.");
                }

                if (readOnly) return LeaveFileAlone();

                try
                {
                    File.Copy(SettingsFile, BackupFile, overwrite: true);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"The damaged settings file cannot be copied: {ex.Message}");
                    return LeaveFileAlone();
                }
                Problem = SettingsProblem.Damaged;
                return StartWithDefaults();
            }
        }

        private static AppSettings StartWithDefaults()
        {
            Current = new AppSettings();
            Save(); // Persist defaults so the file always exists
            return Current;
        }

        private static AppSettings LeaveFileAlone()
        {
            Problem = SettingsProblem.Unreadable;
            _isFileUnread = true;
            return Current = new AppSettings();
        }

        /// <summary>
        /// Reads the settings of this or an older version. Validates and clamps all numeric and enum
        /// settings (TD-26). Throws an exception when the text does not contain settings.
        /// </summary>
        private static AppSettings Parse(string json, out bool isEmpty)
        {
            var loaded = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings)
                ?? throw new JsonException("It contains no settings.");

            // Which properties the file really contains (missing ones got class defaults)
            using var doc = JsonDocument.Parse(json);
            bool InFile(string name) => doc.RootElement.TryGetProperty(name, out _);
            isEmpty = !doc.RootElement.EnumerateObject().Any();

            // Clamp numerics (TD-26)
            loaded.KeystrokeDelayMs = Math.Clamp(loaded.KeystrokeDelayMs, 5, 100);
            loaded.CredentialStageDelayMs = Math.Clamp(loaded.CredentialStageDelayMs, 50, 2000);
            loaded.CredentialAutoClearDelaySeconds = Math.Clamp(loaded.CredentialAutoClearDelaySeconds, 1, 60);
            loaded.TypingJitterRangeMs = Math.Clamp(loaded.TypingJitterRangeMs, 1, 50);
            loaded.MaxTextLengthThreshold = Math.Max(0, loaded.MaxTextLengthThreshold);

            // Migrate legacy OverlaySize only for old files that contain OverlaySize but no
            // OverlayScalePercent yet. OverlaySize is still written with its default, so it
            // must not override an explicit 100% scale, and a file without it (e.g. "{}")
            // must keep the default scale.
            if (!InFile(nameof(AppSettings.OverlayScalePercent)) && InFile(nameof(AppSettings.OverlaySize)) &&
                !string.IsNullOrEmpty(loaded.OverlaySize))
            {
                loaded.OverlayScalePercent = loaded.OverlaySize switch
                {
                    "Small" => 50,
                    "Large" => 200,
                    _ => 100
                };
            }

            if (!InFile(nameof(AppSettings.OverlayPositionDpiAware)))
            {
                // Saved by a version before DPI awareness: only a stored position needs migrating
                loaded.OverlayPositionDpiAware = loaded.OverlayX == -1;
            }

            // Clamp scale percent to valid range (25% to 200%)
            loaded.OverlayScalePercent = Math.Clamp(loaded.OverlayScalePercent, 25, 200);

            // Validate enums (TD-26)
            if (!Enum.IsDefined(loaded.NewlineHandling))
            {
                loaded.NewlineHandling = NewlineMode.Enter;
            }
            if (!KeyboardLayouts.IsValidKlid(loaded.TargetKeyboardLayout))
            {
                loaded.TargetKeyboardLayout = KeyboardLayouts.SameAsThisPc;
            }
            if (!Enum.IsDefined(loaded.CredentialAutoTypeMode))
            {
                loaded.CredentialAutoTypeMode = CredentialMode.Off;
            }
            if (!Enum.IsDefined(loaded.Theme))
            {
                loaded.Theme = AppTheme.System;
            }
            loaded.OverlayMonitorId ??= "";
            return loaded;
        }

        /// <summary>
        /// Updates the current in-memory settings with a new instance and persists to disk.
        /// Single entry point to replace settings across the application (TD-39).
        /// </summary>
        public static void Replace(AppSettings newSettings)
        {
            lock (_fileLock)
            {
                Current.CopyFrom(newSettings);
                Save();
            }
        }

        /// <summary>
        /// Takes over the fields of the Settings dialog and persists to disk; everything else in
        /// <see cref="Current"/> stays as it is. Returns false, and why, when the file could not be written.
        /// </summary>
        public static bool ReplaceDialogFields(AppSettings edited, out string error)
        {
            lock (_fileLock)
            {
                Current.CopyDialogFieldsFrom(edited);
                return TrySave(replaceUnreadFile: true, out error);
            }
        }

        /// <summary>
        /// Saves the current settings to disk. For everything ClipTyper stores by the way (place of the
        /// overlay, typing mode, last update check): a failure is only logged.
        /// </summary>
        public static void Save() => _ = TrySave(replaceUnreadFile: false, out _);

        private static bool TrySave(bool replaceUnreadFile, out string error)
        {
            lock (_fileLock)
            {
                error = "";
                if (_isReadOnly) return false;
                if (_isFileUnread && !replaceUnreadFile) return false;

                try
                {
                    string file = SettingsFile;
                    Directory.CreateDirectory(Path.GetDirectoryName(file) ?? SettingsDir);
                    if (_isFileUnread && File.Exists(file))
                    {
                        File.Copy(file, BackupFile, overwrite: true);
                    }

                    byte[] json = JsonSerializer.SerializeToUtf8Bytes(Current, AppSettingsJsonContext.Default.AppSettings);
                    Retry(() => Write(file, json), WriteTimeoutMs);
                    _isFileUnread = false;
                    return true;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning($"Failed to save settings: {ex.Message}");
                    error = ex.Message;
                    return false;
                }
            }
        }

        private static void Write(string file, byte[] content)
        {
            if (File.Exists(file) && NativeMethods.GetHardLinkCount(file) > 1)
            {
                // Hard-linked file (e.g. Scoop "persist"): replacing it would break the link and the
                // settings would be lost on the next update, so overwrite its content in place.
                File.WriteAllBytes(file, content);
                return;
            }

            string newFile = $"{file}.{Environment.ProcessId}.tmp"; // a second ClipTyper may write at the same time
            try
            {
                using (var stream = new FileStream(newFile, FileMode.Create))
                {
                    stream.Write(content);
                    stream.Flush(flushToDisk: true); // or a power failure leaves an empty file behind
                }
                File.Move(newFile, file, overwrite: true);
            }
            catch
            {
                File.Delete(newFile);
                throw;
            }
        }

        /// <summary>
        /// Tries again while another program uses the file. If that takes too long, or there is no such
        /// file, the exception is passed on.
        /// </summary>
        private static void Retry(Action access, int timeoutMs)
        {
            long giveUpAt = Environment.TickCount64 + timeoutMs;
            while (true)
            {
                try
                {
                    access();
                    return;
                }
                catch (Exception ex) when (
                    ex is (IOException or UnauthorizedAccessException) and not (FileNotFoundException or DirectoryNotFoundException) &&
                    Environment.TickCount64 < giveUpAt)
                {
                    Thread.Sleep(50);
                }
            }
        }
    }
}
