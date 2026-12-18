using System;

namespace QuickData.Core
{
    /// <summary>
    /// Smooths a countdown (time left, time to home) for display. The shown value runs down one
    /// second per second like a clock and is pulled towards each new estimate, so a steady flight
    /// shows an even countdown with no lag while noise only nudges it. Bad news (less time left,
    /// a longer way home) is followed quickly, good news slowly, and a large step for the worse is
    /// shown at once. Fixed size: never allocates.
    /// </summary>
    public sealed class CountdownSmoother
    {
        /// <summary>A gap in the samples longer than this starts over from the new estimate, seconds.</summary>
        public const double MaxGapSeconds = 5.0;

        /// <summary>An estimate worse than the shown value by more than this share is shown at once.</summary>
        public const double SnapShare = 0.3;

        private readonly double _worseSeconds;
        private readonly double _betterSeconds;
        private readonly bool _lowerIsWorse;
        private DateTime _last;

        /// <summary>Creates a smoother.</summary>
        /// <param name="worseSeconds">Time constant towards a worse estimate, seconds.</param>
        /// <param name="betterSeconds">Time constant towards a better estimate, seconds.</param>
        /// <param name="lowerIsWorse">True for time left (less is worse), false for a time to home (more is worse).</param>
        public CountdownSmoother(double worseSeconds, double betterSeconds, bool lowerIsWorse)
        {
            if (!(worseSeconds > 0) || !(betterSeconds > 0) || double.IsInfinity(worseSeconds) || double.IsInfinity(betterSeconds))
            {
                throw new ArgumentOutOfRangeException(null, "Time constants must be positive and finite.");
            }

            _worseSeconds = worseSeconds;
            _betterSeconds = betterSeconds;
            _lowerIsWorse = lowerIsWorse;
        }

        /// <summary>The shown value, seconds; NaN when not known.</summary>
        public double Value { get; private set; } = double.NaN;

        /// <summary>Forgets the shown value: the next estimate is shown as it is.</summary>
        public void Reset() => Value = double.NaN;

        /// <summary>Takes a new estimate (NaN, infinite or negative: not known) and returns the value to show.</summary>
        public double Update(DateTime nowUtc, double estimate) => Update(nowUtc, estimate, double.NaN);

        /// <summary>
        /// As <see cref="Update(DateTime, double)"/>, but the shown value first runs down by
        /// <paramref name="progress"/> (for example kilometres flown since the last update) instead
        /// of by the seconds passed: an odometer counting down rather than a clock. NaN: by time.
        /// </summary>
        public double Update(DateTime nowUtc, double estimate, double progress)
        {
            if (double.IsNaN(estimate) || double.IsInfinity(estimate) || estimate < 0)
            {
                Reset();
                return Value;
            }

            double dt = (nowUtc - _last).TotalSeconds;
            if (double.IsNaN(Value) || dt < 0 || dt > MaxGapSeconds)
            {
                _last = nowUtc;
                Value = estimate; // first value, clock went back, or a gap: start over
                return Value;
            }

            if (dt == 0)
            {
                return Value;
            }

            _last = nowUtc;
            double step = double.IsNaN(progress) || double.IsInfinity(progress) || progress < 0 ? dt : progress;
            double predicted = Math.Max(0, Value - step); // the clock (or the odometer) runs down
            double diff = estimate - predicted;
            bool worse = _lowerIsWorse ? diff < 0 : diff > 0;
            if (worse && Math.Abs(diff) > SnapShare * Math.Max(predicted, estimate))
            {
                Value = estimate; // a big step for the worse is never hidden
                return Value;
            }

            double k = 1 - Math.Exp(-dt / (worse ? _worseSeconds : _betterSeconds));
            Value = Math.Max(0, predicted + (k * diff));
            return Value;
        }
    }

    /// <summary>
    /// Manual ETA for display: distance ÷ closing speed, smoothed by a <see cref="CountdownSmoother"/>.
    /// Appears once closing on home at <see cref="ClosingSpeed.MinClosingMps"/> or faster, and goes
    /// back to "not heading home" only after the closing speed has stayed below
    /// <see cref="HideBelowMps"/> for <see cref="HideAfterSeconds"/> (a turn does not make it blink).
    /// </summary>
    public sealed class ManualEtaTracker
    {
        /// <summary>Below this closing speed the ETA starts to fade out, m/s.</summary>
        public const double HideBelowMps = 0.5;

        /// <summary>How long the closing speed must stay low before the ETA is hidden, seconds.</summary>
        public const double HideAfterSeconds = 3.0;

        /// <summary>Time constant towards a longer ETA, seconds.</summary>
        public const double WorseSeconds = 1.0;

        /// <summary>Time constant towards a shorter ETA, seconds.</summary>
        public const double BetterSeconds = 2.0;

        private readonly CountdownSmoother _smoother = new CountdownSmoother(WorseSeconds, BetterSeconds, lowerIsWorse: false);
        private DateTime? _lowSince;

        /// <summary>The ETA to show, seconds; NaN when not heading home.</summary>
        public double Seconds => _smoother.Value;

        /// <summary>Forgets everything (link lost).</summary>
        public void Reset()
        {
            _smoother.Reset();
            _lowSince = null;
        }

        /// <summary>Takes the distance to home and the closing speed; returns the ETA to show.</summary>
        public double Update(DateTime nowUtc, double distanceM, double closingMps)
        {
            bool distanceKnown = !(double.IsNaN(distanceM) || double.IsInfinity(distanceM) || distanceM < 0);
            bool closingKnown = !(double.IsNaN(closingMps) || double.IsInfinity(closingMps));
            if (!distanceKnown)
            {
                Reset();
                return Seconds;
            }

            bool showing = !double.IsNaN(_smoother.Value);
            if (!showing)
            {
                _lowSince = null;
                return closingKnown && closingMps >= ClosingSpeed.MinClosingMps
                    ? _smoother.Update(nowUtc, distanceM / closingMps)
                    : Seconds;
            }

            if (!closingKnown || closingMps < HideBelowMps)
            {
                // Turning or hovering: hold the last ETA a moment, then hide it.
                if (_lowSince is null || nowUtc < _lowSince.Value)
                {
                    _lowSince = nowUtc;
                }

                if ((nowUtc - _lowSince.Value).TotalSeconds >= HideAfterSeconds)
                {
                    Reset();
                }

                return Seconds;
            }

            _lowSince = null;
            return _smoother.Update(nowUtc, distanceM / closingMps);
        }
    }
}
