using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ClipTyper
{
    /// <summary>
    /// Recognizes a monitor again after others were connected or removed, and reads its scaling.
    /// </summary>
    internal static class Monitors
    {
        private const uint EDD_GET_DEVICE_INTERFACE_NAME = 0x1;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DISPLAY_DEVICE
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevicesW(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref RECT lprc, uint dwFlags);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        /// <summary>
        /// Name of the monitor device: it contains the model and the port, so it stays the same when the
        /// numbering changes. Falls back to the name of the display output (\\.\DISPLAY1).
        /// </summary>
        public static string GetId(Screen screen)
        {
            var device = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            return EnumDisplayDevicesW(screen.DeviceName, 0, ref device, EDD_GET_DEVICE_INTERFACE_NAME) &&
                   !string.IsNullOrEmpty(device.DeviceID)
                ? device.DeviceID
                : screen.DeviceName;
        }

        /// <summary>
        /// The monitor stored in the settings, or one that stands in for it (see
        /// <see cref="OverlayPlacement.FindMonitor"/>); at last the primary one.
        /// </summary>
        public static Screen Find(Screen[] screens, AppSettings settings, out bool isStoredMonitor)
        {
            int index = OverlayPlacement.FindMonitor(
                screens.Select(GetId).ToArray(), settings.OverlayMonitorId, settings.OverlayMonitorIndex, out isStoredMonitor);
            return index >= 0 ? screens[index] : screens.FirstOrDefault(s => s.Primary) ?? screens[0];
        }

        /// <summary>Scaling of the monitor as DPI (96 = 100 %), or the fallback if Windows does not say.</summary>
        public static int GetDpi(Screen screen, int fallback)
        {
            Rectangle bounds = screen.Bounds;
            var rect = new RECT { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
            IntPtr monitor = MonitorFromRect(ref rect, MONITOR_DEFAULTTONEAREST);
            return monitor != IntPtr.Zero && GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out uint dpi, out _) == 0 && dpi > 0
                ? (int)dpi
                : fallback;
        }
    }
}
