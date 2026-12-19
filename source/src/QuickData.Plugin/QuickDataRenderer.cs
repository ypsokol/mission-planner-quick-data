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
    /// <summary>
    /// Draws the card design in two layers, for low CPU use on Mission Planner's UI thread:
    /// a cached static layer (background, cards, labels, separators, mode card background, title,
    /// footer), rebuilt only when its look changes, and the value texts and the mode text drawn
    /// directly on the window each frame, only for the rows inside the area being repainted.
    /// No text is measured per frame.
    /// Separate from the form so it can be rendered to a bitmap in tests.
    /// </summary>
    internal sealed partial class QuickDataRenderer : IDisposable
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
            public StaticKey(int w, int h, float dpi, LinkState link, Tone? modeTone, string title, bool pinned, HitZone hover, Palette colours, bool rounded)
            {
                W = w; H = h; Dpi = dpi; Link = link; ModeTone = modeTone; Title = title; Pinned = pinned; Hover = hover; Colours = colours; Rounded = rounded;
            }

            public int W { get; }
            public int H { get; }
            public float Dpi { get; }
            public LinkState Link { get; }
            public Tone? ModeTone { get; }
            public string Title { get; }
            public bool Pinned { get; }
            public HitZone Hover { get; }
            public Palette Colours { get; }
            public bool Rounded { get; }

            public bool Equals(StaticKey o) =>
                W == o.W && H == o.H && Dpi == o.Dpi && Link == o.Link && ModeTone == o.ModeTone &&
                string.Equals(Title, o.Title, StringComparison.Ordinal) && Pinned == o.Pinned && Hover == o.Hover && ReferenceEquals(Colours, o.Colours) && Rounded == o.Rounded;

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
            if (layout is null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            Paint(g, layout, state, title, pinned, hover,
                new Rectangle(0, 0, (int)Math.Ceiling(layout.Width), (int)Math.Ceiling(layout.Height)));
        }

        /// <summary>Draws the part of the frame inside <paramref name="clip"/>.</summary>
        public void Paint(Graphics g, WindowLayout layout, ViewState state, string title, bool pinned, HitZone hover, Rectangle clip)
        {
            if (g is null)
            {
                throw new ArgumentNullException(nameof(g));
            }

            if (layout is null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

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
            if (layout is null)
            {
                throw new ArgumentNullException(nameof(layout));
            }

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
                if (f.Id == FieldId.BatteryVoltage)
                {
                    DrawTemp(g, layout, row, state.Temp);
                }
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
            var key = new StaticKey(w, h, l.Dpi, state.Link, mode?.Tone, title, pinned, hover, Theme.Current, Rounded);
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
                if (Rounded)
                {
                    using GraphicsPath outline = RoundedShape.Path(w - 1, h - 1, RoundedShape.RadiusPx * layout.Dpi);
                    g.DrawPath(border, outline);
                }
                else
                {
                    g.DrawRectangle(border, 0, 0, w - 1, h - 1);
                }
            }
        }

        private static RectangleF R(Box b) => new RectangleF(b.X, b.Y, b.Width, b.Height);

        private static Box Inset(Box b, float by) =>
            new Box(b.X + by, b.Y + by, Math.Max(1, b.Width - (2 * by)), Math.Max(1, b.Height - (2 * by)));

        /// <summary>The window has rounded corners: its border follows them (the cached layer is rebuilt when this changes).</summary>
        internal bool Rounded { get; set; }

        /// <summary>The theme changed: the cached layer and the brushes (keyed by colour) are rebuilt on the next frame.</summary>
        internal void ThemeChanged()
        {
            foreach (SolidBrush b in _brushes.Values)
            {
                b.Dispose();
            }

            _brushes.Clear();
            _tempPen?.Dispose();
            _tempPen = null;
            _staticKey = null;
        }

        /// <summary>Releases the cached image, brushes and fonts.</summary>
        public void Dispose()
        {
            foreach (SolidBrush b in _brushes.Values)
            {
                b.Dispose();
            }

            _brushes.Clear();
            _tempPen?.Dispose();
            _tempPen = null;
            ClearFonts();
            _static?.Dispose();
            _static = null;
            _staticKey = null;
        }
    }
}
