using System;
using System.Collections.Generic;
using System.Globalization;

namespace QuickData.Core
{
    /// <summary>
    /// Turns a <see cref="TelemetrySnapshot"/> into display text and colours.
    /// Pure and deterministic: all behaviour is covered by unit tests.
    /// </summary>
    public sealed partial class TelemetryPresenter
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

        internal const string HManualEta = "Manual ETA";
        internal const string HRange = "Range";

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
                Tone.Normal, live && s.CurrentAtLimit, Temperature(s, live));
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

            return new ViewState(Fields(last, null, false), link, PortText(last), NoDataText(sinceLastPacket), BarsFor(last, false), temp: Temperature(last, false));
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
            if (!Numbers.IsFinite(value) || Math.Abs(value) >= MaxShown)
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

        private DisplayField Number(FieldId id, string header, double value, string unit, Tone liveTone, bool live)
        {
            string text = FormatNumber(value, Decimals);
            Tone tone = text == NoValue || !live ? Tone.Inactive : liveTone;
            return new DisplayField(id, header, text, unit, tone);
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
