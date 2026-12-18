// Renderer: the title bar (link dot, menu, pin, close) and the footer.
using System;
using System.Drawing;
using System.Windows.Forms;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    internal partial class QuickDataRenderer
    {
        private static void DrawTitle(Graphics g, WindowLayout l, LinkState link, bool pinned, HitZone hover)
        {
            Box t = l.Title;
            float d = l.Dpi;
            using (var b = new SolidBrush(Theme.Chrome))
            {
                g.FillRectangle(b, R(t));
            }

            using (var p = new Pen(Theme.ChromeLine))
            {
                g.DrawLine(p, 0, t.Bottom - 1, t.Width, t.Bottom - 1);
            }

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
            if (pinned)
            {
                g.FillEllipse(brush, head);
            }
            else
            {
                g.DrawEllipse(pen, head);
            }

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
            using (var b = new SolidBrush(Theme.Chrome))
            {
                g.FillRectangle(b, R(f));
            }

            using (var p = new Pen(Theme.ChromeLine))
            {
                g.DrawLine(p, 0, f.Y, f.Width, f.Y);
            }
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
    }
}
