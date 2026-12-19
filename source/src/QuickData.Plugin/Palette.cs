using System.Drawing;

namespace QuickData.Plugin
{
    /// <summary>
    /// One colour theme. A theme is a small class: it sets the colours that differ in its constructor.
    /// Every colour has a default (the original teal-on-slate look) or is derived from the base colours
    /// by <see cref="Palettes"/>, so a new theme needs about twenty values. A test checks every theme
    /// in <see cref="Palettes.All"/>: all colours set, readable labels, mode colours distinct from statuses.
    /// </summary>
    internal abstract class Palette
    {
        /// <summary>Name shown in the menu and saved in the settings file.</summary>
        public string Name { get; }

        // Window and title bar.
        public Color Background { get; protected set; }
        public Color ChromeLine { get; protected set; } = Rgb(0x27292F);
        public Color Border { get; protected set; } = Rgb(0x33363F);
        public Color TitleText { get; protected set; } = Rgb(0xE6E8EC);
        public Color FooterText { get; protected set; } = Rgb(0x7D828D);
        public Color ButtonIcon { get; protected set; } = Rgb(0xA3A8B3);
        public Color ButtonBack { get; protected set; } = Rgb(0x272930);
        public Color ButtonHover { get; protected set; } = Rgb(0x383B45);
        public Color CloseHover { get; protected set; } = Rgb(0xC42B1C);

        // Flight card (a soft top-to-bottom shade) and the share of white in its labels.
        public Color TealTop { get; protected set; }
        public Color TealBottom { get; protected set; }
        public double LabelAlpha { get; protected set; } = 0.66;

        // Power card, battery and time cards, bars.
        public Color Slate { get; protected set; }
        public Color SlateLabel { get; protected set; }
        public Color Navy { get; protected set; }
        public Color NavyLabel { get; protected set; }
        public Color Track { get; protected set; }

        // GPS strip and health line.
        public Color GpsGood { get; protected set; }
        public Color GpsWarning { get; protected set; } = Rgb(0xF5C542);
        public Color GpsBad { get; protected set; } = Rgb(0xD63038);
        public Color GpsDarkText { get; protected set; } = Rgb(0x1D1E22);
        public Color HealthCalmText { get; protected set; } = Rgb(0xD5D9E0);
        public Color ThresholdMark { get; protected set; } = Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF);

        // Values and status. Cold is the temperature colour of a cold pack; Blue and Violet are
        // mode-only text tones.
        public Color Value { get; protected set; } = Color.White;
        public Color Green { get; protected set; } = Rgb(0x8BD45B);
        public Color Yellow { get; protected set; } = Rgb(0xF5C542);
        public Color Red { get; protected set; } = Rgb(0xFF6B6B);
        public Color Blue { get; protected set; } = Rgb(0x2F7CE8);
        public Color Violet { get; protected set; } = Rgb(0xA891FF);
        public Color Cold { get; protected set; } = Rgb(0x7DB8FF);

        // Mode cards. Mode colours never repeat a status colour (green, yellow, red stay for values).
        public Color ModeAuto { get; protected set; } = Rgb(0x8A5A2B);
        public Color ModeLoiter { get; protected set; } = Rgb(0x0B86A6);
        public Color ModeDanger { get; protected set; } = Rgb(0x9E1F2A);
        public Color ModeAltHoldTop { get; protected set; } = Rgb(0x8C6CFF);
        public Color ModeAltHoldBottom { get; protected set; } = Rgb(0x6345E0);

        // Greyed out (stale, disconnected, error).
        public Color InactiveCard { get; protected set; } = Rgb(0x30333C);
        public Color InactivePowerCard { get; protected set; } = Rgb(0x262931);
        public Color InactiveNavy { get; protected set; } = Rgb(0x262931);
        public Color InactiveValue { get; protected set; } = Rgb(0x7E838E);
        public Color InactiveLabel { get; protected set; } = Rgb(0x646973);

        // Derived from the base colours by Seal() unless a theme sets them itself.
        public Color Chrome { get; protected set; }
        public Color Teal { get; protected set; }
        public Color TealLabel { get; protected set; }
        public Color TealUnit { get; protected set; }
        public Color TealSeparator { get; protected set; }
        public Color SlateUnit { get; protected set; }
        public Color SlateSeparator { get; protected set; }
        public Color NavyUnit { get; protected set; }
        public Color HealthCalm { get; protected set; }
        public Color ModeRtl { get; protected set; }
        public Color ModeAltHold { get; protected set; }
        public Color ModeOther { get; protected set; }
        public Color InactiveSeparator { get; protected set; }

        protected Palette(string name) => Name = name;

        /// <summary>Opaque colour from 0xRRGGBB.</summary>
        protected static Color Rgb(int rgb) => Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

        /// <summary>Fills every colour the theme left unset from the base colours. Runs once, from <see cref="Palettes"/>.</summary>
        internal void Seal()
        {
            Fill(c => Chrome = c, Chrome, Background);
            Color teal = Theme.Blend(TealTop, TealBottom, 0.5);
            Fill(c => Teal = c, Teal, teal);
            Fill(c => TealLabel = c, TealLabel, Theme.Blend(Color.White, Teal, LabelAlpha));
            Fill(c => TealUnit = c, TealUnit, Theme.Blend(Color.White, Teal, 0.78));
            Fill(c => TealSeparator = c, TealSeparator, Theme.Blend(Color.White, Teal, 0.16));
            Fill(c => SlateUnit = c, SlateUnit, Theme.Blend(Color.White, Slate, 0.78));
            Fill(c => SlateSeparator = c, SlateSeparator, Theme.Blend(Color.White, Slate, 0.07));
            Fill(c => NavyUnit = c, NavyUnit, Theme.Blend(Color.White, Navy, 0.78));
            Fill(c => HealthCalm = c, HealthCalm, Slate);
            Fill(c => ModeRtl = c, ModeRtl, Blue);
            Fill(c => ModeAltHold = c, ModeAltHold, Theme.Blend(ModeAltHoldTop, ModeAltHoldBottom, 0.5));
            Fill(c => ModeOther = c, ModeOther, Slate);
            Fill(c => InactiveSeparator = c, InactiveSeparator, Theme.Blend(Color.White, InactiveCard, 0.06));
        }

        private static void Fill(System.Action<Color> set, Color current, Color derived)
        {
            if (current.IsEmpty)
            {
                set(derived);
            }
        }
    }
}
