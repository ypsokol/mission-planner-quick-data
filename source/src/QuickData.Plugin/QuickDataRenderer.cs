using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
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

    /// <summary>
    /// Draws the card design in two layers, for low CPU use on Mission Planner's UI thread:
    /// a cached static layer (background, cards, labels, separators, mode card background, title,
    /// footer), rebuilt only when its look changes, and the value texts and the mode text drawn
    /// directly on the window each frame, only for the rows inside the area being repainted.
    /// No text is measured per frame.
    /// Separate from the form so it can be rendered to a bitmap in tests.
    /// </summary>
    internal sealed class QuickDataRenderer : IDisposable
    {
        internal const string TextFamily = "Segoe UI";
        private const int MaxCachedFonts = 48;
        internal const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

        private static readonly FieldId[] FlightFields = { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome };
        private static readonly FieldId[] PowerFields = { FieldId.BatteryVoltage, FieldId.Current };

        private readonly Dictionary<(string Family, int SizeTenths, FontStyle Style), Font> _fonts =
            new Dictionary<(string, int, FontStyle), Font>();

        private Bitmap? _static;
        private StaticKey? _staticKey;

        /// <summary>What the cached layer depends on.</summary>
        private readonly struct StaticKey : IEquatable<StaticKey>
        {
            public StaticKey(int w, int h, float dpi, LinkState link, Tone? modeTone, string title, bool pinned, HitZone hover)
            {
                W = w; H = h; Dpi = dpi; Link = link; ModeTone = modeTone; Title = title; Pinned = pinned; Hover = hover;
            }

            public int W { get; }
            public int H { get; }
            public float Dpi { get; }
            public LinkState Link { get; }
            public Tone? ModeTone { get; }
            public string Title { get; }
            public bool Pinned { get; }
            public HitZone Hover { get; }

            public bool Equals(StaticKey o) =>
                W == o.W && H == o.H && Dpi == o.Dpi && Link == o.Link && ModeTone == o.ModeTone &&
                string.Equals(Title, o.Title, StringComparison.Ordinal) && Pinned == o.Pinned && Hover == o.Hover;

            public bool Equals(StaticKey? o) => o.HasValue && Equals(o.Value);

            public override bool Equals(object? obj) => obj is StaticKey k && Equals(k);

            public override int GetHashCode() => (W * 397) ^ H ^ ((int)Link << 4) ^ ((int)Hover << 8);
        }
        private int _valueHeight;
        private int _labelHeight;

        internal int CachedFontCount => _fonts.Count;

        /// <summary>Brushes kept for reuse (for tests).</summary>
        internal int CachedBrushCount => _brushes.Count;

        /// <summary>Number of times the static layer was (re)built (for tests and diagnostics).</summary>
        internal int StaticBuilds { get; private set; }

        /// <summary>Draws the whole frame.</summary>
        public void Draw(Graphics g, WindowLayout layout, ViewState state, string title, bool pinned, HitZone hover)
        {
            if (layout is null) throw new ArgumentNullException(nameof(layout));
            Paint(g, layout, state, title, pinned, hover,
                new Rectangle(0, 0, (int)Math.Ceiling(layout.Width), (int)Math.Ceiling(layout.Height)));
        }

        /// <summary>Draws the part of the frame inside <paramref name="clip"/>.</summary>
        public void Paint(Graphics g, WindowLayout layout, ViewState state, string title, bool pinned, HitZone hover, Rectangle clip)
        {
            if (g is null) throw new ArgumentNullException(nameof(g));
            if (layout is null) throw new ArgumentNullException(nameof(layout));
            if (state is null) throw new ArgumentNullException(nameof(state));

            Bitmap background = EnsureStatic(layout, state, title, pinned, hover);

            Rectangle area = Rectangle.Intersect(clip, new Rectangle(0, 0, background.Width, background.Height));
            if (area.Width <= 0 || area.Height <= 0)
            {
                return;
            }

            PaintFrame(g, layout, state, background, area);
        }

        /// <summary>
        /// The area to repaint when only a row's value changed: its value line, not the whole row
        /// (the label under it is redrawn only where the band overlaps it). Whole row until the text has been measured.
        /// </summary>
        public Rectangle ValueBand(WindowLayout layout, Box row)
        {
            if (layout is null) throw new ArgumentNullException(nameof(layout));
            Rectangle whole = Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(row.X, row.Y, row.Width, row.Height)), 1, 1);
            if (row.Equals(layout.BatteryBar) || row.Equals(layout.TimeBar))
            {
                return Rectangle.Inflate(TrackRect(row), 2, 2); // the tick reaches 1 px above and below
            }

            if (_valueHeight <= 0 || _labelHeight <= 0 || row.Height < layout.Row(FieldId.Altitude).Height * 0.6f ||
                row.Equals(layout.ModeCard) || row.Equals(layout.GpsStrip) || row.Equals(layout.Footer))
            {
                return whole; // single-line rows (bar cards, GPS, mode, footer) repaint whole
            }

            float gapY = 1f * layout.Dpi;
            float block = _valueHeight + gapY + _labelHeight;
            float top = row.Y + Math.Max(0, (row.Height - block) / 2f);
            return Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(row.X, top, row.Width, _valueHeight)), 1, 2);
        }

        private void PaintFrame(Graphics g, WindowLayout layout, ViewState state, Bitmap background, Rectangle area)
        {
            CompositingMode oldMode = g.CompositingMode;
            InterpolationMode oldInterp = g.InterpolationMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(background, area, area, GraphicsUnit.Pixel);
            g.CompositingMode = oldMode;
            g.InterpolationMode = oldInterp;

            float gapY = 1f * layout.Dpi;
            foreach (DisplayField f in state.Fields)
            {
                if (f.Id == FieldId.Mode)
                {
                    // Drawn directly on the window like the values (not from the cached image),
                    // so it is rendered exactly as sharply as they are.
                    Box card = layout.ModeCard;
                    var modeArea = Rectangle.Round(new RectangleF(card.X + layout.CardPadX, card.Y, Math.Max(1, card.Width - (2 * layout.CardPadX)), card.Height));
                    if (area.IntersectsWith(modeArea))
                    {
                        TextRenderer.DrawText(g, f.Value, GetFont(TextFamily, layout.ModeFontPx, FontStyle.Bold), modeArea, Theme.ModeText(f.Tone),
                            Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }

                    continue;
                }

                Box row = layout.Row(f.Id);
                if (!area.IntersectsWith(Rectangle.Ceiling(new RectangleF(row.X, row.Y, row.Width, row.Height))))
                {
                    continue;
                }

                if (f.Id == FieldId.RemainingPercent || f.Id == FieldId.TimeLeft || f.Id == FieldId.UsedAh || f.Id == FieldId.ManualEta || f.Id == FieldId.Range)
                {
                    // Bar-card lines: one line, label (cached) on the left, value on the right.
                    float px = f.Id == FieldId.UsedAh ? layout.GaugeSmallFontPx
                        : f.Id == FieldId.ManualEta || f.Id == FieldId.Range ? layout.GaugeMarginFontPx
                        : f.Id == FieldId.TimeLeft ? layout.TimeFontPx
                        : layout.GaugeValueFontPx;
                    float left = Math.Max(row.X + layout.CardPadX, LabelRight(f.Id, row.X + layout.CardPadX));
                    var lineArea = Rectangle.Round(new RectangleF(left, row.Y, Math.Max(1, row.Right - layout.CardPadX - left), row.Height));
                    Color soft = state.Link == LinkState.Ok ? Theme.NavyUnit : Theme.InactiveLabel;
                    DrawSplit(g, f, lineArea, px, layout.UnitFontPx * 0.95f, layout.Dpi, soft, true);
                    continue;
                }

                if (f.Id == FieldId.GpsFix)
                {
                    DrawGpsStrip(g, layout, row, f);
                    continue;
                }

                if (f.Id == FieldId.GpsHealth)
                {
                    DrawGpsHealth(g, layout, row, f);
                    continue;
                }

                float block = _valueHeight + gapY + _labelHeight;
                float top = row.Y + Math.Max(0, (row.Height - block) / 2f);
                var textArea = Rectangle.Round(new RectangleF(row.X + layout.CardPadX, top, Math.Max(1, row.Width - (2 * layout.CardPadX)), _valueHeight));
                bool flight = f.Id == FieldId.Altitude || f.Id == FieldId.GroundSpeed || f.Id == FieldId.VerticalSpeed || f.Id == FieldId.DistanceToHome;
                if (flight)
                {
                    DrawRowLabel(g, layout, row, f, area, state.Link);
                }
                else if (f.Id == FieldId.Current && state.CurrentAtLimit && state.Link == LinkState.Ok)
                {
                    DrawLimitTag(g, layout, row);
                }

                Color softWhite = state.Link != LinkState.Ok ? Theme.InactiveLabel : flight ? Theme.TealUnit : Theme.SlateUnit;
                DrawSplit(g, f, textArea, layout.ValueFontPx, layout.UnitFontPx, layout.Dpi, softWhite, false);
            }

            Rectangle batteryTrack = TrackRect(layout.BatteryBar);
            if (area.IntersectsWith(Rectangle.Inflate(batteryTrack, 1, 2)))
            {
                DrawBatteryBar(g, batteryTrack, state.Bars);
            }

            Rectangle timeTrack = TrackRect(layout.TimeBar);
            if (area.IntersectsWith(Rectangle.Inflate(timeTrack, 1, 2)))
            {
                DrawTimeBar(g, timeTrack, state.Bars);
            }

            Box foot = layout.Footer;
            if (area.IntersectsWith(Rectangle.Ceiling(new RectangleF(foot.X, foot.Y, foot.Width, foot.Height))))
            {
                DrawFooterText(g, layout, state);
            }
        }

        // Unit widths, measured once per unit and size (a handful of strings).
        private readonly Dictionary<(string Unit, float Px), int> _unitWidth = new Dictionary<(string, float), int>();

        /// <summary>
        /// A value and its unit, right-aligned: the number in bold at its size (shrinking rather
        /// than overflow), the unit at about half size beside it in the value's colour (a softer
        /// white beside a white value). Text is measured only when the value's shape changes.
        /// </summary>
        private void DrawSplit(Graphics g, DisplayField f, Rectangle area, float px, float unitPx, float dpi, Color softWhite, bool center)
        {
            string unit = f.Value == TelemetryPresenter.NoValue ? string.Empty : f.Unit;
            Font unitFont = GetFont(TextFamily, unitPx, FontStyle.Bold);
            int unitW = 0;
            if (unit.Length > 0 && !_unitWidth.TryGetValue((unit, unitPx), out unitW))
            {
                unitW = TextRenderer.MeasureText(g, unit, unitFont, Size.Empty, Flags).Width;
                _unitWidth[(unit, unitPx)] = unitW;
            }

            int gap = unitW > 0 ? (int)Math.Ceiling(2.5f * dpi) : 0;
            int room = Math.Max(1, area.Width - unitW - gap);
            Font valueFont = FitFont(g, f.Id, f.Value, px, room, dpi);
            Color color = Theme.ForTone(f.Tone);
            TextFormatFlags v = center ? TextFormatFlags.VerticalCenter : TextFormatFlags.Bottom;
            TextRenderer.DrawText(g, f.Value, valueFont, new Rectangle(area.X, area.Y, room, area.Height), color,
                Flags | TextFormatFlags.Right | v | TextFormatFlags.EndEllipsis);
            if (unitW > 0)
            {
                // Baselines matched: centred text of a smaller font sits higher, bottom-aligned lower.
                int shift = (int)Math.Round(Math.Max(0, valueFont.Size - unitFont.Size) * (center ? 0.28f : -0.18f));
                var unitArea = new Rectangle(area.Right - unitW, area.Y + shift, unitW, area.Height);
                TextRenderer.DrawText(g, unit, unitFont, unitArea, Theme.UnitFor(f.Tone, softWhite), Flags | TextFormatFlags.Right | v);
            }
        }

        private Bitmap EnsureStatic(WindowLayout l, ViewState state, string title, bool pinned, HitZone hover)
        {
            int w = Math.Max(1, (int)Math.Ceiling(l.Width));
            int h = Math.Max(1, (int)Math.Ceiling(l.Height));
            DisplayField? mode = null;
            foreach (DisplayField f in state.Fields)
            {
                if (f.Id == FieldId.Mode)
                {
                    mode = f;
                }
            }

            // Everything that changes the static layer's look. Value texts are deliberately excluded
            // (footer text too: drawn per frame). Compared field by field: no allocation per frame.
            var key = new StaticKey(w, h, l.Dpi, state.Link, mode?.Tone, title, pinned, hover);
            if (_static != null && key.Equals(_staticKey))
            {
                return _static;
            }

            if (_fonts.Count > MaxCachedFonts)
            {
                ClearFonts();
            }

            if (_static == null || _static.Width != w || _static.Height != h)
            {
                _static?.Dispose();
                // Opaque format on purpose: Windows draws label text (GDI, ClearType) into it
                // without the dark fringe it leaves in an image with transparency.
                _static = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            }

            using (Graphics g = Graphics.FromImage(_static))
            {
                DrawStatic(g, l, state, title, pinned, hover);
            }

            _staticKey = key;
            StaticBuilds++;
            return _static;
        }

        private void DrawStatic(Graphics g, WindowLayout layout, ViewState state, string title, bool pinned, HitZone hover)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int w = (int)Math.Ceiling(layout.Width);
            int h = (int)Math.Ceiling(layout.Height);
            using (var bg = new SolidBrush(Theme.Background))
            {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            Font valueFont = GetFont(TextFamily, layout.ValueFontPx, FontStyle.Bold);
            Font labelFont = GetFont(TextFamily, layout.LabelFontPx, FontStyle.Bold);
            _valueHeight = TextRenderer.MeasureText(g, "Ag0", valueFont, Size.Empty, Flags).Height;
            _labelHeight = TextRenderer.MeasureText(g, "Ag0", labelFont, Size.Empty, Flags).Height;

            bool inactive = state.Link != LinkState.Ok;
            var fields = new Dictionary<FieldId, DisplayField>();
            foreach (DisplayField f in state.Fields)
            {
                fields[f.Id] = f;
            }

            DrawCard(g, layout, layout.FlightCard, FlightFields, fields,
                inactive ? Theme.InactiveCard : Theme.TealTop, inactive ? (Color?)null : Theme.TealBottom,
                inactive ? Theme.InactiveLabel : Theme.TealLabel,
                inactive ? Theme.InactiveSeparator : Theme.TealSeparator, labelsCached: false);

            DrawCard(g, layout, layout.PowerCard, PowerFields, fields,
                inactive ? Theme.InactivePowerCard : Theme.Slate, null,
                inactive ? Theme.InactiveLabel : Theme.SlateLabel,
                Theme.SlateSeparator, labelsCached: true);

            DrawGaugeCard(g, layout, layout.BatteryCard, layout.BatteryBar, "Battery", "Used", inactive);
            DrawGaugeCard(g, layout, layout.TimeCard, layout.TimeBar, "Time left", "Manual ETA", inactive, "Range");

            if (fields.TryGetValue(FieldId.Mode, out DisplayField? mode))
            {
                DrawModeCard(g, layout, mode);
            }

            DrawTitle(g, layout, state.Link, pinned, hover);
            DrawFooter(g, layout);

            using (var border = new Pen(Theme.Border))
            {
                g.DrawRectangle(border, 0, 0, w - 1, h - 1);
            }
        }

        /// <summary>Bar card background, its two labels and the empty track; values and fills are drawn per frame.</summary>
        private void DrawGaugeCard(Graphics g, WindowLayout l, Box card, Box bar, string headLabel, string subLabel, bool inactive, string? thirdLabel = null)
        {
            FillRounded(g, card, l.CardRadius, inactive ? Theme.InactiveNavy : Theme.Navy);
            Font label = GetFont(TextFamily, l.GaugeLabelFontPx, FontStyle.Bold);
            Color labelColor = inactive ? Theme.InactiveLabel : Theme.NavyLabel;
            string headText = headLabel.ToUpperInvariant(), subText = subLabel.ToUpperInvariant();
            float pad = l.CardPadX;
            var head = new Box(card.X, card.Y + (6 * l.Dpi), card.Width, 20 * l.Dpi);
            var sub = new Box(card.X, card.Y + (43 * l.Dpi), card.Width, 14 * l.Dpi);
            TextRenderer.DrawText(g, headText, label, Rectangle.Round(new RectangleF(head.X + pad, head.Y, Math.Max(1, head.Width - (2 * pad)), head.Height)),
                labelColor, Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, subText, label, Rectangle.Round(new RectangleF(sub.X + pad, sub.Y, Math.Max(1, sub.Width - (2 * pad)), sub.Height)),
                labelColor, Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // Remember where each label ends, so a value can never be drawn over it (measured
            // here, once per cache rebuild, not per frame).
            float gap = 4 * l.Dpi;
            _labelRight[headLabel] = head.X + pad + TextRenderer.MeasureText(g, headText, label, Size.Empty, Flags).Width + gap;
            _labelRight[subLabel] = sub.X + pad + TextRenderer.MeasureText(g, subText, label, Size.Empty, Flags).Width + gap;
            if (thirdLabel != null)
            {
                // A second sub line (the time card's Range), one row below the first.
                string thirdText = thirdLabel.ToUpperInvariant();
                var third = new Box(sub.X, sub.Y + (WindowLayout.BaseRangeRow * l.Dpi), sub.Width, sub.Height);
                TextRenderer.DrawText(g, thirdText, label, Rectangle.Round(new RectangleF(third.X + pad, third.Y, Math.Max(1, third.Width - (2 * pad)), third.Height)),
                    labelColor, Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                _labelRight[thirdLabel] = third.X + pad + TextRenderer.MeasureText(g, thirdText, label, Size.Empty, Flags).Width + gap;
            }

            Rectangle track = TrackRect(bar);
            FillRounded(g, new Box(track.X, track.Y, track.Width, track.Height), track.Height / 2f, Theme.Track);
        }

        /// <summary>The track in whole pixels (the same width the repaint check uses).</summary>
        private static Rectangle TrackRect(Box bar) =>
            new Rectangle((int)Math.Round(bar.X, MidpointRounding.AwayFromZero), (int)Math.Round(bar.Y, MidpointRounding.AwayFromZero),
                WindowLayout.TrackPixels(bar), Math.Max(1, (int)Math.Round(bar.Height, MidpointRounding.AwayFromZero)));

        private readonly Dictionary<string, float> _labelRight = new Dictionary<string, float>(StringComparer.Ordinal);

        // Solid brushes reused across frames (a handful of fixed colours), released in Dispose.
        private readonly Dictionary<int, SolidBrush> _brushes = new Dictionary<int, SolidBrush>();

        private SolidBrush Brush(Color c)
        {
            int argb = c.ToArgb();
            if (!_brushes.TryGetValue(argb, out SolidBrush? b))
            {
                b = new SolidBrush(c);
                _brushes[argb] = b;
            }

            return b;
        }

        // Last fitted font per bar-card line: a value is re-measured only when its text, room or size changes.
        private readonly Dictionary<FieldId, (string Text, int Room, float Px, Font Font)> _fitted = new Dictionary<FieldId, (string, int, float, Font)>();

        /// <summary>Smallest size a bar-card value is shrunk to, in pixels at 96 DPI.</summary>
        public const float MinFitPx = 9f;

        /// <summary>
        /// The font for a bar-card value: its normal size, or a smaller one (in 0.5 px steps, not
        /// below <see cref="MinFitPx"/>) when the text would not fit beside its label.
        /// </summary>
        internal Font FitFont(Graphics g, FieldId id, string text, float px, int room, float dpi)
        {
            // Values change every update but their shape rarely does ("66.60 %" -> "66.59 %"):
            // the fit is decided on the shape with every digit as '0' (digits are equally wide in
            // Segoe UI; '0' is never narrower), so measuring happens only when the shape changes.
            string shape = Shape(text);
            if (_fitted.TryGetValue(id, out var last) && last.Text == shape && last.Room == room && last.Px == px)
            {
                return last.Font;
            }

            float size = px;
            Font font = GetFont(TextFamily, size, FontStyle.Bold);
            float min = MinFitPx * Math.Max(0.5f, dpi);
            while (size > min && TextRenderer.MeasureText(g, shape, font, Size.Empty, Flags).Width + 1 > room)
            {
                size = Math.Max(min, size - (0.5f * Math.Max(0.5f, dpi)));
                font = GetFont(TextFamily, size, FontStyle.Bold);
            }

            _fitted[id] = (shape, room, px, font);
            MeasureCount++;
            return font;
        }

        /// <summary>Number of fits that had to measure text (for tests and the benchmark).</summary>
        internal int MeasureCount { get; private set; }

        private static string Shape(string text)
        {
            bool digits = false;
            foreach (char c in text)
            {
                if (c >= '1' && c <= '9')
                {
                    digits = true;
                    break;
                }
            }

            if (!digits)
            {
                return text; // already its own shape: no allocation
            }

            char[] chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '1' && chars[i] <= '9')
                {
                    chars[i] = '0';
                }
            }

            return new string(chars);
        }

        private float LabelRight(FieldId id, float fallback)
        {
            string? key = id switch
            {
                FieldId.RemainingPercent => "Battery",
                FieldId.UsedAh => "Used",
                FieldId.TimeLeft => "Time left",
                FieldId.ManualEta => "Manual ETA",
                FieldId.Range => "Range",
                _ => null,
            };
            return key != null && _labelRight.TryGetValue(key, out float x) ? x : fallback;
        }

        /// <summary>Remaining-% thresholds marked on the battery bar (set from the options).</summary>
        public (double Warning, double Critical) BatteryMarks { get; set; } = (QuickDataOptions.DefaultRemainWarningPct / 100.0, QuickDataOptions.DefaultRemainCriticalPct / 100.0);

        /// <summary>Battery bar: fill in the Remaining colour, then the threshold marks on top.</summary>
        private void DrawBatteryBar(Graphics g, Rectangle track, BarState bars)
        {
            if (track.Width <= 0 || track.Height <= 0)
            {
                return; // nothing to draw on (never a negative size handed to GDI+)
            }

            // The empty rounded track comes from the cached layer, which is always copied under this area first.
            FillBar(g, track, BarMath.FillPixels(bars.BatteryFill, track.Width), Theme.ForTone(bars.BatteryTone));
            DrawMark(g, track, BatteryMarks.Warning);
            DrawMark(g, track, BatteryMarks.Critical);
        }

        private void DrawMark(Graphics g, Rectangle track, double fraction)
        {
            int x = BarMath.TickPixel(fraction, track.Width);
            if (x > 0 && x < track.Width)
            {
                g.FillRectangle(Brush(Theme.ThresholdMark), track.X + x, track.Y, 1, track.Height);
            }
        }

        /// <summary>Time bar: the remaining share of a full pack, in the Time left colour.</summary>
        private void DrawTimeBar(Graphics g, Rectangle track, BarState bars)
        {
            if (track.Width <= 0 || track.Height <= 0)
            {
                return;
            }

            FillBar(g, track, BarMath.FillPixels(bars.TimeFill, track.Width), Theme.ForTone(bars.TimeTone));
        }

        /// <summary>A bar fill with rounded ends (square below one bar height, where a rounded end would not show).</summary>
        private void FillBar(Graphics g, Rectangle track, int fill, Color color)
        {
            if (fill <= 0)
            {
                return;
            }

            if (fill < track.Height)
            {
                g.FillRectangle(Brush(color), track.X, track.Y, fill, track.Height);
                return;
            }

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                FillRounded(g, new Box(track.X, track.Y, fill, track.Height), track.Height / 2f, Brush(color));
            }
            finally
            {
                g.SmoothingMode = old;
            }
        }

        /// <summary>
        /// GPS strip, drawn per frame because its whole background follows the fix: green with a
        /// dot for 3D and better, yellow for 2D, red with a cross without a fix, grey (ring) when
        /// unknown or not live. Label "GPS" on the left, the fix on the right.
        /// </summary>
        private string? _healthRightText;
        private float _healthRightPx = -1;
        private int _healthRightWidth;

        /// <summary>
        /// GPS health line, drawn per frame: calm grey while fine, yellow / red for a warning, the
        /// line greyed when not live. Left: accuracy or the alert; right: speed accuracy or the
        /// position accuracy beside an alert. The left text shrinks a little rather than overlap.
        /// </summary>
        private void DrawGpsHealth(Graphics g, WindowLayout layout, Box line, DisplayField f)
        {
            if (line.Width < 2 || line.Height < 2)
            {
                return;
            }

            (Color back, Color text) = f.Tone switch
            {
                Tone.Warning => (Theme.GpsWarning, Theme.GpsDarkText),
                Tone.Critical => (Theme.GpsBad, Theme.Value),
                Tone.Inactive => (Theme.InactivePowerCard, Theme.InactiveValue),
                _ => (Theme.HealthCalm, Theme.HealthCalmText),
            };

            SmoothingMode oldSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                FillRounded(g, line, layout.CardRadius * 0.8f, Brush(back));
            }
            finally
            {
                g.SmoothingMode = oldSmoothing;
            }

            float d = layout.Dpi;
            var area = Rectangle.Round(new RectangleF(line.X + layout.CardPadX, line.Y, Math.Max(1, line.Width - (2 * layout.CardPadX)), line.Height));
            Font rightFont = GetFont(TextFamily, layout.GpsHealthFontPx, FontStyle.Bold);
            if (!string.Equals(_healthRightText, f.Unit, StringComparison.Ordinal) || _healthRightPx != layout.GpsHealthFontPx)
            {
                _healthRightWidth = f.Unit.Length == 0 ? 0 : TextRenderer.MeasureText(g, f.Unit, rightFont, Size.Empty, Flags).Width;
                _healthRightText = f.Unit;
                _healthRightPx = layout.GpsHealthFontPx;
            }

            TextRenderer.DrawText(g, f.Unit, rightFont, area, text, Flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            int leftRoom = Math.Max(1, area.Width - _healthRightWidth - (int)Math.Ceiling(6f * d));
            Font leftFont = FitFont(g, FieldId.GpsHealth, f.Value, layout.GpsHealthFontPx, leftRoom, d);
            TextRenderer.DrawText(g, f.Value, leftFont, new Rectangle(area.X, area.Y, leftRoom, area.Height), text,
                Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private const string GpsLabel = "GPS";
        private float _gpsLabelPx = -1;
        private int _gpsLabelWidth;

        private void DrawGpsStrip(Graphics g, WindowLayout layout, Box strip, DisplayField f)
        {
            if (strip.Width < 2 || strip.Height < 2)
            {
                return;
            }

            (Color back, Color text) = f.Tone switch
            {
                Tone.Good => (Theme.GpsGood, Theme.Value),
                Tone.Warning => (Theme.GpsWarning, Theme.GpsDarkText),
                Tone.Critical => (Theme.GpsBad, Theme.Value),
                _ => (Theme.InactivePowerCard, Theme.InactiveValue),
            };

            SmoothingMode oldSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            try
            {
                FillRounded(g, strip, layout.CardRadius, Brush(back));

                float d = layout.Dpi;
                float r = 4f * d;
                float cx = strip.X + layout.CardPadX + r;
                float cy = strip.Y + (strip.Height / 2f);
                switch (f.Tone)
                {
                    case Tone.Good:
                    case Tone.Warning:
                        g.FillEllipse(Brush(text), cx - r, cy - r, 2 * r, 2 * r);
                        break;
                    case Tone.Critical:
                        using (var cross = new Pen(text, 2f * d))
                        {
                            g.DrawLine(cross, cx - r, cy - r, cx + r, cy + r);
                            g.DrawLine(cross, cx - r, cy + r, cx + r, cy - r);
                        }

                        break;
                    default:
                        using (var ring = new Pen(text, 1.5f * d))
                        {
                            g.DrawEllipse(ring, cx - r, cy - r, 2 * r, 2 * r);
                        }

                        break;
                }

                float labelX = cx + r + (5f * d);
                var labelArea = Rectangle.Round(new RectangleF(labelX, strip.Y, Math.Max(1, strip.Right - layout.CardPadX - labelX), strip.Height));
                Font labelFont = GetFont(TextFamily, layout.LabelFontPx, FontStyle.Bold);
                TextRenderer.DrawText(g, GpsLabel, labelFont, labelArea, text, Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                // The value takes the room right of the label; a long one ("RTK fixed") shrinks a
                // little rather than overlapping it. The label width is measured once per font size.
                if (_gpsLabelPx != layout.LabelFontPx)
                {
                    _gpsLabelWidth = TextRenderer.MeasureText(g, GpsLabel, labelFont, Size.Empty, Flags).Width;
                    _gpsLabelPx = layout.LabelFontPx;
                }

                int valueLeft = labelArea.X + _gpsLabelWidth + (int)Math.Ceiling(6f * d);
                var valueArea = new Rectangle(valueLeft, labelArea.Y, Math.Max(1, labelArea.Right - valueLeft), labelArea.Height);
                Font valueFont = FitFont(g, FieldId.GpsFix, f.Value, layout.GpsFontPx, valueArea.Width, d);
                TextRenderer.DrawText(g, f.Value, valueFont, valueArea, text,
                    Flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            finally
            {
                g.SmoothingMode = oldSmoothing;
            }
        }

        /// <summary>Where a two-line row's label sits (under its value).</summary>
        private Rectangle LabelRect(WindowLayout l, Box row)
        {
            float gapY = 1f * l.Dpi;
            float block = _valueHeight + gapY + _labelHeight;
            float top = row.Y + Math.Max(0, (row.Height - block) / 2f);
            return Rectangle.Round(new RectangleF(row.X + l.CardPadX, top + _valueHeight + gapY, Math.Max(1, row.Width - (2 * l.CardPadX)), _labelHeight));
        }

        // Upper-case label texts, made once per header (a handful of strings; no allocation per frame).
        private readonly Dictionary<string, string> _upperLabel = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// A flight card label, drawn directly on the window like the values, so ClearType blends it
        /// against the card and not against black. Clipped to the repainted area: drawing text
        /// twice over itself would thicken its edges.
        /// </summary>
        private void DrawRowLabel(Graphics g, WindowLayout l, Box row, DisplayField f, Rectangle area, LinkState link)
        {
            Rectangle rect = LabelRect(l, row);
            if (!area.IntersectsWith(rect))
            {
                return;
            }

            if (!_upperLabel.TryGetValue(f.Header, out string? text))
            {
                text = f.Header.ToUpperInvariant();
                if (_upperLabel.Count < 64)
                {
                    _upperLabel[f.Header] = text;
                }
            }

            Color color = link == LinkState.Ok ? Theme.TealLabel : Theme.InactiveLabel;
            Font font = GetFont(TextFamily, l.LabelFontPx, FontStyle.Bold);
            if (area.Contains(rect))
            {
                TextRenderer.DrawText(g, text, font, rect, color, Flags | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
                return;
            }

            Region old = g.Clip;
            try
            {
                g.SetClip(area, CombineMode.Intersect);
                TextRenderer.DrawText(g, text, font, rect, color, Flags | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            }
            finally
            {
                g.Clip = old;
                old.Dispose();
            }
        }

        /// <summary>Card background, labels and separators; the values are drawn per frame.</summary>
        private void DrawCard(
            Graphics g, WindowLayout l, Box card, FieldId[] ids, Dictionary<FieldId, DisplayField> fields,
            Color background, Color? backgroundBottom, Color label, Color separator, bool labelsCached)
        {
            FillCard(g, card, l.CardRadius, background, backgroundBottom);

            Font labelFont = GetFont(TextFamily, l.LabelFontPx, FontStyle.Bold);
            float padX = l.CardPadX;

            for (int i = 0; i < ids.Length; i++)
            {
                if (!fields.TryGetValue(ids[i], out DisplayField? f))
                {
                    continue;
                }

                Box row = l.Row(ids[i]);
                // Flight card labels are drawn per frame (see DrawRowLabel): Windows blends ClearType
                // text drawn into a memory image against black, which left a dark rim on the light
                // teal card. On the dark cards that rim cannot be seen, so they stay cached.
                if (labelsCached)
                {
                    TextRenderer.DrawText(g, f.Header.ToUpperInvariant(), labelFont, LabelRect(l, row),
                        label, Flags | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
                }

                if (i < ids.Length - 1)
                {
                    using var p = new Pen(separator, Math.Max(1f, l.Dpi));
                    float y = (float)Math.Round(row.Bottom - 0.5f);
                    g.SmoothingMode = SmoothingMode.None;
                    g.DrawLine(p, row.X + padX + (2 * l.Dpi), y, row.Right - padX - (2 * l.Dpi), y);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                }
            }
        }

        private static void DrawModeCard(Graphics g, WindowLayout l, DisplayField mode)
        {
            // AltHold: a violet shade; the others flat in their colour. Text: drawn per frame.
            if (mode.Tone == Tone.Accent)
            {
                FillCard(g, l.ModeCard, l.CardRadius, Theme.ModeAltHoldTop, Theme.ModeAltHoldBottom);
            }
            else
            {
                FillRounded(g, l.ModeCard, l.CardRadius, Theme.ModeBackground(mode.Tone));
            }
        }

        /// <summary>A card filled flat, or shaded top to bottom when a second colour is given.</summary>
        private static void FillCard(Graphics g, Box card, float radius, Color top, Color? bottom)
        {
            if (bottom is null || card.Height < 2 || card.Width < 2)
            {
                FillRounded(g, card, radius, top);
                return;
            }

            using var shade = new LinearGradientBrush(new RectangleF(card.X, card.Y - 1, card.Width, card.Height + 2), top, bottom.Value, LinearGradientMode.Vertical);
            FillRounded(g, card, radius, shade);
        }

        private static void DrawTitle(Graphics g, WindowLayout l, LinkState link, bool pinned, HitZone hover)
        {
            Box t = l.Title;
            float d = l.Dpi;
            using (var b = new SolidBrush(Theme.Chrome)) g.FillRectangle(b, R(t));
            using (var p = new Pen(Theme.ChromeLine)) g.DrawLine(p, 0, t.Bottom - 1, t.Width, t.Bottom - 1);

            float dot = l.StatusDot;
            float halo = 2.5f * d;
            using (var h = new SolidBrush(Color.FromArgb(0x38, Theme.ForLink(link))))
            {
                g.FillEllipse(h, l.ChromePadX - halo, ((t.Height - dot) / 2f) - halo, dot + (2 * halo), dot + (2 * halo));
            }

            using (var b = new SolidBrush(Theme.ForLink(link)))
            {
                g.FillEllipse(b, l.ChromePadX, (t.Height - dot) / 2f, dot, dot);
            }

            // No title text: the bar holds the link dot and the buttons only.

            FillRounded(g, Inset(l.MenuButton, 1.5f * d), 4f * d, hover == HitZone.MenuButton ? Theme.ButtonHover : Theme.ButtonBack);
            DrawMenuDots(g, l.MenuButton, d);
            Box pin = Inset(l.PinButton, 1.5f * d);
            FillRounded(g, pin, 4f * d, hover == HitZone.PinButton ? Theme.ButtonHover : Theme.ButtonBack);
            if (hover == HitZone.CloseButton)
            {
                FillRounded(g, Inset(l.CloseButton, 1.5f * d), 4f * d, Theme.CloseHover);
            }

            DrawPin(g, l.PinButton, pinned, d);
            DrawClose(g, l.CloseButton, d);
        }

        private static void DrawPin(Graphics g, Box box, bool pinned, float d)
        {
            float cx = box.X + (box.Width / 2f);
            float cy = box.Y + (box.Height / 2f);
            Color c = pinned ? Theme.Green : Theme.ButtonIcon;
            using var pen = new Pen(c, Math.Max(1f, 1.2f * d));
            using var brush = new SolidBrush(c);
            float r = 2.4f * d;
            float top = cy - (5.5f * d);
            var head = new RectangleF(cx - r, top, 2 * r, 2 * r);
            if (pinned) g.FillEllipse(brush, head); else g.DrawEllipse(pen, head);
            g.DrawLine(pen, cx - (3.5f * d), cy + (0.5f * d), cx + (3.5f * d), cy + (0.5f * d));
            g.DrawLine(pen, cx, top + (2 * r), cx, cy + (0.5f * d));
            g.DrawLine(pen, cx, cy + (0.5f * d), cx, cy + (5.5f * d));
        }

        /// <summary>"⋯": three dots, the menu button.</summary>
        private static void DrawMenuDots(Graphics g, Box box, float d)
        {
            float cx = box.X + (box.Width / 2f);
            float cy = box.Y + (box.Height / 2f);
            float r = 1.3f * d;
            float step = 4f * d;
            using var brush = new SolidBrush(Theme.ButtonIcon);
            for (int i = -1; i <= 1; i++)
            {
                g.FillEllipse(brush, cx + (i * step) - r, cy - r, 2 * r, 2 * r);
            }
        }

        private static void DrawClose(Graphics g, Box box, float d)
        {
            float cx = box.X + (box.Width / 2f);
            float cy = box.Y + (box.Height / 2f);
            float s = 3.5f * d;
            using var pen = new Pen(Theme.TitleText, Math.Max(1f, 1.2f * d));
            g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
            g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
        }

        private static void DrawFooter(Graphics g, WindowLayout l)
        {
            Box f = l.Footer;
            using (var b = new SolidBrush(Theme.Chrome)) g.FillRectangle(b, R(f));
            using (var p = new Pen(Theme.ChromeLine)) g.DrawLine(p, 0, f.Y, f.Width, f.Y);
        }

        /// <summary>Text of the tag under Current while the battery sensor is at its MAVLink ceiling.</summary>
        internal const string LimitTagText = "OVER 327 A";

        /// <summary>
        /// The "OVER 327 A" tag: a yellow pill at the left of Current's label line (the label sits on
        /// the right). Drawn per frame; a change of the tag repaints the whole window.
        /// </summary>
        private void DrawLimitTag(Graphics g, WindowLayout l, Box row)
        {
            Rectangle label = LabelRect(l, row);
            Font font = GetFont(TextFamily, l.LabelFontPx * 0.8f, FontStyle.Bold);
            Size text = TextRenderer.MeasureText(g, LimitTagText, font, Size.Empty, Flags);
            float padX = 5f * l.Dpi;
            float h = Math.Min(label.Height + (2f * l.Dpi), text.Height + (2f * l.Dpi));
            var pill = new Box(label.X, label.Y + ((label.Height - h) / 2f), Math.Min(label.Width / 2f, text.Width + (2 * padX)), h);
            FillRounded(g, pill, h / 2f, Theme.Yellow);
            TextRenderer.DrawText(g, LimitTagText, font, Rectangle.Round(R(pill)), Theme.Background,
                Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Footer texts, drawn per frame (they change every second while data is missing).</summary>
        private void DrawFooterText(Graphics g, WindowLayout l, ViewState state)
        {
            Box f = l.Footer;
            Font font = GetFont(TextFamily, l.FooterFontPx, FontStyle.Regular);
            float pad = l.ChromePadX;
            var rect = Rectangle.Round(new RectangleF(pad, f.Y, Math.Max(1, f.Width - (2 * pad)), f.Height));
            Color right = state.Link != LinkState.Ok ? Theme.ForLink(state.Link)
                : state.FooterRightTone == Tone.Good ? Theme.ForTone(Tone.Good) : Theme.FooterText;
            TextRenderer.DrawText(g, state.FooterRight, font, rect, right, Flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            Size rs = TextRenderer.MeasureText(g, state.FooterRight, font, Size.Empty, Flags);
            var leftRect = new Rectangle(rect.X, rect.Y, Math.Max(0, rect.Width - rs.Width - (int)pad), rect.Height);
            TextRenderer.DrawText(g, state.FooterLeft, font, leftRect, Theme.FooterText, Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private static void FillRounded(Graphics g, Box b, float radius, Color color)
        {
            using var brush = new SolidBrush(color);
            FillRounded(g, b, radius, brush);
        }

        private static void FillRounded(Graphics g, Box b, float radius, Brush brush)
        {
            float r = Math.Max(0.5f, Math.Min(radius, Math.Min(b.Width, b.Height) / 2f));
            float dia = 2 * r;
            using var path = new GraphicsPath();
            path.AddArc(b.X, b.Y, dia, dia, 180, 90);
            path.AddArc(b.Right - dia, b.Y, dia, dia, 270, 90);
            path.AddArc(b.Right - dia, b.Bottom - dia, dia, dia, 0, 90);
            path.AddArc(b.X, b.Bottom - dia, dia, dia, 90, 90);
            path.CloseFigure();
            g.FillPath(brush, path);
        }

        private Font GetFont(string family, float px, FontStyle style)
        {
            int key = (int)Math.Round(Math.Max(4f, px) * 10f);
            var k = (family, key, style);
            if (!_fonts.TryGetValue(k, out Font? font))
            {
                font = new Font(family, key / 10f, style, GraphicsUnit.Pixel);
                _fonts[k] = font;
            }

            return font;
        }

        private static RectangleF R(Box b) => new RectangleF(b.X, b.Y, b.Width, b.Height);

        private static Box Inset(Box b, float by) =>
            new Box(b.X + by, b.Y + by, Math.Max(1, b.Width - (2 * by)), Math.Max(1, b.Height - (2 * by)));

        private void ClearFonts()
        {
            foreach (Font f in _fonts.Values) f.Dispose();
            _fonts.Clear();
            _fitted.Clear(); // it holds references to the fonts just disposed
            _unitWidth.Clear();
        }

        public void Dispose()
        {
            foreach (SolidBrush b in _brushes.Values) b.Dispose();
            _brushes.Clear();
            ClearFonts();
            _static?.Dispose();
            _static = null;
            _staticKey = null;
        }
    }
}
