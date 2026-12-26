using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>Entries in Windows, second start, and the messages that ask ClipTyper to end.</summary>
    public class StartAndExitTest
    {
        // ── Start menu shortcut and autostart ───────────────────────

        [Theory]
        // portable, Setup copy, Setup copy elsewhere, entries point here, answer, autostart on | ask, shortcut, autostart
        [InlineData(true, false, false, false, null, true, false, false, null)]     // portable: never adds anything
        [InlineData(true, false, false, true, true, true, false, false, null)]
        [InlineData(false, true, false, false, null, true, false, true, true)]      // installed by Setup
        [InlineData(false, true, false, true, null, false, false, true, false)]     // ... autostart switched off
        [InlineData(false, false, true, false, null, true, false, false, null)]     // another copy is installed: leave its entries alone
        [InlineData(false, false, true, false, true, false, false, false, null)]
        [InlineData(false, false, false, false, null, true, true, false, null)]     // plain EXE, first start: ask
        [InlineData(false, false, false, true, null, true, false, true, true)]      // v1.8.1 added the entries without asking
        [InlineData(false, false, false, true, null, false, false, true, false)]
        [InlineData(false, false, false, false, true, true, false, true, true)]     // yes; the EXE may have been moved since
        [InlineData(false, false, false, false, true, false, false, true, false)]
        [InlineData(false, false, false, false, false, false, false, false, null)]  // no
        [InlineData(false, false, false, false, false, true, false, false, true)]   // no, later switched on in Settings
        public void StartupEntries_OnlyWhatThisCopyMayAdd(
            bool isPortable, bool isSetupCopy, bool setupCopyElsewhere, bool entriesPointHere, bool? answer, bool autoStartEnabled,
            bool expectedAsk, bool expectedShortcut, bool? expectedAutoStart)
        {
            var entries = InstallHelper.DecideStartupEntries(
                isPortable, isSetupCopy, setupCopyElsewhere, entriesPointHere, answer, autoStartEnabled);

            Assert.Equal(new StartupEntries(expectedAsk, expectedShortcut, expectedAutoStart), entries);
        }

        [Theory]
        [InlineData(@"C:\Users\me\AppData\Local\Programs\ClipTyper\ClipTyper.exe", @"C:\Users\me\AppData\Local\Programs\ClipTyper\", true)]
        [InlineData(@"C:\Users\me\AppData\Local\Programs\ClipTyper\ClipTyper.exe", @"c:\users\ME\appdata\local\programs\cliptyper", true)]
        [InlineData(@"C:\Users\me\AppData\Local\Programs\ClipTyper\ClipTyper.exe", "\"C:\\Users\\me\\AppData\\Local\\Programs\\ClipTyper\"", true)]
        [InlineData(@"C:\Users\me\Downloads\ClipTyper.exe", @"C:\Users\me\AppData\Local\Programs\ClipTyper\", false)]
        [InlineData(@"C:\Users\me\AppData\Local\Programs\ClipTyper\old\ClipTyper.exe", @"C:\Users\me\AppData\Local\Programs\ClipTyper\", false)]
        [InlineData(@"C:\Tools\ClipTyper.exe", null, false)]
        [InlineData(@"C:\Tools\ClipTyper.exe", "", false)]
        [InlineData(@"C:\Tools\ClipTyper.exe", "C:\\Tools\0", false)]
        public void IsInFolder_ComparesTheFolderOnly(string exePath, string? folder, bool expected)
        {
            Assert.Equal(expected, InstallHelper.IsInFolder(exePath, folder));
        }

        [Fact]
        public void StartupQuestion_NamesTheFile_AndHasPlainAnswers()
        {
            var question = InstallHelper.StartupQuestion();
            var page = Dialogs.BuildConfirmationPage(question, out var confirm);

            Assert.Contains(Environment.ProcessPath!, page.Text, StringComparison.Ordinal);
            Assert.Contains("Settings > General", page.Text, StringComparison.Ordinal);
            Assert.Equal("Yes", confirm.Text);
            Assert.Equal("No", page.Buttons[1].Text);
            Assert.True(page.AllowCancel); // Esc means no
            Assert.Equal(TaskDialogIcon.None, page.Icon);
        }

        // ── Second start ────────────────────────────────────────────

        private sealed class MessageWindow : Form
        {
            public int Received { get; private set; }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == SingleInstance.ShowSettingsMessage) Received++;
                if (ShutdownMessages.Handle(ref m, Application.ExitThread)) return;
                base.WndProc(ref m);
            }
        }

        [Fact]
        public void SecondStart_ReachesTheRunningClipTyper()
        {
            StaThread.Run(() =>
            {
                string title = "ClipTyper test " + Guid.NewGuid().ToString("N");
                using var window = new MessageWindow { Text = title };
                _ = window.Handle; // never shown, like the real one

                Assert.True(SingleInstance.ShowSettingsOfRunningInstance(title));
                Application.DoEvents();

                Assert.Equal(1, window.Received);
            });
        }

        [Fact]
        public void SecondStart_WithoutAReachableWindow_SaysSo()
        {
            Assert.False(SingleInstance.ShowSettingsOfRunningInstance("ClipTyper test " + Guid.NewGuid().ToString("N")));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void StartAsAdministrator_TakesThePlaceOfTheRunningClipTyper(bool runningOneAnswers)
        {
            using (var free = SingleInstance.TryAcquire())
            {
                if (free == null) return; // a real ClipTyper is running on this PC
                free.ReleaseMutex();
            }

            string title = "ClipTyper test " + Guid.NewGuid().ToString("N");
            using var started = new ManualResetEventSlim();
            using var end = new ManualResetEventSlim();
            var running = new Thread(() =>
            {
                using var mutex = SingleInstance.TryAcquire();
                using var window = new MessageWindow { Text = title };
                _ = window.Handle;
                started.Set();
                if (runningOneAnswers) Application.Run(); // until it is asked to end
                else end.Wait();
                mutex!.ReleaseMutex();
            });
            running.SetApartmentState(ApartmentState.STA);
            running.Start();
            started.Wait();

            using var ours = SingleInstance.ReplaceRunningInstance(title, timeoutMs: runningOneAnswers ? 10_000 : 300);

            Assert.Equal(runningOneAnswers, ours != null);
            ours?.ReleaseMutex();
            end.Set();
            running.Join();
        }

        [Fact]
        public void TryAcquire_OnlyOneAtATime()
        {
            using var first = SingleInstance.TryAcquire();
            if (first == null) return; // a real ClipTyper is running on this PC

            Assert.Null(SingleInstance.TryAcquire());
            first.ReleaseMutex();
        }

        // ── Messages that ask ClipTyper to end ──────────────────────

        [Theory]
        [InlineData(ShutdownMessages.WM_QUERYENDSESSION, 0, true, false, 1)]  // may Windows sign out? yes, but keep running
        [InlineData(ShutdownMessages.WM_ENDSESSION, 0, true, false, 0)]       // another program cancelled it
        [InlineData(ShutdownMessages.WM_ENDSESSION, 1, true, true, 0)]
        [InlineData(ShutdownMessages.WM_CLOSE, 0, true, true, 0)]
        [InlineData(GlobalHotkey.WM_HOTKEY, 1, false, false, 77)]             // anything else is left alone
        public void ShutdownMessages_ExitOnlyWhenItIsCertain(int message, int wParam, bool expectedHandled, bool expectedExit, int expectedResult)
        {
            int exits = 0;
            var m = Message.Create(IntPtr.Zero, message, wParam, IntPtr.Zero);
            m.Result = 77;

            bool handled = ShutdownMessages.Handle(ref m, () => exits++);

            Assert.Equal(expectedHandled, handled);
            Assert.Equal(expectedExit ? 1 : 0, exits);
            Assert.Equal(expectedResult, (int)m.Result);
        }

        [Fact]
        public void Overlay_AsksToClose_InsteadOfClosingItself()
        {
            StaThread.Run(() =>
            {
                using var overlay = new OverlayForm(_ => { });
                int requests = 0;
                overlay.CloseRequested += () => requests++;
                _ = overlay.Handle;

                Assert.Equal(1, SendMessageW(overlay.Handle, ShutdownMessages.WM_QUERYENDSESSION, 0, 0));
                Assert.Equal(0, requests);
                _ = SendMessageW(overlay.Handle, ShutdownMessages.WM_ENDSESSION, 1, 0);

                Assert.Equal(1, requests);
                Assert.False(overlay.IsDisposed);
            });
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern nint SendMessageW(IntPtr hWnd, int msg, nint wParam, nint lParam);
    }
}
