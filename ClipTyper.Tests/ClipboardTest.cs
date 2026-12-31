using System.Collections.Specialized;
using System.Runtime.InteropServices;
using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>
    /// Plays the other program: a window on a thread of its own that fills, empties or blocks the
    /// clipboard. At the end it puts back the text that was there before.
    /// </summary>
    public sealed class OtherProgram : IDisposable
    {
        private readonly Thread _thread;
        private readonly string _before;
        private Form _window = null!;

        public OtherProgram()
        {
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _window = new Form { ShowInTaskbar = false };
                _ = _window.Handle;
                ready.Set();
                Application.Run();
                _window.Dispose();
            });
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait();
            new WindowsClipboardReader().TryReadText(out _before);
        }

        /// <summary>Runs the action in the other program and passes on its exception.</summary>
        public void Do(Action<IntPtr> action) => _window.Invoke(() => action(_window.Handle));

        public void Dispose()
        {
            Do(_ =>
            {
                if (_before.Length > 0) Clipboard.SetText(_before);
                else Clipboard.Clear();
            });
            _window.BeginInvoke(Application.ExitThread);
            _thread.Join();
        }
    }

    /// <summary><see cref="WindowsClipboardReader"/> on the real clipboard.</summary>
    public sealed class ClipboardTest(OtherProgram other) : IClassFixture<OtherProgram>
    {
        [DllImport("user32.dll")]
        private static extern bool OpenClipboard(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool CloseClipboard();

        private readonly WindowsClipboardReader _reader = new();

        private string Read()
        {
            Assert.True(_reader.TryReadText(out string text));
            return text;
        }

        [Theory]
        [InlineData("admin\tsecret\r\n")]
        [InlineData("ä ö ü ß € 日本 \U0001F600")]
        [InlineData(" ")]
        public void Text_IsReadAsItIs(string text)
        {
            other.Do(_ => Clipboard.SetText(text));
            Assert.Equal(text, Read());
        }

        [Fact]
        public void LongText_IsReadCompletely()
        {
            string text = string.Concat(Enumerable.Range(0, 20_000).Select(i => $"line {i}\r\n"));
            other.Do(_ => Clipboard.SetText(text));
            Assert.Equal(text, Read());
        }

        [Fact]
        public void TextThatIsDeliveredOnDemand_IsRead()
        {
            // Office and many other programs copy this way: nothing is handed over until somebody reads it
            other.Do(_ => Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, "on demand"), copy: false));
            Assert.Equal("on demand", Read());
        }

        [Fact]
        public void EmptyClipboardAndOtherContent_AreNoTextButNoFailure()
        {
            other.Do(_ => Clipboard.Clear());
            Assert.Equal("", Read());

            other.Do(_ => Clipboard.SetFileDropList(new StringCollection { @"C:\Windows" }));
            Assert.Equal("", Read());
        }

        [Fact]
        public void ClearedClipboard_HasNoTextLeft()
        {
            other.Do(_ => Clipboard.SetText("secret"));
            Assert.True(_reader.TryClear());
            Assert.Equal("", Read());
        }

        [Fact]
        public void ClipboardThatAnotherProgramHoldsOpen_IsReportedAsSuch()
        {
            other.Do(_ => Clipboard.SetText("secret"));

            other.Do(window => Assert.True(OpenClipboard(window)));
            try
            {
                Assert.False(_reader.TryReadText(out string whileOpen));
                Assert.Equal("", whileOpen);
                Assert.False(_reader.TryClear());
            }
            finally
            {
                other.Do(_ => CloseClipboard());
            }

            Assert.Equal("secret", Read());
        }
    }
}
