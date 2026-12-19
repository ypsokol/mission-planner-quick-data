using System.Globalization;

namespace QuickData.Core
{
    /// <summary>The battery temperature as the BATT row shows it.</summary>
    public sealed class TempState
    {
        /// <summary>Creates a temperature to show.</summary>
        public TempState(string text, Tone tone)
        {
            Text = text;
            Tone = tone;
        }

        /// <summary>Nothing to show (no sensor, or a value that cannot be a temperature).</summary>
        public static TempState None { get; } = new TempState(string.Empty, Tone.Inactive);

        /// <summary>"24°", "−7°" or "≤0°"; empty when there is nothing to show.</summary>
        public string Text { get; }

        /// <summary>Colour role: Cold below 10 °C, Normal, Warning above 45 °C, Critical above 60 °C, Inactive when not live.</summary>
        public Tone Tone { get; }

        /// <summary>True when there is a temperature to draw.</summary>
        public bool Visible => Text.Length > 0;

        /// <summary>True when the cold icon (a snowflake) is drawn instead of the battery.</summary>
        public bool IsCold => Tone == Tone.Cold;
    }

    /// <summary>
    /// Works out what the battery temperature means. Some battery monitors report exactly 0 when the
    /// pack is colder than they can measure, and Mission Planner shows 0 too when there is no sensor at
    /// all. So a 0 is ignored until a real (non-zero) reading has been seen in this window; after that a
    /// 0 held for <see cref="ZeroSeconds"/> is shown as "0 or colder". Not verified on a real vehicle.
    /// </summary>
    public sealed class BatteryTempTracker
    {
        /// <summary>How long an exact 0 must stay before it is shown as "0 or colder", seconds.</summary>
        public const double ZeroSeconds = 3;

        private const double MaxPlausibleC = 150;

        private bool _seenNonZero;
        private System.DateTime? _zeroSince;
        private double _lastRaw = double.NaN;

        /// <summary>The temperature to show, °C; NaN when there is none.</summary>
        public double ValueC { get; private set; } = double.NaN;

        /// <summary>True when an exact 0 has been held long enough to mean "0 or colder".</summary>
        public bool ColdHeld { get; private set; }

        /// <summary>A line for the log when the raw reading just became 0 or changed sign; otherwise null.</summary>
        public string? Note { get; private set; }

        /// <summary>One live reading.</summary>
        public void Update(System.DateTime nowUtc, double raw)
        {
            Note = null;
            if (!Numbers.IsFinite(raw) || System.Math.Abs(raw) > MaxPlausibleC)
            {
                Reset();
                return;
            }

            if (raw != 0)
            {
                _seenNonZero = true;
                _zeroSince = null;
                ColdHeld = false;
                ValueC = raw;
                if (_lastRaw != 0 && !double.IsNaN(_lastRaw) && System.Math.Sign(raw) != System.Math.Sign(_lastRaw))
                {
                    Note = "battery temperature changed sign: " + raw.ToString("0.0", CultureInfo.InvariantCulture) + " C";
                }
            }
            else
            {
                if (_lastRaw != 0)
                {
                    Note = _seenNonZero ? "battery temperature now reads exactly 0 C" : "battery temperature reads exactly 0 C (no sensor, or colder than it reports)";
                }

                if (_seenNonZero)
                {
                    ValueC = 0;
                    ColdHeld = Since.Seconds(ref _zeroSince, nowUtc) >= ZeroSeconds;
                }
                else
                {
                    ValueC = double.NaN;
                    ColdHeld = false;
                }
            }

            _lastRaw = raw;
        }

        /// <summary>The link was lost: show nothing until live data returns.</summary>
        public void Pause()
        {
            Reset();
            _lastRaw = double.NaN;
        }

        private void Reset()
        {
            _zeroSince = null;
            ValueC = double.NaN;
            ColdHeld = false;
        }
    }
}
