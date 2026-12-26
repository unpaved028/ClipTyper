using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ClipTyper
{
    /// <summary>
    /// A floating, borderless, semi-transparent overlay button that provides
    /// a clickable alternative to the global hotkey for triggering clip-type.
    /// Designed for fullscreen RDP sessions where global hotkeys are forwarded
    /// to the remote session.
    /// </summary>
    public class OverlayForm : Form
    {
        // ── Size & Scale Constants ──────────────────────────────────
        private const int BaseSize         = 128;  // Base size in pixels (100% scale at 96 DPI)

        // ── Peek / animation constants ──────────────────────────────
        private const double OpacityNormal = 0.7;
        private const double OpacityHover  = 0.95;
        private const int AnimationStepMs  = 15;   // Timer interval for slide animation
        private const int AnimationTotalMs = 200;  // Total slide duration
        private const int DisplayChangeDelayMs = 1000;  // monitors settle, then the overlay is placed

        // ── Fields ──────────────────────────────────────────────────
        private Icon? _overlayIcon128;   // 128×128 from media/ClipTyper_128.ico
        private Icon? _overlayIcon256;   // 256×256 from media/ClipTyper_256.ico
        private PictureBox _iconBox = null!;
        private ContextMenuStrip _overlayMenu = null!;

        // Drag state
        private bool _isDragging;
        private Point _dragOffset;
        private bool _hasDragged;
        private bool _isSecondClick;      // of a double-click
        private Point _dragStartScreenPos;

        // Place: the monitor the overlay belongs to, and the edge it is parked at (see OverlayPlacement)
        private Screen _screen;
        private ScreenEdge _edge = ScreenEdge.None;
        private int _scalePercent;
        private bool _placeIsTemporary;   // its own monitor is not connected: do not overwrite the stored place
        private System.Windows.Forms.Timer _displayChangeTimer = null!;

        // Slide animation at an edge
        private System.Windows.Forms.Timer _peekTimer = null!;
        private Point _slideTarget;
        private int _slideStep;           // pixels per timer tick

        // Focus tracking — polls the foreground window so we know which window to type into when the
        // overlay is clicked while a window of ClipTyper is active.
        private System.Windows.Forms.Timer _focusTracker = null!;
        private IntPtr _lastForegroundWindow = IntPtr.Zero;

        // Callbacks for clip-typing and cancellation
        private readonly Action<IntPtr> _triggerClipType;
        private readonly Action? _stopTyping;
        private readonly Func<bool>? _isTypingQuery;
        private ToolStripMenuItem? _stopTypingMenuItem;
        private ToolStripSeparator? _stopTypingSeparator;

        // Initialization state
        private bool _isInitialized;

        /// <summary>
        /// Raised when Windows, Setup or another program asks ClipTyper to end.
        /// </summary>
        public event Action? CloseRequested;
        private readonly Action _raiseCloseRequested;

        /// <summary>
        /// Raised when the user selects "Hide Overlay" from the context menu.
        /// </summary>
        public event Action? OverlayHidden;

        /// <summary>
        /// Raised when the user changes the overlay scale from the context menu.
        /// </summary>
        public event Action<int>? ScaleChanged;

        // ── Constructor ─────────────────────────────────────────────

        /// <param name="triggerClipType">
        /// Callback to invoke when the user clicks the overlay to start typing, with the window to type
        /// into (zero if none is known).
        /// </param>
        /// <param name="onStopTyping">
        /// Optional callback to invoke when user requests typing cancellation from the overlay.
        /// </param>
        /// <param name="isTypingQuery">
        /// Optional callback querying whether typing is actively running.
        /// </param>
        public OverlayForm(Action<IntPtr> triggerClipType, Action? onStopTyping = null, Func<bool>? isTypingQuery = null)
        {
            _triggerClipType = triggerClipType;
            _stopTyping = onStopTyping;
            _isTypingQuery = isTypingQuery;
            _raiseCloseRequested = () => CloseRequested?.Invoke();
            _screen = Monitors.Find(Screen.AllScreens, SettingsManager.Current, out _);
            InitializeForm();
            InitializeIcon();
            ApplyScale(SettingsManager.Current.OverlayScalePercent);
            InitializeContextMenu();
            InitializeFocusTracker();
            InitializePeekTimer();
            InitializeDisplayChangeHandling();
            _isInitialized = true;
        }

        // ── Initialization ──────────────────────────────────────────

        private void InitializeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Opacity = OpacityNormal;
            // Near-black instead of Magenta to avoid visible purple fringe
            // from anti-aliasing when the icon is composited.
            BackColor = Color.FromArgb(1, 1, 1);
            TransparencyKey = Color.FromArgb(1, 1, 1);

            // Size is applied after InitializeIcon() in the constructor
            Size = new Size(BaseSize, BaseSize);
        }

        private void InitializeIcon()
        {
            _overlayIcon128 = LoadEmbeddedIcon("ClipTyper.icon_overlay.ico", 128);
            _overlayIcon256 = LoadEmbeddedIcon("ClipTyper.icon_large.ico", 256);

            _iconBox = new PictureBox
            {
                Dock = DockStyle.Fill,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };

            UpdateIconImage();

            _iconBox.MouseDown += OnIconMouseDown;
            _iconBox.MouseMove += OnIconMouseMove;
            _iconBox.MouseUp += OnIconMouseUp;
            _iconBox.MouseEnter += OnMouseEnterOverlay;
            _iconBox.MouseLeave += OnMouseLeaveOverlay;

            Controls.Add(_iconBox);
        }

        private bool _hasUpdateBadge;

        /// <summary>
        /// Enables or disables the red update badge on the overlay icon.
        /// </summary>
        public void SetUpdateBadge(bool hasBadge)
        {
            if (_hasUpdateBadge != hasBadge)
            {
                _hasUpdateBadge = hasBadge;
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(UpdateIconImage));
                }
                else
                {
                    UpdateIconImage();
                }
            }
        }

        private bool _isTyping;
        private int _typingCurrent;
        private int _typingTotal;
        private bool _isTypingCompleted;
        private DateTime _typingStartTime;
        private System.Windows.Forms.Timer? _completedResetTimer;
        private DateTime _lastIconUpdate = DateTime.MinValue;

        /// <summary>
        /// Updates the typing visual state on the overlay (pulsing border, typing progress, completion checkmark).
        /// </summary>
        public void SetTypingState(bool isTyping, int current = 0, int total = 0, bool completed = false)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetTypingState(isTyping, current, total, completed)));
                return;
            }

            bool stateChanged = (_isTyping != isTyping) || (_isTypingCompleted != completed);
            _isTyping = isTyping;
            if (isTyping && _typingStartTime == default)
            {
                _typingStartTime = DateTime.Now;
            }
            else if (!isTyping && !completed)
            {
                _typingStartTime = default;
            }

            _typingCurrent = current;
            _typingTotal = total;
            _isTypingCompleted = completed;

            if (completed)
            {
                _typingStartTime = default;
                _completedResetTimer?.Stop();
                _completedResetTimer?.Dispose();
                _completedResetTimer = new System.Windows.Forms.Timer { Interval = 1000 };
                _completedResetTimer.Tick += (s, e) =>
                {
                    _completedResetTimer.Stop();
                    _isTypingCompleted = false;
                    UpdateIconImage();
                };
                _completedResetTimer.Start();
            }

            // Throttle icon updates during active typing (max 20 FPS / 50ms) unless state changed or complete (TD-44)
            var now = DateTime.UtcNow;
            if (stateChanged || completed || current == total || (now - _lastIconUpdate).TotalMilliseconds >= 50)
            {
                _lastIconUpdate = now;
                UpdateIconImage();
            }
        }

        /// <summary>
        /// Selects the best icon for the current form size: up to 128 px the 128px icon,
        /// above (large scale or high-DPI monitors) the 256px icon, so it is only ever scaled down.
        /// Draws a red update badge in top-right corner if _hasUpdateBadge is true.
        /// Draws typing progress or completion checkmark when active.
        /// </summary>
        private void UpdateIconImage()
        {
            if (_iconBox == null) return;
            var oldImage = _iconBox.Image;
            var icon = Width > BaseSize ? _overlayIcon256 : _overlayIcon128;
            var bmp = icon?.ToBitmap();

            if (bmp != null)
            {
                using var g = Graphics.FromImage(bmp);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                if (_hasUpdateBadge)
                {
                    int badgeSize = Math.Max(12, bmp.Width / 6);
                    int margin = badgeSize / 4;
                    int x = bmp.Width - badgeSize - margin;
                    int y = margin;
                    using (var whiteBrush = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(whiteBrush, x - 2, y - 2, badgeSize + 4, badgeSize + 4);
                    }
                    using (var redBrush = new SolidBrush(Color.Red))
                    {
                        g.FillEllipse(redBrush, x, y, badgeSize, badgeSize);
                    }
                }

                if (_isTyping)
                {
                    // Draw pulsing border ring around icon
                    int pulseAlpha = (int)(128 + 127 * Math.Sin(DateTime.Now.Millisecond / 100.0));
                    using var pen = new Pen(Color.FromArgb(pulseAlpha, 0, 120, 215), Math.Max(4, bmp.Width / 16));
                    g.DrawEllipse(pen, pen.Width / 2, pen.Width / 2, bmp.Width - pen.Width, bmp.Height - pen.Width);

                    // Show progress if typing > 3s or total length is known
                    if ((DateTime.Now - _typingStartTime).TotalSeconds >= 3 || _typingTotal > 0)
                    {
                        string statusText = _typingTotal > 0 ? $"{(_typingCurrent * 100) / _typingTotal}%" : "Typing...";
                        using var font = new Font(FontFamily.GenericSansSerif, Math.Max(8, bmp.Width / 10), FontStyle.Bold);
                        var textSize = g.MeasureString(statusText, font);
                        float rectX = (bmp.Width - textSize.Width - 8) / 2;
                        float rectY = bmp.Height - textSize.Height - 6;
                        using var bgBrush = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
                        g.FillRectangle(bgBrush, rectX, rectY, textSize.Width + 8, textSize.Height + 4);
                        using var textBrush = new SolidBrush(Color.White);
                        g.DrawString(statusText, font, textBrush, rectX + 4, rectY + 2);
                    }
                }
                else if (_isTypingCompleted)
                {
                    // Draw green checkmark badge in center
                    int badgeSize = bmp.Width / 2;
                    int badgeX = (bmp.Width - badgeSize) / 2;
                    int badgeY = (bmp.Height - badgeSize) / 2;
                    using var greenBrush = new SolidBrush(Color.FromArgb(220, 40, 167, 69));
                    g.FillEllipse(greenBrush, badgeX, badgeY, badgeSize, badgeSize);

                    using var font = new Font(FontFamily.GenericSansSerif, badgeSize / 2, FontStyle.Bold);
                    using var whiteBrush = new SolidBrush(Color.White);
                    var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString("✓", font, whiteBrush, new RectangleF(badgeX, badgeY, badgeSize, badgeSize), sf);
                }
            }

            _iconBox.Image = bmp;
            oldImage?.Dispose();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SetInitialPosition();
        }

        private void InitializeContextMenu()
        {
            _overlayMenu = new ContextMenuStrip { Renderer = ModernMenuRenderer.Instance };

            // TD-75: "Stop Typing" option reachable directly from the overlay
            _stopTypingMenuItem = new ToolStripMenuItem("⏹ Stop Typing", null, (_, _) =>
            {
                _stopTyping?.Invoke();
            })
            {
                Font = new Font(_overlayMenu.Font, FontStyle.Bold),
                Tag = ModernMenuRenderer.DangerTag,
                Visible = false
            };
            _stopTypingSeparator = new ToolStripSeparator() { Visible = false };

            _overlayMenu.Items.Add(_stopTypingMenuItem);
            _overlayMenu.Items.Add(_stopTypingSeparator);

            // Quick switch: in fullscreen RDP / KVM this menu is the only one within reach
            TypingModeMenu.AddTo(_overlayMenu);
            _overlayMenu.Items.Add(new ToolStripSeparator());

            _overlayMenu.Items.Add("Hide Overlay", null, (_, _) =>
            {
                // The handler disposes this form and its menu: run it after the click has finished
                BeginInvoke(new Action(() => OverlayHidden?.Invoke()));
            });

            var monitorMenu = new ToolStripMenuItem("Monitor");
            monitorMenu.DropDownOpening += (s, e) => PopulateMonitorMenu(monitorMenu);
            _overlayMenu.Items.Add(monitorMenu);

            var scaleMenu = new ToolStripMenuItem("Scale");
            scaleMenu.DropDownOpening += (s, e) => PopulateScaleMenu(scaleMenu);
            _overlayMenu.Items.Add(scaleMenu);

            _overlayMenu.Opening += (s, e) =>
            {
                bool isTypingActive = _isTyping || _isTypingQuery?.Invoke() == true;
                _stopTypingMenuItem.Visible = isTypingActive;
                _stopTypingSeparator.Visible = isTypingActive;
            };

            // The overlay stays pulled out while its menu is open. The mouse has usually left it by the
            // end, and nothing would report that again.
            _overlayMenu.Closed += (s, e) =>
            {
                if (!IsHandleCreated || Disposing || IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    if (!IsDisposed && !Bounds.Contains(Cursor.Position))
                    {
                        OnMouseLeaveOverlay(this, EventArgs.Empty);
                    }
                }));
            };
        }

        private void PopulateMonitorMenu(ToolStripMenuItem monitorMenu)
        {
            monitorMenu.DropDownItems.Clear();
            var screens = Screen.AllScreens;
            int currentScreenIndex = Array.IndexOf(screens, _screen);

            for (int i = 0; i < screens.Length; i++)
            {
                var screen = screens[i];
                string name = $"Monitor {i + 1}" + (screen.Primary ? " (Primary)" : "");
                int index = i;
                var item = new ToolStripMenuItem(name, null, (_, _) =>
                {
                    MoveToMonitor(index);
                });
                item.Checked = (index == currentScreenIndex);
                monitorMenu.DropDownItems.Add(item);
            }
        }

        private void PopulateScaleMenu(ToolStripMenuItem scaleMenu)
        {
            scaleMenu.DropDownItems.Clear();
            int currentScale = SettingsManager.Current.OverlayScalePercent;

            int[] presets = { 50, 75, 100, 150, 200 };
            foreach (int preset in presets)
            {
                string label = $"{preset}%";
                if (preset == 50) label += " (Small)";
                else if (preset == 100) label += " (Medium)";
                else if (preset == 200) label += " (Large)";

                var item = new ToolStripMenuItem(label, null, (_, _) =>
                {
                    // TD-71: ApplyScale already triggers SavePosition() which saves once
                    SettingsManager.Current.OverlayScalePercent = preset;
                    ApplyScale(preset);
                    ScaleChanged?.Invoke(preset);
                });
                item.Checked = (currentScale == preset);
                scaleMenu.DropDownItems.Add(item);
            }
        }

        private void InitializeFocusTracker()
        {
            _focusTracker = new System.Windows.Forms.Timer { Interval = 250 };
            _focusTracker.Tick += (_, _) => RememberForegroundWindow();
            _focusTracker.Start();
        }

        /// <summary>
        /// Stores the active window. Settings, About and ClipTyper's questions are never the place to
        /// type into: while one of them is active, the window before it stays remembered.
        /// </summary>
        private void RememberForegroundWindow()
        {
            var window = NativeMethods.GetForegroundWindow();
            if (window != IntPtr.Zero && !NativeMethods.IsOwnWindow(window))
            {
                _lastForegroundWindow = window;
            }
        }

        private void InitializePeekTimer()
        {
            _peekTimer = new System.Windows.Forms.Timer { Interval = AnimationStepMs };
            _peekTimer.Tick += OnPeekTimerTick;
        }

        /// <summary>
        /// Docking, undocking or a new resolution: put the overlay back where it belongs, or on another
        /// monitor as long as its own one is missing.
        /// </summary>
        private void InitializeDisplayChangeHandling()
        {
            _displayChangeTimer = new System.Windows.Forms.Timer { Interval = DisplayChangeDelayMs };
            _displayChangeTimer.Tick += (_, _) =>
            {
                _displayChangeTimer.Stop();
                if (!_isDragging)
                {
                    SetInitialPosition();
                }
            };
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            // Restarted with every change: monitors come one by one, and Windows moves windows meanwhile
            _displayChangeTimer.Stop();
            _displayChangeTimer.Start();
        }

        // ── Public methods ──────────────────────────────────────────

        /// <summary>
        /// Puts the overlay at its stored place. Without one (coordinates -1), or when that place cannot
        /// be reached at the moment, it goes to the right edge, vertically centered.
        /// </summary>
        public void SetInitialPosition()
        {
            var settings = SettingsManager.Current;

            // Positions saved before DPI awareness are logical pixels; on a scaled display they
            // would land in the wrong place, so start once from the default edge position.
            if (!settings.OverlayPositionDpiAware)
            {
                settings.OverlayPositionDpiAware = true;
                if (DeviceDpi != 96)
                {
                    settings.OverlayX = -1;
                    settings.OverlayY = -1;
                }
            }

            var stored = new Point(settings.OverlayX, settings.OverlayY);
            bool hasStoredPlace = stored.X != -1 && stored.Y != -1;
            bool isMonitorIdKnown = settings.OverlayMonitorId.Length > 0;
            bool IsStoredPlaceOn(Screen screen) =>
                hasStoredPlace && OverlayPlacement.IsReachable(new Rectangle(stored, SizeOn(screen)), screen.WorkingArea);

            var screens = Screen.AllScreens;
            _screen = Monitors.Find(screens, settings, out bool isStoredMonitor);

            // Up to v1.8.1 the monitor was stored by its number, and at an inner edge as the next monitor
            if (!isMonitorIdKnown && hasStoredPlace && !IsStoredPlaceOn(_screen) &&
                screens.FirstOrDefault(IsStoredPlaceOn) is Screen match)
            {
                _screen = match;
                isStoredMonitor = true;
            }

            bool useStoredPlace = IsStoredPlaceOn(_screen);
            _placeIsTemporary = !isStoredMonitor || (hasStoredPlace && !useStoredPlace);

            Size size = SizeOn(_screen);
            PlaceAt(new Rectangle(useStoredPlace ? stored : OverlayPlacement.Default(size, _screen.WorkingArea), size));

            if (!_placeIsTemporary && (!hasStoredPlace || !isMonitorIdKnown))
            {
                SavePosition();
            }
        }

        /// <summary>
        /// Moves the overlay to the default position: right edge of the
        /// configured monitor, vertically centered, in peek mode.
        /// </summary>
        public void MoveToDefaultPosition()
        {
            _screen = Monitors.Find(Screen.AllScreens, SettingsManager.Current, out _);
            _placeIsTemporary = false;
            Size size = SizeOn(_screen);
            PlaceAt(new Rectangle(OverlayPlacement.Default(size, _screen.WorkingArea), size));
            SavePosition();
        }

        /// <summary>
        /// Repositions the overlay to the selected monitor index,
        /// preserving its relative vertical and horizontal position.
        /// </summary>
        public void MoveToMonitor(int index)
        {
            var screens = Screen.AllScreens;
            if (index < 0 || index >= screens.Length)
            {
                index = 0;
            }

            Rectangle from = _screen.WorkingArea;
            _screen = screens[index];
            _placeIsTemporary = false;
            Size size = SizeOn(_screen);
            PlaceAt(new Rectangle(OverlayPlacement.MoveToArea(Bounds, _edge, from, _screen.WorkingArea, size), size));
            SavePosition();
        }

        /// <summary>
        /// Applies a scale percentage.
        /// Preserves the overlay's anchor position so it stays visually
        /// in the same spot after resizing.
        /// </summary>
        /// <param name="scalePercent">Size in percent of the base size.</param>
        /// <param name="save">False for a preview: nothing is stored.</param>
        public void ApplyScale(int scalePercent, bool save = true)
        {
            _scalePercent = scalePercent;
            ApplySize();
            if (save && _isInitialized)
            {
                SavePosition();
            }
        }

        // ── Size and place ──────────────────────────────────────────

        /// <summary>
        /// Size for the scaling of the overlay's own monitor. DeviceDpi would be wrong here: it is the
        /// scaling of the monitor most of the window is on, at an inner edge the next one.
        /// </summary>
        private Size SizeOn(Screen screen)
        {
            int size = BaseSize * _scalePercent * Monitors.GetDpi(screen, fallback: DeviceDpi) / (100 * 96);
            size = Math.Clamp(size, 32, 1024);
            return new Size(size, size);
        }

        /// <summary>Resizes around the center; at an edge the overlay stays parked there.</summary>
        private void ApplySize()
        {
            Size size = SizeOn(_screen);
            // Each half rounded on its own: the center does not wander, however many steps the slider makes
            var resized = new Rectangle(new Point(Left + Width / 2 - size.Width / 2, Top + Height / 2 - size.Height / 2), size);
            Bounds = new Rectangle(OverlayPlacement.Parked(resized, _edge, _screen.WorkingArea), size);
            UpdateIconImage();
        }

        /// <summary>Places the overlay on its monitor and parks it if that is at an edge.</summary>
        private void PlaceAt(Rectangle bounds, int edgeThreshold = OverlayPlacement.EdgeThreshold)
        {
            bool sizeChanges = bounds.Size != Size;
            _peekTimer.Stop();
            _edge = OverlayPlacement.FindEdge(bounds, _screen.WorkingArea, edgeThreshold);
            Bounds = new Rectangle(OverlayPlacement.Parked(bounds, _edge, _screen.WorkingArea), bounds.Size);
            UpdateClippingRegion();
            if (sizeChanges)
            {
                UpdateIconImage();
            }
        }

        // ── Drag & Drop ─────────────────────────────────────────────

        private void OnIconMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _isDragging = true;
                _dragOffset = e.Location;
                _dragStartScreenPos = Cursor.Position;
                _hasDragged = false;
                _isSecondClick = e.Clicks > 1;
            }
            else if (e.Button == MouseButtons.Right)
            {
                _overlayMenu.Show(this, e.Location);
            }
        }

        private void OnIconMouseMove(object? sender, MouseEventArgs e)
        {
            if (!_isDragging) return;

            Point currentScreenPos = Cursor.Position;
            if (!_hasDragged)
            {
                if (Math.Abs(currentScreenPos.X - _dragStartScreenPos.X) >= SystemInformation.DragSize.Width ||
                    Math.Abs(currentScreenPos.Y - _dragStartScreenPos.Y) >= SystemInformation.DragSize.Height)
                {
                    _hasDragged = true;
                    _peekTimer.Stop();
                    _edge = ScreenEdge.None; // free while it is dragged, also across other monitors
                    UpdateClippingRegion();
                }
            }

            if (_hasDragged)
            {
                var newPos = PointToScreen(e.Location);
                Location = new Point(newPos.X - _dragOffset.X, newPos.Y - _dragOffset.Y);
            }
        }

        private void OnIconMouseUp(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            // The second click of a double-click would stop what the first one has just started
            bool wasClick = !_hasDragged && !_isSecondClick;

            if (_isDragging)
            {
                _isDragging = false;
                if (_hasDragged)
                {
                    _screen = Screen.FromPoint(new Point(Left + Width / 2, Top + Height / 2));
                    _placeIsTemporary = false;
                    ApplySize(); // the monitor may have another scaling
                    PlaceAt(Bounds, OverlayPlacement.SnapThreshold);
                    SavePosition();
                }
            }

            if (wasClick)
            {
                // TD-75: If active typing is in progress, clicking the overlay acts as an immediate stop button
                if (_isTyping || _isTypingQuery?.Invoke() == true)
                {
                    _stopTyping?.Invoke();
                    return;
                }

                OnOverlayClicked();
            }
        }

        // ── Click → Trigger clip-type ───────────────────────────────

        private void OnOverlayClicked()
        {
            // Because WS_EX_NOACTIVATE is set, clicking the overlay does NOT
            // steal focus from the target window. The cursor stays in whatever
            // input field was active (password box, RDP session, etc.).
            //
            // The window that is active at this moment counts, not the one of the last timer tick.
            RememberForegroundWindow();
            _triggerClipType(_lastForegroundWindow);
        }

        // ── Peek / Slide animation ──────────────────────────────────

        private void OnMouseEnterOverlay(object? sender, EventArgs e)
        {
            Opacity = OpacityHover;

            if (_edge != ScreenEdge.None)
            {
                SlideTo(OverlayPlacement.PulledOut(Bounds, _edge, _screen.WorkingArea));
            }
        }

        private void OnMouseLeaveOverlay(object? sender, EventArgs e)
        {
            // Don't slide back while dragging or while context menu is open
            if (_isDragging || _overlayMenu.Visible) return;

            Opacity = OpacityNormal;

            if (_edge != ScreenEdge.None)
            {
                SlideTo(OverlayPlacement.Parked(Bounds, _edge, _screen.WorkingArea));
            }
        }

        private void SlideTo(Point target)
        {
            _slideTarget = target;
            int distance = Math.Max(Math.Abs(target.X - Left), Math.Abs(target.Y - Top));
            _slideStep = Math.Max(1, distance / (AnimationTotalMs / AnimationStepMs));
            _peekTimer.Start();
        }

        private void OnPeekTimerTick(object? sender, EventArgs e)
        {
            Location = new Point(Step(Left, _slideTarget.X), Step(Top, _slideTarget.Y));
            if (Location == _slideTarget)
            {
                _peekTimer.Stop();
            }

            int Step(int current, int target) => Math.Abs(target - current) <= _slideStep
                ? target
                : current + Math.Sign(target - current) * _slideStep;
        }

        // ── Helpers ─────────────────────────────────────────────────

        /// <summary>
        /// Saves the settings with the overlay's place and monitor. While its own monitor is missing, the
        /// stored place is kept, so the overlay returns to it later.
        /// </summary>
        private void SavePosition()
        {
            if (!_placeIsTemporary)
            {
                var settings = SettingsManager.Current;
                settings.OverlayX = Left == -1 ? 0 : Left; // -1 stands for the default place
                settings.OverlayY = Top == -1 ? 0 : Top;
                settings.OverlayMonitorIndex = Math.Max(0, Array.IndexOf(Screen.AllScreens, _screen));
                settings.OverlayMonitorId = Monitors.GetId(_screen);
            }
            SettingsManager.Save();
        }

        /// <summary>
        /// Updates the form's clipping region to prevent bleeding onto adjacent monitors.
        /// </summary>
        private void UpdateClippingRegion()
        {
            if (_edge == ScreenEdge.None)
            {
                Region = null;
                return;
            }

            var area = _screen.WorkingArea;

            Rectangle formBounds = Bounds;
            Rectangle intersection = Rectangle.Intersect(formBounds, area);

            if (intersection.Width <= 0 || intersection.Height <= 0)
            {
                Region = new Region(Rectangle.Empty);
            }
            else if (intersection == formBounds)
            {
                Region = null;
            }
            else
            {
                int localX = intersection.Left - Left;
                int localY = intersection.Top - Top;
                Region = new Region(new Rectangle(localX, localY, intersection.Width, intersection.Height));
            }

            // Re-apply TopMost because changing the Region can reset it
            TopMost = true;
        }

        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            // Not Windows' suggestion: the size follows the overlay's own monitor (see SizeOn).
            // At an inner edge this also comes while the overlay slides from one monitor to the other;
            // its size stays the same then, and parking it again would stop it halfway.
            e.Cancel = true;
            base.OnDpiChanged(e);
            if (Size != SizeOn(_screen))
            {
                ApplySize();
            }
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            UpdateClippingRegion();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateClippingRegion();
        }

        /// <summary>
        /// Loads the frame of the given size from an embedded (multi-size) icon.
        /// </summary>
        private static Icon? LoadEmbeddedIcon(string resourceName, int size)
        {
            try
            {
                var assembly = Assembly.GetExecutingAssembly();
                using var stream = assembly.GetManifestResourceStream(resourceName);
                if (stream != null)
                {
                    return new Icon(stream, size, size);
                }
            }
            catch { /* fall through */ }

            return SystemIcons.Application;
        }

        // ── Cleanup ─────────────────────────────────────────────────

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                _displayChangeTimer?.Stop();
                _displayChangeTimer?.Dispose();
                _focusTracker?.Stop();
                _focusTracker?.Dispose();
                _peekTimer?.Stop();
                _peekTimer?.Dispose();
                _completedResetTimer?.Stop();
                _completedResetTimer?.Dispose();
                _completedResetTimer = null;
                _overlayIcon128?.Dispose();
                _overlayIcon256?.Dispose();
                _stopTypingMenuItem?.Font?.Dispose();
                _overlayMenu?.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Prevents the form from appearing in Alt+Tab and from stealing
        /// focus when clicked.
        /// WS_EX_TOOLWINDOW (0x80) — hides from Alt+Tab
        /// WS_EX_NOACTIVATE (0x08000000) — clicking does not activate the
        ///   window, so the target application keeps its focus and the
        ///   cursor stays in whatever input field was active.
        /// </summary>
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00000008;       // WS_EX_TOPMOST
                cp.ExStyle |= 0x00000080;       // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000;       // WS_EX_NOACTIVATE
                return cp;
            }
        }

        // WM_MOUSEACTIVATE constants
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 0x0003;

        /// <summary>
        /// Intercepts WM_MOUSEACTIVATE to return MA_NOACTIVATE, which
        /// tells Windows not to activate this window when it is clicked.
        /// Also handles close messages from Windows / Installer to exit cleanly.
        /// WM_CLOSE here always means an external shutdown request: the owner hides
        /// the overlay via Dispose(), never Close(), so hiding does not exit the app.
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            if (ShutdownMessages.Handle(ref m, _raiseCloseRequested))
            {
                return;
            }
            base.WndProc(ref m);
        }
    }
}
