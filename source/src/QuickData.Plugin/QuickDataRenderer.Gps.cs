// Renderer: the GPS strip and the GPS health line.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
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
    }
}
