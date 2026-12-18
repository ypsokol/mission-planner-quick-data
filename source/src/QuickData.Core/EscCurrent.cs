using System;

namespace QuickData.Core
{
    /// <summary>
    /// The ESCs' total current, used only while it is live. Mission Planner keeps the last ESC
    /// values when ESC telemetry stops, so a non-zero total that has not changed at all for
    /// <see cref="FrozenAfterSeconds"/> is treated as unknown until it moves again. Fixed size: never allocates.
    /// </summary>
    public sealed class EscCurrentTotal
    {
        /// <summary>A non-zero total unchanged this long is stale, seconds.</summary>
        public const double FrozenAfterSeconds = 3.0;

        /// <summary>A total above this is not believed (a bad reading), amps.</summary>
        public const double MaxPlausibleA = 3000.0;

        private double _last = double.NaN;
        private DateTime _changed;

        /// <summary>Forgets the history (link lost).</summary>
        public void Reset() => _last = double.NaN;

        /// <summary>Takes the total as read; returns it while live, NaN when unknown, implausible or frozen.</summary>
        public double Update(DateTime nowUtc, double totalA)
        {
            if (double.IsNaN(totalA) || double.IsInfinity(totalA) || totalA < 0 || totalA > MaxPlausibleA)
            {
                _last = double.NaN;
                return double.NaN;
            }

            // Exactly equal floats from Mission Planner mean "no new ESC message".
#pragma warning disable S1244 // a repeated reading is bit-for-bit the same value
            if (double.IsNaN(_last) || totalA != _last || nowUtc < _changed)
#pragma warning restore S1244
            {
                _last = totalA;
                _changed = nowUtc;
                return totalA;
            }

            return totalA > 0 && (nowUtc - _changed).TotalSeconds >= FrozenAfterSeconds ? double.NaN : totalA;
        }
    }
}
