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
        private readonly ITargetWindows _windows;

        // Starting, stopping and closing take the lock: no run starts beside another one or after Dispose
        private readonly object _runLock = new();
        private CancellationTokenSource? _currentRun; // null while nothing is typed
        private readonly ManualResetEventSlim _noKeysBeingSent = new(initialState: true);
        private volatile bool _disposed;

        private const int DisposeTimeoutMs = 500;
        private const int MouseUpPauseMs = 150; // a click on the overlay is over by then
        private const int FocusPauseMs = 300;   // until a window that comes to the front has its cursor back

        /// <summary>
        /// Gets whether a typing session is currently in progress.
        /// </summary>
        public bool IsTyping
        {
            get
            {
                lock (_runLock) return _currentRun != null;
            }
        }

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
            IKeyboardLayoutProvider? layoutProvider = null,
            ITargetWindows? windows = null)
        {
            _syncContext = syncContext ?? SynchronizationContext.Current;
            _keyboardSender = keyboardSender ?? new WindowsKeyboardSender();
            _clipboardReader = clipboardReader ?? new WindowsClipboardReader();
            _userPrompt = userPrompt ?? new WindowsUserPrompt();
            _layoutProvider = layoutProvider ?? new WindowsKeyboardLayoutProvider();
            _windows = windows ?? new WindowsTargetWindows();
        }

        /// <summary>
        /// Requests cancellation of the currently active typing session (TD-60, TD-69).
        /// </summary>
        public void CancelTyping()
        {
            lock (_runLock) _currentRun?.Cancel();
        }

        /// <summary>
        /// Types the clipboard into the window that is active right now (shortcut).
        /// </summary>
        public Task TriggerClipTypeAsync() => RunAsync(_windows.GetForegroundWindow(), clickedOnOverlay: false);

        /// <summary>
        /// Types the clipboard into the window that was active when the user clicked on the overlay.
        /// </summary>
        public Task TriggerClipTypeAsync(IntPtr targetHWnd) => RunAsync(targetHWnd, clickedOnOverlay: true);

        /// <summary>
        /// One typing run. Never two at the same time (TD-01). The target is fixed from the start, and
        /// Escape stops the run from here on, also before the first character.
        /// </summary>
        private async Task RunAsync(IntPtr targetHWnd, bool clickedOnOverlay)
        {
            var run = new CancellationTokenSource();
            lock (_runLock)
            {
                if (_disposed || _currentRun != null)
                {
                    run.Dispose();
                    Logger.LogInfo("Clip-type trigger ignored: typing is already in progress, or ClipTyper is closing.");
                    return;
                }
                _currentRun = run;
            }

            try
            {
                ForgetEscape(); // pressed before this run, e.g. to close a menu
                await Task.Run(() => PerformClipType(targetHWnd, clickedOnOverlay, run.Token));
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
                lock (_runLock) _currentRun = null;
                run.Dispose();
            }
        }

        private void PerformClipType(IntPtr targetHWnd, bool clickedOnOverlay, CancellationToken cancel)
        {
            // 1. Can this window be typed into at all?
            if (!CheckTarget(targetHWnd))
            {
                return;
            }

            if (clickedOnOverlay)
            {
                // The click itself does not move the focus. If something else did, it is moved back.
                cancel.WaitHandle.WaitOne(MouseUpPauseMs);
                if (_windows.GetForegroundWindow() != targetHWnd)
                {
                    ReturnToTarget(targetHWnd, cancel);
                }
            }

            var settings = SettingsManager.Current;

            // 2. Read plain text from Clipboard safely
            if (!_clipboardReader.TryReadText(out string clipboardText))
            {
                Logger.LogWarning("Nothing typed: the clipboard could not be read.");
                Warn("The clipboard could not be read. Another program is probably using it right now. Try again in a moment.",
                    "ClipTyper - Clipboard in use");
                return;
            }

            // From here on only the text as it will be typed counts: an invisible character must not
            // hide credentials or pass for a text
            string textToType = KeyboardSimulator.NormalizeLineBreaks(clipboardText);
            if (settings.SanitizeInput)
            {
                textToType = KeyboardSimulator.SanitizeText(textToType);
            }

            if (textToType.Length == 0)
            {
                Logger.LogInfo("Clip-type trigger ignored: clipboard contains no usable text.");
                PostToUISync(() => ClipboardEmpty?.Invoke());
                return;
            }

            if (IsStopRequested(cancel))
            {
                HandleTypingResult(TypeResult.AbortedByEscape, settings);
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

                bool confirmed = Confirm(
                    new ConfirmationRequest(
                        Caption: "ClipTyper - Large Text",
                        Heading: $"Type {textToType.Length:N0} characters?",
                        Text: $"Typing will take about {timeStr}. Press Esc to stop at any time.",
                        ConfirmButtonText: "Type"),
                    targetHWnd,
                    cancel);
                if (!confirmed)
                {
                    Logger.LogInfo("Large text typing cancelled by user.");
                    return;
                }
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
                        Warn($"The keyboard layout \"{KeyboardLayouts.GetDisplayName(settings.TargetKeyboardLayout)}\" could not be loaded, so nothing was typed. Choose a different target keyboard in Settings.",
                            "ClipTyper - Keyboard layout");
                        return;
                    }

                    vkLayout = new KeyboardLayoutMapper(layout);
                    var textsToCheck = credResult != null
                        ? new[] { credResult.Part1, credResult.Part2 }
                        : new[] { textToType };
                    if (!ConfirmUnmappableCharacters(vkLayout, textsToCheck, settings, isCredential: credResult != null, targetHWnd, cancel))
                    {
                        return;
                    }
                }

                Logger.LogInfo(DescribeTypingRun(settings, credResult != null, _windows.GetProcessName(targetHWnd)));

                if (credResult != null)
                {
                    PerformCredentialAutoType(credResult, settings, targetHWnd, clipboardText, vkLayout, cancel);
                    return;
                }

                PerformStandardType(textToType, settings, targetHWnd, vkLayout, cancel);
            }
            finally
            {
                layout?.Dispose();
            }
        }

        /// <summary>Tells the user why nothing can be typed into this window and returns false then.</summary>
        private bool CheckTarget(IntPtr targetHWnd)
        {
            if (targetHWnd == IntPtr.Zero)
            {
                Logger.LogWarning("Nothing typed: no window is active.");
                Warn("Nothing was typed because no window is active. Click into the target window and try again.",
                    "ClipTyper - No target window");
                return false;
            }

            // The text would end up in a number box or press a button
            if (_windows.IsOwnWindow(targetHWnd))
            {
                Logger.LogWarning("Nothing typed: the active window belongs to ClipTyper.");
                Warn("ClipTyper does not type into its own windows. Click into the target window and try again.",
                    "ClipTyper - No target window");
                return false;
            }

            if (_windows.IsInputBlocked(targetHWnd))
            {
                Logger.LogWarning("Target window is elevated (Admin). Input blocked by UIPI.");
                Warn("The target window runs as Administrator, so Windows blocks typed input from ClipTyper. Start ClipTyper as Administrator to type into this window.",
                    "ClipTyper - Administrator window");
                return false;
            }

            return true;
        }

        /// <summary>
        /// Asks a question and goes back to the target window after a yes. Escape in the meantime belonged
        /// to the question or to another window; after that it stops the run again.
        /// </summary>
        private bool Confirm(ConfirmationRequest request, IntPtr targetHWnd, CancellationToken cancel)
        {
            bool confirmed = false;
            PostToUISync(() => confirmed = _userPrompt.Confirm(request));
            if (confirmed)
            {
                ForgetEscape();
                ReturnToTarget(targetHWnd, cancel);
            }
            return confirmed;
        }

        /// <summary>
        /// Makes the target the active window again. Whether that worked is checked before every key.
        /// </summary>
        private void ReturnToTarget(IntPtr targetHWnd, CancellationToken cancel)
        {
            if (_windows.GetForegroundWindow() != targetHWnd)
            {
                _windows.BringToFront(targetHWnd);
            }
            cancel.WaitHandle.WaitOne(FocusPauseMs);
        }

        private bool IsStopRequested(CancellationToken cancel) =>
            cancel.IsCancellationRequested || _keyboardSender.IsAbortKeyPressed();

        private void ForgetEscape() => _ = _keyboardSender.IsAbortKeyPressed();

        /// <summary>
        /// Warns before typing when characters have no key on the target layout. Returns false
        /// when the user cancels. Credential characters are never shown, only counted.
        /// </summary>
        private bool ConfirmUnmappableCharacters(
            KeyboardLayoutMapper vkLayout,
            IEnumerable<string> texts,
            AppSettings settings,
            bool isCredential,
            IntPtr targetHWnd,
            CancellationToken cancel)
        {
            var unmappable = texts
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

            if (!Confirm(request, targetHWnd, cancel))
            {
                Logger.LogInfo("Typing cancelled by user: characters missing on the target keyboard layout.");
                return false;
            }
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

        /// <summary>Types one text with the user's settings.</summary>
        private TypeResult SendText(
            string text,
            AppSettings settings,
            IntPtr targetHWnd,
            KeyboardLayoutMapper? vkLayout,
            NewlineMode newlineMode,
            Action<int, int> onProgress,
            CancellationToken cancel)
        {
            return SendKeys(() => _keyboardSender.SendText(
                text,
                delayMs: settings.KeystrokeDelayMs,
                targetHWnd: targetHWnd,
                vkLayout: vkLayout,
                sanitize: false, // done before the text was split and checked
                newlineMode: newlineMode,
                enableJitter: settings.EnableTypingJitter,
                jitterRangeMs: settings.TypingJitterRangeMs,
                onProgress: onProgress,
                isCancelRequested: () => cancel.IsCancellationRequested));
        }

        /// <summary>Lets <see cref="Dispose()"/> wait for the end of the current key.</summary>
        private TypeResult SendKeys(Func<TypeResult> send)
        {
            _noKeysBeingSent.Reset();
            try
            {
                return send();
            }
            finally
            {
                _noKeysBeingSent.Set();
            }
        }

        /// <summary>Resets the progress display, then plays the sound or tells the user why typing stopped.</summary>
        private void FinishRun(TypeResult result, AppSettings settings, string focusLostMessage = FocusLostMessage)
        {
            PostToUISync(() =>
            {
                ProgressChanged?.Invoke(false, 0, 0);
                TypingCompleted?.Invoke(result == TypeResult.Completed);
            });

            HandleTypingResult(result, settings, focusLostMessage);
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

            // ── Transition: Tab or Enter, then the pause; Esc and Stop Typing work here too ──
            // Without this key the password would land in the username field, and after a change of the
            // active window in another program.
            TypeResult transition = SendKeys(() => _keyboardSender.SendVirtualKey(
                cred.TransitionVk, cred.TransitionNeedsShift, targetHWnd, () => cancel.IsCancellationRequested));
            if (transition == TypeResult.Completed && !WaitForStageDelay(settings.CredentialStageDelayMs, cancel))
            {
                transition = TypeResult.AbortedByEscape;
            }
            if (transition == TypeResult.Completed && _windows.GetForegroundWindow() != targetHWnd)
            {
                transition = TypeResult.FocusLost;
            }
            if (transition != TypeResult.Completed)
            {
                FinishRun(transition, settings,
                    "The password was not typed because the active window changed after the username. Click into the login field and try again.");
                return;
            }

            // ── Stage 2: Password ──
            TypeResult r2 = SendText(stage2Text, settings, targetHWnd, vkLayout, NewlineMode.Enter,
                (current, _) => PostToUI(() => ProgressChanged?.Invoke(true, stage1Text.Length + current, totalChars)), cancel);

            FinishRun(r2, settings);

            // ── Optional Auto-Clear of Clipboard ──
            if (r2 == TypeResult.Completed && settings.CredentialAutoClearClipboard)
            {
                int delaySeconds = settings.CredentialAutoClearDelaySeconds;
                // Not part of the run: stopping the next one must not keep the password in the clipboard
                _ = Task.Run(() => ClearClipboardLaterAsync(delaySeconds, clipboardText), CancellationToken.None);
            }
        }

        /// <summary>Waits between username and password. Returns false when the user aborts.</summary>
        private bool WaitForStageDelay(int delayMs, CancellationToken cancel)
        {
            long end = Environment.TickCount64 + delayMs;
            while (true)
            {
                if (IsStopRequested(cancel)) return false;
                long remaining = end - Environment.TickCount64;
                if (remaining <= 0) return true;
                Thread.Sleep((int)Math.Min(remaining, 20));
            }
        }

        private const string FocusLostMessage =
            "Typing stopped because the active window changed. Click into the target window and try again.";

        private void HandleTypingResult(TypeResult result, AppSettings settings, string focusLostMessage = FocusLostMessage)
        {
            const string caption = "ClipTyper - Typing cancelled";
            switch (result)
            {
                case TypeResult.Completed:
                    if (settings.SoundFeedbackEnabled)
                    {
                        try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
                    }

                    // No character count: the text is often a password, also outside the credential mode
                    Logger.LogInfo("Typing finished.");
                    break;

                case TypeResult.FocusLost:
                    Logger.LogWarning("Typing process cancelled due to focus loss.");
                    Warn(focusLostMessage, caption);
                    break;

                case TypeResult.InputBlocked:
                    Logger.LogWarning("Typing stopped: Windows did not accept the simulated input.");
                    Warn("Typing stopped because Windows blocked the input. The text in the target window is incomplete.", caption);
                    break;

                case TypeResult.ModifierHeld:
                    Logger.LogWarning("Typing stopped: Ctrl, Alt, Shift or the Windows key was held down.");
                    Warn("Typing stopped because Ctrl, Alt, Shift or the Windows key was held down. The text in the target window may be incomplete.", caption);
                    break;

                case TypeResult.AbortedByEscape:
                    Logger.LogInfo("Typing cancelled by pressing Escape or programmatic abort.");
                    break;
            }
        }

        /// <summary>How long clearing the clipboard is tried while another program uses it.</summary>
        internal int ClearClipboardTimeoutMs { get; set; } = 30_000;

        /// <summary>
        /// Clears the clipboard after the delay, but only what was typed: anything the user copied in the
        /// meantime stays. Other programs may use the clipboard at that moment, so it is tried again for
        /// a while. If it still does not work, the user has to know that the password is still there.
        /// </summary>
        private async Task ClearClipboardLaterAsync(int delaySeconds, string typedText)
        {
            try
            {
                await Task.Delay(Math.Max(1, delaySeconds) * 1000);

                long giveUpAt = Environment.TickCount64 + ClearClipboardTimeoutMs;
                while (true)
                {
                    if (_clipboardReader.TryReadText(out string currentText))
                    {
                        if (!string.Equals(currentText, typedText, StringComparison.Ordinal))
                        {
                            Logger.LogInfo("Clipboard auto-clear skipped: clipboard content changed since typing.");
                            return;
                        }
                        if (_clipboardReader.TryClear())
                        {
                            Logger.LogInfo("Clipboard automatically cleared after credential auto-type.");
                            return;
                        }
                    }

                    if (Environment.TickCount64 >= giveUpAt) break;
                    await Task.Delay(500);
                }

                Logger.LogWarning("Clipboard auto-clear failed: another program is using the clipboard.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Clipboard auto-clear failed", ex);
            }

            Warn("The clipboard could not be cleared because another program is using it. It may still contain the credentials you typed.",
                "ClipTyper - Clipboard not cleared");
        }

        private void Warn(string message, string caption) => PostToUISync(() => _userPrompt.ShowWarning(message, caption));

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
            if (!disposing) return;

            lock (_runLock)
            {
                if (_disposed) return;
                _disposed = true;
                _currentRun?.Cancel();
            }

            if (!_noKeysBeingSent.Wait(DisposeTimeoutMs))
            {
                Logger.LogWarning("Typing did not stop in time while closing.");
            }
        }
    }
}
