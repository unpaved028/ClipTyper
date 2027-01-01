using System.Text;
using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>"ClipTyper.exe --type": when it runs, which text it accepts and when it types.</summary>
    [Collection("SettingsState")]
    public sealed class TypeCommandTest : IDisposable
    {
        private static readonly IntPtr Terminal = new(100);

        private readonly AppSettings _before = SettingsManager.Current.Clone();

        public TypeCommandTest() => SettingsManager.Current.CopyFrom(new AppSettings());

        public void Dispose() => SettingsManager.Current.CopyFrom(_before);

        // ── Whether it runs ─────────────────────────────────────────

        [Fact]
        public void IsOffByDefault()
        {
            Assert.False(new AppSettings().AllowTypeCommand);
            Assert.Contains("switched off",
                TypeCommand.FindObstacle(new[] { "--type" }, new AppSettings(), true)!.Value.Heading, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(true, "--type")]
        [InlineData(true, "--TYPE")]
        [InlineData(true, "secret", "--type")]
        [InlineData(false)]
        [InlineData(false, "type")]
        [InlineData(false, "--typewriter")]
        public void IsRequested_OnlyByItsArgument(bool expected, params string[] args)
        {
            Assert.Equal(expected, TypeCommand.IsRequested(args));
        }

        [Fact]
        public void PasswordAsArgument_IsRefused_AndNotRepeated()
        {
            var obstacle = TypeCommand.FindObstacle(
                new[] { "--type", "hunter2" }, new AppSettings { AllowTypeCommand = true }, true);

            Assert.NotNull(obstacle);
            Assert.DoesNotContain("hunter2", obstacle.Value.Heading + obstacle.Value.Text, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData(true, true)]
        [InlineData(false, false)]
        public void NeedsAPipe(bool isInputRedirected, bool expectedToRun)
        {
            var obstacle = TypeCommand.FindObstacle(
                new[] { "--type" }, new AppSettings { AllowTypeCommand = true }, isInputRedirected);

            Assert.Equal(expectedToRun, obstacle == null);
        }

        // ── The text ────────────────────────────────────────────────

        private static string? Read(byte[] bytes, out string error)
        {
            using var stream = new MemoryStream(bytes);
            return PipedText.Read(stream, out error);
        }

        [Theory]
        [InlineData("secret", "secret")]
        [InlineData("secret\n", "secret")]
        [InlineData("secret\r\n", "secret")]
        [InlineData(" secret \r\n\r\n", " secret ")]
        [InlineData("admin\tsecret\n", "admin\tsecret")]
        [InlineData("Pässwört€😀\n", "Pässwört€😀")]
        public void Read_TakesUtf8_WithoutTheLastLineBreak(string input, string expected)
        {
            Assert.Equal(expected, Read(Encoding.UTF8.GetBytes(input), out string error));
            Assert.Equal("", error);
        }

        [Fact]
        public void Read_UnderstandsByteOrderMarks()
        {
            Assert.Equal("ä1", Read(new byte[] { 0xEF, 0xBB, 0xBF, 0xC3, 0xA4, 0x31 }, out _));
            Assert.Equal("ä1", Read(new byte[] { 0xFF, 0xFE, 0xE4, 0x00, 0x31, 0x00 }, out _));
        }

        [Theory]
        [InlineData(new byte[] { 0x61, 0xE4, 0x62 })]             // ä in the Windows code page
        [InlineData(new byte[] { 0x61, 0x84, 0x62 })]             // ä in the console code page
        [InlineData(new byte[] { 0x61, 0x00, 0x62, 0x00 })]       // UTF-16 without a mark
        public void Read_RefusesOtherEncodings_InsteadOfGuessing(byte[] bytes)
        {
            Assert.Null(Read(bytes, out string error));
            Assert.Contains("UTF-8", error, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("")]
        [InlineData("\r\n")]
        public void Read_SaysWhenNothingArrived(string input)
        {
            Assert.Null(Read(Encoding.UTF8.GetBytes(input), out string error));
            Assert.Contains("No text arrived", error, StringComparison.Ordinal);
        }

        [Fact]
        public void Read_StopsAtTheLimit()
        {
            Assert.NotNull(Read(Enumerable.Repeat((byte)'a', PipedText.MaxBytes).ToArray(), out _));
            Assert.Null(Read(Enumerable.Repeat((byte)'a', PipedText.MaxBytes + 1).ToArray(), out string error));
            Assert.Contains("too long", error, StringComparison.Ordinal);
        }

        // ── The target ──────────────────────────────────────────────

        [Fact]
        public void TargetPicker_IgnoresTheTerminal_UntilAnotherWindowWasActive()
        {
            var picker = new TargetPicker(Terminal);

            picker.Update(Terminal, isOwn: false);
            Assert.Equal(IntPtr.Zero, picker.Target);

            picker.Update(FakeTargetWindows.Target, isOwn: false);
            Assert.Equal(FakeTargetWindows.Target, picker.Target);

            picker.Update(FakeTargetWindows.Other, isOwn: true);
            picker.Update(IntPtr.Zero, isOwn: false);
            Assert.Equal(FakeTargetWindows.Target, picker.Target);

            picker.Update(Terminal, isOwn: false); // chosen on purpose now
            Assert.Equal(Terminal, picker.Target);
        }

        // ── The window ──────────────────────────────────────────────

        /// <summary>Runs the window; the steps are tried one after the other until each one succeeds.</summary>
        private static (TypeCommandForm Form, FakeKeyboardSender Sender, FakeUserPrompt Prompt) RunWindow(
            string input, FakeTargetWindows windows, params Func<TypeCommandForm, bool>[] steps)
        {
            var sender = new FakeKeyboardSender { SimulatedDelayMs = 0 };
            var prompt = new FakeUserPrompt();
            TypeCommandForm form = null!;
            StaThread.Run(() =>
            {
                form = new TypeCommandForm(new MemoryStream(Encoding.UTF8.GetBytes(input)), windows, sender, prompt);
                int next = 0;
                long giveUpAt = Environment.TickCount64 + 10_000;
                using var timer = new System.Windows.Forms.Timer { Interval = 20 };
                timer.Tick += (_, _) =>
                {
                    if (next < steps.Length && steps[next](form)) next++;
                    if (Environment.TickCount64 > giveUpAt) form.Close();
                };
                timer.Start();
                Application.Run(form);
                Assert.Equal(steps.Length, next);
            });
            return (form, sender, prompt);
        }

        private static Button ButtonOf(Form form, int index) => form.Controls.OfType<Button>().ElementAt(index);

        private static bool Click(Form form, int index)
        {
            var button = ButtonOf(form, index);
            if (!button.Enabled) return false;
            button.PerformClick();
            return true;
        }

        private static bool IsWaitingForATarget(Form form) =>
            form.Controls.OfType<Label>().Any(l => l.Text == "Click into the window for the text");

        [Fact]
        public void Window_TypesIntoTheChosenWindow_AfterTheClickOnly()
        {
            var windows = new FakeTargetWindows { Foreground = Terminal };

            var (form, sender, prompt) = RunWindow("secret\r\n", windows,
                f =>
                {
                    if (!IsWaitingForATarget(f)) return false;
                    Assert.False(ButtonOf(f, 0).Enabled);
                    windows.Foreground = FakeTargetWindows.Target;
                    return true;
                },
                f => Click(f, 0));

            Assert.True(form.Typed);
            Assert.Null(form.Problem);
            Assert.Equal("secret", sender.LastSentText);
            Assert.Equal(1, sender.SendTextCallCount);
            Assert.Equal(FakeTargetWindows.Target, sender.LastTarget);
            Assert.Equal(0, prompt.WarningCount);
        }

        [Fact]
        public void Window_Cancel_TypesNothing()
        {
            var windows = new FakeTargetWindows { Foreground = Terminal };

            var (form, sender, _) = RunWindow("secret", windows,
                f => IsWaitingForATarget(f) && Click(f, 1));

            Assert.False(form.Typed);
            Assert.Equal(0, sender.SendTextCallCount);
        }

        [Fact]
        public void Window_ClosesWithAReason_WhenNoTextArrives()
        {
            var (form, sender, _) = RunWindow("", new FakeTargetWindows());

            Assert.Contains("No text arrived", form.Problem, StringComparison.Ordinal);
            Assert.Equal(0, sender.SendTextCallCount);
        }

        [Fact]
        public void Window_AdministratorTarget_IsExplained()
        {
            var windows = new FakeTargetWindows { Foreground = Terminal };
            windows.BlockedWindows.Add(FakeTargetWindows.Target);

            var (form, sender, prompt) = RunWindow("secret", windows,
                f => { windows.Foreground = FakeTargetWindows.Target; return true; },
                f => Click(f, 0));

            Assert.False(form.Typed);
            Assert.Equal(1, prompt.WarningCount);
            Assert.Equal(0, sender.SendTextCallCount);
        }

        // ── The settings file ───────────────────────────────────────

        [Theory]
        [InlineData(null)]
        [InlineData("{ damaged")]
        public void ReadOnlyLoad_LeavesTheFolderAlone(string? content)
        {
            string folder = Directory.CreateTempSubdirectory("ClipTyper").FullName;
            string file = Path.Combine(folder, "settings.json");
            if (content != null) File.WriteAllText(file, content);
            SettingsManager.SetSettingsFileForTesting(file);
            try
            {
                Assert.False(SettingsManager.Load(readOnly: true).AllowTypeCommand);
                SettingsManager.Save();

                Assert.Equal(content == null ? 0 : 1, Directory.GetFiles(folder).Length);
                if (content != null) Assert.Equal(content, File.ReadAllText(file));
            }
            finally
            {
                SettingsManager.Load(); // ends the read-only state
                SettingsManager.SetSettingsFileForTesting(null);
                Directory.Delete(folder, recursive: true);
            }
        }
    }
}
