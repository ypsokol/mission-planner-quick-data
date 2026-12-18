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

        private readonly DateTime[] _t = new DateTime[Capacity];
        private readonly double[] _d = new double[Capacity];
        private int _start;
        private int _count;

        /// <summary>Closing speed, m/s (positive towards home); NaN while not known.</summary>
        public double Mps { get; private set; } = double.NaN;

        /// <summary>Forgets everything (link lost, distance unknown).</summary>
        public void Reset()
        {
            _start = 0;
            _count = 0;
            Mps = double.NaN;
        }

        /// <summary>Adds one live sample.</summary>
        public void Update(DateTime nowUtc, double distanceM)
        {
            if (double.IsNaN(distanceM) || double.IsInfinity(distanceM) || distanceM < 0)
            {
                Reset();
                return;
            }

            if (_count > 0)
            {
                int lastIndex = (_start + _count - 1) % Capacity;
                double dt = (nowUtc - _t[lastIndex]).TotalSeconds;
                if (dt < 0 || (dt > 0 && Math.Abs(distanceM - _d[lastIndex]) / dt > MaxPlausibleMps) || dt > WindowSeconds)
                {
                    Reset(); // clock went back, a jump, or a gap: start over
                }
                else if (dt == 0)
                {
                    return; // same instant: nothing new
                }
            }

            if (_count == Capacity)
            {
                _start = (_start + 1) % Capacity;
                _count--;
            }

            int index = (_start + _count) % Capacity;
            _t[index] = nowUtc;
            _d[index] = distanceM;
            _count++;

            while (_count > 1 && (nowUtc - _t[_start]).TotalSeconds > WindowSeconds)
            {
                _start = (_start + 1) % Capacity;
                _count--;
            }

            double span = (nowUtc - _t[_start]).TotalSeconds;
            Mps = span >= MinSpanSeconds ? -Slope(nowUtc) : double.NaN;
        }

        // Least-squares slope of distance over time, m/s (times relative to now: well conditioned).
        private double Slope(DateTime nowUtc)
        {
            double st = 0, sd = 0, stt = 0, std = 0;
            for (int i = 0; i < _count; i++)
            {
                int k = (_start + i) % Capacity;
                double t = (_t[k] - nowUtc).TotalSeconds;
                st += t;
                sd += _d[k];
                stt += t * t;
                std += t * _d[k];
            }

            double n = _count;
            double den = (n * stt) - (st * st);
            return den > 1e-9 ? ((n * std) - (st * sd)) / den : double.NaN;
        }

        /// <summary>Time to home at <paramref name="closingMps"/>, seconds; NaN when not heading home.</summary>
        public static double EtaSeconds(double distanceM, double closingMps) =>
            double.IsNaN(distanceM) || double.IsInfinity(distanceM) || distanceM < 0 ||
            double.IsNaN(closingMps) || double.IsInfinity(closingMps) || closingMps < MinClosingMps
                ? double.NaN
                : distanceM / closingMps;
    }
}
