// Renderer: card backgrounds, row labels, the mode card and the OVER 327 A tag.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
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
    }
}
