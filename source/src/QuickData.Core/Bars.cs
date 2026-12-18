using System;

namespace QuickData.Core
{
    /// <summary>
    /// What the two bars show, as fractions of their track (0 = empty, 1 = full) or NaN for
    /// "nothing to draw". Values are already clamped; the text rows still show the real numbers.
    /// </summary>
    public sealed class BarState : IEquatable<BarState>
    {
        /// <summary>Both bars empty.</summary>
        public static readonly BarState Empty = new BarState(double.NaN, Tone.Inactive, double.NaN, Tone.Inactive);

        /// <summary>Creates a bar state; every fraction is clamped to 0–1 (NaN and ∞ become NaN).</summary>
        public BarState(double batteryFill, Tone batteryTone, double timeFill, Tone timeTone)
        {
            BatteryFill = BarMath.Clamp01(batteryFill);
            BatteryTone = batteryTone;
            TimeFill = BarMath.Clamp01(timeFill);
            TimeTone = timeTone;
        }

        /// <summary>Remaining charge as a fraction of the capacity; NaN when unknown.</summary>
        public double BatteryFill { get; }

        /// <summary>Colour of the battery bar (as the Remaining value).</summary>
        public Tone BatteryTone { get; }

        /// <summary>Time left as a fraction of a full pack at the current draw; NaN when unknown.</summary>
        public double TimeFill { get; }

        /// <summary>Colour of the time fill (as the Time left value).</summary>
        public Tone TimeTone { get; }

        /// <summary>Exact equality.</summary>
        public bool Equals(BarState? other) =>
            other is not null && Same(BatteryFill, other.BatteryFill) && BatteryTone == other.BatteryTone &&
            Same(TimeFill, other.TimeFill) && TimeTone == other.TimeTone;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as BarState);

        /// <inheritdoc/>
        public override int GetHashCode() => BatteryFill.GetHashCode() ^ (TimeFill.GetHashCode() * 31);

        private static bool Same(double a, double b) => a.Equals(b); // NaN equals NaN here
    }

    /// <summary>Bar arithmetic shared by the presenter, the painter and the repaint check.</summary>
    public static class BarMath
    {
        /// <summary>Clamps to 0–1; NaN and ±∞ give NaN.</summary>
        public static double Clamp01(double v) =>
            double.IsNaN(v) || double.IsInfinity(v) ? double.NaN : v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>
        /// Width in whole pixels of a fill of <paramref name="fraction"/> on a track
        /// <paramref name="trackPx"/> wide: -1 for "nothing" (NaN), 0 for empty, and at least 1 px
        /// for any charge above zero so it never vanishes while there is some left.
        /// </summary>
        public static int FillPixels(double fraction, int trackPx)
        {
            if (trackPx <= 0 || double.IsNaN(fraction) || double.IsInfinity(fraction))
            {
                return -1;
            }

            double f = fraction < 0 ? 0 : fraction > 1 ? 1 : fraction;
            if (f <= 0)
            {
                return 0;
            }

            int px = (int)Math.Round(f * trackPx, MidpointRounding.AwayFromZero);
            return Math.Min(trackPx, Math.Max(1, px));
        }

        /// <summary>Pixel position of a mark, 0 … trackPx; -1 for "no mark".</summary>
        public static int TickPixel(double fraction, int trackPx)
        {
            if (trackPx <= 0 || double.IsNaN(fraction) || double.IsInfinity(fraction))
            {
                return -1;
            }

            double f = fraction < 0 ? 0 : fraction > 1 ? 1 : fraction;
            return (int)Math.Round(f * trackPx, MidpointRounding.AwayFromZero);
        }

        /// <summary>True when the two states differ in any pixel of the battery bar.</summary>
        public static bool BatteryDiffers(BarState a, BarState b, int trackPx) =>
            a is null || b is null || a.BatteryTone != b.BatteryTone ||
            FillPixels(a.BatteryFill, trackPx) != FillPixels(b.BatteryFill, trackPx);

        /// <summary>True when the two states differ in any pixel of the time bar.</summary>
        public static bool TimeDiffers(BarState a, BarState b, int trackPx) =>
            a is null || b is null || a.TimeTone != b.TimeTone ||
            FillPixels(a.TimeFill, trackPx) != FillPixels(b.TimeFill, trackPx);
    }
}
