using System;
using System.Collections.Generic;
using System.Drawing;

namespace ClipTyper
{
    internal enum ScreenEdge
    {
        None,
        Left,
        Right,
        Top,
        Bottom
    }

    /// <summary>
    /// Where the overlay sits on its monitor; plain geometry in physical pixels. A parked overlay lies
    /// mostly behind the edge, which can be outside every monitor or on the next one. All positions are
    /// therefore based on the work area of the monitor the overlay belongs to, never on the monitor
    /// its center happens to be on.
    /// </summary>
    internal static class OverlayPlacement
    {
        /// <summary>Closer than this to an edge counts as being at the edge.</summary>
        public const int EdgeThreshold = 10;

        /// <summary>After dragging, the overlay snaps to an edge that is closer than this.</summary>
        public const int SnapThreshold = 20;

        /// <summary>Part of the overlay that has to be on its monitor so that it can be seen and grabbed.</summary>
        private const double MinVisiblePart = 0.25;

        /// <summary>The edge the overlay touches (within the threshold) or sticks out of.</summary>
        public static ScreenEdge FindEdge(Rectangle overlay, Rectangle area, int threshold)
        {
            if (overlay.Right > area.Right - threshold) return ScreenEdge.Right;
            if (overlay.Left < area.Left + threshold) return ScreenEdge.Left;
            if (overlay.Top < area.Top + threshold) return ScreenEdge.Top;
            if (overlay.Bottom > area.Bottom - threshold) return ScreenEdge.Bottom;
            return ScreenEdge.None;
        }

        /// <summary>Position behind the edge: about 30 % of the overlay stays visible.</summary>
        public static Point Parked(Rectangle overlay, ScreenEdge edge, Rectangle area) => edge switch
        {
            ScreenEdge.Right => new Point(area.Right - (int)(overlay.Width * 0.3), TopInside(overlay, area)),
            ScreenEdge.Left => new Point(area.Left - (int)(overlay.Width * 0.7), TopInside(overlay, area)),
            ScreenEdge.Top => new Point(LeftInside(overlay, area), area.Top - (int)(overlay.Height * 0.7)),
            ScreenEdge.Bottom => new Point(LeftInside(overlay, area), area.Bottom - (int)(overlay.Height * 0.3)),
            _ => overlay.Location
        };

        /// <summary>Position at the edge, but fully visible: while the mouse is over the overlay.</summary>
        public static Point PulledOut(Rectangle overlay, ScreenEdge edge, Rectangle area) => edge switch
        {
            ScreenEdge.Right => new Point(area.Right - overlay.Width, TopInside(overlay, area)),
            ScreenEdge.Left => new Point(area.Left, TopInside(overlay, area)),
            ScreenEdge.Top => new Point(LeftInside(overlay, area), area.Top),
            ScreenEdge.Bottom => new Point(LeftInside(overlay, area), area.Bottom - overlay.Height),
            _ => overlay.Location
        };

        // An overlay sticks out at one edge only. In a corner, for example over the taskbar, too little of
        // it would be left to see and grab.
        private static int TopInside(Rectangle overlay, Rectangle area) =>
            Math.Max(area.Top, Math.Min(overlay.Top, area.Bottom - overlay.Height));

        private static int LeftInside(Rectangle overlay, Rectangle area) =>
            Math.Max(area.Left, Math.Min(overlay.Left, area.Right - overlay.Width));

        /// <summary>Default: at the right edge, vertically centered.</summary>
        public static Point Default(Size size, Rectangle area) =>
            new(area.Right - size.Width, area.Top + (area.Height - size.Height) / 2);

        /// <summary>True when enough of the overlay is on the monitor to see and grab it.</summary>
        public static bool IsReachable(Rectangle overlay, Rectangle area)
        {
            var visible = Rectangle.Intersect(overlay, area);
            return visible.Width >= overlay.Width * MinVisiblePart &&
                   visible.Height >= overlay.Height * MinVisiblePart;
        }

        /// <summary>
        /// The same relative place on another monitor; at an edge it stays at that edge.
        /// </summary>
        public static Point MoveToArea(Rectangle overlay, ScreenEdge edge, Rectangle from, Rectangle to, Size newSize)
        {
            double relX = (overlay.Left + overlay.Width / 2.0 - from.Left) / from.Width;
            double relY = (overlay.Top + overlay.Height / 2.0 - from.Top) / from.Height;
            var moved = new Rectangle(
                to.Left + (int)Math.Round(relX * to.Width - newSize.Width / 2.0),
                to.Top + (int)Math.Round(relY * to.Height - newSize.Height / 2.0),
                newSize.Width,
                newSize.Height);
            return PulledOut(moved, edge, to);
        }

        /// <summary>
        /// Finds the monitor stored in the settings: by its id, and only if that one is not connected (or
        /// no id is stored, as before v1.8.2) by its number. Returns -1 when neither exists: the primary
        /// monitor, which is also the place as long as nothing is stored.
        /// </summary>
        /// <param name="monitorIds">Ids of the connected monitors, in the order Windows lists them.</param>
        /// <param name="storedId">Stored monitor id, "" if unknown.</param>
        /// <param name="storedIndex">Stored number of the monitor, -1 if none is stored.</param>
        /// <param name="isStoredMonitor">
        /// False when another monitor has to stand in for the stored one, which is not connected.
        /// </param>
        public static int FindMonitor(IReadOnlyList<string> monitorIds, string storedId, int storedIndex, out bool isStoredMonitor)
        {
            if (!string.IsNullOrEmpty(storedId))
            {
                for (int i = 0; i < monitorIds.Count; i++)
                {
                    if (string.Equals(monitorIds[i], storedId, StringComparison.OrdinalIgnoreCase))
                    {
                        isStoredMonitor = true;
                        return i;
                    }
                }
            }

            bool indexExists = storedIndex >= 0 && storedIndex < monitorIds.Count;
            isStoredMonitor = string.IsNullOrEmpty(storedId) && (indexExists || storedIndex < 0);
            return indexExists ? storedIndex : -1;
        }
    }
}
