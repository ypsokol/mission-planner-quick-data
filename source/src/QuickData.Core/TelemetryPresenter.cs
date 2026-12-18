using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuickData.Core
{
    /// <summary>
    /// Turns a <see cref="TelemetrySnapshot"/> into display text and colours.
    /// Pure and deterministic: all behaviour is covered by unit tests.
    /// </summary>
    public sealed class TelemetryPresenter
    {
        /// <summary>Text shown for unavailable values.</summary>
        public const string NoValue = "--";

        /// <summary>Digits after the decimal point, for every number shown.</summary>
        public const int Decimals = 2;

        /// <summary>Shown before a positive (climbing) vertical speed.</summary>
        public const string UpArrow = "\u2191";

        /// <summary>Shown before a negative (descending) vertical speed.</summary>
        public const string DownArrow = "\u2193";

        internal const string HAltitude = "Altitude";
        internal const string HGroundSpeed = "Ground speed";
        internal const string HVerticalSpeed = "Vertical speed";
        internal const string HHome = "Distance";
        internal const string HVoltage = "Batt";
        internal const string HCurrent = "Current";
        internal const string HMode = "Mode";
        internal const string HUsed = "Used";
        internal const string HRemaining = "Remaining";
        internal const string HTimeLeft = "Time left";
        internal const string HGps = "GPS";
        internal const string HGpsHealth = "GPS health";

        /// <summary>GPS health text for a glitch reported by ArduPilot.</summary>
        public const string GlitchText = "GLITCH";

        /// <summary>GPS health text when ArduPilot's GPS health flag is off.</summary>
        public const string GpsBadText = "GPS BAD";

        /// <summary>Accuracies at or above this are shown as "&gt;99" (receivers report huge values without a fix).</summary>
        public const double MaxAccuracyShown = 100;
        internal const string HManualEta = "Manual ETA";
        internal const string HRange = "Range";

        /// <summary>GPS strip text when the receiver reports no fix.</summary>
        public const string NoFixText = "NO FIX";

        /// <summary>GPS strip text when there is no GPS at all.</summary>
        public const string NoGpsText = "NO GPS";

        /// <summary>Digits after the decimal point for the used charge (Ah), i.e. 1 mAh steps.</summary>
        public const int UsedDecimals = 3;

        private readonly QuickDataOptions _options;
        private readonly CultureInfo _culture;

        /// <summary>Creates a presenter.</summary>
        /// <param name="options">Thresholds and timing.</param>
        /// <param name="culture">Number formatting culture (decimal separator).</param>
        public TelemetryPresenter(QuickDataOptions options, CultureInfo culture)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _culture = culture ?? throw new ArgumentNullException(nameof(culture));
        }

        /// <summary>Works out the link state of a snapshot.</summary>
        public LinkState ClassifyLink(TelemetrySnapshot s)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            if (!s.PortOpen || s.TimeSinceLastPacket is null)
            {
                return LinkState.Disconnected; // no packet yet counts as no vehicle
            }

            return s.TimeSinceLastPacket.Value.TotalSeconds > _options.StaleSeconds ? LinkState.Stale : LinkState.Ok;
        }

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
            if (double.IsNaN(amps) || double.IsInfinity(amps))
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

        /// <summary>Builds the full frame for a snapshot, colouring current by its instant value.</summary>
        public ViewState Build(TelemetrySnapshot s) => Build(s, null);

        /// <summary>Builds the full frame for a snapshot.</summary>
        /// <param name="s">Snapshot to show.</param>
        /// <param name="currentForColour">
        /// Value that decides the current colour (normally a short moving average, so spikes do not flash red).
        /// The displayed number is always the instant value. Null uses the instant value.
        /// </param>
        public ViewState Build(TelemetrySnapshot s, double? currentForColour)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            LinkState link = ClassifyLink(s);
            if (link == LinkState.Disconnected)
            {
                return new ViewState(EmptyFields(), link, "No vehicle", string.Empty);
            }

            bool live = link == LinkState.Ok;
            string right = !live ? NoDataText(s.TimeSinceLastPacket!.Value)
                : string.Format(CultureInfo.InvariantCulture, "{0} Hz", _options.RefreshHz);

            return new ViewState(Fields(s, currentForColour, live), link, PortText(s), right, BarsFor(s, live),
                Tone.Normal, live && s.CurrentAtLimit);
        }


        /// <summary>
        /// The two bars. Battery: remaining charge ÷ capacity, coloured as Remaining. Time: the full
        /// track is a full pack at the flying draw, so the fill is the same remaining share,
        /// coloured as Time left. Clamped to the track; unknown parts are not drawn; grey when not live.
        /// </summary>
        public BarState BarsFor(TelemetrySnapshot s, bool live)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            double pct = RemainingPercent(s.UsedMah, s.CapacityMah);
            double battery = pct / 100.0;
            double left = TimeLeftOf(s);
            double timeFill = double.IsNaN(left) ? double.NaN : battery;
            return live
                ? new BarState(battery, RemainingTone(pct), timeFill, TimeTone(left))
                : new BarState(battery, Tone.Inactive, timeFill, Tone.Inactive);
        }

        /// <summary>
        /// Frame shown after the link is lost: the last values received, greyed, instead of dashes.
        /// </summary>
        /// <param name="last">Last snapshot that carried data.</param>
        /// <param name="sinceLastPacket">Time since that data arrived.</param>
        /// <param name="link">Current link state (normally Disconnected).</param>
        public ViewState BuildHeld(TelemetrySnapshot last, TimeSpan sinceLastPacket, LinkState link)
        {
            if (last is null)
            {
                throw new ArgumentNullException(nameof(last));
            }

            return new ViewState(Fields(last, null, false), link, PortText(last), NoDataText(sinceLastPacket), BarsFor(last, false));
        }

        /// <summary>"No data 12 s", "No data 5 min" or "No data 3 h".</summary>
        public static string NoDataText(TimeSpan age)
        {
            double s = Math.Max(0, Math.Floor(age.TotalSeconds));
            if (s < 120)
            {
                return string.Format(CultureInfo.InvariantCulture, "No data {0:0} s", s);
            }

            double min = Math.Floor(s / 60);
            return min < 120
                ? string.Format(CultureInfo.InvariantCulture, "No data {0:0} min", min)
                : string.Format(CultureInfo.InvariantCulture, "No data {0:0} h", Math.Floor(min / 60));
        }

        private List<DisplayField> Fields(TelemetrySnapshot s, double? currentForColour, bool live) =>
            new List<DisplayField>(14)
            {
                Number(FieldId.Altitude, HAltitude, s.AltitudeM, "m", Tone.Normal, live),
                Number(FieldId.GroundSpeed, HGroundSpeed, s.GroundSpeedMps, "m/s", GroundSpeedTone(s.GroundSpeedMps), live),
                VerticalSpeed(s.ClimbRateMps, live),
                Number(FieldId.DistanceToHome, HHome, s.DistanceToHomeM ?? double.NaN, "m", Tone.Normal, live && !s.PositionUntrusted), // frozen or out-of-range position: grey
                Voltage(s.BatteryVoltageV, live),
                Current(s.CurrentA, currentForColour ?? s.CurrentA, live),
                Used(s.UsedMah, s.CapacityMah, live),
                Remaining(s.UsedMah, s.CapacityMah, live),
                TimeLeft(s, live),
                ManualEta(s, live),
                Range(s, live),
                Mode(s.Mode, live),
                Gps(s.GpsFix, live),
                GpsHealth(s, live),
            };

        /// <summary>Flight time left, seconds: remaining charge ÷ flying average current; NaN when unknown.</summary>
        public static double TimeLeftSeconds(double usedMah, double capacityMah, double flightCurrentA)
        {
            double pct = RemainingPercent(usedMah, capacityMah);
            if (double.IsNaN(pct) || !(flightCurrentA > 0.5) || double.IsInfinity(flightCurrentA))
            {
                return double.NaN;
            }

            double remainingAh = Math.Max(0, capacityMah - usedMah) / 1000.0;
            return remainingAh / flightCurrentA * 3600.0;
        }

        /// <summary>"12:47" (min:sec), or "1h05" from an hour up (short enough for the bar card); "--" when unknown.</summary>
        public static string FormatDuration(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || Math.Abs(seconds) >= 360000)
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
            if (double.IsNaN(seconds) || double.IsInfinity(seconds))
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

        /// <summary>GPS fix text and colour: red without a fix, yellow for 2D, green for 3D and better.</summary>
        public static (string Text, Tone Tone) GpsText(double fix)
        {
            if (double.IsNaN(fix) || double.IsInfinity(fix))
            {
                return (NoValue, Tone.Inactive);
            }

            switch ((int)Math.Round(fix))
            {
                case 0: return (NoGpsText, Tone.Critical);
                case 1: return (NoFixText, Tone.Critical);
                case 2: return ("2D", Tone.Warning);
                case 3: return ("3D", Tone.Good);
                case 4: return ("DGPS", Tone.Good);
                case 5: return ("RTK float", Tone.Good);
                case 6: return ("RTK fixed", Tone.Good);
                default: return fix > 6 ? ("3D+", Tone.Good) : (NoGpsText, Tone.Critical);
            }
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
            bool battery = !(double.IsNaN(batteryA) || double.IsInfinity(batteryA));
            bool esc = !(double.IsNaN(escTotalA) || double.IsInfinity(escTotalA)) && escTotalA >= 0;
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

        private static DisplayField Gps(double fix, bool live)
        {
            (string text, Tone tone) = GpsText(fix);
            return new DisplayField(FieldId.GpsFix, HGps, text, string.Empty, live ? tone : Tone.Inactive);
        }

        /// <summary>
        /// GPS health line. In order: a glitch ArduPilot reported (red), ArduPilot's GPS health
        /// flag off (red), a position jump (yellow), otherwise the receiver's own accuracy coloured
        /// by the thresholds (worse of position and speed). Grey when not live.
        /// </summary>
        private DisplayField GpsHealth(TelemetrySnapshot s, bool live)
        {
            GpsQuality gps = s.Gps;
            string position = AccuracyText(gps.HorizontalAccuracyM, "m");
            string speed = AccuracyText(gps.SpeedAccuracyMps, "m/s"); // "±0.20 m/s": both read as accuracy, no label needed
            string left;
            string right;
            Tone tone;
            if (s.GpsAlert.Kind == GpsAlertKind.Glitch)
            {
                (left, right, tone) = (GlitchText, position, Tone.Critical);
            }
            else if (gps.Healthy == false)
            {
                (left, right, tone) = (GpsBadText, position, Tone.Critical);
            }
            else if (s.GpsAlert.Kind == GpsAlertKind.Jump)
            {
                double m = Math.Min(Math.Round(s.GpsAlert.JumpM), MaxShown);
                left = "JUMP " + m.ToString("0", _culture) + " m";
                (right, tone) = (position, Tone.Warning);
            }
            else
            {
                (left, right, tone) = (position, speed, AccuracyTone(gps.HorizontalAccuracyM, gps.SpeedAccuracyMps));
            }

            return new DisplayField(FieldId.GpsHealth, HGpsHealth, left, right, live ? tone : Tone.Inactive);
        }

        /// <summary>Colour of the accuracy: worse of position and speed; Normal (calm grey) when fine or unknown.</summary>
        public Tone AccuracyTone(double positionM, double speedMps)
        {
            static int Level(double v, double warn, double crit) =>
                double.IsNaN(v) ? 0 : v > crit ? 2 : v > warn ? 1 : 0;
            int level = Math.Max(
                Level(positionM, _options.GpsAccWarningM, _options.GpsAccCriticalM),
                Level(speedMps, _options.GpsSpeedAccWarningMps, _options.GpsSpeedAccCriticalMps));
            return level == 2 ? Tone.Critical : level == 1 ? Tone.Warning : Tone.Normal;
        }

        /// <summary>"±1.20 m"; "±-- m" when unknown; "±>99 m" for huge values.</summary>
        private string AccuracyText(double v, string unit) =>
            "\u00B1" + (double.IsNaN(v) ? NoValue : v >= MaxAccuracyShown ? ">99" : v.ToString("0.00", _culture)) + " " + unit;

        /// <summary>Remaining battery, percent of the capacity: 100 − used ÷ capacity × 100; NaN when unknown.</summary>
        public static double RemainingPercent(double usedMah, double capacityMah) =>
            double.IsNaN(usedMah) || double.IsInfinity(usedMah) || double.IsNaN(capacityMah) || double.IsInfinity(capacityMah) || capacityMah <= 0
                ? double.NaN
                : 100.0 - (usedMah / capacityMah * 100.0);

        /// <summary>Colour of the remaining battery: red below critical, yellow below warning, otherwise green.</summary>
        public Tone RemainingTone(double percent)
        {
            if (double.IsNaN(percent) || double.IsInfinity(percent))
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

        /// <summary>Frame shown when reading telemetry keeps failing.</summary>
        /// <param name="reason">Short cause shown in the footer, e.g. "MAVState.sysid not found".</param>
        public static ViewState BuildError(string? reason = null) =>
            new ViewState(
                EmptyFields(),
                LinkState.Error,
                string.IsNullOrWhiteSpace(reason) ? "Read error" : "Read error: " + reason!.Trim(),
                "see log");

        /// <summary>Anything this large (or larger negative) is not a real reading and shows as "--".</summary>
        public const double MaxShown = 1e9;

        /// <summary>Formats a number, normalising -0 and rejecting NaN/Infinity and absurd magnitudes.</summary>
        public string FormatNumber(double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) >= MaxShown)
            {
                return NoValue;
            }

            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (rounded == 0)
            {
                rounded = 0; // avoid "-0.0"
            }

            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), _culture);
        }

        private static bool IsUsableVoltage(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v > 0.05;

        private DisplayField Number(FieldId id, string header, double value, string unit, Tone liveTone, bool live)
        {
            string text = FormatNumber(value, Decimals);
            Tone tone = text == NoValue || !live ? Tone.Inactive : liveTone;
            return new DisplayField(id, header, text, unit, tone);
        }

        /// <summary>
        /// Ground speed colour: yellow from 25 m/s, red from 36 m/s (the limits included, both from
        /// the settings), white below. Compared as shown (2 decimals): 25.00 is yellow, 36.00 red,
        /// and the colour never disagrees with the number on screen.
        /// </summary>
        internal Tone GroundSpeedTone(double mps)
        {
            if (double.IsNaN(mps) || double.IsInfinity(mps))
            {
                return Tone.Normal;
            }

            double shown = Math.Round(mps, Decimals, MidpointRounding.AwayFromZero);
            return shown >= _options.GroundSpeedCriticalMps ? Tone.Critical
                : shown >= _options.GroundSpeedWarningMps ? Tone.Warning
                : Tone.Normal;
        }

        private DisplayField Voltage(double volts, bool live)
        {
            if (!IsUsableVoltage(volts))
            {
                return new DisplayField(FieldId.BatteryVoltage, HVoltage, NoValue, "V", Tone.Inactive);
            }

            return new DisplayField(FieldId.BatteryVoltage, HVoltage, FormatNumber(volts, Decimals), "V", live ? VoltageTone(volts) : Tone.Inactive);
        }

        /// <summary>Vertical speed as its size with ↑ (climbing) or ↓ (descending); no arrow at 0.00.</summary>
        private DisplayField VerticalSpeed(double climb, bool live)
        {
            string text = FormatNumber(climb, Decimals);
            if (text != NoValue)
            {
                double rounded = Math.Round(climb, Decimals, MidpointRounding.AwayFromZero);
                if (rounded > 0)
                {
                    text = UpArrow + " " + text;
                }
                else if (rounded < 0)
                {
                    text = DownArrow + " " + FormatNumber(-climb, Decimals);
                }
            }

            Tone tone = text == NoValue || !live ? Tone.Inactive : Tone.Normal;
            return new DisplayField(FieldId.VerticalSpeed, HVerticalSpeed, text, "m/s", tone);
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

        private static DisplayField Mode(string? mode, bool live)
        {
            string text = string.IsNullOrWhiteSpace(mode) ? NoValue : mode!.Trim(); // as Mission Planner names it, e.g. "Loiter"
            if (text.Length > 24)
            {
                text = text.Substring(0, 24);
            }

            Tone tone = text == NoValue || !live ? Tone.Inactive : ModeTone(text);
            return new DisplayField(FieldId.Mode, HMode, text, string.Empty, tone);
        }

        /// <summary>Mode colours (any letter case): RTL blue, Loiter cyan, Auto bronze, AltHold violet, Guided and Stabilize dark red, any other mode grey.</summary>
        public static Tone ModeTone(string? mode)
        {
            switch ((mode ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "RTL": return Tone.Info;
                case "LOITER": return Tone.Warning;
                case "AUTO": return Tone.Good;
                case "ALTHOLD":
                case "ALT_HOLD":
                case "ALT HOLD": return Tone.Accent;
                case "GUIDED":
                case "STABILIZE": return Tone.Critical;
                default: return Tone.Normal;
            }
        }

        private static string PortText(TelemetrySnapshot s)
        {
            string name = string.IsNullOrWhiteSpace(s.PortName) ? "Connected" : s.PortName!.Trim();
            return s.BaudRate > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0} · {1}", name, s.BaudRate)
                : name;
        }

        private static DisplayField[] EmptyFields() => new[]
        {
            new DisplayField(FieldId.Altitude, HAltitude, NoValue, "m", Tone.Inactive),
            new DisplayField(FieldId.GroundSpeed, HGroundSpeed, NoValue, "m/s", Tone.Inactive),
            new DisplayField(FieldId.VerticalSpeed, HVerticalSpeed, NoValue, "m/s", Tone.Inactive),
            new DisplayField(FieldId.DistanceToHome, HHome, NoValue, "m", Tone.Inactive),
            new DisplayField(FieldId.BatteryVoltage, HVoltage, NoValue, "V", Tone.Inactive),
            new DisplayField(FieldId.Current, HCurrent, NoValue, "A", Tone.Inactive),
            new DisplayField(FieldId.UsedAh, HUsed, NoValue, "Ah", Tone.Inactive),
            new DisplayField(FieldId.RemainingPercent, HRemaining, NoValue, "%", Tone.Inactive),
            new DisplayField(FieldId.TimeLeft, HTimeLeft, NoValue, string.Empty, Tone.Inactive),
            new DisplayField(FieldId.ManualEta, HManualEta, NoValue, string.Empty, Tone.Inactive),
            new DisplayField(FieldId.Range, HRange, NoValue, string.Empty, Tone.Inactive),
            new DisplayField(FieldId.Mode, HMode, NoValue, string.Empty, Tone.Inactive),
            new DisplayField(FieldId.GpsFix, HGps, NoValue, string.Empty, Tone.Inactive),
            new DisplayField(FieldId.GpsHealth, HGpsHealth, "\u00B1" + NoValue + " m", "\u00B1" + NoValue + " m/s", Tone.Inactive),
        };
    }
}
