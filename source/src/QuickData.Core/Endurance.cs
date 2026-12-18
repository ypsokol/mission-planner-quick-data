using System;

namespace QuickData.Core
{
    /// <summary>
    /// Average battery current while flying, for the time-left estimate: a time-window average
    /// over <see cref="WindowSeconds"/> fed only while armed, available after
    /// <see cref="MinArmedSeconds"/> armed, cleared on disarm.
    /// </summary>
    public sealed class FlightCurrent
    {
        /// <summary>Averaging window, seconds.</summary>
        public const double WindowSeconds = 60;

        /// <summary>Armed time needed before the average is shown, seconds.</summary>
        public const double MinArmedSeconds = 30;

        private readonly MovingAverage _average = new MovingAverage(TimeSpan.FromSeconds(WindowSeconds));
        private DateTime? _armedSince;

        /// <summary>The average, amps; NaN while not available.</summary>
        public double AverageA { get; private set; } = double.NaN;

        /// <summary>Processes one live sample.</summary>
        public void Update(DateTime nowUtc, double amps, bool? armed)
        {
            if (armed != true)
            {
                _armedSince = null;
                _average.Reset();
                AverageA = double.NaN;
                return;
            }

            if (_armedSince is null || nowUtc < _armedSince.Value)
            {
                _armedSince = nowUtc;
                _average.Reset();
            }

            _average.Add(nowUtc, amps);
            AverageA = (nowUtc - _armedSince.Value).TotalSeconds >= MinArmedSeconds ? _average.Value ?? double.NaN : double.NaN;
        }
    }
}

namespace QuickData.Core
{
    /// <summary>
    /// Speed at which the vehicle is closing on home, from how fast the distance to home shrinks
    /// over the last <see cref="WindowSeconds"/>: the slope of a straight line fitted through every
    /// sample in that time (smooths GPS jitter and gusts far better than the first and last alone). Positive when approaching. Works in every
    /// flight mode; needs only the distance Mission Planner already computes.
    /// </summary>
    public sealed class ClosingSpeed
    {
        /// <summary>Samples kept, seconds.</summary>
        public const double WindowSeconds = 4.0;

        /// <summary>Shortest span used for a speed, seconds.</summary>
        public const double MinSpanSeconds = 2.0;

        /// <summary>Closing speeds below this are "not heading home", m/s.</summary>
        public const double MinClosingMps = 1.0;

        /// <summary>A change faster than this is a jump (home moved, GPS glitch), not flight, m/s.</summary>
        public const double MaxPlausibleMps = 100.0;

        private const int Capacity = 256; // > WindowSeconds × 20 Hz; fixed: never grows

        private readonly Ring<(DateTime T, double D)> _samples = new Ring<(DateTime T, double D)>(Capacity);

        /// <summary>Closing speed, m/s (positive towards home); NaN while not known.</summary>
        public double Mps { get; private set; } = double.NaN;

        /// <summary>Forgets everything (link lost, distance unknown).</summary>
        public void Reset()
        {
            _samples.Clear();
            Mps = double.NaN;
        }

        /// <summary>Adds one live sample.</summary>
        public void Update(DateTime nowUtc, double distanceM)
        {
            if (!Numbers.IsFinite(distanceM) || distanceM < 0)
            {
                Reset();
                return;
            }

            if (_samples.Count > 0)
            {
                var last = _samples.Newest;
                double dt = (nowUtc - last.T).TotalSeconds;
                if (dt < 0 || (dt > 0 && Math.Abs(distanceM - last.D) / dt > MaxPlausibleMps) || dt > WindowSeconds)
                {
                    Reset(); // clock went back, a jump, or a gap: start over
                }
                else if (dt == 0)
                {
                    return; // same instant: nothing new
                }
            }

            _samples.Add((nowUtc, distanceM));
            while (_samples.Count > 1 && (nowUtc - _samples.Oldest.T).TotalSeconds > WindowSeconds)
            {
                _samples.DropOldest();
            }

            double span = (nowUtc - _samples.Oldest.T).TotalSeconds;
            Mps = span >= MinSpanSeconds ? -Slope(nowUtc) : double.NaN;
        }

        // Least-squares slope of distance over time, m/s (times relative to now: well conditioned).
        private double Slope(DateTime nowUtc)
        {
            double st = 0, sd = 0, stt = 0, std = 0;
            for (int i = 0; i < _samples.Count; i++)
            {
                var s = _samples[i];
                double t = (s.T - nowUtc).TotalSeconds;
                st += t;
                sd += s.D;
                stt += t * t;
                std += t * s.D;
            }

            double n = _samples.Count;
            double den = (n * stt) - (st * st);
            return den > 1e-9 ? ((n * std) - (st * sd)) / den : double.NaN;
        }

        /// <summary>Time to home at <paramref name="closingMps"/>, seconds; NaN when not heading home.</summary>
        public static double EtaSeconds(double distanceM, double closingMps) =>
            !Numbers.IsFinite(distanceM) || distanceM < 0 ||
            !Numbers.IsFinite(closingMps) || closingMps < MinClosingMps
                ? double.NaN
                : distanceM / closingMps;
    }
}
