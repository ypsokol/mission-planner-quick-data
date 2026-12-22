using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace QuickData.Core
{
    /// <summary>
    /// One named set of battery values: series count, capacity, colour limits and extra load.
    /// The profile in use is a copy of the live options; choosing another writes its values into them.
    /// </summary>
    public sealed class BatteryProfile
    {
        /// <summary>Most profiles kept (the ⋯ menu has this many lines).</summary>
        public const int MaxProfiles = 10;

        /// <summary>Longest profile name.</summary>
        public const int MaxNameLength = 30;

        private const double MinCellV = 1;
        private const double MaxCellV = 5;
        private const char Separator = ';';
        private const char ProfileSeparator = '|';
        private const int Parts = 10;

        /// <summary>Name shown in the menu.</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>Cells in series.</summary>
        public int Cells { get; set; } = QuickDataOptions.DefaultCells;
        /// <summary>Capacity, Ah; 0 = BATT_CAPACITY.</summary>
        public double CapacityAh { get; set; }
        /// <summary>Yellow below this pack voltage.</summary>
        public double WarningV { get; set; }
        /// <summary>Red below this pack voltage.</summary>
        public double CriticalV { get; set; }
        /// <summary>Yellow from this current, amps.</summary>
        public double CurrentWarningA { get; set; }
        /// <summary>Red from this current, amps.</summary>
        public double CurrentCriticalA { get; set; }
        /// <summary>Yellow from this ground speed, m/s.</summary>
        public double GroundSpeedWarningMps { get; set; }
        /// <summary>Red from this ground speed, m/s.</summary>
        public double GroundSpeedCriticalMps { get; set; }
        /// <summary>Load the battery sensor does not measure, watts.</summary>
        public double ExtraLoadW { get; set; }

        /// <summary>The values in use now, under a name.</summary>
        public static BatteryProfile From(QuickDataOptions options, string name)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            return new BatteryProfile
            {
                Name = name,
                Cells = options.Cells,
                CapacityAh = options.CapacityAh,
                WarningV = options.BatteryWarningV,
                CriticalV = options.BatteryCriticalV,
                CurrentWarningA = options.CurrentWarningA,
                CurrentCriticalA = options.CurrentCriticalA,
                GroundSpeedWarningMps = options.GroundSpeedWarningMps,
                GroundSpeedCriticalMps = options.GroundSpeedCriticalMps,
                ExtraLoadW = options.ExtraLoadW,
            };
        }

        /// <summary>A copy under another name.</summary>
        public BatteryProfile Copy(string name)
        {
            var copy = (BatteryProfile)MemberwiseClone();
            copy.Name = name;
            return copy;
        }

        /// <summary>Puts these values in use and writes each to its own settings key.</summary>
        public void Apply(QuickDataOptions options, ISettingsStore store)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            options.ProfileName = Name;
            options.Cells = Cells;
            options.CapacityAh = CapacityAh;
            options.BatteryWarningV = WarningV;
            options.BatteryCriticalV = CriticalV;
            options.CurrentWarningA = CurrentWarningA;
            options.CurrentCriticalA = CurrentCriticalA;
            options.GroundSpeedWarningMps = GroundSpeedWarningMps;
            options.GroundSpeedCriticalMps = GroundSpeedCriticalMps;
            options.ExtraLoadW = ExtraLoadW;

            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyProfile, Name);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCells, Cells);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCapacity, CapacityAh);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyWarning, WarningV);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCritical, CriticalV);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCurrentWarning, CurrentWarningA);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCurrentCritical, CurrentCriticalA);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyGroundSpeedWarning, GroundSpeedWarningMps);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyGroundSpeedCritical, GroundSpeedCriticalMps);
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyExtraLoad, ExtraLoadW);
        }

        /// <summary>What is wrong with these values, in plain words; null when they can be used. NaN counts as wrong.</summary>
        public string? Problem()
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                return "Give the profile a name";
            }

            if (Name.Length > MaxNameLength || Name.Any(c => c == Separator || c == ProfileSeparator || char.IsControl(c)))
            {
                return $"Name: up to {MaxNameLength} characters, without {Separator} and {ProfileSeparator}";
            }

            // The limits of QuickDataOptions.Load, so a saved value is never dropped at the next start.
            return !Within(Cells, 1, QuickDataOptions.MaxCells) ? $"Series: 1 to {QuickDataOptions.MaxCells}"
                : !Within(CapacityAh, 0, QuickDataOptions.MaxCapacityAh) ? $"Capacity: 0 to {QuickDataOptions.MaxCapacityAh:0} Ah, or empty"
                : !Within(ExtraLoadW, 0, QuickDataOptions.MaxExtraLoadW) ? $"Extra load: 0 to {QuickDataOptions.MaxExtraLoadW:0} W"
                : !Within(WarningV / Cells, MinCellV, MaxCellV) || !Within(CriticalV / Cells, MinCellV, MaxCellV) ? $"Cell voltage: {MinCellV:0} to {MaxCellV:0} V"
                : CriticalV >= WarningV ? "Cell voltage: red must be below yellow"
                : !Within(CurrentWarningA, 1, QuickDataOptions.MaxCurrentA) || !Within(CurrentCriticalA, 1, QuickDataOptions.MaxCurrentA) ? $"Current: 1 to {QuickDataOptions.MaxCurrentA:0} A"
                : CurrentCriticalA <= CurrentWarningA ? "Current: red must be above yellow"
                : !Within(GroundSpeedWarningMps, 1, QuickDataOptions.MaxGroundSpeedMps) || !Within(GroundSpeedCriticalMps, 1, QuickDataOptions.MaxGroundSpeedMps) ? $"Ground speed: 1 to {QuickDataOptions.MaxGroundSpeedMps:0} m/s"
                : GroundSpeedCriticalMps <= GroundSpeedWarningMps ? "Ground speed: red must be above yellow"
                : null;
        }

        /// <summary>Pack volts for a cell voltage, rounded to 0.01 V as the window shows them.</summary>
        public static double PackVolts(double cellVolts, int cells) => Math.Round(cellVolts * cells, 2, MidpointRounding.AwayFromZero);

        /// <summary>A number as typed: a dot or a comma as the decimal mark; NaN when it is not a number.</summary>
        public static double ParseNumber(string? text) =>
            double.TryParse((text ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && Numbers.IsFinite(v)
                ? v
                : double.NaN;

        /// <summary>All profiles as one settings line: "name;cells;Ah;yellow V;red V;yellow A;red A;yellow m/s;red m/s;W", joined with "|".</summary>
        public static string FormatAll(IEnumerable<BatteryProfile> profiles) =>
            string.Join(ProfileSeparator.ToString(), profiles.Select(p => string.Join(Separator.ToString(),
                p.Name, Text(p.Cells), Text(p.CapacityAh), Text(p.WarningV), Text(p.CriticalV), Text(p.CurrentWarningA),
                Text(p.CurrentCriticalA), Text(p.GroundSpeedWarningMps), Text(p.GroundSpeedCriticalMps), Text(p.ExtraLoadW))));

        /// <summary>Reads <see cref="FormatAll"/>'s line; damaged or repeated profiles are skipped, at most <see cref="MaxProfiles"/>.</summary>
        public static IReadOnlyList<BatteryProfile> ParseAll(string? text)
        {
            var list = new List<BatteryProfile>();
            foreach (string one in (text ?? string.Empty).Split(ProfileSeparator))
            {
                string[] v = one.Split(Separator);
                if (v.Length != Parts || list.Count >= MaxProfiles || !int.TryParse(v[1], NumberStyles.None, CultureInfo.InvariantCulture, out int cells))
                {
                    continue;
                }

                var p = new BatteryProfile
                {
                    Name = v[0].Trim(),
                    Cells = cells,
                    CapacityAh = ParseNumber(v[2]),
                    WarningV = ParseNumber(v[3]),
                    CriticalV = ParseNumber(v[4]),
                    CurrentWarningA = ParseNumber(v[5]),
                    CurrentCriticalA = ParseNumber(v[6]),
                    GroundSpeedWarningMps = ParseNumber(v[7]),
                    GroundSpeedCriticalMps = ParseNumber(v[8]),
                    ExtraLoadW = ParseNumber(v[9]),
                };
                if (p.Problem() is null && !list.Any(q => SameName(q.Name, p.Name)))
                {
                    list.Add(p);
                }
            }

            return list;
        }

        /// <summary>Profile names are compared without regard to case.</summary>
        public static bool SameName(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Text(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        private static bool Within(double v, double min, double max) => v >= min && v <= max; // false for NaN
    }
}
