// Renderer: the battery and time bars.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
        /// <summary>The track in whole pixels (the same width the repaint check uses).</summary>
        private static Rectangle TrackRect(Box bar) =>
            new Rectangle((int)Math.Round(bar.X, MidpointRounding.AwayFromZero), (int)Math.Round(bar.Y, MidpointRounding.AwayFromZero),
                WindowLayout.TrackPixels(bar), Math.Max(1, (int)Math.Round(bar.Height, MidpointRounding.AwayFromZero)));

        /// <summary>Remaining-% thresholds marked on the battery bar (set from the options).</summary>
        public (double Warning, double Critical) BatteryMarks { get; set; } = (QuickDataOptions.DefaultRemainWarningPct / 100.0, QuickDataOptions.DefaultRemainCriticalPct / 100.0);

        /// <summary>Battery bar: fill in the Remaining colour, then the threshold marks on top.</summary>
        private void DrawBatteryBar(Graphics g, Rectangle track, BarState bars)
        {
            if (track.Width <= 0 || track.Height <= 0)
            {
                return; // nothing to draw on (never a negative size handed to GDI+)
            }

            // The empty rounded track comes from the cached layer, which is always copied under this area first.
            FillBar(g, track, BarMath.FillPixels(bars.BatteryFill, track.Width), Theme.ForTone(bars.BatteryTone));
            DrawMark(g, track, BatteryMarks.Warning);
            DrawMark(g, track, BatteryMarks.Critical);
        }

        private void DrawMark(Graphics g, Rectangle track, double fraction)
        {
            int x = BarMath.TickPixel(fraction, track.Width);
            if (x > 0 && x < track.Width)
            {
                g.FillRectangle(Brush(Theme.ThresholdMark), track.X + x, track.Y, 1, track.Height);
            }
        }

        /// <summary>Time bar: the remaining share of a full pack, in the Time left colour.</summary>
        private void DrawTimeBar(Graphics g, Rectangle track, BarState bars)
        {
            if (track.Width <= 0 || track.Height <= 0)
            {
                return;
            }

            FillBar(g, track, BarMath.FillPixels(bars.TimeFill, track.Width), Theme.ForTone(bars.TimeTone));
        }

        /// <summary>A bar fill with rounded ends (square below one bar height, where a rounded end would not show).</summary>
        private void FillBar(Graphics g, Rectangle track, int fill, Color color)
        {
            if (fill <= 0)
            {
                return;
            }

            if (fill < track.Height)
            {
                g.FillRectangle(Brush(color), track.X, track.Y, fill, track.Height);
                return;
            }

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                FillRounded(g, new Box(track.X, track.Y, fill, track.Height), track.Height / 2f, Brush(color));
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }
    }
}
