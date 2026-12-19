// Renderer: the battery temperature in the BATT row (battery-and-thermometer icon, or a snowflake when cold).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
        // One pen for the icon lines, rebuilt only when its colour or width changes (a few times per flight at most).
        private Pen? _tempPen;

        private Pen TempPen(Color c, float width)
        {
            if (_tempPen == null || _tempPen.Color != c || Math.Abs(_tempPen.Width - width) > 0.01f)
            {
                _tempPen?.Dispose();
                _tempPen = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            }

            return _tempPen;
        }

        /// <summary>The icon and temperature at the left of the BATT row; the voltage stays right-aligned as before.</summary>
        private void DrawTemp(Graphics g, WindowLayout l, Box row, TempState temp)
        {
            if (!temp.Visible)
            {
                return;
            }

            Color c = Theme.TempColor(temp.Tone);
            float s = l.ValueFontPx * 0.85f;      // icon height
            float k = s / 16f;                    // icon drawn on a 24 x 16 grid
            float x0 = row.X + l.CardPadX;
            float y0 = row.Y + ((row.Height - s) / 2f);
            Pen pen = TempPen(c, Math.Max(1f, 1.5f * k));
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float width;
            if (temp.IsCold)
            {
                // snowflake: three crossing lines
                g.DrawLine(pen, x0 + (8 * k), y0 + (1.5f * k), x0 + (8 * k), y0 + (14.5f * k));
                g.DrawLine(pen, x0 + (2.4f * k), y0 + (4.7f * k), x0 + (13.6f * k), y0 + (11.3f * k));
                g.DrawLine(pen, x0 + (2.4f * k), y0 + (11.3f * k), x0 + (13.6f * k), y0 + (4.7f * k));
                width = 16 * k;
            }
            else
            {
                // battery outline with its terminal, and a thermometer beside it
                g.DrawRectangle(pen, x0 + k, y0 + (5 * k), 15 * k, 9 * k);
                g.FillRectangle(Brush(c), x0 + (16.5f * k), y0 + (8 * k), 1.8f * k, 3 * k);
                g.DrawLine(pen, x0 + (21 * k), y0 + (2 * k), x0 + (21 * k), y0 + (10 * k));
                g.FillEllipse(Brush(c), x0 + (19.1f * k), y0 + (10.1f * k), 3.8f * k, 3.8f * k);
                width = 24 * k;
            }

            g.SmoothingMode = old;
            float left = x0 + width + (4 * l.Dpi);
            var textArea = Rectangle.Round(new RectangleF(left, row.Y, Math.Max(1, (row.X + (row.Width * 0.5f)) - left), row.Height));
            TextRenderer.DrawText(g, temp.Text, GetFont(TextFamily, l.ValueFontPx * 0.8f, FontStyle.Bold), textArea, c,
                Flags | TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }
    }
}
