using System;
using System.Collections.Generic;

namespace QuickData.Core
{
    /// <summary>Keeps the floating window reachable when monitors change.</summary>
    public static class WindowPlacement
    {
        /// <summary>
        /// Returns <paramref name="desired"/> if enough of its title bar is on a screen;
        /// otherwise moves (and if needed shrinks) it into the work area it overlaps most,
        /// or the first (primary) work area.
        /// </summary>
        /// <param name="desired">Saved bounds.</param>
        /// <param name="workAreas">Screen work areas; the first is the primary.</param>
        /// <param name="titleHeight">Height of the draggable title bar in pixels.</param>
        /// <param name="minVisible">Minimum visible title-bar width in pixels.</param>
        public static PixelRect EnsureVisible(PixelRect desired, IReadOnlyList<PixelRect> workAreas, int titleHeight, int minVisible = 60)
        {
            if (workAreas is null)
            {
                throw new ArgumentNullException(nameof(workAreas));
            }

            if (workAreas.Count == 0)
            {
                return desired;
            }

            var title = new PixelRect(desired.X, desired.Y, desired.Width, Math.Max(1, titleHeight));
            foreach (PixelRect area in workAreas)
            {
                long overlap = title.IntersectionArea(area);
                if (overlap >= (long)Math.Min(minVisible, desired.Width) * Math.Max(1, titleHeight))
                {
                    return desired;
                }
            }

            PixelRect target = workAreas[0];
            long best = 0;
            foreach (PixelRect area in workAreas)
            {
                long overlap = desired.IntersectionArea(area);
                if (overlap > best)
                {
                    best = overlap;
                    target = area;
                }
            }

            return Clamp(desired, target);
        }

        /// <summary>Moves and shrinks <paramref name="r"/> so it fits fully inside <paramref name="area"/>.</summary>
        public static PixelRect Clamp(PixelRect r, PixelRect area)
        {
            int w = Math.Min(r.Width, area.Width);
            int h = Math.Min(r.Height, area.Height);
            int x = Math.Max(area.X, Math.Min(r.X, area.Right - w));
            int y = Math.Max(area.Y, Math.Min(r.Y, area.Bottom - h));
            return new PixelRect(x, y, w, h);
        }

        /// <summary>
        /// Gives a window saved by an older, larger layout the new size while keeping it where the
        /// user put it: the top edge stays, and so does the side edge nearer to its screen's edge
        /// (a window docked on the right stays docked on the right).
        /// </summary>
        public static PixelRect Resize(PixelRect saved, int width, int height, IReadOnlyList<PixelRect> workAreas)
        {
            if (workAreas is null)
            {
                throw new ArgumentNullException(nameof(workAreas));
            }

            bool keepRight = false;
            if (workAreas.Count > 0)
            {
                PixelRect area = workAreas[0];
                long best = 0;
                foreach (PixelRect a in workAreas)
                {
                    long overlap = saved.IntersectionArea(a);
                    if (overlap > best)
                    {
                        best = overlap;
                        area = a;
                    }
                }

                keepRight = (long)saved.X + saved.Right > (long)area.X + area.Right; // centre right of area centre
            }

            int x = keepRight ? saved.Right - width : saved.X;
            return new PixelRect(x, saved.Y, width, height);
        }

        /// <summary>
        /// Grows <paramref name="r"/> to at least the given size, keeping its top-left corner
        /// (a window saved by an older version with fewer rows must not cut a row off).
        /// </summary>
        public static PixelRect AtLeast(PixelRect r, int minWidth, int minHeight) =>
            new PixelRect(r.X, r.Y, Math.Max(r.Width, minWidth), Math.Max(r.Height, minHeight));

        /// <summary>Shrinks <paramref name="r"/> to at most the given size, keeping its top-left corner.</summary>
        public static PixelRect AtMost(PixelRect r, int maxWidth, int maxHeight) =>
            new PixelRect(r.X, r.Y, Math.Min(r.Width, Math.Max(1, maxWidth)), Math.Min(r.Height, Math.Max(1, maxHeight)));

        /// <summary>First-run position: top-right corner of the given work area, with a margin.</summary>
        public static PixelRect Default(PixelRect workArea, int width, int height, int margin)
        {
            var r = new PixelRect(workArea.Right - width - margin, workArea.Y + margin * 4, width, height);
            return Clamp(r, workArea);
        }
    }
}
