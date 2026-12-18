using System;
using System.Collections.Generic;

namespace QuickData.Core
{
    /// <summary>
    /// Time-window moving average. Used so the current colour reflects sustained load,
    /// not one-second spikes. Independent of the refresh rate because it is time based.
    /// </summary>
    public sealed class MovingAverage
    {
        private readonly Queue<(DateTime Time, double Value)> _samples = new Queue<(DateTime, double)>();
        private readonly TimeSpan _window;
        private double _sum;

        /// <summary>Creates an average over the given window; a zero window keeps only the latest sample.</summary>
        public MovingAverage(TimeSpan window)
        {
            if (window < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(window));
            }

            _window = window;
        }

        /// <summary>Number of samples currently in the window.</summary>
        public int Count => _samples.Count;

        /// <summary>Average of samples in the window; null when empty.</summary>
        public double? Value => _samples.Count == 0 ? (double?)null : _sum / _samples.Count;

        /// <summary>Adds a sample. NaN and infinity are ignored. Time going backwards resets the window.</summary>
        public void Add(DateTime time, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return;
            }

            if (_samples.Count > 0 && time < LastTime)
            {
                Reset();
            }

            _samples.Enqueue((time, value));
            _sum += value;
            LastTime = time;

            while (_samples.Count > 1 && time - _samples.Peek().Time >= _window && _window > TimeSpan.Zero
                   || _samples.Count > 1 && _window == TimeSpan.Zero)
            {
                _sum -= _samples.Dequeue().Value;
            }

            if (_samples.Count == 1)
            {
                _sum = value; // avoid floating-point drift
            }
        }

        /// <summary>Clears all samples (on disconnect or lost link).</summary>
        public void Reset()
        {
            _samples.Clear();
            _sum = 0;
        }

        private DateTime LastTime { get; set; }
    }
}
