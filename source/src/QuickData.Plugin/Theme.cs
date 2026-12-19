using System;
using System.Drawing;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    /// <summary>Colours of the card design: each one comes from the current <see cref="Palette"/>.</summary>
    internal static class Theme
    {
        /// <summary>The theme in use. Set on the UI thread only (the window's menu and settings load).</summary>
        internal static Palette Current { get; set; } = Palettes.Default;

        public static Color Background => Current.Background;
        public static Color Chrome => Current.Chrome;
        public static Color ChromeLine => Current.ChromeLine;
        public static Color Border => Current.Border;
        public static Color TitleText => Current.TitleText;
        public static Color FooterText => Current.FooterText;
        public static Color ButtonIcon => Current.ButtonIcon;
        public static Color ButtonBack => Current.ButtonBack;
        public static Color ButtonHover => Current.ButtonHover;
        public static Color CloseHover => Current.CloseHover;
        public static Color TealTop => Current.TealTop;
        public static Color TealBottom => Current.TealBottom;
        public static Color Teal => Current.Teal;
        public static Color TealLabel => Current.TealLabel;
        public static Color TealUnit => Current.TealUnit;
        public static Color TealSeparator => Current.TealSeparator;
        public static Color Slate => Current.Slate;
        public static Color SlateLabel => Current.SlateLabel;
        public static Color SlateUnit => Current.SlateUnit;
        public static Color SlateSeparator => Current.SlateSeparator;
        public static Color Navy => Current.Navy;
        public static Color NavyLabel => Current.NavyLabel;
        public static Color NavyUnit => Current.NavyUnit;
        public static Color InactiveNavy => Current.InactiveNavy;
        public static Color Track => Current.Track;
        public static Color GpsGood => Current.GpsGood;
        public static Color GpsWarning => Current.GpsWarning;
        public static Color GpsBad => Current.GpsBad;
        public static Color GpsDarkText => Current.GpsDarkText;
        public static Color HealthCalm => Current.HealthCalm;
        public static Color HealthCalmText => Current.HealthCalmText;
        public static Color ThresholdMark => Current.ThresholdMark;
        public static Color Value => Current.Value;
        public static Color Green => Current.Green;
        public static Color Yellow => Current.Yellow;
        public static Color Red => Current.Red;
        public static Color Blue => Current.Blue;
        public static Color Violet => Current.Violet;
        public static Color Cold => Current.Cold;
        public static Color ModeAuto => Current.ModeAuto;
        public static Color ModeLoiter => Current.ModeLoiter;
        public static Color ModeDanger => Current.ModeDanger;
        public static Color ModeRtl => Current.ModeRtl;
        public static Color ModeAltHoldTop => Current.ModeAltHoldTop;
        public static Color ModeAltHoldBottom => Current.ModeAltHoldBottom;
        public static Color ModeAltHold => Current.ModeAltHold;
        public static Color ModeOther => Current.ModeOther;
        public static Color InactiveCard => Current.InactiveCard;
        public static Color InactivePowerCard => Current.InactivePowerCard;
        public static Color InactiveValue => Current.InactiveValue;
        public static Color InactiveLabel => Current.InactiveLabel;
        public static Color InactiveSeparator => Current.InactiveSeparator;

        /// <summary>Text colour of a value on its card.</summary>
        public static Color ForTone(Tone tone) => tone switch
        {
            Tone.Good => Green,
            Tone.Warning => Yellow,
            Tone.Critical => Red,
            Tone.Info => Blue,
            Tone.Accent => Violet,
            Tone.Cold => Cold,
            Tone.Inactive => InactiveValue,
            _ => Value,
        };

        /// <summary>Colour of the battery temperature: a softer white when normal, otherwise the tone's colour.</summary>
        public static Color TempColor(Tone tone) => tone == Tone.Normal ? SlateUnit : ForTone(tone);

        /// <summary>Unit colour: the value's colour; beside a white value a softer white on that card.</summary>
        public static Color UnitFor(Tone tone, Color softWhite) => tone == Tone.Normal ? softWhite : ForTone(tone);

        /// <summary>Mode card background for a mode tone (RTL blue, LOITER yellow, AUTO green).</summary>
        public static Color ModeBackground(Tone tone) => tone switch
        {
            Tone.Info => ModeRtl,
            Tone.Warning => ModeLoiter,
            Tone.Good => ModeAuto,
            Tone.Accent => ModeAltHold,
            Tone.Critical => ModeDanger,
            Tone.Inactive => InactiveCard,
            _ => ModeOther,
        };

        /// <summary>Mode text colour: dark on yellow, grey when inactive, otherwise white.</summary>
        public static Color ModeText(Tone tone) => tone switch
        {
            Tone.Inactive => InactiveValue,
            _ => Value,
        };

        public static Color ForLink(LinkState link) => link switch
        {
            LinkState.Ok => Green,
            LinkState.Stale => Yellow,
            _ => Red,
        };

        internal static Color Blend(Color fg, Color bg, double alpha) => Color.FromArgb(
            (int)Math.Round((fg.R * alpha) + (bg.R * (1 - alpha))),
            (int)Math.Round((fg.G * alpha) + (bg.G * (1 - alpha))),
            (int)Math.Round((fg.B * alpha) + (bg.B * (1 - alpha))));
    }
}
