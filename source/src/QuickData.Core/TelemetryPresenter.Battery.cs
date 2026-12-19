// Presenter: voltage, current, Used, Battery %, Time left, Manual ETA and Range.
using System;
using System.Globalization;

namespace QuickData.Core
{
    public partial class TelemetryPresenter
    {
        /// <summary>Digits after the decimal point for the used charge (Ah), i.e. 1 mAh steps.</summary>
        public const int UsedDecimals = 3;

        /// <summary>Colour of a battery voltage. Red below critical, yellow below warning, otherwise green.</summary>
        public Tone VoltageTone(double volts)
        {
            if (!IsUsableVoltage(volts))
            {
                return Tone.Inactive;
            }

            if (volts < _options.BatteryCriticalV)
            {
                return Tone.Critical;
            }

            return volts < _options.BatteryWarningV ? Tone.Warning : Tone.Good;
        }

        /// <summary>
        /// Colour of a battery current. Red at or above critical, yellow at or above warning,
        /// green below. Negative current (regeneration, sensor offset) stays white.
        /// </summary>
        public Tone CurrentTone(double amps)
        {
            if (!Numbers.IsFinite(amps))
            {
                return Tone.Inactive;
            }

            if (amps >= _options.CurrentCriticalA)
            {
                return Tone.Critical;
            }

            if (amps >= _options.CurrentWarningA)
            {
                return Tone.Warning;
            }

            return amps < 0 ? Tone.Normal : Tone.Good;
        }

        /// <summary>Flight time left, seconds: remaining charge ÷ flying average current; NaN when unknown.</summary>
        public static double TimeLeftSeconds(double usedMah, double capacityMah, double flightCurrentA)
        {
            double pct = RemainingPercent(usedMah, capacityMah);
            if (double.IsNaN(pct) || !(flightCurrentA > 0.5) || !Numbers.IsFinite(flightCurrentA))
            {
                return double.NaN;
            }

            double remainingAh = Math.Max(0, capacityMah - usedMah) / 1000.0;
            return remainingAh / flightCurrentA * 3600.0;
        }

        /// <summary>"12:47" (min:sec), or "1h05" from an hour up (short enough for the bar card); "--" when unknown.</summary>
        public static string FormatDuration(double seconds)
        {
            if (!Numbers.IsFinite(seconds) || Math.Abs(seconds) >= 360000)
            {
                return NoValue;
            }

            long total = (long)Math.Floor(Math.Abs(seconds));
            long h = total / 3600, m = (total / 60) % 60, sec = total % 60;
            return h > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0}h{1:00}", h, m)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", m, sec);
        }

        /// <summary>
        /// Colour of a time (Time left, or the manual margin Time left − Manual ETA): red below the
        /// critical minutes (5), yellow below the warning minutes (10), otherwise green.
        /// </summary>
        public Tone TimeTone(double seconds)
        {
            if (!Numbers.IsFinite(seconds))
            {
                return Tone.Inactive;
            }

            double minutes = seconds / 60.0;
            if (minutes < _options.MarginCriticalMin)
            {
                return Tone.Critical;
            }

            return minutes < _options.MarginWarningMin ? Tone.Warning : Tone.Good;
        }

        private DisplayField TimeLeft(TelemetrySnapshot s, bool live)
        {
            double sec = TimeLeftOf(s);
            string text = FormatDuration(sec);
            Tone tone = text == NoValue || !live ? Tone.Inactive : TimeTone(sec);
            return new DisplayField(FieldId.TimeLeft, HTimeLeft, text, string.Empty, tone);
        }

        /// <summary>Time to home at the speed actually closing on it, seconds; NaN when not heading home.</summary>
        public static double ManualEtaSeconds(TelemetrySnapshot s)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return s.ManualEtaS ?? ClosingSpeed.EtaSeconds(s.DistanceToHomeM ?? double.NaN, s.ClosingSpeedMps);
        }

        /// <summary>
        /// The current to show and to average: the battery monitor's current, unless the ESCs' total
        /// is higher (the battery current reaches MAVLink as a 16-bit count of 10 mA, so it stops at
        /// 327.67 A, while each ESC reports up to 655 A). Either may be unknown (NaN); both unknown → NaN.
        /// </summary>
        public static double CombinedCurrent(double batteryA, double escTotalA)
        {
            bool battery = Numbers.IsFinite(batteryA);
            bool esc = Numbers.IsFinite(escTotalA) && escTotalA >= 0;
            if (!esc)
            {
                return battery ? batteryA : double.NaN;
            }

            return battery && batteryA >= escTotalA ? batteryA : escTotalA;
        }

        /// <summary>Time left shown for a snapshot: the smoothed value when the window filled it in, else worked out.</summary>
        public static double TimeLeftOf(TelemetrySnapshot s)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            return s.TimeLeftS ?? TimeLeftSeconds(s.UsedMah, s.CapacityMah, s.FlightCurrentA);
        }

        /// <summary>
        /// Manual ETA, coloured by the manual margin (time left − ETA) with the time limits (10 / 5 min);
        /// white when time left is not known yet; grey without a 3D fix or when not live.
        /// </summary>
        private DisplayField ManualEta(TelemetrySnapshot s, bool live)
        {
            double eta = ManualEtaSeconds(s);
            string text = FormatDuration(eta);
            Tone tone;
            if (text == NoValue || !live || s.PositionUntrusted)
            {
                tone = Tone.Inactive;
            }
            else
            {
                double left = TimeLeftOf(s);
                tone = double.IsNaN(left) ? Tone.Normal : TimeTone(left - eta);
            }

            return new DisplayField(FieldId.ManualEta, HManualEta, text, string.Empty, tone);
        }

        // Range left: km with 1 decimal ("26.6 km"), white; "--" when not known.
        private DisplayField Range(TelemetrySnapshot s, bool live)
        {
            double km = s.RangeKm ?? double.NaN;
            string text = FormatNumber(km, 1);
            return new DisplayField(FieldId.Range, HRange, text, text == NoValue ? string.Empty : "km", text == NoValue || !live ? Tone.Inactive : Tone.Normal);
        }

        /// <summary>Remaining battery, percent of the capacity: 100 − used ÷ capacity × 100; NaN when unknown.</summary>
        public static double RemainingPercent(double usedMah, double capacityMah) =>
            !Numbers.IsFinite(usedMah) || !Numbers.IsFinite(capacityMah) || capacityMah <= 0
                ? double.NaN
                : 100.0 - (usedMah / capacityMah * 100.0);

        /// <summary>Colour of the remaining battery: red below critical, yellow below warning, otherwise green.</summary>
        public Tone RemainingTone(double percent)
        {
            if (!Numbers.IsFinite(percent))
            {
                return Tone.Inactive;
            }

            if (percent < _options.RemainCriticalPct)
            {
                return Tone.Critical;
            }

            return percent < _options.RemainWarningPct ? Tone.Warning : Tone.Good;
        }

        /// <summary>Decimals of the capacity (total) shown beside Used, Ah.</summary>
        public const int CapacityDecimals = 1;

        // "capacity / used" in Ah, e.g. "128.0 / 21.375": capacity from BATT_CAPACITY ("--" when unknown).
        private DisplayField Used(double usedMah, double capacityMah, bool live)
        {
            string used = FormatNumber(usedMah / 1000.0, UsedDecimals);
            if (used == NoValue)
            {
                return new DisplayField(FieldId.UsedAh, HUsed, NoValue, string.Empty, Tone.Inactive);
            }

            // No "Ah" unit here: "128.0 / 21.375" with its unit does not fit beside the label at the
            // default width, and both numbers are amp-hours (the row sits under the battery bar).
            string capacity = capacityMah > 0 ? FormatNumber(capacityMah / 1000.0, CapacityDecimals) : NoValue;
            return new DisplayField(FieldId.UsedAh, HUsed, capacity + " / " + used, string.Empty, live ? Tone.Normal : Tone.Inactive);
        }

        private DisplayField Remaining(double usedMah, double capacityMah, bool live)
        {
            double pct = RemainingPercent(usedMah, capacityMah);
            string text = FormatNumber(pct, Decimals);
            return new DisplayField(FieldId.RemainingPercent, HRemaining, text, "%", text == NoValue || !live ? Tone.Inactive : RemainingTone(pct));
        }

        /// <summary>Battery temperature below this (°C, as shown) is "cold".</summary>
        public const double TempColdBelowC = 10;

        /// <summary>Battery temperature above this (°C, as shown) is yellow.</summary>
        public const double TempWarmAboveC = 45;

        /// <summary>Battery temperature above this (°C, as shown) is red.</summary>
        public const double TempHotAboveC = 60;

        /// <summary>
        /// The battery temperature for the BATT row: "24°", "−7°", or "≤0°" when a 0 was held (see
        /// <see cref="BatteryTempTracker"/>). Empty when there is no temperature.
        /// </summary>
        /// <param name="s">Snapshot after the window's tracking.</param>
        /// <param name="live">False greys it out.</param>
        public static TempState Temperature(TelemetrySnapshot s, bool live)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            double t = s.BatteryTempC;
            if (!Numbers.IsFinite(t))
            {
                return TempState.None;
            }

            if (s.TempColdHeld)
            {
                return new TempState("\u2264" + "0\u00B0", live ? Tone.Cold : Tone.Inactive);
            }

            double r = Math.Round(t, MidpointRounding.AwayFromZero);
            string text = (r < 0 ? "\u2212" : string.Empty) + Math.Abs(r).ToString("0", CultureInfo.InvariantCulture) + "\u00B0";
            Tone tone = r < TempColdBelowC ? Tone.Cold : r < TempWarmAboveC ? Tone.Normal : r <= TempHotAboveC ? Tone.Warning : Tone.Critical;
            return new TempState(text, live ? tone : Tone.Inactive);
        }

        private static bool IsUsableVoltage(double v) => Numbers.IsFinite(v) && v > 0.05;

        private DisplayField Voltage(double volts, bool live)
        {
            if (!IsUsableVoltage(volts))
            {
                return new DisplayField(FieldId.BatteryVoltage, HVoltage, NoValue, "V", Tone.Inactive);
            }

            return new DisplayField(FieldId.BatteryVoltage, HVoltage, FormatNumber(volts, Decimals), "V", live ? VoltageTone(volts) : Tone.Inactive);
        }

        private DisplayField Current(double amps, double colourAmps, bool live)
        {
            string text = FormatNumber(amps, Decimals);
            Tone tone = text == NoValue || !live ? Tone.Inactive : CurrentTone(colourAmps);
            if (tone == Tone.Inactive && text != NoValue && live)
            {
                tone = CurrentTone(amps); // averaging produced nothing usable: fall back to instant
            }

            return new DisplayField(FieldId.Current, HCurrent, text, "A", tone);
        }
    }
}
