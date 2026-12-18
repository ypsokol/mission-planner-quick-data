// Presenter: the GPS strip, accuracy colours and the GPS health line.
using System;

namespace QuickData.Core
{
    public partial class TelemetryPresenter
    {
        /// <summary>GPS health text for a glitch reported by ArduPilot.</summary>
        public const string GlitchText = "GLITCH";

        /// <summary>GPS health text when ArduPilot's GPS health flag is off.</summary>
        public const string GpsBadText = "GPS BAD";

        /// <summary>Accuracies at or above this are shown as "&gt;99" (receivers report huge values without a fix).</summary>
        public const double MaxAccuracyShown = 100;

        /// <summary>GPS strip text when the receiver reports no fix.</summary>
        public const string NoFixText = "NO FIX";

        /// <summary>GPS strip text when there is no GPS at all.</summary>
        public const string NoGpsText = "NO GPS";

        /// <summary>GPS fix text and colour: red without a fix, yellow for 2D, green for 3D and better.</summary>
        public static (string Text, Tone Tone) GpsText(double fix)
        {
            if (!Numbers.IsFinite(fix))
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
    }
}
