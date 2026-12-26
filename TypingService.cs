using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClipTyper
{
    /// <summary>
    /// Encapsulates single-instance typing execution, clipboard extraction, safety checks,
    /// two-stage credential typing, thread-safe UI dialog marshalling, and progress notification.
    /// </summary>
    public class TypingService : IDisposable
    {
        private readonly SynchronizationContext? _syncContext;
        private readonly IKeyboardSender _keyboardSender;
        private readonly IClipboardReader _clipboardReader;
        private readonly IUserPrompt _userPrompt;
        private readonly IKeyboardLayoutProvider _layoutProvider;
        private int _isTypingFlag; // 0 = idle, 1 = typing active
        private CancellationTokenSource? _cts;
        private readonly ManualResetEventSlim _noKeysBeingSent = new(initialState: true);
        private volatile bool _disposed;
        private const int DisposeTimeoutMs = 500;

        /// <summary>
        /// Gets whether a typing session is currently in progress.
        /// </summary>
        public bool IsTyping => Volatile.Read(ref _isTypingFlag) == 1;

        /// <summary>
        /// Event fired to report progress updates (isTyping, currentChars, totalChars).
        /// </summary>
        public event Action<bool, int, int>? ProgressChanged;

        /// <summary>
        /// Event fired when typing completes (true if completed successfully, false if cancelled/aborted).
        /// </summary>
        public event Action<bool>? TypingCompleted;

        /// <summary>
        /// Event fired when a clip-type action was triggered but the clipboard contained no usable text (TD-41).
        /// </summary>
        public event Action? ClipboardEmpty;

        public TypingService(
            SynchronizationContext? syncContext = null,
            IKeyboardSender? keyboardSender = null,
            IClipboardReader? clipboardReader = null,
            IUserPrompt? userPrompt = null,
            IKeyboardLayoutProvider? layoutProvider = null)
        {
            _syncContext = syncContext ?? SynchronizationContext.Current;
            _keyboardSender = keyboardSender ?? new WindowsKeyboardSender();
            _clipboardReader = clipboardReader ?? new WindowsClipboardReader();
            _userPrompt = userPrompt ?? new WindowsUserPrompt();
            _layoutProvider = layoutProvider ?? new WindowsKeyboardLayoutProvider();
        }

        /// <summary>
        /// Requests cancellation of the currently active typing session (TD-60, TD-69).
        /// </summary>
        public void CancelTyping()
        {
            try
            {
                _cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // CTS was disposed concurrently as typing completed; safe to ignore.
            }
        }

        /// <summary>
        /// Triggers clip-type operation safely. Prevents parallel runs via atomic flag (TD-01).
        /// Reads clipboard, checks UIPI elevation, max length threshold, and executes keyboard simulation.
        /// </summary>
        public async Task TriggerClipTypeAsync()
        {
            // TD-01: Single Typing Guard - atomic check and set
            if (Interlocked.CompareExchange(ref _isTypingFlag, 1, 0) != 0)
            {
                Logger.LogInfo("Clip-type trigger ignored: typing is already in progress.");
                return;
            }

            var cts = new CancellationTokenSource();
            _cts = cts;

            try
            {
                await Task.Run(() => PerformClipType(cts.Token));
            }
            catch (Exception ex)
            {
                // Callers fire and forget this task, so an exception would otherwise vanish unlogged
                // and leave the overlay/tray stuck in the "typing" state.
                Logger.LogError("Clip-type failed", ex);
                PostToUI(() =>
                {
                    ProgressChanged?.Invoke(false, 0, 0);
                    TypingCompleted?.Invoke(false);
                });
            }
            finally
            {
                _cts = null;
                cts.Dispose();
                Interlocked.Exchange(ref _isTypingFlag, 0);
            }
        }

        private void PerformClipType(CancellationToken cancel)
        {
            IntPtr targetHWnd = NativeMethods.GetForegroundWindow();

            // 1. UIPI Check: Target window elevated?
            if (NativeMethods.IsTargetWindowElevated(targetHWnd))
            {
                Logger.LogWarning("Target window is elevated (Admin). Input blocked by UIPI.");
                PostToUISync(() =>
                {
                    _userPrompt.ShowWarning(
                        "The target window runs as Administrator, so Windows blocks typed input from ClipTyper. Start ClipTyper as Administrator to type into this window.",
                        "ClipTyper - Administrator window");
                });
                return;
            }

            var settings = SettingsManager.Current;

            // 2. Read plain text from Clipboard safely
            string textToType = _clipboardReader.ReadText();
            if (string.IsNullOrEmpty(textToType))
            {
                Logger.LogInfo("Clip-type trigger ignored: clipboard contains no usable text.");
                PostToUISync(() => ClipboardEmpty?.Invoke());
                return;
            }

            // 3. Max Text Length Check & Confirmation
            if (settings.MaxTextLengthThreshold > 0 && textToType.Length > settings.MaxTextLengthThreshold)
            {
                double estSeconds = KeyboardSimulator.EstimateTypingTime(
                    textToType,
                    settings.KeystrokeDelayMs,
                    settings.EnableVkCompatibilityMode,
                    KeyboardSimulator.MeasureTimerTickMs()).TotalSeconds;
                string timeStr = estSeconds >= 60 ? $"{estSeconds / 60:F1} minutes" : $"{estSeconds:F0} seconds";

                bool userConfirmed = false;
                PostToUISync(() =>
                {
                    userConfirmed = _userPrompt.Confirm(new ConfirmationRequest(
                        Caption: "ClipTyper - Large Text",
                        Heading: $"Type {textToType.Length:N0} characters?",
                        Text: $"Typing will take about {timeStr}. Press Esc to stop at any time.",
                        ConfirmButtonText: "Type"));
                });

                if (!userConfirmed)
                {
                    Logger.LogInfo("Large text typing cancelled by user.");
                    return;
                }

                // Restore focus to target window after user confirmed the dialog
                NativeMethods.ForceForegroundWindow(targetHWnd);
                Thread.Sleep(200);
            }

            // 4. Check for Two-Stage Credential Auto-Type (TD-23: custom transition key)
            CredentialParser.TrySplit(
                textToType,
                settings.CredentialAutoTypeMode,
                settings.CredentialCustomDelimiter,
                out var credResult,
                settings.CredentialCustomTransitionKey);

            // 5. VK compatibility mode: open the target keyboard layout for the whole typing run
            IKeyboardLayout? layout = null;
            try
            {
                KeyboardLayoutMapper? vkLayout = null;
                if (settings.EnableVkCompatibilityMode)
                {
                    layout = _layoutProvider.Open(settings.TargetKeyboardLayout, targetHWnd);
                    if (layout == null)
                    {
                        Logger.LogWarning($"Target keyboard layout '{settings.TargetKeyboardLayout}' could not be loaded.");
                        PostToUISync(() =>
                        {
                            _userPrompt.ShowWarning(
                                $"The keyboard layout \"{KeyboardLayouts.GetDisplayName(settings.TargetKeyboardLayout)}\" could not be loaded, so nothing was typed. Choose a different target keyboard in Settings.",
                                "ClipTyper - Keyboard layout");
                        });
                        return;
                    }

                    vkLayout = new KeyboardLayoutMapper(layout);
                    var textsToCheck = credResult != null
                        ? new[] { credResult.Part1, credResult.Part2 }
                        : new[] { textToType };
                    if (!ConfirmUnmappableCharacters(vkLayout, textsToCheck, settings, isCredential: credResult != null, targetHWnd))
                    {
                        return;
                    }
                }

                // Forget an Escape pressed before this run (e.g. to close a menu)
                _ = _keyboardSender.IsAbortKeyPressed();

                Logger.LogInfo(DescribeTypingRun(settings, credResult != null, NativeMethods.TryGetProcessName(targetHWnd)));

                if (credResult != null)
                {
                    PerformCredentialAutoType(credResult, settings, targetHWnd, textToType, vkLayout, cancel);
                    return;
                }

                PerformStandardType(textToType, settings, targetHWnd, vkLayout, cancel);
            }
            finally
            {
                layout?.Dispose();
            }
        }

        /// <summary>
        /// Warns before typing when characters have no key on the target layout. Returns false
        /// when the user cancels. Credential characters are never shown, only counted.
        /// </summary>
        private bool ConfirmUnmappableCharacters(
            KeyboardLayoutMapper vkLayout,
            IEnumerable<string> texts,
            AppSettings settings,
            bool isCredential,
            IntPtr targetHWnd)
        {
            var unmappable = texts
                .Select(t => settings.SanitizeInput ? KeyboardSimulator.SanitizeText(t) : t)
                .SelectMany(vkLayout.FindUnmappable)
                .Distinct()
                .ToList();
            if (unmappable.Count == 0)
            {
                return true;
            }

            Logger.LogWarning($"{unmappable.Count} distinct character(s) have no key on the target keyboard layout.");

            string layoutText = string.IsNullOrEmpty(settings.TargetKeyboardLayout)
                ? "the current keyboard layout"
                : $"the keyboard layout \"{KeyboardLayouts.GetDisplayName(settings.TargetKeyboardLayout)}\"";
            string subject = isCredential ? "The credentials contain" : "The text contains";

            // The characters are only listed behind "Show characters" (never for credentials):
            // the text is often a password, and the screen may be visible to others.
            var request = new ConfirmationRequest(
                Caption: "ClipTyper - Characters Not On Keyboard Layout",
                Heading: "Some characters cannot be typed",
                Text: $"{subject} {unmappable.Count} character(s) that {layoutText} has no key for. " +
                      "They would be sent as Unicode characters, which most remote consoles ignore or type incorrectly.",
                ConfirmButtonText: "Type anyway",
                ConfirmIsDefault: false,
                Details: isCredential ? null : FormatCharacters(unmappable),
                DetailsButtonText: "Show characters");

            bool userConfirmed = false;
            PostToUISync(() => userConfirmed = _userPrompt.Confirm(request));

            if (!userConfirmed)
            {
                Logger.LogInfo("Typing cancelled by user: characters missing on the target keyboard layout.");
                return false;
            }

            NativeMethods.ForceForegroundWindow(targetHWnd);
            Thread.Sleep(200);
            return true;
        }

        /// <summary>
        /// One log line describing how a typing run is done, for support and beta reports.
        /// Never contains clipboard text or its length.
        /// </summary>
        internal static string DescribeTypingRun(AppSettings settings, bool isCredential, string? targetProcess)
        {
            string method = settings.EnableVkCompatibilityMode
                ? $"key presses (VK), layout={KeyboardLayouts.GetDisplayName(settings.TargetKeyboardLayout)}" +
                  (string.IsNullOrEmpty(settings.TargetKeyboardLayout) ? "" : $" [{settings.TargetKeyboardLayout}]")
                : "characters (Unicode)";
            string jitter = settings.EnableTypingJitter ? $"+/-{settings.TypingJitterRangeMs} ms" : "off";
            return $"Typing started: method={method}, delay={settings.KeystrokeDelayMs} ms, jitter={jitter}, " +
                   $"line breaks={settings.NewlineHandling}, credentials={(isCredential ? "2 stages" : "no")}, " +
                   $"target={targetProcess ?? "unknown"}";
        }

        private static string FormatCharacters(List<string> characters)
        {
            const int maxShown = 15;
            var shown = characters.Take(maxShown).Select(c =>
                c.Length == 1 && (char.IsControl(c[0]) || char.IsWhiteSpace(c[0]) || char.GetUnicodeCategory(c[0]) == System.Globalization.UnicodeCategory.Format)
                    ? $"U+{(int)c[0]:X4}"
                    : c);
            string list = string.Join("  ", shown);
            return characters.Count > maxShown ? $"{list}  (+{characters.Count - maxShown} more)" : list;
        }

        private void PerformStandardType(string textToType, AppSettings settings, IntPtr targetHWnd, KeyboardLayoutMapper? vkLayout, CancellationToken cancel)
        {
            PostToUI(() => ProgressChanged?.Invoke(true, 0, textToType.Length));

            TypeResult result = SendText(textToType, settings, targetHWnd, vkLayout, settings.NewlineHandling,
                (current, total) => PostToUI(() => ProgressChanged?.Invoke(true, current, total)), cancel);

            FinishRun(result, settings);
        }

        /// <summary>Types one text with the user's settings and lets <see cref="Dispose()"/> wait for the end of it.</summary>
        private TypeResult SendText(
            string text,
            AppSettings settings,
            IntPtr targetHWnd,
            KeyboardLayoutMapper? vkLayout,
            NewlineMode newlineMode,
            Action<int, int> onProgress,
            CancellationToken cancel)
        {
            _noKeysBeingSent.Reset();
            try
            {
                return _keyboardSender.SendText(
                    text,
                    delayMs: settings.KeystrokeDelayMs,
                    targetHWnd: targetHWnd,
                    vkLayout: vkLayout,
                    sanitize: settings.SanitizeInput,
                    newlineMode: newlineMode,
                    enableJitter: settings.EnableTypingJitter,
                    jitterRangeMs: settings.TypingJitterRangeMs,
                    onProgress: onProgress,
                    isCancelRequested: () => cancel.IsCancellationRequested);
            }
            finally
            {
                _noKeysBeingSent.Set();
            }
        }

        /// <summary>Resets the progress display, then plays the sound or tells the user why typing stopped.</summary>
        private void FinishRun(TypeResult result, AppSettings settings)
        {
            PostToUISync(() =>
            {
                ProgressChanged?.Invoke(false, 0, 0);
                TypingCompleted?.Invoke(result == TypeResult.Completed);
            });

            HandleTypingResult(result, settings);
        }

        private void PerformCredentialAutoType(
            CredentialSplitResult cred,
            AppSettings settings,
            IntPtr targetHWnd,
            string clipboardText,
            KeyboardLayoutMapper? vkLayout,
            CancellationToken cancel)
        {
            // Security: Never log actual credential content or lengths (TD-79)!
            Logger.LogInfo("Starting Credential Auto-Type (2 stages).");

            // TD-76: Trim trailing newlines from Stage 2 password to avoid premature form submission
            string stage1Text = cred.Part1;
            string stage2Text = cred.Part2.TrimEnd('\r', '\n');

            int totalChars = stage1Text.Length + stage2Text.Length;
            PostToUI(() => ProgressChanged?.Invoke(true, 0, totalChars));

            // ── Stage 1: Username ──
            TypeResult r1 = SendText(stage1Text, settings, targetHWnd, vkLayout, NewlineMode.Enter,
                (current, _) => PostToUI(() => ProgressChanged?.Invoke(true, current, totalChars)), cancel);

            if (r1 != TypeResult.Completed)
            {
                FinishRun(r1, settings);
                return;
            }

            // ── Transition: Send Tab or Enter, only while the target still has the focus ──
            // (remembered: if the focus comes back without the Tab, the password would land in the username field)
            bool transitionSent = NativeMethods.GetForegroundWindow() == targetHWnd;
            if (transitionSent)
            {
                if (!_keyboardSender.SendVirtualKey(cred.TransitionVk, cred.TransitionNeedsShift))
                {
                    // Without the Tab the password would land in the username field
                    FinishRun(TypeResult.InputBlocked, settings);
                    return;
                }

                // ── Stage Delay: Esc and Stop Typing work here too, before the password ──
                if (!WaitForStageDelay(settings.CredentialStageDelayMs, cancel))
                {
                    FinishRun(TypeResult.AbortedByEscape, settings);
                    return;
                }
            }

            // ── Stage 2 Safety Check: Focus verification ──
            if (!transitionSent || NativeMethods.GetForegroundWindow() != targetHWnd)
            {
                Logger.LogWarning("Credential Auto-Type aborted before Stage 2: target window lost focus.");
                PostToUI(() =>
                {
                    ProgressChanged?.Invoke(false, 0, 0);
                    TypingCompleted?.Invoke(false);
                });
                PostToUISync(() =>
                {
                    _userPrompt.ShowWarning(
                        "The password was not typed because the active window changed after the username. Click into the login field and try again.",
                        "ClipTyper - Typing cancelled");
                });
                return;
            }

            // ── Stage 2: Password ──
            TypeResult r2 = SendText(stage2Text, settings, targetHWnd, vkLayout, NewlineMode.Enter,
                (current, _) => PostToUI(() => ProgressChanged?.Invoke(true, stage1Text.Length + current, totalChars)), cancel);

            FinishRun(r2, settings);

            // ── Optional Auto-Clear of Clipboard ──
            if (r2 == TypeResult.Completed && settings.CredentialAutoClearClipboard)
            {
                ScheduleClipboardClear(settings.CredentialAutoClearDelaySeconds, clipboardText);
            }
        }

        /// <summary>Waits between username and password. Returns false when the user aborts.</summary>
        private bool WaitForStageDelay(int delayMs, CancellationToken cancel)
        {
            long end = Environment.TickCount64 + delayMs;
            while (true)
            {
                if (cancel.IsCancellationRequested || _keyboardSender.IsAbortKeyPressed()) return false;
                long remaining = end - Environment.TickCount64;
                if (remaining <= 0) return true;
                Thread.Sleep((int)Math.Min(remaining, 20));
            }
        }

        private void HandleTypingResult(TypeResult result, AppSettings settings)
        {
            if (result == TypeResult.Completed)
            {
                if (settings.SoundFeedbackEnabled)
                {
                    try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                }

                // No character count: the text is often a password, also outside the credential mode
                Logger.LogInfo("Typing finished.");
            }
            else if (result == TypeResult.FocusLost)
            {
                Logger.LogWarning("Typing process cancelled due to focus loss.");
                PostToUISync(() =>
                {
                    _userPrompt.ShowWarning(
                        "Typing stopped because the active window changed. Click into the target window and try again.",
                        "ClipTyper - Typing cancelled");
                });
            }
            else if (result == TypeResult.InputBlocked)
            {
                Logger.LogWarning("Typing stopped: Windows did not accept the simulated input.");
                PostToUISync(() =>
                {
                    _userPrompt.ShowWarning(
                        "Typing stopped because Windows blocked the input. The text in the target window is incomplete.",
                        "ClipTyper - Typing cancelled");
                });
            }
            else if (result == TypeResult.AbortedByEscape)
            {
                Logger.LogInfo("Typing cancelled by pressing Escape or programmatic abort.");
            }
        }

        private void ScheduleClipboardClear(int delaySeconds, string typedClipboardText)
        {
            Task.Run(async () =>
            {
                await Task.Delay(Math.Max(1, delaySeconds) * 1000);
                PostToUI(() =>
                {
                    try
                    {
                        // Only clear what was typed: leave anything the user copied in the meantime.
                        if (!string.Equals(_clipboardReader.ReadText(), typedClipboardText, StringComparison.Ordinal))
                        {
                            Logger.LogInfo("Clipboard auto-clear skipped: clipboard content changed since typing.");
                            return;
                        }

                        _clipboardReader.Clear();
                        Logger.LogInfo("Clipboard automatically cleared after credential auto-type.");
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError("Failed to clear clipboard", ex);
                    }
                });
            });
        }

        /// <summary>
        /// Convenience method to read text directly via <see cref="WindowsClipboardReader"/>.
        /// </summary>
        public static string ReadClipboardText()
        {
            return new WindowsClipboardReader().ReadText();
        }

        private void PostToUI(Action action)
        {
            if (_disposed) return; // the application is closing: nothing is left to update

            if (_syncContext != null)
            {
                _syncContext.Post(_ => action(), null);
            }
            else
            {
                action();
            }
        }

        private void PostToUISync(Action action)
        {
            if (_disposed) return;

            if (_syncContext != null)
            {
                _syncContext.Send(_ => action(), null);
            }
            else
            {
                action();
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Stops a running typing session and waits until the current keystroke is finished. Ending the
        /// process in the middle of one would leave a key pressed for the whole Windows session.
        /// </summary>
        protected virtual void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                CancelTyping();
                if (!_noKeysBeingSent.Wait(DisposeTimeoutMs))
                {
                    Logger.LogWarning("Typing did not stop in time while closing.");
                }
            }
        }
    }
}
