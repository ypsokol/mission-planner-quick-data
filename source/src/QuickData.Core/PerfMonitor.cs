using System;
using System.Globalization;

namespace QuickData.Core
{
    /// <summary>
    /// Measures the plugin's own work on Mission Planner's UI thread (updates and repaints) and
    /// produces a one-line summary for the log: first after <see cref="FirstReport"/>, then every
    /// <see cref="Interval"/>. Pure: the caller supplies timestamps, so it is unit-testable and costs
    /// only a few additions per event.
    /// </summary>
    public sealed class PerfMonitor
    {
        private readonly double _ticksPerMs;
        private long _windowStart = -1;
        private bool _firstDone;
        private long _updates;
        private long _updateTicks;
        private long _maxUpdateTicks;
        private long _paints;
        private long _paintTicks;
        private long _maxPaintTicks;

        /// <summary>Creates a monitor.</summary>
        /// <param name="timestampFrequency">Ticks per second of the timestamps passed in (Stopwatch.Frequency).</param>
        public PerfMonitor(long timestampFrequency)
        {
            if (timestampFrequency <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(timestampFrequency));
            }

            _ticksPerMs = timestampFrequency / 1000.0;
        }

        /// <summary>Time until the first summary.</summary>
        public TimeSpan FirstReport { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Time between later summaries.</summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>Records one update (read + build + invalidate) that took <paramref name="elapsedTicks"/>.</summary>
        public void AddUpdate(long elapsedTicks)
        {
            long t = Math.Max(0, elapsedTicks);
            _updates++;
            _updateTicks += t;
            if (t > _maxUpdateTicks)
            {
                _maxUpdateTicks = t;
            }
        }

        /// <summary>Records one repaint that took <paramref name="elapsedTicks"/>.</summary>
        public void AddPaint(long elapsedTicks)
        {
            long t = Math.Max(0, elapsedTicks);
            _paints++;
            _paintTicks += t;
            if (t > _maxPaintTicks)
            {
                _maxPaintTicks = t;
            }
        }

        /// <summary>Returns a summary when one is due (and starts a new window), otherwise null.</summary>
        public string? Poll(long nowTicks)
        {
            if (_windowStart < 0)
            {
                _windowStart = nowTicks;
                return null;
            }

            double elapsedMs = (nowTicks - _windowStart) / _ticksPerMs;
            double due = (_firstDone ? Interval : FirstReport).TotalMilliseconds;
            if (elapsedMs < due)
            {
                return null;
            }

            double updMs = _updateTicks / _ticksPerMs;
            double paintMs = _paintTicks / _ticksPerMs;
            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "perf over {0:0} s: {1} updates avg {2:0.000} ms max {7:0.00} ms, {3} repaints avg {4:0.000} ms max {5:0.00} ms, UI-thread time {6:0.00} %",
                elapsedMs / 1000.0,
                _updates,
                _updates > 0 ? updMs / _updates : 0,
                _paints,
                _paints > 0 ? paintMs / _paints : 0,
                _maxPaintTicks / _ticksPerMs,
                elapsedMs > 0 ? (updMs + paintMs) * 100.0 / elapsedMs : 0,
                _maxUpdateTicks / _ticksPerMs);

            _firstDone = true;
            _windowStart = nowTicks;
            _updates = _updateTicks = _maxUpdateTicks = _paints = _paintTicks = _maxPaintTicks = 0;
            return summary;
        }
    }

    /// <summary>Works out which parts of the window must be repainted after a state change.</summary>
    public static class Invalidation
    {
        /// <summary>
        /// Returns null when the whole window must be repainted (link state, mode, footer or labels
        /// changed); otherwise the rows whose value text or colour changed (possibly none).
        /// </summary>
        public static Box[]? Dirty(ViewState? previous, ViewState next, WindowLayout layout)
        {
            if (next is null)
            {
                throw new ArgumentNullException(nameof(next));
            }

            if (layout is null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (previous is null || previous.Link != next.Link || previous.Fields.Count != next.Fields.Count ||
                previous.CurrentAtLimit != next.CurrentAtLimit) // the tag sits in the cached label line: repaint all
            {
                return null;
            }

            var dirty = new System.Collections.Generic.List<Box>(next.Fields.Count + 1);
            if (previous.FooterLeft != next.FooterLeft || previous.FooterRight != next.FooterRight || previous.FooterRightTone != next.FooterRightTone)
            {
                dirty.Add(layout.Footer); // footer text is drawn per frame, not cached
            }

            for (int i = 0; i < next.Fields.Count; i++)
            {
                DisplayField a = previous.Fields[i];
                DisplayField b = next.Fields[i];
                if (a.Id != b.Id || a.Header != b.Header)
                {
                    return null;
                }

                // A changed unit is a layout change, except on the GPS health line, whose second
                // text (speed accuracy) changes all the time and is drawn per frame like its value.
                bool unitChanged = a.Unit != b.Unit;
                if (unitChanged && b.Id != FieldId.GpsHealth)
                {
                    return null;
                }

                if (a.Value == b.Value && a.Tone == b.Tone && !unitChanged)
                {
                    continue;
                }

                if (b.Id == FieldId.Mode)
                {
                    return null; // the mode card background is part of the cached layer
                }

                dirty.Add(layout.Row(b.Id));
            }

            if (previous.Temp.Text != next.Temp.Text || previous.Temp.Tone != next.Temp.Tone)
            {
                dirty.Add(layout.Row(FieldId.BatteryVoltage)); // the temperature is drawn in the BATT row
            }

            // Bars: repainted only when a pixel of them would change.
            if (BarMath.BatteryDiffers(previous.Bars, next.Bars, WindowLayout.TrackPixels(layout.BatteryBar)))
            {
                dirty.Add(layout.BatteryBar);
            }

            if (BarMath.TimeDiffers(previous.Bars, next.Bars, WindowLayout.TrackPixels(layout.TimeBar)))
            {
                dirty.Add(layout.TimeBar);
            }

            return dirty.ToArray();
        }
    }
}
