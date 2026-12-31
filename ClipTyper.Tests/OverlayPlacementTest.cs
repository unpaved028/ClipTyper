using System.Reflection;
using System.Runtime.InteropServices;
using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    [Collection("SettingsState")]
    public class OverlayPlacementTest
    {
        // Two monitors side by side, the taskbar on the first one
        private static readonly Rectangle LeftMonitor = new(0, 0, 1920, 1040);
        private static readonly Rectangle RightMonitor = new(1920, 0, 2560, 1440);
        private static readonly Size Size = new(128, 128);

        // ── Geometry ────────────────────────────────────────────────

        [Theory]
        [InlineData(1791, 400, "Right")]     // 1 px away
        [InlineData(1900, 400, "Right")]     // sticks out
        [InlineData(1783, 400, "Right")]     // 9 px away
        [InlineData(1782, 400, "None")]      // 10 px away
        [InlineData(5, 400, "Left")]
        [InlineData(-60, 400, "Left")]
        [InlineData(700, 3, "Top")]
        [InlineData(700, 910, "Bottom")]
        [InlineData(700, 400, "None")]
        public void FindEdge_AtOrBeyondTheEdge(int x, int y, string expected)
        {
            var edge = OverlayPlacement.FindEdge(new Rectangle(new Point(x, y), Size), LeftMonitor, OverlayPlacement.EdgeThreshold);
            Assert.Equal(expected, edge.ToString());
        }

        [Theory]
        [InlineData("Right")]
        [InlineData("Left")]
        [InlineData("Top")]
        [InlineData("Bottom")]
        public void ParkedOverlay_IsReachable_AndFoundAtTheSameEdgeAgain(string edgeName)
        {
            var edge = Enum.Parse<ScreenEdge>(edgeName);
            foreach (var area in new[] { LeftMonitor, RightMonitor })
            {
                var free = new Rectangle(new Point(area.Left + 700, area.Top + 400), Size);
                var parked = new Rectangle(OverlayPlacement.Parked(free, edge, area), Size);
                var pulledOut = new Rectangle(OverlayPlacement.PulledOut(parked, edge, area), Size);

                // This is what a restart checks: up to v1.8.1 it looked at the center, which is outside
                Assert.True(OverlayPlacement.IsReachable(parked, area));
                Assert.Equal(edge, OverlayPlacement.FindEdge(parked, area, OverlayPlacement.EdgeThreshold));
                Assert.Equal(parked.Location, OverlayPlacement.Parked(parked, edge, area));

                Assert.True(area.Contains(pulledOut));
                Assert.Equal(parked.Location, OverlayPlacement.Parked(pulledOut, edge, area));

                var visible = Rectangle.Intersect(parked, area);
                Assert.InRange(visible.Width * visible.Height / (double)(128 * 128), 0.29, 0.32);
            }
        }

        [Theory]
        [InlineData("Right", 1860, 1000)]    // dropped over the taskbar in the corner
        [InlineData("Right", 1860, -90)]
        [InlineData("Left", -100, 1000)]
        [InlineData("Top", -100, -90)]
        [InlineData("Bottom", 1860, 1000)]
        public void InACorner_TheOverlaySticksOutAtOneEdgeOnly(string edgeName, int x, int y)
        {
            var edge = Enum.Parse<ScreenEdge>(edgeName);
            var dropped = new Rectangle(new Point(x, y), Size);
            var parked = new Rectangle(OverlayPlacement.Parked(dropped, edge, LeftMonitor), Size);
            var pulledOut = new Rectangle(OverlayPlacement.PulledOut(parked, edge, LeftMonitor), Size);

            Assert.True(OverlayPlacement.IsReachable(parked, LeftMonitor));
            Assert.True(LeftMonitor.Contains(pulledOut));
            Assert.Equal(parked.Location, OverlayPlacement.Parked(pulledOut, edge, LeftMonitor));
        }

        [Fact]
        public void AreaSmallerThanTheOverlay_StartsAtItsBeginning()
        {
            var area = new Rectangle(100, 50, 90, 90);
            Assert.Equal(50, OverlayPlacement.Parked(new Rectangle(new Point(120, 60), Size), ScreenEdge.Right, area).Y);
            Assert.Equal(100, OverlayPlacement.Parked(new Rectangle(new Point(120, 60), Size), ScreenEdge.Bottom, area).X);
        }

        [Theory]
        [InlineData(1882, 400, true)]        // parked at the right edge of the left monitor
        [InlineData(1895, 400, false)]       // a strip that is too narrow to grab
        [InlineData(4000, 400, false)]       // on the other monitor
        [InlineData(1882, 1020, false)]      // only a corner
        public void IsReachable_NeedsAPartThatCanBeGrabbed(int x, int y, bool expected)
        {
            Assert.Equal(expected, OverlayPlacement.IsReachable(new Rectangle(new Point(x, y), Size), LeftMonitor));
        }

        [Fact]
        public void MoveToArea_KeepsTheRelativePlace_AndTheEdge()
        {
            // Free: the center stays at the same fraction of the monitor, also with another size
            var centered = new Rectangle(new Point(896, 456), Size);
            Assert.Equal(new Point(1920 + 1280 - 96, 720 - 96),
                OverlayPlacement.MoveToArea(centered, ScreenEdge.None, LeftMonitor, RightMonitor, new Size(192, 192)));

            // Parked: at the same edge there, whether it is pulled out at the moment or not
            var parked = new Rectangle(OverlayPlacement.Parked(centered, ScreenEdge.Right, LeftMonitor), Size);
            var pulledOut = new Rectangle(OverlayPlacement.PulledOut(centered, ScreenEdge.Right, LeftMonitor), Size);
            Assert.Equal(RightMonitor.Right - 128, OverlayPlacement.MoveToArea(parked, ScreenEdge.Right, LeftMonitor, RightMonitor, Size).X);
            Assert.Equal(RightMonitor.Right - 128, OverlayPlacement.MoveToArea(pulledOut, ScreenEdge.Right, LeftMonitor, RightMonitor, Size).X);
        }

        // ── Recognizing the monitor ─────────────────────────────────

        [Theory]
        [InlineData("B", 1, 1, true)]        // unchanged
        [InlineData("B", 0, 1, true)]        // the numbering has changed: the id counts
        [InlineData("b", 0, 1, true)]
        [InlineData("GONE", 1, 1, false)]    // not connected: the number is only a stand-in
        [InlineData("GONE", 5, -1, false)]
        [InlineData("", 1, 1, true)]         // settings from before v1.8.2
        [InlineData("", 5, -1, false)]
        [InlineData("", -1, -1, true)]       // nothing stored yet: the primary monitor, and its place is kept
        public void FindMonitor_ByIdFirst_ThenByNumber(string storedId, int storedIndex, int expectedIndex, bool expectedStored)
        {
            int index = OverlayPlacement.FindMonitor(new[] { "A", "B" }, storedId, storedIndex, out bool isStored);

            Assert.Equal(expectedIndex, index);
            Assert.Equal(expectedStored, isStored);
        }

        [Fact]
        public void MonitorIds_AreKnownAndDifferent()
        {
            var ids = Screen.AllScreens.Select(Monitors.GetId).ToList();

            Assert.All(ids, id => Assert.False(string.IsNullOrWhiteSpace(id)));
            Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }

        // ── The real window on the primary monitor ──────────────────

        private static readonly Rectangle Area = Screen.PrimaryScreen!.WorkingArea;

        private static void WithOverlay(
            Action<AppSettings> prepare, Action<OverlayForm, AppSettings> check, Action<IntPtr>? onClick = null, Func<bool>? isTyping = null,
            Action? onStop = null)
        {
            var before = SettingsManager.Current.Clone();
            string tempDir = Path.Combine(Path.GetTempPath(), "ClipTyper_Test_" + Guid.NewGuid().ToString("N"));
            try
            {
                SettingsManager.SetSettingsFileForTesting(Path.Combine(tempDir, "settings.json"));
                var settings = SettingsManager.Current;
                settings.CopyFrom(new AppSettings
                {
                    OverlayEnabled = true,
                    OverlayPositionDpiAware = true,
                    OverlayMonitorIndex = Array.IndexOf(Screen.AllScreens, Screen.PrimaryScreen),
                    OverlayMonitorId = Monitors.GetId(Screen.PrimaryScreen!)
                });
                prepare(settings);
                StaThread.Run(() =>
                {
                    using var overlay = new OverlayForm(onClick ?? (_ => { }), onStop, isTyping);
                    overlay.Show();
                    check(overlay, settings);
                });
            }
            finally
            {
                SettingsManager.SetSettingsFileForTesting(null);
                SettingsManager.Current.CopyFrom(before);
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void Overlay_FirstStart_ParksAtTheRightEdge_AndRemembersThePlace()
        {
            WithOverlay(s => s.OverlayMonitorId = "", (overlay, settings) =>
            {
                Assert.Equal(Area.Right - (int)(overlay.Width * 0.3), overlay.Left);
                Assert.Equal(Area.Top + (Area.Height - overlay.Height) / 2, overlay.Top);
                Assert.Equal(overlay.Location, new Point(settings.OverlayX, settings.OverlayY));
                Assert.Equal(Monitors.GetId(Screen.PrimaryScreen!), settings.OverlayMonitorId);
            });
        }

        [Theory]
        [InlineData("Left")]
        [InlineData("Right")]
        [InlineData("Top")]
        [InlineData("Bottom")]
        public void Overlay_ParkedAtAnyEdge_IsAtTheSamePlaceAfterARestart(string edgeName)
        {
            var edge = Enum.Parse<ScreenEdge>(edgeName);
            Point parked = default;
            WithOverlay(
                s =>
                {
                    int size = 128 * Monitors.GetDpi(Screen.PrimaryScreen!, 96) / 96;
                    parked = OverlayPlacement.Parked(new Rectangle(Area.Left + 250, Area.Top + 150, size, size), edge, Area);
                    (s.OverlayX, s.OverlayY) = (parked.X, parked.Y);
                },
                (overlay, settings) =>
                {
                    Assert.Equal(parked, overlay.Location);
                    Assert.Equal(parked, new Point(settings.OverlayX, settings.OverlayY));
                });
        }

        [Fact]
        public void Overlay_WithoutItsMonitor_ShowsUpElsewhere_ButKeepsItsStoredPlace()
        {
            WithOverlay(
                s => (s.OverlayMonitorId, s.OverlayMonitorIndex, s.OverlayX, s.OverlayY) = ("NOT CONNECTED", 7, 9000, 300),
                (overlay, settings) =>
                {
                    Assert.True(OverlayPlacement.IsReachable(overlay.Bounds, Area));

                    overlay.ApplyScale(150); // saves the settings, but not this place

                    Assert.Equal(("NOT CONNECTED", 7, 9000, 300),
                        (settings.OverlayMonitorId, settings.OverlayMonitorIndex, settings.OverlayX, settings.OverlayY));

                    // Asking for a place on this monitor is a decision and is stored
                    overlay.MoveToDefaultPosition();
                    Assert.Equal(Monitors.GetId(Screen.PrimaryScreen!), settings.OverlayMonitorId);
                    Assert.Equal(overlay.Location, new Point(settings.OverlayX, settings.OverlayY));
                });
        }

        [Fact]
        public void Overlay_ScalesAtItsEdge_AndAroundItsCenter()
        {
            WithOverlay(_ => { }, (overlay, _) =>
            {
                int middle = overlay.Top + overlay.Height / 2;
                overlay.ApplyScale(200);
                Assert.Equal(Area.Right - (int)(overlay.Width * 0.3), overlay.Left);
                Assert.InRange(overlay.Top + overlay.Height / 2, middle - 1, middle + 1);
            });
            WithOverlay(s => (s.OverlayX, s.OverlayY) = (Area.Left + 300, Area.Top + 200), (overlay, _) =>
            {
                var center = new Point(overlay.Left + overlay.Width / 2, overlay.Top + overlay.Height / 2);
                overlay.ApplyScale(50);
                Assert.InRange(overlay.Left + overlay.Width / 2, center.X - 1, center.X + 1);
                Assert.InRange(overlay.Top + overlay.Height / 2, center.Y - 1, center.Y + 1);
            });
        }

        [Fact]
        public void Overlay_FirstStart_UsesThePrimaryMonitor()
        {
            WithOverlay(s => (s.OverlayMonitorIndex, s.OverlayMonitorId) = (new AppSettings().OverlayMonitorIndex, ""), (overlay, settings) =>
            {
                Assert.True(OverlayPlacement.IsReachable(overlay.Bounds, Area));
                Assert.Equal(Monitors.GetId(Screen.PrimaryScreen!), settings.OverlayMonitorId);
                Assert.Equal(overlay.Location, new Point(settings.OverlayX, settings.OverlayY));
            });
        }

        [Fact]
        public void Overlay_ScalePreview_StoresNothing()
        {
            WithOverlay(_ => { }, (overlay, settings) =>
            {
                var stored = (settings.OverlayX, settings.OverlayY, settings.OverlayScalePercent);
                Rectangle place = overlay.Bounds;

                for (int percent = settings.OverlayScalePercent + 1; percent <= 200; percent++) // the slider on its way
                {
                    overlay.ApplyScale(percent, save: false);
                }
                Assert.True(overlay.Width > place.Width);
                Assert.Equal(stored, (settings.OverlayX, settings.OverlayY, settings.OverlayScalePercent));

                overlay.ApplyScale(settings.OverlayScalePercent, save: false);
                Assert.Equal(place, overlay.Bounds);
            });
        }

        [Fact]
        public void Overlay_InACorner_IsBackAtItsPlaceAfterAPreview()
        {
            int visible = 128 * Monitors.GetDpi(Screen.PrimaryScreen!, 96) / 96 / 3;
            WithOverlay(s => (s.OverlayX, s.OverlayY) = (Area.Right - visible, Area.Bottom - visible), (overlay, settings) =>
            {
                overlay.MoveToMonitor(settings.OverlayMonitorIndex); // stores the place it was corrected to
                Rectangle place = overlay.Bounds;
                Assert.Equal(Area.Bottom, place.Bottom);

                overlay.ApplyScale(200, save: false);
                overlay.ApplyScale(settings.OverlayScalePercent, save: false);
                overlay.SetInitialPosition();

                Assert.Equal(place, overlay.Bounds);
            });
        }

        // ── Messages as Windows sends them ──────────────────────────

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageW(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;
        private const uint WM_LBUTTONDBLCLK = 0x0203;
        private const uint WM_DPICHANGED = 0x02E0;

        [Fact]
        public void Overlay_DoubleClick_StartsTypingOnce_AndDoesNotStopIt()
        {
            int started = 0, stopped = 0;
            WithOverlay(_ => { }, (overlay, _) =>
            {
                IntPtr icon = overlay.Controls[0].Handle;
                void Press(uint message)
                {
                    SendMessageW(icon, message, 1, 0);
                    SendMessageW(icon, WM_LBUTTONUP, 0, 0);
                }

                Press(WM_LBUTTONDOWN);
                Press(WM_LBUTTONDBLCLK); // the second click of a double-click arrives as this message
                Assert.Equal((1, 0), (started, stopped));

                Press(WM_LBUTTONDOWN);   // a click of its own stops
                Assert.Equal((1, 1), (started, stopped));
            }, onClick: _ => started++, isTyping: () => started > stopped, onStop: () => stopped++);
        }

        [Fact]
        public void Overlay_NewScalingWhileSlidingOverAnInnerEdge_DoesNotParkItAgain()
        {
            WithOverlay(_ => { }, (overlay, _) =>
            {
                overlay.Left -= overlay.Width / 2; // on its way out
                Rectangle sliding = overlay.Bounds;
                IntPtr suggestion = Marshal.AllocHGlobal(4 * sizeof(int));
                try
                {
                    Marshal.Copy(new[] { sliding.Left, sliding.Top, sliding.Right, sliding.Bottom }, 0, suggestion, 4);
                    const int dpi = 144; // most of the overlay is now on a monitor with 150 %
                    SendMessageW(overlay.Handle, WM_DPICHANGED, dpi | dpi << 16, suggestion);
                }
                finally
                {
                    Marshal.FreeHGlobal(suggestion);
                }

                Assert.Equal(sliding, overlay.Bounds);
            });
        }

        [Fact]
        public void Overlay_SlidesBackAfterItsMenuWasClosed()
        {
            WithOverlay(_ => { }, (overlay, _) =>
            {
                Point parked = overlay.Location;
                var menu = (ContextMenuStrip)typeof(OverlayForm)
                    .GetField("_overlayMenu", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overlay)!;
                overlay.Location = OverlayPlacement.PulledOut(overlay.Bounds, ScreenEdge.Right, Area); // the mouse was over it

                menu.Show(overlay, 0, 0);
                Application.DoEvents();
                menu.Close();

                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (overlay.Location != parked && watch.ElapsedMilliseconds < 5000)
                {
                    Application.DoEvents();
                    Thread.Sleep(5);
                }
                Assert.Equal(parked, overlay.Location);
            });
        }
    }
}
