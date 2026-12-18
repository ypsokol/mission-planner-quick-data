// Presenter: flight values (ground speed, vertical speed) and the flight mode.
using System;

namespace QuickData.Core
{
    public partial class TelemetryPresenter
    {
        /// <summary>
        /// Ground speed colour: yellow from 25 m/s, red from 36 m/s (the limits included, both from
        /// the settings), white below. Compared as shown (2 decimals): 25.00 is yellow, 36.00 red,
        /// and the colour never disagrees with the number on screen.
        /// </summary>
        internal Tone GroundSpeedTone(double mps)
        {
            if (!Numbers.IsFinite(mps))
            {
                return Tone.Normal;
            }

            double shown = Math.Round(mps, Decimals, MidpointRounding.AwayFromZero);
            return shown >= _options.GroundSpeedCriticalMps ? Tone.Critical
                : shown >= _options.GroundSpeedWarningMps ? Tone.Warning
                : Tone.Normal;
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
    }
}
