using System.Reflection;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    internal sealed class MemoryStore : ISettingsStore
    {
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
        public string? Read(string key) => Values.TryGetValue(key, out string? v) ? v : null;
        public void Write(string key, string value) => Values[key] = value;
    }

    internal sealed class FakeSource : ITelemetrySource
    {
        public TelemetrySnapshot Next { get; set; } = TelemetrySnapshot.Disconnected;
        public Exception? Throw { get; set; }
        public int Reads { get; private set; }

        public TelemetrySnapshot Read()
        {
            Reads++;
            if (Throw != null) throw Throw;
            return Next;
        }
    }

    internal static class Samples
    {
        public static TelemetrySnapshot Live(double volts = 50.2, string mode = "Auto", double ageSeconds = 0.2) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(ageSeconds), 42.66, 8.44, 326.4, volts, 18.55, mode, "COM5", 57600, 1.5, 12345, 64000, false);
    }

    [TestFixture]
    public class HitCodeTests
    {
        [TestCase(HitZone.Caption, 2)]
        [TestCase(HitZone.Client, 1)]
        [TestCase(HitZone.PinButton, 1)]
        [TestCase(HitZone.CloseButton, 1)]
        [TestCase(HitZone.Left, 10)]
        [TestCase(HitZone.Right, 11)]
        [TestCase(HitZone.Top, 12)]
        [TestCase(HitZone.TopLeft, 13)]
        [TestCase(HitZone.TopRight, 14)]
        [TestCase(HitZone.Bottom, 15)]
        [TestCase(HitZone.BottomLeft, 16)]
        [TestCase(HitZone.BottomRight, 17)]
        public void Mapping(HitZone zone, int code) => Assert.AreEqual(code, QuickDataForm.ToNativeHitCode(zone));
    }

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
            Assert.AreEqual(between.Width * between.Height, CountColour(bmp, between, Theme.Chrome, 2), "plain title bar there");
        }

        [Test]
        public void UsedRow_CapacitySlashUsed_FitsBesideTheLabel_AtTheDefaultWidth()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth * 2f, WindowLayout.BaseHeight * 2f, 2f); // default size at 200 %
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
            Assert.IsTrue(CountColour(bmp, new Rectangle(4, 5, 10, 10), Theme.Red) > 10, "title dot red");
        }

        [Test]
        public void Connected_HasGreenDot()
        {
            using Bitmap bmp = Render(Presenter.Build(Samples.Live()));
            Assert.IsTrue(CountColour(bmp, new Rectangle(4, 5, 10, 10), Theme.Green) > 10);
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
            ["BATT_CAPACITY"] = 64000, ["RTL_ALT"] = 12000, ["RTL_SPEED"] = 0, ["RTL_LOIT_TIME"] = 5000, ["WPNAV_SPEED"] = 1400,
            ["WPNAV_SPEED_DN"] = 190, ["LAND_SPEED"] = 70, ["LAND_ALT_LOW"] = 1000,
        });

        private static ViewState Flight(double alt, double amps, string mode = "Auto", double age = 0.2) =>
            Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), alt, 12.3, 950.4, 49.6, amps, mode, "SYSID 1", 0, -1.2));

        private static bool SamePixels(Bitmap a, Bitmap b, out string where)
        {
            for (int y = 0; y < a.Height; y++)
                for (int x = 0; x < a.Width; x++)
                    if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) { where = $"({x},{y})"; return false; }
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

        [Test]
        public void ValueBandRepaints_OverAFlight_AlwaysMatchAFullRepaint_PixelForPixel()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            var rnd = new Random(3);
            using var r = new QuickDataRenderer();
            using var screen = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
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
                    using Bitmap fresh = Render(next);
                    Assert.IsTrue(SamePixels(screen, fresh, out string at), $"step {i}: first difference at {at}");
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

        [TestCase(3.0, 0x2E, 0x8A, 0x3E)]
        [TestCase(6.0, 0x2E, 0x8A, 0x3E)]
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
                for (int x = x0; x < x0 + (int)(w * 0.7) - 1; x++)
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
            if (string.IsNullOrEmpty(dir)) return;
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

            // same 2x scale, window enlarged by the user: text stays the same size
            using Bitmap big = Render(states[0].State, w: 720, h: (int)(WindowLayout.BaseHeight * 2) + 120, dpi: 2f);
            big.Save(Path.Combine(dir, "7-enlarged.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
    }

    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class QuickDataFormTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private int _persisted;

        [SetUp]
        public void SetUp()
        {
            _source = new FakeSource();
            _store = new MemoryStore();
            _store.Write(QuickDataOptions.KeyExtraLoad, "0"); // exact Used / Time left values: no extra load here
            _store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            _persisted = 0;
        }

        private QuickDataForm NewForm() =>
            new QuickDataForm(_source, _store, () => _persisted++);

        [Test]
        public void ShowsLiveValues()
        {
            _source.Next = Samples.Live(48.2);
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();

            Assert.IsTrue(_source.Reads >= 1);
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            Assert.AreEqual("48.20", f.State.Field(FieldId.BatteryVoltage).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.BatteryVoltage).Tone);
            f.Close();
        }

        [Test]
        public void FirstRun_DefaultsToDesignSizeAndTopMost()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual((int)(WindowLayout.BaseWidth * dpi), f.Width);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height);
            Assert.IsTrue(f.TopMost);
            f.Close();
        }

        [Test]
        public void ReadFailures_ShowErrorAfterThree_ThenRecover()
        {
            _source.Next = Samples.Live();
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();

            _source.Throw = new InvalidOperationException("link object gone");
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link, "one glitch keeps last frame");
            f.RefreshNow();
            f.RefreshNow();
            Assert.AreEqual(LinkState.Error, f.State.Link);

            _source.Throw = null;
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            f.Close();
        }

        [Test]
        public void PinToggle_FlipsTopMost_AndIsStoredImmediately()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            f.TogglePin();
            Assert.IsFalse(f.TopMost);
            Assert.AreEqual("false", _store.Values[QuickDataOptions.KeyTopMost]);
            Assert.AreEqual(1, _persisted, "own settings file written once");
            Assert.IsFalse(_store.Values.ContainsKey(QuickDataOptions.KeyRefresh), "window must not save tuning options");
            f.TogglePin();
            Assert.IsTrue(f.TopMost);
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyTopMost]);
            f.Close();
        }

        [Test]
        public void WindowHasNoOwner()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.IsNull(f.Owner, "never owned by another window: no z-order coupling");
            f.Close();
        }

        [Test]
        public void SavedUnpinned_StartsUnpinned()
        {
            _store.Write(QuickDataOptions.KeyTopMost, "false");
            using QuickDataForm f = NewForm();
            Assert.IsFalse(f.TopMost);
        }

        [Test]
        public void Close_SavesBounds_AndPersistsOnce()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.Bounds = new Rectangle(100, 120, 300, 480);
            f.Close();

            Assert.AreEqual(1, _persisted);
            Assert.AreEqual(new PixelRect(100, 120, 300, 480), QuickDataOptions.ParseBounds(_store.Values[QuickDataOptions.KeyBounds]));
        }

        [Test]
        public void TopBarDoubleClick_DoesNotMaximize()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            f.Bounds = new Rectangle(100, 120, 268, 680);
            Application.DoEvents();
            Rectangle before = f.Bounds;
            Assert.IsFalse(f.MaximizeBox, "not maximizable: no double-click or snap maximize");
            var m = Message.Create(f.Handle, 0x00A3, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDBLCLK on the caption
            typeof(QuickDataForm).GetMethod("WndProc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(f, new object[] { m });
            Application.DoEvents();
            Assert.AreEqual(FormWindowState.Normal, f.WindowState);
            Assert.AreEqual(before, f.Bounds);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void FirstOpen_WritesTheOpenStateAtOnce_OnlyWhenItChanges()
        {
            _store.Write(QuickDataOptions.KeyOpenAtStart, "false");
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart]);
            Assert.AreEqual(1, _persisted, "written now: Mission Planner's exit may never let the close run");
            f.Hide();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual(1, _persisted, "already true: no second write");
            f.ShuttingDown = true;
            f.Close();
            f.Dispose();
        }

        [Test]
        public void ProgrammaticMove_WritesNothingUntilMoveEndsOrClose()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.Bounds = new Rectangle(50, 60, 300, 480);
            Application.DoEvents();
            f.RefreshNow();
            Assert.IsFalse(_store.Values.Keys.Any(k => k != QuickDataOptions.KeyExtraLoad && k != QuickDataOptions.KeyOpenAtStart),
                "nothing but the test's own setting and the open state (in memory: not persisted)");
            Assert.AreEqual(0, _persisted);
            f.Close();
            Assert.AreEqual(1, _persisted);
        }

        [Test]
        public void UkrainianWindowsSettings_StillShowDots()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("uk-UA");
                _source.Next = Samples.Live(48.2);
                using QuickDataForm f = NewForm();
                f.RefreshNow();
                Assert.AreEqual("48.20", f.State.Field(FieldId.BatteryVoltage).Value);
                Assert.AreEqual("42.66", f.State.Field(FieldId.Altitude).Value);
                Assert.AreEqual("\u2191 1.50", f.State.Field(FieldId.VerticalSpeed).Value);
                foreach (DisplayField field in f.State.Fields)
                {
                    Assert.IsFalse(field.Value.Contains(","), field.ToString());
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void BoundsFromVersion16_KeepPositionButTakeNewSize()
        {
            Rectangle wa = Screen.PrimaryScreen!.WorkingArea;
            var old = new Rectangle(wa.Right - 260 - 16, wa.Top + 64, 260, 476); // 1.6.1 default spot
            _store.Write(QuickDataOptions.KeyBounds, $"{old.X},{old.Y},{old.Width},{old.Height}");
            _store.Write(QuickDataOptions.KeyVersion, "2");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual((int)(WindowLayout.BaseWidth * dpi), f.Width);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height);
            Assert.AreEqual(old.Right, f.Right, "stays docked on the right");
            Assert.AreEqual(old.Top, f.Top);
            f.Close();
            Assert.AreEqual("5", _store.Values[QuickDataOptions.KeyVersion]);
            Assert.AreEqual(new PixelRect(f.Left, f.Top, f.Width, f.Height), QuickDataOptions.ParseBounds(_store.Values[QuickDataOptions.KeyBounds]));
        }

        [Test]
        public void BoundsFromVersion17_AreUsedAsSaved()
        {
            _store.Write(QuickDataOptions.KeyBounds, "100,120,300,800");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual(new Rectangle(100, 120, 300, 800), f.Bounds);
            f.Close();
        }

        [Test]
        public void WindowSavedBy17_GrowsToFitTheFourthFlightRow()
        {
            _store.Write(QuickDataOptions.KeyBounds, "100,120,134,406");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual(new Point(100, 120), f.Location);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height, "no row is cut off");
            f.Close();
        }

        [Test]
        public void HugeSavedWindow_IsCappedAtTheMaximum()
        {
            _store.Write(QuickDataOptions.KeyBounds, "10,10,9000,9000");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.IsTrue(f.Width <= (int)(WindowLayout.MaxWidth * dpi) && f.Height <= (int)(WindowLayout.MaxHeight * dpi), $"{f.Width} x {f.Height}");
            f.Close();
        }

        [Test]
        public void SavedBoundsOffScreen_AreBroughtBack()
        {
            _store.Write(QuickDataOptions.KeyBounds, "-9000,-9000,300,480");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Rectangle wa = Screen.PrimaryScreen!.WorkingArea;
            Assert.IsTrue(wa.Contains(f.Location), $"{f.Location} inside {wa}");
            f.Close();
        }

        [Test]
        public void CorruptSettings_UseDefaults()
        {
            _store.Write(QuickDataOptions.KeyBounds, "garbage");
            _store.Write(QuickDataOptions.KeyCritical, "oops");
            _store.Write(QuickDataOptions.KeyRefresh, "-5");
            using QuickDataForm f = NewForm();
            Assert.AreEqual(47.9, f.Options.BatteryCriticalV, 1e-9);
            Assert.AreEqual(10, f.Options.RefreshHz);
        }

        [Test]
        public void SettingsStoreThatThrows_DoesNotBreakWindow()
        {
            using var f = new QuickDataForm(_source, new ThrowingStore());
            f.Show();
            Application.DoEvents();
            f.TogglePin();
            f.Close(); // saving fails inside, must not throw
            Assert.IsTrue(f.IsDisposed || !f.Visible);
        }

        [Test]
        public void CurrentSpike_StaysGreen_SustainedLoad_TurnsRed()
        {
            DateTime now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            TelemetrySnapshot At(double amps) => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 40, 8, 300, 50.2, amps, "AUTO", "COM5", 57600);

            for (int i = 0; i < 12; i++) { _source.Next = At(200); now = now.AddMilliseconds(250); f.RefreshNow(); }
            _source.Next = At(420); now = now.AddMilliseconds(250); f.RefreshNow();
            Assert.AreEqual("420.00", f.State.Field(FieldId.Current).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.Current).Tone, "single spike stays green");

            for (int i = 0; i < 12; i++) { _source.Next = At(360); now = now.AddMilliseconds(250); f.RefreshNow(); }
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.Current).Tone, "3 s at 360 A turns red");

            _source.Next = TelemetrySnapshot.Disconnected; f.RefreshNow();
            _source.Next = At(200); now = now.AddMilliseconds(250); f.RefreshNow();
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.Current).Tone, "average restarts after link loss");
            f.Close();
        }

        [Test]
        public void LinkLoss_KeepsLastValues_Greyed_WithAge_ThenLiveAgain()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 64.25, 3.2, 812.4, 48.6, 296.4, "Loiter", "SYSID 1", 0, -0.8);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);

            // Mission Planner gives up on the link (port closed, or no packet for over 30 s).
            _source.Next = TelemetrySnapshot.Disconnected;
            now = now.AddSeconds(45);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Disconnected, f.State.Link);
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value, "value kept, not cleared");
            Assert.AreEqual("\u2193 0.80", f.State.Field(FieldId.VerticalSpeed).Value);
            Assert.AreEqual("48.60", f.State.Field(FieldId.BatteryVoltage).Value);
            Assert.AreEqual("Loiter", f.State.Field(FieldId.Mode).Value);
            Assert.IsTrue(f.State.Fields.All(x => x.Tone == Tone.Inactive), "kept values are grey");
            Assert.AreEqual("SYSID 1", f.State.FooterLeft);
            Assert.AreEqual("No data 45 s", f.State.FooterRight);
            Assert.AreEqual(500, f.PollingInterval, "2 Hz while no vehicle");

            now = now.AddMinutes(10);
            f.RefreshNow();
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value, "still kept after 10 min");
            Assert.AreEqual("No data 10 min", f.State.FooterRight);

            // Reconnecting, no packet yet: still no vehicle, the kept values stay.
            _source.Next = new TelemetrySnapshot(true, null, 0, 0, null, 0, 0, null, "COM5", 57600);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Disconnected, f.State.Link);
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value);

            _source.Next = Samples.Live();
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            Assert.AreEqual("42.66", f.State.Field(FieldId.Altitude).Value);
            Assert.AreEqual(Tone.Normal, f.State.Field(FieldId.Altitude).Tone);
            f.Close();
        }

        [Test]
        public void HotSwap_RestartsUsedCount_AndIsSavedInOwnSettings()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, () => _persisted++, () => now);
            f.Show();
            void Feed(double seconds, double mah, double volts)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, volts, 2, "Loiter", "SYSID 1", 0, 0, mah, 64000, false);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                }
            }

            Feed(10, 51000, 49.8);   // landed, depleted
            Assert.AreEqual("51.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("20.31", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.RemainingPercent).Tone);
            int before = _persisted;

            Feed(10, 51010, 54.1);   // first fresh pack in parallel
            Feed(10, 51020, 58.7);   // old pack out
            Feed(2, 51025, 58.7);
            Assert.AreEqual("0.005", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("99.99", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.RemainingPercent).Tone);
            Assert.IsTrue(_persisted > before, "saved when the swap was detected");
            Assert.AreEqual("51020", _store.Values[QuickDataOptions.KeyPackBaseline]);
            f.Close();
        }

        [Test]
        public void TimeLeftAndMargin_AppearAfter30sArmed_AndClearOnDisarm()
        {
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            double used = 21375;
            void Feed(double seconds, bool armed, double amps)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 98.03, 14, 2950.75, 50.1, amps, "Auto", "SYSID 1", 0, 0.4, used, double.NaN, armed, 3, RendererTests.Rtl);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                    used += amps * 1000.0 / 36000.0; // the used count grows with the current, as in flight
                }
            }

            Feed(20, true, 200);
            Assert.AreEqual("--", f.State.Field(FieldId.TimeLeft).Value, "not yet 30 s armed");
            Feed(15, true, 200);
            // Steady 200 A: the smoothed countdown matches the plain estimate exactly (no lag).
            string shown = f.State.Field(FieldId.TimeLeft).Value;
            double lastUsed = used - (200 * 1000.0 / 36000.0);
            double plain = TelemetryPresenter.TimeLeftSeconds(lastUsed, RendererTests.Rtl.CapacityMah, 200);
            Assert.AreEqual(TelemetryPresenter.FormatDuration(plain), shown);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.TimeLeft).Tone, "over 10 min");
            Assert.AreEqual("3D", f.State.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.GpsFix).Tone);
            Feed(1, false, 2);
            Assert.AreEqual("--", f.State.Field(FieldId.TimeLeft).Value, "disarmed");
            f.Close();
        }

        [Test]
        public void ManualReturnInAltHold_ShowsEtaThroughTheWindow_AndGreysWithoutGps()
        {
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            double dist = 3200;
            void Feed(double seconds, double fix)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 61.2, 13.8, dist, 49.2, 195, "AltHold", "SYSID 1", 0, 0, 26815, double.NaN, true, fix, RendererTests.Rtl);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                    dist -= 1.38; // 13.8 m/s towards home
                }
            }

            Feed(40, 3);
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            string eta = f.State.Field(FieldId.ManualEta).Value;
            Assert.IsTrue(eta != "--", "ETA shown: " + eta);
            Assert.AreNotEqual(Tone.Inactive, f.State.Field(FieldId.ManualEta).Tone);
            Feed(2, 1); // GPS fix lost
            Assert.AreNotEqual("--", f.State.Field(FieldId.ManualEta).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, f.State.Field(FieldId.ManualEta).Tone, "but grey");
            Assert.AreEqual("NO FIX", f.State.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.GpsFix).Tone);
            Assert.AreEqual("10 Hz", f.State.FooterRight, "GPS state only in the strip");
            f.Close();
        }

        [Test]
        public void SavedPackState_IsUsedOnNextStart()
        {
            _store.Write(QuickDataOptions.KeyPackBaseline, "40000");
            _store.Write(QuickDataOptions.KeyPackReference, "58.5");
            _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, 57.9, 2, "Loiter", "SYSID 1", 0, 0, 41234, 64000, false);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.AreEqual("1.234", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("98.07", f.State.Field(FieldId.RemainingPercent).Value);
        }

        [Test]
        public void NeverConnected_StillShowsDashes()
        {
            _source.Next = TelemetrySnapshot.Disconnected;
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.AreEqual("--", f.State.Field(FieldId.Altitude).Value);
            Assert.AreEqual("No vehicle", f.State.FooterLeft);
        }

        [Test]
        public void Polls10HzWithVehicle_2HzWithout()
        {
            using QuickDataForm f = NewForm();
            _source.Next = TelemetrySnapshot.Disconnected;
            f.Show();
            Application.DoEvents();
            f.RefreshNow();
            Assert.AreEqual(500, f.PollingInterval, "no vehicle: 2 Hz");
            _source.Next = Samples.Live();
            f.RefreshNow();
            Assert.AreEqual(100, f.PollingInterval, "vehicle: 10 Hz");
            f.Close();
        }

        [Test]
        public void TimerKeepsPolling()
        {
            _source.Next = Samples.Live();
            using QuickDataForm f = NewForm();
            f.Show();
            int before = _source.Reads;
            DateTime end = DateTime.UtcNow.AddMilliseconds(1300);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Assert.IsTrue(_source.Reads - before >= 8, $"reads in 1.3 s at 10 Hz: {_source.Reads - before}");
            f.Close();
        }

        [Test]
        public void AfterClose_TimerStops()
        {
            _source.Next = Samples.Live();
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.Close();
            int reads = _source.Reads;
            DateTime end = DateTime.UtcNow.AddMilliseconds(600);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Assert.AreEqual(reads, _source.Reads);
        }

        internal sealed class ThrowingStore : ISettingsStore
        {
            public string? Read(string key) => throw new IOException("config.xml locked");
            public void Write(string key, string value) => throw new IOException("config.xml locked");
        }
    }
}

namespace QuickData.Plugin.Tests
{
    using System.IO;

    [NUnit.Framework.TestFixture]
    public class FileSettingsStoreTests
    {
        private string _dir = null!;

        [NUnit.Framework.SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "qd-test-" + Guid.NewGuid().ToString("N"));
        }

        [NUnit.Framework.TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string FilePath => Path.Combine(_dir, "QuickData", "settings.ini");

        [NUnit.Framework.Test]
        public void BackgroundFlush_NeverWaitsForASlowDisk()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(800) };
            s.Write(QuickDataOptions.KeyTopMost, "false");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                s.Write(QuickDataOptions.KeyBounds, "1,2,3," + i);
                s.FlushInBackground();
            }

            NUnit.Framework.Assert.IsTrue(sw.ElapsedMilliseconds < 100, $"caller waited {sw.ElapsedMilliseconds} ms");
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(10000));
            string text = File.ReadAllText(FilePath);
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_Bounds=1,2,3,19"), "newest state on disk:\n" + text);
        }

        [NUnit.Framework.Test]
        public void WhileADiskWriteIsInProgress_TheCallerStillNeverWaits()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(1000) };
            s.FlushInBackground();
            System.Threading.Thread.Sleep(100); // the slow write is now holding the disk
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++)
            {
                s.Write(QuickDataOptions.KeyBounds, "x" + i);
                s.FlushInBackground();
            }

            NUnit.Framework.Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"caller waited {sw.ElapsedMilliseconds} ms during a slow write");
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(10000));
            NUnit.Framework.Assert.IsTrue(File.ReadAllText(FilePath).Contains("QuickData_Bounds=x49"));
        }

        [NUnit.Framework.Test]
        public void SyncFlushOnClose_IsNeverOverwrittenByAnOlderBackgroundWrite()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(300) };
            s.Write(QuickDataOptions.KeyBounds, "old");
            s.FlushInBackground();
            System.Threading.Thread.Sleep(50);               // background write of "old" is under way
            s.Write(QuickDataOptions.KeyBounds, "final");
            s.Flush();                                       // closing: written on this thread
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(5000));
            NUnit.Framework.Assert.IsTrue(File.ReadAllText(FilePath).Contains("QuickData_Bounds=final"));
        }

        [NUnit.Framework.Test]
        public void BackgroundWriteFailure_NeverEscapesItsThread()
        {
            int unhandled = 0;
            UnhandledExceptionEventHandler h = (o, e) => unhandled++;
            AppDomain.CurrentDomain.UnhandledException += h;
            try
            {
                var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => throw new IOException("disk gone") };
                for (int i = 0; i < 10; i++) s.FlushInBackground();
                NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(5000));
                System.Threading.Thread.Sleep(100);
                NUnit.Framework.Assert.AreEqual(0, unhandled);
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= h;
            }
        }

        [NUnit.Framework.Test]
        public void MissingFile_ReadsNothing_AndCreatesNothing()
        {
            var s = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.IsNull(s.Read(QuickDataOptions.KeyCurrentWarning));
            NUnit.Framework.Assert.IsFalse(Directory.Exists(_dir), "opening must not create files");
        }

        [NUnit.Framework.Test]
        public void RoundTrip_AndNoTempFileLeft()
        {
            var s = new FileSettingsStore(FilePath);
            s.Write(QuickDataOptions.KeyTopMost, "false");
            s.Write(QuickDataOptions.KeyBounds, "1,2,300,400");
            s.Flush();
            var r = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.AreEqual("false", r.Read(QuickDataOptions.KeyTopMost));
            NUnit.Framework.Assert.AreEqual("1,2,300,400", r.Read(QuickDataOptions.KeyBounds));
            NUnit.Framework.Assert.IsFalse(File.Exists(FilePath + ".tmp"));
            s.Flush(); // replace existing file
            NUnit.Framework.Assert.IsTrue(File.Exists(FilePath));
            NUnit.Framework.Assert.IsFalse(File.Exists(FilePath + ".tmp"));
        }

        [NUnit.Framework.Test]
        public void UserEditedValues_AndCommentsSurviveWindowSave()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, "# my note\nQuickData_CurrentWarnA = 260\nQuickData_CurrentCriticalA=300\ngarbage line\n\n");
            var s = new FileSettingsStore(FilePath);
            QuickDataOptions o = QuickDataOptions.Load(s);
            NUnit.Framework.Assert.AreEqual(260.0, o.CurrentWarningA, 1e-9);
            o.TopMost = false;
            o.SaveWindowState(s);
            s.Flush();
            string text = File.ReadAllText(FilePath);
            NUnit.Framework.Assert.IsTrue(text.Contains("# my note"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_CurrentWarnA=260"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_CurrentCriticalA=300"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_TopMost=false"));
        }

        [NUnit.Framework.Test]
        public void UnwritableLocation_DoesNotThrow()
        {
            Directory.CreateDirectory(_dir);
            string blocker = Path.Combine(_dir, "QuickData");
            File.WriteAllText(blocker, "a file where the folder should be");
            var s = new FileSettingsStore(FilePath);
            s.Write("QuickData_TopMost", "true");
            s.Flush(); // must log and continue
            NUnit.Framework.Assert.IsTrue(File.Exists(blocker));
        }

        [NUnit.Framework.Test]
        public void UnreadableFile_UsesDefaults()
        {
            Directory.CreateDirectory(FilePath); // a directory where the file should be
            var s = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.IsNull(s.Read("QuickData_TopMost"));
            NUnit.Framework.Assert.AreEqual(47.9, QuickDataOptions.Load(s).BatteryCriticalV, 1e-9);
        }

        [NUnit.Framework.Test]
        public void DefaultPath_IsInLocalAppDataQuickData()
        {
            string p = FileSettingsStore.DefaultPath;
            NUnit.Framework.Assert.IsTrue(p.EndsWith(Path.Combine("QuickData", "settings.ini"), StringComparison.Ordinal), p);
        }
    }

    [NUnit.Framework.TestFixture]
    [NUnit.Framework.Apartment(ApartmentState.STA)]
    public class NonActivatingWindowTests
    {
        [NUnit.Framework.Test]
        public void HasNoActivateStyle()
        {
            using var f = new QuickDataForm(new FakeSource(), new MemoryStore());
            NUnit.Framework.Assert.IsTrue((f.ExtendedStyle & 0x08000000) != 0, "WS_EX_NOACTIVATE");
            NUnit.Framework.Assert.IsTrue((f.ExtendedStyle & 0x00000080) != 0, "WS_EX_TOOLWINDOW");
        }

        [NUnit.Framework.Test]
        public void MouseClick_DoesNotActivate()
        {
            using var f = new QuickDataForm(new FakeSource(), new MemoryStore());
            f.Show();
            Application.DoEvents();
            NUnit.Framework.Assert.AreEqual((IntPtr)3, f.SendTestMessage(0x0021), "WM_MOUSEACTIVATE -> MA_NOACTIVATE");
            f.Close();
        }
    }

    /// <summary>
    /// Proves that nothing the window does can throw into Mission Planner's message loop, that it
    /// survives a day of hostile data, and that opening and closing it leaks nothing.
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class RobustnessTests
    {
        private const int WmNcHitTest = 0x0084, WmDpiChanged = 0x02E0;
        private int _threadExceptions;

        private void OnThreadException(object sender, ThreadExceptionEventArgs e) => _threadExceptions++;

        [SetUp]
        public void SetUp()
        {
            _threadExceptions = 0;
            Application.ThreadException += OnThreadException;
        }

        [TearDown]
        public void TearDown() => Application.ThreadException -= OnThreadException;

        private static void Invoke(Form f, string method, params object[] args) =>
            typeof(Form).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, args.Select(a => a.GetType()).ToArray(), null)!.Invoke(f, args);

        private static readonly string[] EntryPoints =
        {
            "refresh", "read", "paint", "hit test", "dpi change", "mouse move", "mouse leave",
            "mouse down", "mouse up", "pin", "resize end", "closing", "placement",
        };

        [Test]
        public void EveryEntryPoint_ContainsAFault_AndTheWindowKeepsWorking()
        {
            foreach (string target in EntryPoints)
            {
                var source = new FakeSource { Next = Samples.Live() };
                var f = new QuickDataForm(source, new MemoryStore());
                f.InjectFault = w => w == target;
                try
                {
                    f.Show();
                    Application.DoEvents();
                    f.RefreshNow();
                    f.Invalidate();
                    f.Update();
                    f.SendTestMessage(WmNcHitTest, IntPtr.Zero, (IntPtr)((50 << 16) | 10));
                    f.SendTestMessage(WmDpiChanged, (IntPtr)((144 << 16) | 144), IntPtr.Zero);
                    var down = new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0);
                    Invoke(f, "OnMouseMove", down);
                    Invoke(f, "OnMouseDown", down);
                    Invoke(f, "OnMouseUp", down);
                    Invoke(f, "OnMouseLeave", EventArgs.Empty);
                    Invoke(f, "OnResizeEnd", EventArgs.Empty);
                    f.TogglePin();
                    Application.DoEvents();

                    if (target != "read" && target != "closing")
                    {
                        Assert.IsTrue(f.CaughtFaults >= 1, target + ": fault was hit and contained");
                    }

                    f.InjectFault = null; // the problem goes away: the window must recover by itself
                    source.Next = Samples.Live(47.0);
                    f.RefreshNow();
                    Assert.AreEqual(LinkState.Ok, f.State.Link, target + ": recovers");
                    Assert.AreEqual("47.00", f.State.Field(FieldId.BatteryVoltage).Value);
                    int caught = f.CaughtFaults;
                    f.InjectFault = w => w == target;
                    f.Close(); // closing with the fault active must not throw either
                    if (target == "closing")
                    {
                        Assert.IsTrue(f.CaughtFaults > caught, "closing: fault was hit and contained");
                    }
                }
                finally
                {
                    f.InjectFault = null;
                    f.Dispose();
                }
            }

            Application.DoEvents();
            Assert.AreEqual(0, _threadExceptions, "nothing reached the message loop's error handler");
        }

        [Test]
        public void ReadAlwaysFailing_ShowsErrorButNeverThrows()
        {
            var source = new FakeSource { Throw = new System.Reflection.TargetInvocationException(new InvalidCastException()) };
            using var f = new QuickDataForm(source, new MemoryStore());
            f.Show();
            for (int i = 0; i < 1000; i++) f.RefreshNow();
            Application.DoEvents();
            Assert.AreEqual(LinkState.Error, f.State.Link);
            Assert.AreEqual(500, f.PollingInterval, "2 Hz while every read fails");
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]

        [Category("Long")]
        public void OneDayOfHostileData_At10Hz_NoFault_NoGrowth()
        {
            var r = new Random(2026);
            DateTime now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            f.Show();
            Application.DoEvents();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using var g = Graphics.FromImage(bmp);
            using var renderer = new QuickDataRenderer();
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            double[] nasty = { double.NaN, double.PositiveInfinity, -1e300, 0, -0.0, 1e12 };
            double Num(double typical) => r.Next(50) == 0 ? nasty[r.Next(nasty.Length)] : typical * (0.5 + r.NextDouble());

            long before = 0;
            const int ticks = 864000; // 24 h at 10 Hz
            for (int i = 0; i < ticks; i++)
            {
                now = r.Next(20000) == 0 ? now.AddMinutes(-r.Next(120)) : now.AddMilliseconds(100); // occasional clock jump back
                int phase = (i / 3000) % 10;
                source.Next = phase switch
                {
                    0 => TelemetrySnapshot.Disconnected,
                    1 => new TelemetrySnapshot(true, null, 0, 0, null, 0, 0, null, "COM5", 57600),
                    2 => new TelemetrySnapshot(true, TimeSpan.FromSeconds(r.Next(40)), Num(50), Num(8), Num(300), Num(50), Num(200), "RTL", "SYSID 1", 0, Num(1), Num(30000), 64000, false),
                    _ => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(r.Next(300)), Num(50), Num(8), Num(300), Num(50), Num(200),
                        r.Next(3) == 0 ? new string('x', r.Next(100)) : "Loiter", "SYSID 1", 0, Num(1), Num(30000), r.Next(10) == 0 ? double.NaN : 64000, r.Next(4) != 0,
                        r.Next(20) == 0 ? double.NaN : r.Next(-1, 9), r.Next(10) == 0 ? VehicleParams.Unknown : RendererTests.Rtl),
                };
                if (r.Next(100000) == 0) source.Throw = new InvalidOperationException("MP hiccup"); else source.Throw = null;
                f.RefreshNow();
                if (i % 2000 == 0)
                {
                    renderer.Draw(g, layout, f.State, "Quick Data", true, HitZone.Client);
                    Application.DoEvents();
                }

                if (i == 20000)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    before = GC.GetTotalMemory(true);
                }
            }

            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long after = GC.GetTotalMemory(true);
            Assert.AreEqual(0, f.CaughtFaults, "no internal error in 24 h of hostile data");
            Assert.IsTrue(after - before < 2_000_000, $"memory grew {(after - before) / 1024} KB over a day");
            Assert.IsTrue(renderer.CachedFontCount <= 16, "fonts: " + renderer.CachedFontCount);
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]

        [Category("Long")]
        public void OpenAndClose300Times_NoLeak()
        {
            var store = new MemoryStore();
            long before = 0;
            for (int i = 0; i < 300; i++)
            {
                using (var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store))
                {
                    f.Show();
                    f.RefreshNow();
                    Application.DoEvents();
                    f.Close();
                }

                Application.DoEvents();
                if (i == 30)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    before = GC.GetTotalMemory(true);
                }
            }

            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long after = GC.GetTotalMemory(true);
            Assert.IsTrue(after - before < 3_000_000, $"memory grew {(after - before) / 1024} KB over 270 cycles");
            Assert.AreEqual(0, Application.OpenForms.Count, "no window left behind");
            Assert.AreEqual(0, _threadExceptions);
        }

        [Test]

        [Category("Long")]
        public void ResizeAndDpiStorm_NeverThrows()
        {
            var r = new Random(5);
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, new MemoryStore());
            f.Show();
            for (int i = 0; i < 400; i++)
            {
                f.Size = new Size(r.Next(-50, 3000), r.Next(-50, 3000));
                if (i % 7 == 0) f.SendTestMessage(WmDpiChanged, (IntPtr)((r.Next(1, 400) << 16) | r.Next(1, 400)), IntPtr.Zero);
                f.SendTestMessage(WmNcHitTest, IntPtr.Zero, (IntPtr)r.Next());
                f.RefreshNow();
                f.Update();
            }

            Application.DoEvents();
            Assert.AreEqual(0, f.CaughtFaults);
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]
        public void WhileOpen_AndOnClose_SettingsAreWrittenOffTheUiThread()
        {
            int now = 0, soon = 0;
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store, () => now++, null, () => soon++);
            f.Show();
            f.TogglePin();
            typeof(Form).GetMethod("OnResizeEnd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(f, new object[] { EventArgs.Empty });
            Assert.AreEqual(2, soon, "pin and resize use the background write");
            Assert.AreEqual(0, now);
            f.Close();
            Assert.AreEqual(0, now, "closing the window by hand also writes in the background");
            Assert.AreEqual(3, soon);
        }

        [Test]
        public void MissionPlannerShutdown_WritesOnThisThread_SoNothingIsLost()
        {
            int now = 0, soon = 0;
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store, () => now++, null, () => soon++);
            f.Show();
            f.ShuttingDown = true;
            f.Close();
            Assert.AreEqual(1, now);
            Assert.AreEqual(0, soon);
        }

        [Test]
        public void SettingsFileBroken_PackSwapStillWorks()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new QuickDataFormTests.ThrowingStore(), () => throw new System.IO.IOException("disk full"), () => now);
            f.Show();
            foreach ((double v, double mah) in new[] { (49.8, 51000.0), (58.7, 51010.0), (58.7, 51015.0) })
            {
                for (int i = 0; i < 100; i++)
                {
                    source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, v, 2, "Loiter", "SYSID 1", 0, 0, mah, 64000, false);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                }
            }

            // 0.005 Ah since the swap, plus the default 50 W extra load over the last 10 s (settings unreadable: defaults).
            double used = double.Parse(f.State.Field(FieldId.UsedAh).Value.UsedPart(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(used >= 0.005 && used < 0.05, "swap detected even though it could not be saved: " + used.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(0, f.CaughtFaults);
            f.Close();
        }
    }

    /// <summary>Measurements, printed when QUICKDATA_BENCH is set (not pass/fail).</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class UiThreadBenchmark
    {
        [Test]
        public void TenMinutesOfFlight_ThenOneMinuteLinkLost()
        {
            if (Environment.GetEnvironmentVariable("QUICKDATA_BENCH") is null) return;
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            f.Show();
            Application.DoEvents();
            var r = new Random(1);
            double alt = 0, dist = 0, used = 1000, volts = 58.6;
            void Tick(TelemetrySnapshot s)
            {
                source.Next = s;
                f.RefreshNow();
                Application.DoEvents(); // let WM_PAINT run, as Mission Planner's message loop would
                now = now.AddMilliseconds(100);
            }

            int builds0 = f.Renderer.StaticBuilds;
            var allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            long Alloc() => allocated != null ? (long)allocated.Invoke(null, null)! : -1;
            long alloc0 = Alloc();
            int gc0 = GC.CollectionCount(0);
            for (int i = 0; i < 6000; i++)
            {
                alt += (r.NextDouble() - 0.45) * 0.3; dist += 1.4; used += 200.0 / 36; volts -= 0.0015;
                double amps = 200 + (r.NextDouble() - 0.5) * 20;
                // GPS accuracy changes every reading: the health line repaints each time (worst case)
                Tick(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14 + r.NextDouble() * 0.2, dist, volts, amps, "Auto", "SYSID 1", 0,
                    (r.NextDouble() - 0.5) * 0.6, used, double.NaN, true, 3, RendererTests.Rtl,
                    gps: new GpsQuality(50.45 + (dist / 111195.0), 30.52, 1 + (r.NextDouble() * 0.5), 0.1 + (r.NextDouble() * 0.2), true, GpsMessage.None)));
            }

            long flightAlloc = Alloc() - alloc0;
            int flightGc = GC.CollectionCount(0) - gc0;
            long flightRefresh = f.RefreshTicks, flightPaint = f.PaintTicks, flightPaints = f.PaintCount, flightPixels = f.PaintedPixels;
            int flightBuilds = f.Renderer.StaticBuilds - builds0;
            for (int i = 0; i < 600; i++)
            {
                Tick(i < 30 ? new TelemetrySnapshot(true, TimeSpan.FromSeconds(i / 10.0), alt, 14, dist, volts, 200, "Auto", "SYSID 1", 0, 0, used, double.NaN, true, 3, RendererTests.Rtl)
                            : TelemetrySnapshot.Disconnected);
            }

            double ms(long t) => t * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int windowPixels = f.ClientSize.Width * f.ClientSize.Height;
            Console.WriteLine($"BENCH flight 10 min: refresh avg {ms(flightRefresh) / 6000 * 1000:0.0} us, paints {flightPaints}, paint avg {ms(flightPaint) / Math.Max(1, flightPaints):0.000} ms, " +
                $"painted {100.0 * flightPixels / Math.Max(1, flightPaints) / windowPixels:0}% of window per paint, static rebuilds {flightBuilds}, UI time {(ms(flightRefresh) + ms(flightPaint)) / 600000 * 100:0.000}%");
            Console.WriteLine($"BENCH allocations: {(flightAlloc < 0 ? "n/a" : (flightAlloc / 6000.0 / 1024).ToString("0.0") + " KB per update (incl. test data)")}, gen0 collections in 10 min: {flightGc}");
                        Console.WriteLine($"BENCH link lost 1 min: paints {f.PaintCount - flightPaints}, paint total {ms(f.PaintTicks - flightPaint):0.0} ms, static rebuilds {f.Renderer.StaticBuilds - builds0 - flightBuilds}");
            f.Close();
        }
    }

    [TestFixture]
    public class LogTests
    {
        private sealed class SlowListener : System.Diagnostics.TraceListener
        {
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
            public int DelayMs;
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (message is null || !message.StartsWith("QuickData: test-", StringComparison.Ordinal)) return;
                if (DelayMs > 0) Thread.Sleep(DelayMs);
                Lines.Enqueue(message);
            }
        }

        [Test]
        public void SlowLogger_NeverHoldsUpTheCaller_AndOrderIsKept()
        {
            var listener = new SlowListener { DelayMs = 100 }; // a log file stuck behind antivirus
            System.Diagnostics.Trace.Listeners.Add(listener);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) Log.Info("test-" + i);
                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"caller waited {sw.ElapsedMilliseconds} ms for 20 messages");
                Assert.IsTrue(Log.WaitForIdle(10000));
                string[] got = listener.Lines.ToArray();
                Assert.AreEqual(20, got.Length);
                for (int i = 0; i < 20; i++) Assert.AreEqual("QuickData: test-" + i, got[i]);
            }
            finally
            {
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }

        private sealed class StuckListener : System.Diagnostics.TraceListener
        {
            public readonly ManualResetEventSlim Release = new ManualResetEventSlim(false);
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (message is null || !message.StartsWith("QuickData: ", StringComparison.Ordinal)) return;
                Release.Wait(10000); // Mission Planner's logger hung
                Lines.Enqueue(message);
            }
        }

        [Test]
        public void HungLogger_QueueStaysBounded_DropsAreReported_CallerNeverWaits()
        {
            var listener = new StuckListener();
            System.Diagnostics.Trace.Listeners.Add(listener);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 10000; i++) Log.Info("cap-" + i);
                Assert.IsTrue(sw.ElapsedMilliseconds < 500, $"caller waited {sw.ElapsedMilliseconds} ms");
                Assert.IsTrue(Log.Dropped >= 10000 - Log.MaxQueued - 1, "dropped: " + Log.Dropped);
                listener.Release.Set();
                Assert.IsTrue(Log.WaitForIdle(20000));
                string[] got = listener.Lines.ToArray();
                Assert.IsTrue(got.Length <= Log.MaxQueued + 2, "written: " + got.Length);
                Assert.IsTrue(got.Any(l => l.Contains("log messages dropped")), "the loss is reported");
                Assert.AreEqual(0, Log.Dropped);
            }
            finally
            {
                listener.Release.Set();
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }

        [Test]
        public void LoggingFromManyThreads_LosesNothing_ThrowsNothing()
        {
            var listener = new SlowListener();
            System.Diagnostics.Trace.Listeners.Add(listener);
            int unhandled = 0;
            UnhandledExceptionEventHandler h = (o, e) => unhandled++;
            AppDomain.CurrentDomain.UnhandledException += h;
            try
            {
                var threads = Enumerable.Range(0, 8).Select(t => new Thread(() => { for (int i = 0; i < 250; i++) Log.Warn("test-" + t + "-" + i, new InvalidOperationException()); })).ToList();
                threads.ForEach(t => t.Start());
                threads.ForEach(t => t.Join());
                Assert.IsTrue(Log.WaitForIdle(10000));
                Assert.AreEqual(2000, listener.Lines.Count);
                Assert.AreEqual(0, unhandled);
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= h;
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }
    }
}
