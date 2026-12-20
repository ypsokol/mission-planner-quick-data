// Renderer: fonts, brushes and text fitting (all cached; nothing measured per frame).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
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

        private void ClearFonts()
        {
            foreach (Font f in _fonts.Values)
            {
                f.Dispose();
            }

            _fonts.Clear();
            _fitted.Clear(); // it holds references to the fonts just disposed
            _unitWidth.Clear();
        }
    }
}
