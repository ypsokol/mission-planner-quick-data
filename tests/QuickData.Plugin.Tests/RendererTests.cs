using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class RendererTests
    {
        private static readonly TelemetryPresenter Presenter = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        internal static Bitmap Render(ViewState state, bool pinned = true, int w = (int)WindowLayout.BaseWidth, int h = (int)WindowLayout.BaseHeight, float dpi = 1f, HitZone hover = HitZone.Client)
        {
            var bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var r = new QuickDataRenderer())
            {
                r.Draw(g, new WindowLayout(w, h, dpi), state, "Quick Data", pinned, hover);
            }

            return bmp;
        }

        private static int CountColour(Bitmap bmp, Rectangle area, Color c, int tolerance = 40)
        {
            int n = 0;
            for (int y = Math.Max(0, area.Top); y < Math.Min(bmp.Height, area.Bottom); y++)
            {
                for (int x = Math.Max(0, area.Left); x < Math.Min(bmp.Width, area.Right); x++)
                {
                    Color p = bmp.GetPixel(x, y);
                    if (Math.Abs(p.R - c.R) <= tolerance && Math.Abs(p.G - c.G) <= tolerance && Math.Abs(p.B - c.B) <= tolerance)
                    {
                        n++;
                    }
                }
            }

            return n;
        }

        private static readonly WindowLayout DesignLayout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);

        private static Rectangle Area(Box b) => new Rectangle((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);

        // upper part of a value row: where the value text is drawn
        private static Rectangle ValueArea(FieldId id)
        {
            Box r = DesignLayout.Row(id);
            return new Rectangle((int)r.X + 8, (int)r.Y + 4, (int)r.Width - 16, (int)(r.Height * 0.55f));
        }

        [TestCase(47.0, "Red")]
        [TestCase(48.5, "Yellow")]
        [TestCase(50.2, "Green")]
        public void VoltageRow_IsDrawnInThresholdColour(double volts, string colour)
        {
            Color expected = colour == "Red" ? Theme.Red : colour == "Yellow" ? Theme.Yellow : Theme.Green;
            using Bitmap bmp = Render(Presenter.Build(Samples.Live(volts)));
            Assert.IsTrue(CountColour(bmp, ValueArea(FieldId.BatteryVoltage), expected) > 25, $"voltage row should contain {colour} text");
            foreach (Color other in new[] { Theme.Red, Theme.Yellow, Theme.Green }.Where(c => c != expected))
            {
                Assert.IsTrue(CountColour(bmp, ValueArea(FieldId.BatteryVoltage), other, 12) < 5, "no other alert colour in voltage row");
            }
        }

        [TestCase(200.0, "Green")]
        [TestCase(265.0, "Yellow")]
        [TestCase(340.0, "Red")]
        public void CurrentRow_IsDrawnInThresholdColour(double amps, string colour)
        {
            Color expected = colour == "Red" ? Theme.Red : colour == "Yellow" ? Theme.Yellow : Theme.Green;
            var snap = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 42, 8, 300, 50.2, amps, "AUTO", "COM5", 57600);
            using Bitmap bmp = Render(Presenter.Build(snap));
            Assert.IsTrue(CountColour(bmp, ValueArea(FieldId.Current), expected) > 25, $"current row should contain {colour} text");
        }

        [TestCase(24.99, "White")]
        [TestCase(25.0, "Yellow")]
        [TestCase(36.0, "Red")]
        [TestCase(40.0, "Red")]
        public void GroundSpeed_DrawnYellowFrom25_RedFrom36(double mps, string colour)
        {
            var snap = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 42, mps, 300, 50.2, 20, "AUTO", "COM5", 57600);
            using Bitmap bmp = Render(Presenter.Build(snap));
            Rectangle area = ValueArea(FieldId.GroundSpeed);
            int red = CountColour(bmp, area, Theme.Red), yellow = CountColour(bmp, area, Theme.Yellow), white = CountColour(bmp, area, Color.White, 20);
            string seen = red > 25 ? "Red" : yellow > 25 ? "Yellow" : white > 25 ? "White" : "none";
            Assert.AreEqual(colour, seen, $"{mps} m/s: red {red}, yellow {yellow}, white {white}");
        }

        [Test]
        public void TitleBar_HasNoTitleText_OnlyDotAndButtons()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Box t = DesignLayout.Title;
            int x0 = (int)Math.Ceiling(DesignLayout.ChromePadX + DesignLayout.StatusDot + 4), x1 = (int)DesignLayout.MenuButton.X - 1;
            var between = new Rectangle(x0, (int)t.Y + 1, Math.Max(1, x1 - x0), (int)t.Height - 2);
            Assert.AreEqual(0, CountColour(bmp, between, Theme.TitleText, 60), "nothing written between the dot and the buttons");
            Assert.AreEqual(between.Width * between.Height, CountColour(bmp, between, Theme.Background, 2), "plain window background there");
            var bottomRow = new Rectangle(x0, (int)t.Bottom - 1, Math.Max(1, x1 - x0), 1);
            Assert.AreEqual(bottomRow.Width, CountColour(bmp, bottomRow, Theme.Background, 2), "no line under the title");
            Box f = DesignLayout.Footer;
            var topRow = new Rectangle(x0, (int)f.Y, Math.Max(1, x1 - x0), 1);
            Assert.AreEqual(topRow.Width, CountColour(bmp, topRow, Theme.Background, 2), "no line above the footer");
        }

        [TestCase(2f)]    // Windows at 200 %
        [TestCase(1.2f)]  // interface size 120 %
        [TestCase(0.75f)] // interface size 75 %
        public void UsedRow_CapacitySlashUsed_FitsBesideTheLabel_AtTheDefaultWidth(float scale)
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth * scale, WindowLayout.BaseHeight * scale, scale);
            var snap = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 98, 14, 2950, 49.6, 214.8, "Auto", "SYSID 1", 0, 3.1, 99999, 128000, true, 3);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)layout.Width, (int)layout.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                r.Draw(g, layout, Presenter.Build(snap), "Quick Data", true, HitZone.Client);
                DisplayField f = Presenter.Build(snap).Field(FieldId.UsedAh);
                Assert.AreEqual("128.0 / 99.999", f.Value);
                Box row = layout.Row(FieldId.UsedAh);
                float labelRight = row.X + layout.CardPadX + TextRenderer.MeasureText(g, "USED", new Font(QuickDataRenderer.TextFamily, layout.LabelFontPx, FontStyle.Bold, GraphicsUnit.Pixel), Size.Empty, QuickDataRenderer.Flags).Width;
                int room = (int)(row.Right - layout.CardPadX - labelRight);
                Font font = r.FitFont(g, FieldId.UsedAh, f.Value, layout.GaugeSmallFontPx, room, layout.Dpi);
                Assert.IsTrue(TextRenderer.MeasureText(g, f.Value, font, Size.Empty, QuickDataRenderer.Flags).Width <= room, "fits whole");
                Assert.IsTrue(font.Size >= QuickDataRenderer.MinFitPx * layout.Dpi + 1, "not squeezed to the minimum: " + font.Size.ToString(CultureInfo.InvariantCulture));
            }
        }

        [Test]
        public void MenuButton_DrawnAsThreeDots_LeftOfThePin()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Box b = DesignLayout.MenuButton;
            Assert.IsTrue(b.Right <= DesignLayout.PinButton.X + 0.01f, "left of the pin");
            Assert.IsTrue(CountColour(bmp, Area(b), Theme.ButtonIcon, 40) >= 3, "dots drawn");
        }

        [TestCase("RTL", "Blue")]
        [TestCase("Loiter", "Cyan")]
        [TestCase("Auto", "Bronze")]
        [TestCase("Stabilize", "DarkRed")]
        [TestCase("Guided", "DarkRed")]
        [TestCase("PosHold", "Slate")]
        [TestCase("AltHold", "Violet")]
        public void ModeCard_BackgroundFollowsMode(string mode, string colour)
        {
            Color expected = colour == "Blue" ? Theme.ModeRtl : colour == "Cyan" ? Theme.ModeLoiter : colour == "Bronze" ? Theme.ModeAuto
                : colour == "Violet" ? Theme.ModeAltHold : colour == "DarkRed" ? Theme.ModeDanger : Theme.ModeOther;
            using Bitmap bmp = Render(Presenter.Build(Samples.Live(50.2, mode)));
            Rectangle card = Area(DesignLayout.ModeCard);
            // AltHold is shaded top to bottom: most of the card is near its middle colour, the rest still violet
            int tolerance = colour == "Violet" ? 24 : 6;
            Assert.IsTrue(CountColour(bmp, card, expected, tolerance) > card.Width * card.Height / 2, $"{mode} card should be {colour}");
        }

        [Test]
        public void FlightCard_IsDarkTeal_WithWhiteValues()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Rectangle card = Area(DesignLayout.FlightCard);
            // shaded #198B99 at the top to #137483 at the bottom: most of the card is within 12 of its middle
            Assert.IsTrue(CountColour(bmp, card, Theme.Teal, 12) > card.Width * card.Height / 2, "teal background");
            Assert.IsTrue(Near(At(bmp, card.X + (card.Width / 2), card.Y + 6), Theme.TealTop, 12), "lighter at the top: " + At(bmp, card.X + (card.Width / 2), card.Y + 6));
            Assert.IsTrue(Near(At(bmp, card.X + (card.Width / 2), card.Bottom - 6), Theme.TealBottom, 12), "darker at the bottom");
            Assert.IsTrue(CountColour(bmp, ValueArea(FieldId.Altitude), Color.White, 20) > 25, "white altitude value");
        }

        [Test]
        public void PowerCard_IsDarkSlate()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Rectangle card = Area(DesignLayout.PowerCard);
            Assert.IsTrue(CountColour(bmp, card, Theme.Slate, 4) > card.Width * card.Height / 2);
        }

        [Test]
        public void Stale_GreysOutAllCards()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live(47.0, "RTL", 8)));
            Rectangle flight = Area(DesignLayout.FlightCard);
            Assert.AreEqual(0, CountColour(bmp, flight, Theme.Teal, 4), "no teal when stale");
            Assert.AreEqual(0, CountColour(bmp, Area(DesignLayout.ModeCard), Theme.ModeRtl, 6), "no blue mode card when stale");
            Assert.AreEqual(0, CountColour(bmp, ValueArea(FieldId.BatteryVoltage), Theme.Red, 12), "no red when stale");
        }

        [Test]
        public void Disconnected_HasNoColourInCards_AndRedDot()
        {
            using Bitmap bmp = Render(Presenter.Build(TelemetrySnapshot.Disconnected));
            var cards = new Rectangle(0, 21, (int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight - 21 - 19);
            Assert.AreEqual(0, CountColour(bmp, cards, Theme.Red, 12));
            Assert.AreEqual(0, CountColour(bmp, cards, Theme.Green, 12));
            Assert.AreEqual(0, CountColour(bmp, cards, Theme.Teal, 4));
            Assert.IsTrue(CountColour(bmp, new Rectangle((int)DesignLayout.ChromePadX - 2, 5, 10, 10), Theme.Red) > 10, "title dot red");
        }

        [Test]
        public void Connected_HasGreenDot()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Assert.IsTrue(CountColour(bmp, new Rectangle((int)DesignLayout.ChromePadX - 2, 5, 10, 10), Theme.Green) > 10);
        }

        [Test]
        public void CloseHover_PaintsRedButton()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()), hover: HitZone.CloseButton);
            Box close = DesignLayout.CloseButton;
            Assert.IsTrue(CountColour(bmp, new Rectangle((int)close.X, (int)close.Y, (int)close.Width, (int)close.Height), Theme.CloseHover, 10) > 100);
        }

        [TestCase(134, 406, 1f)]
        [TestCase(201, 609, 1.5f)]
        [TestCase(268, 812, 2f)]
        [TestCase(170, 254, 1f)]
        [TestCase(260, 410, 1f)]
        [TestCase(260, 476, 1f)]
        [TestCase(390, 615, 1.5f)]
        [TestCase(800, 1300, 1f)]
        [TestCase(1, 1, 1f)]
        public void AnySize_RendersWithoutError(int w, int h, float dpi)
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live(47.0)), w: w, h: h, dpi: dpi);
            Assert.AreEqual(w, bmp.Width);
        }

        [TestCase("12345.67 m", "value")]
        [TestCase("-1234.56 m", "value")]
        [TestCase("99.99 m/s", "value")]
        [TestCase("\u2193 12.34 m/s", "value")]
        [TestCase("\u2191 12.34 m/s", "value")]
        [TestCase("47.40 V", "value")]
        [TestCase("341.25 A", "value")]
        [TestCase("64.000 Ah", "value")]
        [TestCase("100.00 %", "value")]
        [TestCase("-10.00 %", "value")]
        [TestCase("RTK fixed", "gps")]
        [TestCase("RTK float", "gps")]
        [TestCase("Ground speed", "label")]
        [TestCase("Vertical speed", "label")]
        [TestCase("Smart_RTL", "mode")]
        [TestCase("Auto RTL", "mode")]
        public void LongestRealisticValues_FitTheCompactCards(string text, string kind)
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            float px = kind == "mode" ? l.ModeFontPx : kind == "label" ? l.LabelFontPx : kind == "gps" ? l.GpsFontPx : l.ValueFontPx;
            using var font = new Font(QuickDataRenderer.TextFamily, px, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            Size size = TextRenderer.MeasureText(g, text, font, Size.Empty, QuickDataRenderer.Flags);
            float room = l.FlightCard.Width - (2 * l.CardPadX) - (kind == "gps" ? 30 : 0); // GPS shares its line with the label
            Assert.IsTrue(size.Width <= room, $"{text} is {size.Width} px, room {room} px");
        }

        internal static readonly VehicleParams Rtl = new VehicleParams(new Dictionary<string, double>
        {
            ["BATT_CAPACITY"] = 64000,
            ["RTL_ALT"] = 12000,
            ["RTL_SPEED"] = 0,
            ["RTL_LOIT_TIME"] = 5000,
            ["WPNAV_SPEED"] = 1400,
            ["WPNAV_SPEED_DN"] = 190,
            ["LAND_SPEED"] = 70,
            ["LAND_ALT_LOW"] = 1000,
        });

        private static ViewState Flight(double alt, double amps, string mode = "Auto", double age = 0.2) =>
            Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), alt, 12.3, 950.4, 49.6, amps, mode, "SYSID 1", 0, -1.2));

        // tolerance: largest allowed difference per colour channel (0 = exact).
        private static bool SamePixels(Bitmap a, Bitmap b, out string where, int tolerance = 0)
        {
            for (int y = 0; y < a.Height; y++)
            {
                for (int x = 0; x < a.Width; x++)
                {
                    Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                    if (Math.Abs(p.R - q.R) > tolerance || Math.Abs(p.G - q.G) > tolerance || Math.Abs(p.B - q.B) > tolerance || p.A != q.A)
                    {
                        where = $"({x},{y}): {p} vs {q}";
                        return false;
                    }
                }
            }

            where = "";
            return true;
        }

        [Test]
        public void PartialRepaint_GivesExactlyTheSamePixelsAsAFullRepaint()
        {
            ViewState s1 = Flight(100.0, 180.0);
            ViewState s2 = Flight(101.4, 296.0); // altitude text and current text+colour change
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var screen = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using (Graphics g = Graphics.FromImage(screen))
            {
                r.Draw(g, layout, s1, "Quick Data", true, HitZone.Client);
                foreach (Box b in Invalidation.Dirty(s1, s2, layout)!)
                {
                    Rectangle clip = Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(b.X, b.Y, b.Width, b.Height)), 1, 1);
                    g.SetClip(clip);
                    r.Paint(g, layout, s2, "Quick Data", true, HitZone.Client, clip);
                    g.ResetClip();
                }
            }

            using Bitmap fresh = Render(s2);
            Assert.IsTrue(SamePixels(screen, fresh, out string at), "first difference at " + at);
        }

        /// <summary>Applies one update the way the window does: only the value bands (and footer) repainted.</summary>
        private static void RepaintLikeTheWindow(QuickDataRenderer r, Graphics g, WindowLayout layout, ViewState from, ViewState to)
        {
            Box[]? dirty = Invalidation.Dirty(from, to, layout);
            if (dirty is null)
            {
                r.Draw(g, layout, to, "Quick Data", true, HitZone.Client);
                return;
            }

            foreach (Box b in dirty)
            {
                Rectangle clip = r.ValueBand(layout, b);
                g.SetClip(clip);
                r.Paint(g, layout, to, "Quick Data", true, HitZone.Client, clip);
                g.ResetClip();
            }
        }

        [TestCase(1f)]
        [TestCase(0.75f)] // interface size 75 %
        [TestCase(1.2f)]  // interface size 120 %
        [TestCase(1.5f)]
        public void ValueBandRepaints_OverAFlight_AlwaysMatchAFullRepaint_PixelForPixel(float scale)
        {
            int w = (int)(WindowLayout.BaseWidth * scale), h = (int)(WindowLayout.BaseHeight * scale);
            var layout = new WindowLayout(w, h, scale);
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            var rnd = new Random(3);
            using var r = new QuickDataRenderer();
            using var screen = new Bitmap(w, h);
            using Graphics g = Graphics.FromImage(screen);
            ViewState prev = p.Build(TelemetrySnapshot.Disconnected);
            r.Draw(g, layout, prev, "Quick Data", true, HitZone.Client);
            for (int i = 0; i < 60; i++)
            {
                // values, colours, arrows, footer age and link state all change along the way
                double age = i < 40 ? 0.1 : (i - 39) * 1.0;
                var snap = new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), 100 + (rnd.NextDouble() * 50), rnd.NextDouble() * 20, 3000 + (i * 7), 47 + (rnd.NextDouble() * 4),
                    150 + (rnd.NextDouble() * 200), i < 20 ? "Auto" : "RTL", "SYSID 1", 0, (rnd.NextDouble() - 0.5) * 4, 20000 + (i * 400), double.NaN, true, i % 7 == 0 ? 2 : 3, Rtl, 200);
                ViewState next = p.Build(snap);
                RepaintLikeTheWindow(r, g, layout, prev, next);
                prev = next;
                if (i % 5 == 4)
                {
                    using Bitmap fresh = Render(next, w: w, h: h, dpi: scale);
                    // Windows blends the anti-aliased window border a few levels differently after repeated
                    // partial repaints (3 edge pixels, ≤ 5 levels); a stale value differs by far more.
                    Assert.IsTrue(SamePixels(screen, fresh, out string at, tolerance: 8), $"step {i}: first difference at {at}");
                }
            }
        }

        [Test]
        public void FlightLabels_NotInTheCachedImage_DrawnOnTheWindow_OtherLabelsStayCached()
        {
            // ClearType text drawn into a memory image is blended against black on Windows (a dark
            // rim on the light teal card), so the flight card labels are drawn per frame instead.
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var screen = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using (Graphics g = Graphics.FromImage(screen))
            {
                r.Draw(g, layout, Presenter.Build(Samples.Live()), "Quick Data", true, HitZone.Client);
            }

            var cached = (Bitmap)typeof(QuickDataRenderer).GetField("_static", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(r)!;
            foreach (FieldId id in new[] { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome })
            {
                Box row = layout.Row(id);
                var lower = Rectangle.Round(new RectangleF(row.X + layout.CardPadX, row.Y + (row.Height * 0.55f), row.Width - (2 * layout.CardPadX), row.Height * 0.4f));
                Assert.AreEqual(0, CountColour(cached, lower, Theme.TealLabel, 18), id + ": no label in the cached image");
                Assert.IsTrue(CountColour(screen, lower, Theme.TealLabel, 18) > 5, id + ": label on the window");
            }

            Box power = layout.Row(FieldId.BatteryVoltage);
            var powerLower = Rectangle.Round(new RectangleF(power.X + layout.CardPadX, power.Y + (power.Height * 0.55f), power.Width - (2 * layout.CardPadX), power.Height * 0.4f));
            Assert.IsTrue(CountColour(cached, powerLower, Theme.SlateLabel, 18) > 5, "dark card labels stay cached");
        }

        [Test]
        public void ValueBand_IsMuchSmallerThanTheRow_AndCoversTheValueText()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            Box row = layout.Row(FieldId.Altitude);
            Assert.AreEqual(Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(row.X, row.Y, row.Width, row.Height)), 1, 1), r.ValueBand(layout, row), "whole row before measuring");
            r.Draw(g, layout, Flight(1, 1), "Quick Data", true, HitZone.Client);
            Rectangle band = r.ValueBand(layout, row);
            Assert.IsTrue(band.Height < row.Height * 0.7, $"band {band.Height} px of a {row.Height} px row");
            Assert.AreEqual(Rectangle.Inflate(Rectangle.Ceiling(new RectangleF(layout.GpsStrip.X, layout.GpsStrip.Y, layout.GpsStrip.Width, layout.GpsStrip.Height)), 1, 1),
                r.ValueBand(layout, layout.GpsStrip), "the GPS strip and mode card repaint whole");
        }

        [Test]
        public void FooterAgeTicking_DoesNotRebuildTheCachedLayer()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            var last = new TelemetrySnapshot(true, TimeSpan.FromSeconds(1), 98, 14, 2950, 47.4, 341, "Auto", "SYSID 1", 0, 3.1);
            ViewState prev = p.BuildHeld(last, TimeSpan.FromSeconds(31), LinkState.Disconnected);
            r.Draw(g, layout, prev, "Quick Data", true, HitZone.Client);
            for (int s = 32; s < 300; s++)
            {
                ViewState next = p.BuildHeld(last, TimeSpan.FromSeconds(s), LinkState.Disconnected);
                RepaintLikeTheWindow(r, g, layout, prev, next);
                prev = next;
            }

            Assert.AreEqual(1, r.StaticBuilds, "\"No data N s\" ticking only repaints the footer");
            using Bitmap fresh = Render(prev);
            Assert.IsTrue(SamePixels(bmp, fresh, out string at), "first difference at " + at);
        }

        [TestCase("Battery", "100.00 %", 14.5f)]
        [TestCase("Battery", "-10.00 %", 14.5f)]
        [TestCase("Time left", "99h59", 14.5f)]
        [TestCase("Time left", "59:59", 14.5f)]
        [TestCase("Manual ETA", "99h59", 12.5f)]
        [TestCase("Manual ETA", "59:59", 12.5f)]
        [TestCase("Used", "64.000 Ah", 10.5f)]
        [TestCase("Used", "199.999 Ah", 10.5f)]
        public void BarCardLines_LabelAndValueFitSideBySide(string label, string value, float valuePx)
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var lf = new Font(QuickDataRenderer.TextFamily, l.GaugeLabelFontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var vf = new Font(QuickDataRenderer.TextFamily, valuePx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            int labelW = TextRenderer.MeasureText(g, label, lf, Size.Empty, QuickDataRenderer.Flags).Width;
            int room = (int)(l.BatteryCard.Width - (2 * l.CardPadX)) - labelW - 4;
            using var r = new QuickDataRenderer();
            Font fitted = r.FitFont(g, FieldId.ManualEta, value, valuePx, room, 1f);
            int valueW = TextRenderer.MeasureText(g, value, fitted, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(valueW <= room, $"{label} + {value}: value {valueW} px in {room} px at {fitted.Size} px");
            Assert.IsTrue(fitted.Size >= QuickDataRenderer.MinFitPx, "never below the minimum size");
            Assert.IsTrue(fitted.Size >= valuePx - 3.5f, $"shrunk only a little: {fitted.Size} px from {valuePx} px");
        }

        private static ViewState WithBars(BarState bars, LinkState link = LinkState.Ok) =>
            new ViewState(Presenter.Build(TelemetrySnapshot.Disconnected).Fields, link, "SYSID 1", "10 Hz", bars);

        private static Color At(Bitmap b, int x, int y) => b.GetPixel(x, y);

        private static bool Near(Color a, Color b, int tol = 30) => Math.Abs(a.R - b.R) <= tol && Math.Abs(a.G - b.G) <= tol && Math.Abs(a.B - b.B) <= tol;

        [Test]
        public void BatteryBar_FillsInItsColour_ThenTrack_WithThresholdMarks()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = Render(WithBars(new BarState(0.5, Tone.Good, double.NaN, Tone.Good)));
            Box bar = layout.BatteryBar;
            int w = WindowLayout.TrackPixels(bar), y = (int)(bar.Y + (bar.Height / 2));
            Assert.IsTrue(Near(At(bmp, (int)bar.X + 2, y), Color.FromArgb(0x8B, 0xD4, 0x5B)), "green fill at the start");
            Assert.IsTrue(Near(At(bmp, (int)bar.X + (w / 2) + 3, y), Color.FromArgb(0x11, 0x18, 0x23), 8), "empty track after 50 %");
            int mark = (int)bar.X + BarMath.TickPixel(0.3, w);
            Assert.IsTrue(At(bmp, mark, y).G > At(bmp, mark + 2, y).G, "30 % mark lighter than the fill next to it");
        }

        [TestCase(-0.5)]
        [TestCase(0.0)]
        public void BatteryBar_EmptyOrOverCapacity_DrawsNoFill(double fill)
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = Render(WithBars(new BarState(fill, Tone.Critical, double.NaN, Tone.Good)));
            Box bar = layout.BatteryBar;
            Assert.IsTrue(Near(At(bmp, (int)bar.X + 1, (int)(bar.Y + 3)), Color.FromArgb(0x11, 0x18, 0x23), 8), "no red pixel on an empty bar");
        }

        [Test]
        public void BatteryBar_OverFull_StopsAtTheTrackEnd()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = Render(WithBars(new BarState(5.0, Tone.Good, double.NaN, Tone.Good)));
            Box bar = layout.BatteryBar, card = layout.BatteryCard;
            int y = (int)(bar.Y + 3);
            Assert.IsTrue(Near(At(bmp, (int)bar.Right - 2, y), Color.FromArgb(0x8B, 0xD4, 0x5B)), "full");
            Assert.IsTrue(Near(At(bmp, (int)bar.Right + 2, y), Color.FromArgb(0x1D, 0x2C, 0x3D), 10), "card colour right after the track: nothing painted past it");
        }

        private static ViewState WithGps(double fix, LinkState link = LinkState.Ok)
        {
            ViewState live = Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 50, 5, 100, 49, 100, "Loiter", "SYSID 1", 0, 0, 1000, 64000, true, fix));
            return link == LinkState.Ok ? live : new ViewState(live.Fields.Select(f => f.Id == FieldId.GpsFix ? new DisplayField(f.Id, f.Header, f.Value, f.Unit, Tone.Inactive) : f).ToList(), link, "SYSID 1", "No data 5 s", live.Bars);
        }

        [TestCase(3.0, 0x23, 0x75, 0x3A)]
        [TestCase(6.0, 0x23, 0x75, 0x3A)]
        [TestCase(2.0, 0xF5, 0xC5, 0x42)]
        [TestCase(1.0, 0xD6, 0x30, 0x38)]
        [TestCase(0.0, 0xD6, 0x30, 0x38)]
        public void GpsStrip_WholeStripTakesTheFixColour(double fix, int r, int g, int b)
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = Render(WithGps(fix));
            Box strip = layout.GpsStrip;
            Color want = Color.FromArgb(r, g, b);
            // a column at the left edge, away from the rounded corners and the text
            int x = (int)strip.X + 4; // inside the strip, left of the icon, clear of any text
            for (int y = (int)strip.Y + 7; y < (int)strip.Bottom - 7; y++)
            {
                Assert.IsTrue(Near(At(bmp, x, y), want, 6), $"fix {fix}: strip colour at y {y}: {At(bmp, x, y)}");
            }
        }

        [Test]
        public void GpsStrip_UnknownOrNotLive_IsGrey_AndRepaintedWhenTheFixChanges()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Box strip = layout.GpsStrip;
            int x = (int)(strip.X + (strip.Width * 0.5f)), y = (int)(strip.Y + 3);
            foreach (ViewState v in new[] { WithGps(double.NaN), WithGps(3, LinkState.Stale) })
            {
                using Bitmap bmp = Render(v);
                Color c = At(bmp, x, y);
                Assert.IsTrue(Math.Abs(c.R - c.G) < 12 && Math.Abs(c.G - c.B) < 16, "grey: " + c);
            }

            Box[] dirty = Invalidation.Dirty(WithGps(3), WithGps(1), layout)!;
            Assert.IsTrue(dirty.Any(d => d == layout.GpsStrip), "the strip repaints when the fix changes");
        }

        [TestCase("RTK fixed")]
        [TestCase("NO GPS")]
        [TestCase("NO FIX")]
        public void GpsStrip_TextsFitBesideTheLabel(string value)
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var lf = new Font(QuickDataRenderer.TextFamily, l.LabelFontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var vf = new Font(QuickDataRenderer.TextFamily, l.GpsFontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            int room = (int)(l.GpsStrip.Width - l.CardPadX - 8 - 5 - TextRenderer.MeasureText(g, "GPS", lf, Size.Empty, QuickDataRenderer.Flags).Width - 6 - l.CardPadX);
            using var r = new QuickDataRenderer();
            Font fitted = r.FitFont(g, FieldId.GpsFix, value, l.GpsFontPx, room, 1f);
            int w = TextRenderer.MeasureText(g, value, fitted, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(w <= room, $"{value}: {w} px in {room} px");
            Assert.IsTrue(fitted.Size >= l.GpsFontPx - 2f, $"shrunk only a little: {fitted.Size} px");
        }

        [Test]
        public void TimeBar_FillsInTheTimeLeftColour_NoTick()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Box bar = layout.TimeBar;
            int w = WindowLayout.TrackPixels(bar), x0 = (int)bar.X, y = (int)(bar.Y + (bar.Height / 2));
            foreach ((Tone tone, Color colour) in new[]
            {
                (Tone.Good, Color.FromArgb(0x8B, 0xD4, 0x5B)),
                (Tone.Warning, Color.FromArgb(0xF5, 0xC5, 0x42)),
                (Tone.Critical, Color.FromArgb(0xFF, 0x6B, 0x6B)),
            })
            {
                using Bitmap bmp = Render(WithBars(new BarState(0.7, Tone.Good, 0.7, tone)));
                for (int x = x0 + 1; x < x0 + (int)(w * 0.7) - 1; x++) // both end pixels are anti-aliased edges (Windows blends the first one)
                {
                    Assert.IsTrue(Near(At(bmp, x, y), colour), $"{tone}: one colour, no tick or blue part, at {x}: {At(bmp, x, y)}");
                }

                Assert.IsTrue(Near(At(bmp, x0 + (int)(w * 0.7) + 4, y), Color.FromArgb(0x11, 0x18, 0x23), 8), "empty after the fill");
            }
        }

        [Test]
        public void TimeBar_Full_StopsAtTheTrackEnd_UnknownDrawsNothing()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Box bar = layout.TimeBar;
            int y = (int)(bar.Y + (bar.Height / 2));
            using (Bitmap bmp = Render(WithBars(new BarState(1, Tone.Good, 3.0, Tone.Good))))
            {
                Assert.IsTrue(Near(At(bmp, (int)bar.Right - 1, y), Color.FromArgb(0x8B, 0xD4, 0x5B)), "full to the end");
                Assert.IsTrue(Near(At(bmp, (int)bar.Right + 2, y), Color.FromArgb(0x1D, 0x2C, 0x3D), 10), "not past it");
            }

            using (Bitmap bmp = Render(WithBars(new BarState(0.6, Tone.Good, double.NaN, Tone.Good))))
            {
                Assert.IsTrue(Near(At(bmp, (int)bar.X + 3, y), Color.FromArgb(0x11, 0x18, 0x23), 8), "disarmed: empty track");
            }
        }

        [Test]
        public void Bars_WhenNotLive_AreGrey()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = Render(WithBars(new BarState(0.7, Tone.Inactive, 0.7, Tone.Inactive), LinkState.Stale));
            Box bar = layout.TimeBar;
            Color c = At(bmp, (int)bar.X + 6, (int)(bar.Y + (bar.Height / 2)));
            Assert.IsTrue(Math.Abs(c.R - c.G) < 20 && Math.Abs(c.G - c.B) < 25, "grey, not a warning colour: " + c);
        }

        [Test]
        public void BarsChanging_DoNotRebuildTheCachedLayer()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            for (int i = 0; i <= 100; i++)
            {
                double f = 1 - (i / 100.0);
                r.Draw(g, layout, WithBars(new BarState(f, f < 0.2 ? Tone.Critical : f < 0.3 ? Tone.Warning : Tone.Good, f, Tone.Good)), "Quick Data", true, HitZone.Client);
            }

            Assert.AreEqual(1, r.StaticBuilds);
        }

        [Test]
        public void FitFont_RemeasuresOnlyWhenTheTextChanges_AndKeepsNormalSizeWhenItFits()
        {
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            Font a = r.FitFont(g, FieldId.TimeLeft, "12:47", 14.5f, 100, 1f);
            Assert.AreEqual(14.5f, a.Size, 0.01, "fits: normal size");
            Assert.IsTrue(ReferenceEquals(a, r.FitFont(g, FieldId.TimeLeft, "12:47", 14.5f, 100, 1f)), "same text: cached");
            Font tight = r.FitFont(g, FieldId.TimeLeft, "12:47", 14.5f, 20, 1f);
            Assert.IsTrue(tight.Size < 14.5f && tight.Size >= QuickDataRenderer.MinFitPx);
            Font none = r.FitFont(g, FieldId.TimeLeft, "12:47", 14.5f, 0, 1f);
            Assert.AreEqual(QuickDataRenderer.MinFitPx, none.Size, 0.01, "no room at all: stops at the minimum, no endless loop");
        }

        [TestCase(1, 1)]
        [TestCase(10, 626)]
        [TestCase(30, 100)]
        [TestCase(134, 40)]
        public void TinyWindow_WithBarsAndTickAtTheEnd_DrawsWithoutError(int w, int h)
        {
            var layout = new WindowLayout(w, h, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(w, h);
            using Graphics g = Graphics.FromImage(bmp);
            foreach (BarState bars in new[]
            {
                new BarState(1, Tone.Good, 1, Tone.Good),
                new BarState(0.001, Tone.Critical, 0.001, Tone.Critical),
                new BarState(-5, Tone.Critical, 9, Tone.Good),
            })
            {
                r.Draw(g, layout, WithBars(bars), "Quick Data", true, HitZone.Client);
            }
        }

        [Test]
        public void ThousandsOfFrames_KeepAHandfulOfBrushes_AndMeasureOnlyWhenTheShapeChanges()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            var rnd = new Random(8);
            for (int i = 0; i < 2000; i++)
            {
                double used = 21000 + (i * 5.5);       // Remaining and Used change every frame
                var snap = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 98, 14, 2950 + i, 50, 200 + rnd.NextDouble(), "Auto", "SYSID 1", 0, 0.3,
                    used, double.NaN, true, 3, Rtl, 200);
                r.Draw(g, layout, p.Build(snap), "Quick Data", true, HitZone.Client);
            }

            Assert.IsTrue(r.CachedBrushCount <= 12, "brushes: " + r.CachedBrushCount);
            Assert.IsTrue(r.MeasureCount < 40, $"text measured {r.MeasureCount} times in 2000 frames (only when a value's shape changes)");
        }

        [Test]
        public void Shape_IsConservative_WideDigitsStillFit()
        {
            // the fit is decided on '0's; a value made of other digits must never be wider than its fitted room
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            foreach (string v in new[] { "88.88 %", "44.44 %", "11.11 %", "100.00 %", "77:77", "+48:48" })
            {
                for (int room = 30; room <= 110; room += 4)
                {
                    Font f = r.FitFont(g, FieldId.TimeLeft, v, 14.5f, room, 1f);
                    int w = TextRenderer.MeasureText(g, v, f, Size.Empty, QuickDataRenderer.Flags).Width;
                    if (f.Size > QuickDataRenderer.MinFitPx + 0.01f)
                    {
                        Assert.IsTrue(w <= room, $"{v} at {f.Size} px is {w} px in {room} px");
                    }
                }
            }
        }

        [Test]
        public void StaticLayer_IsNotRebuiltWhenOnlyNumbersChange()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            for (int i = 0; i < 100; i++)
            {
                r.Draw(g, layout, Flight(100 + (i * 0.1), 150 + i), "Quick Data", true, HitZone.Client);
            }

            Assert.AreEqual(1, r.StaticBuilds);
        }

        [Test]
        public void StaticLayer_IsRebuiltWhenItsLookChanges()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(300, 600);
            using Graphics g = Graphics.FromImage(bmp);
            r.Draw(g, layout, Flight(100, 150), "Quick Data", true, HitZone.Client);
            r.Draw(g, layout, Flight(100, 150, "RTL"), "Quick Data", true, HitZone.Client);            // mode colour
            r.Draw(g, layout, Flight(100, 150, "RTL", 8), "Quick Data", true, HitZone.Client);         // link
            r.Draw(g, layout, Flight(100, 150, "RTL", 8), "Quick Data", false, HitZone.Client);        // pin
            r.Draw(g, layout, Flight(100, 150, "RTL", 8), "Quick Data", false, HitZone.CloseButton);   // hover
            r.Draw(g, new WindowLayout(300, 600, 1f), Flight(100, 150, "RTL", 8), "Quick Data", false, HitZone.CloseButton); // size
            Assert.AreEqual(6, r.StaticBuilds);
        }

        [Test]
        public void ModeTextChange_KeepsCachedLayer_WhenColourIsTheSame()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            r.Draw(g, layout, Flight(100, 150, "Stabilize"), "Quick Data", true, HitZone.Client);
            r.Draw(g, layout, Flight(100, 150, "Guided"), "Quick Data", true, HitZone.Client);
            Assert.AreEqual(1, r.StaticBuilds, "mode text is drawn per frame, like the values");
        }

        [Test]
        public void ModeText_IsDrawnOnTheWindow_NotFromTheCachedLayer()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Rectangle card = Area(layout.ModeCard);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            r.Paint(g, layout, Flight(100, 150, "RTL"), "Quick Data", true, HitZone.Client, card);
            Assert.IsTrue(CountColour(bmp, card, Color.White, 30) > 40, "white RTL text on the blue card");
        }

        [Test]
        public void PaintOutsideAnyRow_DrawsOnlyTheBackground()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using Graphics g = Graphics.FromImage(bmp);
            r.Paint(g, layout, Flight(100, 150), "Quick Data", true, HitZone.Client, new Rectangle(0, 0, 260, 20));
            Assert.AreEqual(1, r.StaticBuilds);
        }

        [Test]
        public void FontCache_StaysBoundedWhileResizing()
        {
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(900, 1400);
            using Graphics g = Graphics.FromImage(bmp);
            ViewState s = Presenter.Build(Samples.Live());
            for (int w = 170; w < 900; w += 7)
            {
                r.Draw(g, new WindowLayout(w, w * 1.6f, 1f), s, "Quick Data", true, HitZone.Client);
            }

            Assert.IsTrue(r.CachedFontCount <= 60, "cache: " + r.CachedFontCount);
        }

        [Test]
        public void NullArguments_Throw()
        {
            using var r = new QuickDataRenderer();
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            Assert.Throws<ArgumentNullException>(() => r.Draw(null!, new WindowLayout(1, 1, 1), Presenter.Build(Samples.Live()), "", true, HitZone.Client));
            Assert.Throws<ArgumentNullException>(() => r.Draw(g, null!, Presenter.Build(Samples.Live()), "", true, HitZone.Client));
            Assert.Throws<ArgumentNullException>(() => r.Draw(g, new WindowLayout(1, 1, 1), null!, "", true, HitZone.Client));
        }

        /// <summary>Writes preview PNGs when QUICKDATA_PREVIEW_DIR is set.</summary>
        [Test]
        public void WritePreviews()
        {
            string? dir = Environment.GetEnvironmentVariable("QUICKDATA_PREVIEW_DIR");
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            Directory.CreateDirectory(dir);
            var states = new (string Name, ViewState State)[]
            {
                ("1-rtl", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 122.84, 17.12, 5364.13, 49.3, 181.04, "RTL", "SYSID 1", 0, -2.35, 51300, 64000, true, 3, Rtl, 210.3, 14.0,
                    gps: new GpsQuality(50.45, 30.52, 1.2, 0.2, true, GpsMessage.None), rangeKm: 128.4))),
                ("2-loiter", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 64.25, 0.41, 812.4, 48.6, 296.4, "Loiter", "SYSID 1", 0, 0.0, 37520, 64000, true, 3, Rtl, 204.6,
                    gps: new GpsQuality(50.45, 30.52, 0.9, 0.15, true, GpsMessage.None), rangeKm: 21.7))),
                ("3-auto", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 98.03, 14.6, 2950.75, 47.4, 341.2, "Auto", "SYSID 1", 0, 3.1, 21375, 64000, true, 3, Rtl, 200.4, rangeKm: 9.3))),
                ("16-capacity-128", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 98.03, 14.6, 2950.75, 49.6, 214.8, "Auto", "SYSID 1", 0, 3.1, 21375, 128000, true, 3, Rtl, 210.4))),
                ("14-over-limit", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 98.03, 14.6, 2950.75, 47.4, 327.67, "Auto", "SYSID 1", 0, 3.1, 21375, 64000, true, 3, Rtl, 300.4,
                    currentAtLimit: true))),
                ("4-stale", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(6.4), 98.03, 14.6, 2950.75, 47.4, 341.2, "Auto", "SYSID 1", 0, 3.1, 21375, 64000, true, 3, Rtl, 200.4))),
                ("5-link-lost", Presenter.BuildHeld(new TelemetrySnapshot(true, TimeSpan.FromSeconds(1), 98.03, 14.6, 2950.75, 47.4, 341.2, "Auto", "SYSID 1", 0, 3.1, 21375, 64000, true, 3, Rtl, 200.4), TimeSpan.FromSeconds(272), LinkState.Disconnected)),
                ("6-never-connected", Presenter.Build(TelemetrySnapshot.Disconnected)),
                ("9-gps-2d", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 61.2, 3.2, 410.4, 49.1, 150.2, "PosHold", "SYSID 1", 0, 0, 12465, 64000, true, 2, Rtl, 150.2))),
                ("10-rtk", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 61.2, 3.2, 410.4, 49.1, 150.2, "PosHold", "SYSID 1", 0, 0, 12465, 64000, true, 6, Rtl, 150.2))),
                ("11-althold", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 35.6, 2.1, 640.3, 50.1, 142.8, "AltHold", "SYSID 1", 0, 0.4, 18240, 64000, true, 3, Rtl, 142.8,
                    gps: new GpsQuality(50.45, 30.52, 1.1, 0.18, true, GpsMessage.None)))),
                ("12-gps-glitch", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 64.2, 9.4, 1840.6, 49.9, 210.5, "Auto", "SYSID 1", 0, -1.4, 26100, 64000, true, 3, Rtl, 210.5,
                    gps: new GpsQuality(50.45, 30.52, 4.1, 0.8, true, GpsMessage.None), gpsAlert: new GpsAlert(GpsAlertKind.Glitch, 0)))),
                ("13-gps-noise", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 122.84, 17.12, 5364.13, 49.3, 181.04, "RTL", "SYSID 1", 0, -2.35, 51300, 64000, true, 3, Rtl, 210.3, 14.0,
                    gps: new GpsQuality(50.45, 30.52, 4.1, 0.8, true, GpsMessage.None)))),
                ("8-gps-lost", Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 61.2, 0, 2810.4, 48.9, 201.7, "AltHold", "SYSID 1", 0, 0, 30465, 64000, true, 1, Rtl, 201.7, 13.0))),
            };
            // One window per mode colour.
            foreach (string m in new[] { "Auto", "Loiter", "RTL", "AltHold", "Guided", "Stabilize", "PosHold" })
            {
                using Bitmap mb = Render(Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 64.2, 12.4, 1840.6, 49.9, 160.5, m, "SYSID 1", 0, 0.6, 26100, 64000, true, 3, Rtl, 160.5,
                    gps: new GpsQuality(50.45, 30.52, 1.2, 0.2, true, GpsMessage.None))), w: 268, h: 1324, dpi: 2f);
                mb.Save(Path.Combine(dir, "m-" + m + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            foreach (var (name, state) in states)
            {
                using Bitmap bmp = Render(state, w: (int)(WindowLayout.BaseWidth * 2), h: (int)(WindowLayout.BaseHeight * 2), dpi: 2f);
                bmp.Save(Path.Combine(dir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            // every theme
            TelemetrySnapshot Sample() => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(200), 122.84, 17.12, 5364.13, 49.3, 181.04, "RTL", "SYSID 1", 0, -2.35, 51300, 64000, true, 3, Rtl, 210.3, 14.0,
                gps: new GpsQuality(50.45, 30.52, 1.2, 0.2, true, GpsMessage.None), rangeKm: 128.4);
            Palette before = Theme.Current;
            try
            {
                foreach (Palette p in Palettes.All)
                {
                    Theme.Current = p;
                    using Bitmap tb = Render(Presenter.Build(Sample()), w: (int)(WindowLayout.BaseWidth * 2), h: (int)(WindowLayout.BaseHeight * 2), dpi: 2f);
                    tb.Save(Path.Combine(dir, "t-" + p.Name.Replace(' ', '-') + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            finally
            {
                Theme.Current = before;
            }

            // interface sizes, with the longest texts
            foreach (float size in new[] { 0.75f, 1f, 1.2f })
            {
                foreach (var (name, state) in states.Where(x => x.Name == "1-rtl" || x.Name == "14-over-limit" || x.Name == "12-gps-glitch" || x.Name == "5-link-lost"))
                {
                    using Bitmap sb = Render(state, w: (int)(WindowLayout.BaseWidth * size), h: (int)(WindowLayout.BaseHeight * size), dpi: size);
                    sb.Save(Path.Combine(dir, "s-" + ((int)(size * 100)).ToString(CultureInfo.InvariantCulture) + "-" + name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }

            // same 2x scale, window enlarged by the user: text stays the same size
            using Bitmap big = Render(states[0].State, w: 720, h: (int)(WindowLayout.BaseHeight * 2) + 120, dpi: 2f);
            big.Save(Path.Combine(dir, "7-enlarged.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }
}
