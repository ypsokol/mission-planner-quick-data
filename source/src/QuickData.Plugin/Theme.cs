using System;
using System.Drawing;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    /// <summary>Colours of the card design (variant B, darker teal).</summary>
    internal static class Theme
    {
        // window: darker than the cards, so they stand out
        public static readonly Color Background = Color.FromArgb(0x1C, 0x1E, 0x24);
        public static readonly Color Chrome = Background;
        public static readonly Color ChromeLine = Color.FromArgb(0x27, 0x29, 0x2F);
        public static readonly Color Border = Color.FromArgb(0x33, 0x36, 0x3F);
        public static readonly Color TitleText = Color.FromArgb(0xE6, 0xE8, 0xEC);
        public static readonly Color FooterText = Color.FromArgb(0x7D, 0x82, 0x8D);
        public static readonly Color ButtonIcon = Color.FromArgb(0xA3, 0xA8, 0xB3);
        public static readonly Color ButtonBack = Color.FromArgb(0x27, 0x29, 0x30);
        public static readonly Color ButtonHover = Color.FromArgb(0x38, 0x3B, 0x45);
        public static readonly Color CloseHover = Color.FromArgb(0xC4, 0x2B, 0x1C);

        // flight card: teal, a soft top-to-bottom shade
        public static readonly Color TealTop = Color.FromArgb(0x19, 0x8B, 0x99);
        public static readonly Color TealBottom = Color.FromArgb(0x13, 0x74, 0x83);
        public static readonly Color Teal = Blend(TealTop, TealBottom, 0.5);
        public static readonly Color TealLabel = Blend(Color.White, Teal, 0.66);
        public static readonly Color TealUnit = Blend(Color.White, Teal, 0.78);
        public static readonly Color TealSeparator = Blend(Color.White, Teal, 0.16);

        // power card
        public static readonly Color Slate = Color.FromArgb(0x2A, 0x2D, 0x36);
        public static readonly Color SlateLabel = Color.FromArgb(0x9A, 0xA0, 0xAB);
        public static readonly Color SlateUnit = Blend(Color.White, Slate, 0.78);
        public static readonly Color SlateSeparator = Blend(Color.White, Slate, 0.07);

        // Battery and time cards: dark navy, set apart from the power card. No border.
        public static readonly Color Navy = Color.FromArgb(0x1D, 0x2C, 0x3D);
        public static readonly Color NavyLabel = Color.FromArgb(0xA6, 0xB4, 0xC4);
        public static readonly Color NavyUnit = Blend(Color.White, Navy, 0.78);
        public static readonly Color InactiveNavy = Color.FromArgb(0x26, 0x29, 0x31);

        // Bars.
        public static readonly Color Track = Color.FromArgb(0x11, 0x18, 0x23);

        // GPS strip: the whole strip takes the fix colour so it reads at a glance.
        public static readonly Color GpsGood = Color.FromArgb(0x2E, 0x8A, 0x3E);
        public static readonly Color GpsWarning = Color.FromArgb(0xF5, 0xC5, 0x42);
        public static readonly Color GpsBad = Color.FromArgb(0xD6, 0x30, 0x38);
        public static readonly Color GpsDarkText = Color.FromArgb(0x1D, 0x1E, 0x22);
        public static readonly Color HealthCalm = Slate;
        public static readonly Color HealthCalmText = Color.FromArgb(0xD5, 0xD9, 0xE0);
        public static readonly Color ThresholdMark = Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF);

        // values and status
        public static readonly Color Value = Color.White;
        public static readonly Color Green = Color.FromArgb(0x8B, 0xD4, 0x5B);
        public static readonly Color Yellow = Color.FromArgb(0xF5, 0xC5, 0x42);
        public static readonly Color Red = Color.FromArgb(0xFF, 0x6B, 0x6B);
        public static readonly Color Blue = Color.FromArgb(0x2F, 0x7C, 0xE8);
        public static readonly Color Violet = Color.FromArgb(0xA8, 0x91, 0xFF);

        // mode card backgrounds
        // Mode colours never repeat a status colour (green / yellow / red stay for values):
        // Auto bronze, Loiter cyan, RTL blue, AltHold violet, Guided and Stabilize dark red.
        public static readonly Color ModeAuto = Color.FromArgb(0x8A, 0x5A, 0x2B);
        public static readonly Color ModeLoiter = Color.FromArgb(0x0B, 0x86, 0xA6);
        public static readonly Color ModeDanger = Color.FromArgb(0x9E, 0x1F, 0x2A);
        public static readonly Color ModeRtl = Blue;
        public static readonly Color ModeAltHoldTop = Color.FromArgb(0x8C, 0x6C, 0xFF);
        public static readonly Color ModeAltHoldBottom = Color.FromArgb(0x63, 0x45, 0xE0);
        public static readonly Color ModeAltHold = Blend(ModeAltHoldTop, ModeAltHoldBottom, 0.5);
        public static readonly Color ModeOther = Slate;

        // greyed out (stale / disconnected / error)
        public static readonly Color InactiveCard = Color.FromArgb(0x30, 0x33, 0x3C);
        public static readonly Color InactivePowerCard = Color.FromArgb(0x26, 0x29, 0x31);
        public static readonly Color InactiveValue = Color.FromArgb(0x7E, 0x83, 0x8E);
        public static readonly Color InactiveLabel = Color.FromArgb(0x64, 0x69, 0x73);
        public static readonly Color InactiveSeparator = Blend(Color.White, InactiveCard, 0.06);

        /// <summary>Text colour of a value on its card.</summary>
        public static Color ForTone(Tone tone) => tone switch
        {
            Tone.Good => Green,
            Tone.Warning => Yellow,
            Tone.Critical => Red,
            Tone.Info => Blue,
            Tone.Accent => Violet,
            Tone.Inactive => InactiveValue,
            _ => Value,
        };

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
