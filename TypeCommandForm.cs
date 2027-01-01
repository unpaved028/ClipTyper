using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// Small window of "ClipTyper.exe --type": shows which window will get the text and types only after a
    /// click on "Type". It never takes the focus, so the cursor stays in the target window. It never
    /// shows the text.
    /// </summary>
    internal sealed class TypeCommandForm : Form
    {
        private const int Gap = 16; // 96-DPI pixels, also the distance from the screen edge

        private readonly Label _heading;
        private readonly Label _target;
        private readonly Button _typeButton;
        private readonly Button _cancelButton;
        private readonly Font _headingFont = new("Segoe UI Semibold", 10f);
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 150 };
        private readonly Stream _input;
        private readonly ITargetWindows _windows;
        private readonly IKeyboardSender? _keyboardSender;
        private readonly IUserPrompt? _userPrompt;
        private readonly TargetPicker _picker;
        private TypingService? _typingService; // set as soon as the text is there

        /// <summary>The whole text was typed.</summary>
        public bool Typed { get; private set; }

        /// <summary>Why there was nothing to type, or null.</summary>
        public string? Problem { get; private set; }

        /// <param name="input">Where the text comes from. Read until its end, which may take a while: the
        /// password manager may still be asking the user to unlock it.</param>
        public TypeCommandForm(
            Stream input,
            ITargetWindows? windows = null,
            IKeyboardSender? keyboardSender = null,
            IUserPrompt? userPrompt = null)
        {
            _input = input;
            _windows = windows ?? new WindowsTargetWindows();
            _keyboardSender = keyboardSender;
            _userPrompt = userPrompt;
            IntPtr startWindow = _windows.GetForegroundWindow();
            _picker = new TargetPicker(startWindow);

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "ClipTyper";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(380, 124);

            _heading = new Label { Font = _headingFont, UseMnemonic = false, Location = new Point(Gap, 12), Size = new Size(348, 22) };
            _target = new Label { AutoEllipsis = true, UseMnemonic = false, Location = new Point(Gap, 40), Size = new Size(348, 20) };
            _typeButton = new Button { Text = "Type", Enabled = false, Location = new Point(178, 80), Size = new Size(86, 28) };
            _typeButton.Click += async (_, _) => await TypeAsync();
            _cancelButton = new Button { Text = "Cancel", Location = new Point(276, 80), Size = new Size(86, 28) };
            _cancelButton.Click += (_, _) => CancelOrStop();
            Controls.AddRange(new Control[] { _heading, _target, _typeButton, _cancelButton });
            ResumeLayout(false);

            var area = Screen.FromHandle(startWindow).WorkingArea;
            Load += (_, _) =>
            {
                int gap = LogicalToDeviceUnits(Gap);
                Location = new Point(area.Right - Width - gap, area.Bottom - Height - gap);
            };

            _timer.Tick += (_, _) => RefreshTarget();
            RefreshTarget();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _timer.Start();

            string? text = null;
            string error = "";
            try
            {
                text = await Task.Run(() => PipedText.Read(_input, out error));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = "The text could not be read.";
            }
            if (IsDisposed) return; // cancelled meanwhile

            if (text == null)
            {
                Problem = error;
                Close();
                return;
            }

            _typingService = new TypingService(
                keyboardSender: _keyboardSender,
                clipboardReader: new PipedText(text),
                userPrompt: _userPrompt,
                windows: _windows);
            _typingService.ProgressChanged += (isTyping, current, total) =>
            {
                if (isTyping && total > 0) _heading.Text = $"Typing… {current * 100 / total} %  (Esc stops)";
            };
            _typingService.TypingCompleted += completed => Typed = completed;
            _typingService.ClipboardEmpty += () => Problem = "The text contains only invisible characters.";
            RefreshTarget();
        }

        /// <summary>Follows the active window until typing starts.</summary>
        internal void RefreshTarget()
        {
            if (_typingService?.IsTyping == true) return;

            IntPtr foreground = _windows.GetForegroundWindow();
            _picker.Update(foreground, _windows.IsOwnWindow(foreground));
            bool hasTarget = _picker.Target != IntPtr.Zero;

            _heading.Text = _typingService == null ? "Waiting for the text…"
                : hasTarget ? "Type the text into this window?"
                : "Click into the window for the text";
            _target.Text = hasTarget ? "Target: " + Describe(_picker.Target) : "Target: none yet";
            _typeButton.Enabled = _typingService != null && hasTarget;
        }

        /// <summary>The title alone can be misleading: any program chooses its own.</summary>
        private string Describe(IntPtr window)
        {
            string title = NativeMethods.GetWindowTitle(window);
            string program = _windows.GetProcessName(window) ?? "unknown program";
            return title.Length == 0 ? program : $"{program} - {title}";
        }

        private async Task TypeAsync()
        {
            if (_typingService == null || _picker.Target == IntPtr.Zero) return;

            _timer.Stop();
            _typeButton.Enabled = false;
            _cancelButton.Text = "Stop";
            // One attempt only: afterwards the text is gone, whatever the result
            await _typingService.TriggerClipTypeAsync(_picker.Target);
            if (!IsDisposed) Close();
        }

        private void CancelOrStop()
        {
            if (_typingService?.IsTyping == true) _typingService.CancelTyping();
            else Close();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000008; // WS_EX_TOPMOST; with the TopMost property the window would take the focus when it opens
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE: a click leaves the focus where it is
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_MOUSEACTIVATE = 0x0021;
            const int MA_NOACTIVATE = 0x0003;
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _typingService?.Dispose(); // stops typing and waits for the end of the current key
                _headingFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
