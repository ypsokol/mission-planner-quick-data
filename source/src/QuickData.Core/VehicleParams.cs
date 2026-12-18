using System;
using System.Collections.Generic;

namespace QuickData.Core
{
    /// <summary>
    /// The vehicle parameters the window uses (only BATT_CAPACITY, mAh), as Mission Planner holds
    /// them. Read-only copies; NaN where a parameter is not (yet) known.
    /// </summary>
    public sealed class VehicleParams
    {
        /// <summary>Parameter names looked up, in a fixed order.</summary>
        public static readonly IReadOnlyList<string> Names = new[]
        {
            "BATT_CAPACITY",
        };

        /// <summary>Nothing known.</summary>
        public static readonly VehicleParams Unknown = new VehicleParams(new Dictionary<string, double>());

        private readonly Dictionary<string, double> _values;

        /// <summary>Creates a set from looked-up values (missing names are unknown).</summary>
        public VehicleParams(IDictionary<string, double> values)
        {
            if (values is null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            _values = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, double> kv in values)
            {
                if (!double.IsNaN(kv.Value) && !double.IsInfinity(kv.Value))
                {
                    _values[kv.Key] = kv.Value;
                }
            }
        }

        /// <summary>Value of a parameter; NaN when unknown.</summary>
        public double this[string name] => _values.TryGetValue(name, out double v) ? v : double.NaN;

        /// <summary>BATT_CAPACITY in mAh; NaN when unknown or not positive.</summary>
        public double CapacityMah => this["BATT_CAPACITY"] > 0 ? this["BATT_CAPACITY"] : double.NaN;

        /// <summary>Number of parameters known.</summary>
        public int Count => _values.Count;
    }
}
