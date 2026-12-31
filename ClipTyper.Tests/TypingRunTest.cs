using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>
    /// Which window a typing run types into, what stops it before the first character, and what
    /// happens to the clipboard afterwards.
    /// </summary>
    [Collection("SettingsState")]
    public sealed class TypingRunTest : IDisposable
    {
        private readonly FakeKeyboardSender _sender = new() { SimulatedDelayMs = 0 };
        private readonly FakeClipboardReader _clipboard = new();
        private readonly FakeUserPrompt _prompt = new();
        private readonly FakeTargetWindows _windows = new();
        private readonly TypingService _service;
        private readonly AppSettings _before = SettingsManager.Current.Clone();
        private readonly AppSettings _settings = SettingsManager.Current;

        public TypingRunTest()
        {
            _settings.CopyFrom(new AppSettings { CredentialStageDelayMs = 50 });
            _service = new TypingService(
                keyboardSender: _sender, clipboardReader: _clipboard, userPrompt: _prompt, windows: _windows);
        }

        public void Dispose()
        {
            _service.Dispose();
            _settings.CopyFrom(_before);
        }

        // ── The target window ───────────────────────────────────────

        [Fact]
        public async Task Shortcut_TypesIntoTheWindowThatWasActiveWhenItWasPressed()
        {
            _clipboard.OnRead = () => _windows.Foreground = FakeTargetWindows.Other;

            await _service.TriggerClipTypeAsync();

            // The typing loop compares it with the active window before every key
            Assert.Equal(FakeTargetWindows.Target, _sender.LastTarget);
            Assert.Empty(_windows.BroughtToFront);
        }

        [Fact]
        public async Task OverlayClick_LeavesTheFocusAlone_WhenTheTargetIsActive()
        {
            await _service.TriggerClipTypeAsync(FakeTargetWindows.Target);

            Assert.Equal(FakeTargetWindows.Target, _sender.LastTarget);
            Assert.Empty(_windows.BroughtToFront);
        }

        [Fact]
        public async Task OverlayClick_BringsTheTargetBack_WhenAnotherWindowIsActive()
        {
            _windows.Foreground = FakeTargetWindows.Other; // e.g. ClipTyper's own Settings

            await _service.TriggerClipTypeAsync(FakeTargetWindows.Target);

            Assert.Equal(new[] { FakeTargetWindows.Target }, _windows.BroughtToFront);
            Assert.Equal(FakeTargetWindows.Target, _sender.LastTarget);
        }

        [Theory]
        [InlineData("none", "no window is active")]
        [InlineData("own", "its own windows")]
        [InlineData("admin", "Administrator")]
        public async Task WindowThatCannotBeTypedInto_IsExplained_AndTheClipboardStaysUnread(string kind, string expectedMessage)
        {
            if (kind == "none") _windows.Foreground = IntPtr.Zero;
            if (kind == "own") _windows.OwnWindows.Add(FakeTargetWindows.Target);
            if (kind == "admin") _windows.BlockedWindows.Add(FakeTargetWindows.Target);

            await _service.TriggerClipTypeAsync();
            await _service.TriggerClipTypeAsync(_windows.Foreground);

            Assert.Equal(2, _prompt.WarningCount);
            Assert.Contains(expectedMessage, _prompt.LastWarningMessage, StringComparison.Ordinal);
            Assert.Equal(0, _clipboard.ReadCount);
            Assert.Equal(0, _sender.SendTextCallCount);
        }

        [Fact]
        public async Task Question_ReturnsToTheTargetAfterwards()
        {
            _settings.MaxTextLengthThreshold = 5;
            _prompt.OnConfirm = () => _windows.Foreground = FakeTargetWindows.Other;

            await _service.TriggerClipTypeAsync();

            Assert.Equal(1, _prompt.ConfirmationCount);
            Assert.Equal(new[] { FakeTargetWindows.Target }, _windows.BroughtToFront);
            Assert.Equal(1, _sender.SendTextCallCount);
        }

        // ── Escape, Stop Typing and closing before the first character ──

        [Fact]
        public async Task EscapeBeforeTheRun_DoesNotStopIt()
        {
            _sender.EscapePressed = true; // it closed a menu, for example

            await _service.TriggerClipTypeAsync();

            Assert.Equal(1, _sender.SendTextCallCount);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task EscapeOrStopTyping_WhileTheClipboardIsRead_StopsTheRun(bool stopTyping)
        {
            _clipboard.OnRead = () =>
            {
                if (stopTyping) _service.CancelTyping();
                else _sender.EscapePressed = true;
            };

            await _service.TriggerClipTypeAsync();

            Assert.Equal(0, _sender.SendTextCallCount);
            Assert.Equal(0, _prompt.WarningCount);
            Assert.False(_service.IsTyping);
        }

        [Fact]
        public async Task EscapeWhileAQuestionIsOpen_BelongsToTheQuestion()
        {
            _settings.MaxTextLengthThreshold = 5;
            _prompt.OnConfirm = () => _sender.EscapePressed = true;

            await _service.TriggerClipTypeAsync();

            Assert.Equal(1, _sender.SendTextCallCount);
        }

        [Fact]
        public async Task ClosedClipTyper_StartsNoRun()
        {
            _service.Dispose();

            await _service.TriggerClipTypeAsync();
            await _service.TriggerClipTypeAsync(FakeTargetWindows.Target);

            Assert.Equal(0, _clipboard.ReadCount);
            Assert.Equal(0, _sender.SendTextCallCount);
        }

        // ── The text ────────────────────────────────────────────────

        [Fact]
        public async Task ClipboardInUse_IsExplained_AndNotTakenForAnEmptyOne()
        {
            _clipboard.TimesInUse = 1;
            bool emptyFired = false;
            _service.ClipboardEmpty += () => emptyFired = true;

            await _service.TriggerClipTypeAsync();

            Assert.Equal(1, _prompt.WarningCount);
            Assert.Contains("could not be read", _prompt.LastWarningMessage, StringComparison.Ordinal);
            Assert.False(emptyFired);
            Assert.Equal(0, _sender.SendTextCallCount);
        }

        [Theory]
        [InlineData(true, 0)]
        [InlineData(false, 1)]
        public async Task OnlyInvisibleCharacters_CountAsNoText_WhenTheyAreRemoved(bool sanitize, int expectedTexts)
        {
            _settings.SanitizeInput = sanitize;
            _clipboard.TextToReturn = "\u200B\uFEFF";
            bool emptyFired = false;
            _service.ClipboardEmpty += () => emptyFired = true;

            await _service.TriggerClipTypeAsync();

            Assert.Equal(sanitize, emptyFired);
            Assert.Equal(expectedTexts, _sender.SendTextCallCount);
        }

        [Theory]
        [InlineData("admin\tsecret\r\n\u200B")]
        [InlineData("\uFEFFadmin\tsecret")]
        [InlineData("admin\u2028secret")]
        [InlineData("admin\vsecret")]
        public async Task Credentials_AreRecognizedDespiteInvisibleCharactersAndRareLineBreaks(string text)
        {
            _settings.CredentialAutoTypeMode = CredentialMode.AutoDetect;
            _clipboard.TextToReturn = text;

            await _service.TriggerClipTypeAsync();

            Assert.Equal(2, _sender.SendTextCallCount);
            Assert.Equal(1, _sender.SendVirtualKeyCallCount);
            Assert.Equal("secret", _sender.LastSentText);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task RareLineBreaks_AreTypedAsLineBreaks(bool sanitize)
        {
            _settings.SanitizeInput = sanitize;
            _clipboard.TextToReturn = "a\vb\fc\u0085d\u2028e\u2029f\r\ng";

            await _service.TriggerClipTypeAsync();

            Assert.Equal("a\nb\nc\nd\ne\nf\r\ng", _sender.LastSentText);
        }

        // ── Between username and password ───────────────────────────

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task PauseBeforeThePassword_NoticesAnotherWindowAndEscape(bool escape)
        {
            _settings.CredentialAutoTypeMode = CredentialMode.TabOnly;
            _clipboard.TextToReturn = "admin\tsecret";
            _sender.OnSend = () =>
            {
                if (_sender.SendVirtualKeyCallCount == 0) return;
                if (escape) _sender.EscapePressed = true;
                else _windows.Foreground = FakeTargetWindows.Other;
            };
            bool? completed = null;
            _service.TypingCompleted += result => completed = result;

            await _service.TriggerClipTypeAsync();

            Assert.Equal("admin", _sender.LastSentText);
            Assert.False(completed);
            Assert.Equal(escape ? 0 : 1, _prompt.WarningCount);
            if (!escape)
            {
                Assert.Contains("password was not typed", _prompt.LastWarningMessage, StringComparison.Ordinal);
            }
        }

        // ── Clearing the clipboard afterwards ───────────────────────

        private async Task TypeCredentialsAsync()
        {
            _settings.CredentialAutoTypeMode = CredentialMode.TabOnly;
            _settings.CredentialAutoClearClipboard = true;
            _settings.CredentialAutoClearDelaySeconds = 1;
            _clipboard.TextToReturn = "admin\tsecret";
            await _service.TriggerClipTypeAsync();
            Assert.Equal("secret", _sender.LastSentText);
        }

        [Fact]
        public async Task ClipboardInUse_IsClearedAsSoonAsItIsFree()
        {
            await TypeCredentialsAsync();
            _clipboard.TimesInUse = 2;

            Assert.True(SpinWait.SpinUntil(() => _clipboard.ClearCalled, TimeSpan.FromSeconds(10)));
            Assert.Equal(0, _prompt.WarningCount);
        }

        [Fact]
        public async Task ClipboardThatCannotBeCleared_IsReported()
        {
            _service.ClearClipboardTimeoutMs = 100;
            await TypeCredentialsAsync();
            _clipboard.TimesInUse = int.MaxValue;

            Assert.True(SpinWait.SpinUntil(() => _prompt.WarningCount > 0, TimeSpan.FromSeconds(10)));
            Assert.Contains("could not be cleared", _prompt.LastWarningMessage, StringComparison.Ordinal);
            Assert.False(_clipboard.ClearCalled);
        }
    }
}
