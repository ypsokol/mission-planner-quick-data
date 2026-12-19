using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class GpsHealthWindowTests
    {
        private static readonly TelemetryPresenter Presenter = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Gps(double acc, double speedAcc, bool? healthy = true, GpsMessage msg = GpsMessage.None, double lat = 50.45) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 8, 900, 50, 100, "Loiter", "SYSID 1", 0, 0, 1000, 64000, true, 3,
                gps: new GpsQuality(lat, 30.52, acc, speedAcc, healthy, msg));

        private static bool Near(Color a, Color b, int tol = 8) => Math.Abs(a.R - b.R) <= tol && Math.Abs(a.G - b.G) <= tol && Math.Abs(a.B - b.B) <= tol;

        [TestCase(1.2, 0.2, true, 0x1D, 0x2C, 0x3D)]   // calm: the default theme's navy
        [TestCase(4.1, 0.8, true, 0xF5, 0xC5, 0x42)]   // yellow
        [TestCase(7.9, 1.3, true, 0xD6, 0x30, 0x38)]   // red
        [TestCase(1.2, 0.2, false, 0xD6, 0x30, 0x38)]  // GPS BAD
        public void HealthLine_TakesItsColour(double acc, double speedAcc, bool healthy, int r, int g, int b)
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = RendererTests.Render(Presenter.Build(Gps(acc, speedAcc, healthy)));
            Box line = layout.GpsHealthLine;
            int x = (int)line.X + 3;
            for (int y = (int)line.Y + 5; y < (int)line.Bottom - 5; y++)
            {
                Assert.IsTrue(Near(bmp.GetPixel(x, y), Color.FromArgb(r, g, b)), $"y {y}: {bmp.GetPixel(x, y)}");
            }
        }

        [Test]
        public void HealthLine_IsGreyWhenNotLive_AndRepaintsWhenItChanges()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            ViewState held = Presenter.BuildHeld(Gps(6.4, 0.8), TimeSpan.FromSeconds(10), LinkState.Disconnected);
            using Bitmap bmp = RendererTests.Render(held);
            Color c = bmp.GetPixel((int)layout.GpsHealthLine.X + 3, (int)(layout.GpsHealthLine.Y + 10));
            Assert.IsTrue(Math.Abs(c.R - c.G) < 12 && Math.Abs(c.G - c.B) < 16, "grey: " + c);

            Box[] dirty = Invalidation.Dirty(Presenter.Build(Gps(1.2, 0.2)), Presenter.Build(Gps(1.3, 0.2)), layout)!;
            Assert.IsTrue(dirty.Contains(layout.GpsHealthLine), "the line repaints when its text changes");
            Assert.IsFalse(dirty.Contains(layout.GpsStrip), "the GPS strip does not");

            Box[] speedOnly = Invalidation.Dirty(Presenter.Build(Gps(1.2, 0.2)), Presenter.Build(Gps(1.2, 0.3)), layout)!;
            Assert.IsNotNull(speedOnly, "a speed-accuracy change is not a full repaint");
            Assert.AreEqual(1, speedOnly.Length);
            Assert.AreEqual(layout.GpsHealthLine, speedOnly[0]);
        }

        [TestCase("±>99 m", "±-- m/s")]
        [TestCase("GLITCH", "±99.99 m")]
        [TestCase("GPS BAD", "±99.99 m")]
        [TestCase("JUMP 1000000000 m", "±99.99 m")]
        [TestCase("±99.99 m", "99.99 m/s")]
        public void HealthLine_LongestTexts_Fit(string left, string right)
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var font = new Font(QuickDataRenderer.TextFamily, l.GpsHealthFontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            int area = (int)(l.GpsHealthLine.Width - (2 * l.CardPadX));
            int rightW = TextRenderer.MeasureText(g, right, font, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(rightW <= area - 40, $"{right}: {rightW} px leaves the alert at least 40 px");
            int room = area - rightW - 6;
            using var r = new QuickDataRenderer();
            Font fitted = r.FitFont(g, FieldId.GpsHealth, left, l.GpsHealthFontPx, room, 1f);
            int w = TextRenderer.MeasureText(g, left, fitted, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(w <= room || fitted.Size <= QuickDataRenderer.MinFitPx + 0.01f, $"{left}: {w} px in {room} px at {fitted.Size} px");
        }

        [Test]
        public void GlitchMessage_ShowsInTheWindow_UntilClearedPlus10s()
        {
            var source = new FakeSource();
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            source.Next = Gps(1.2, 0.2, true, GpsMessage.Glitch);
            f.RefreshNow();
            Assert.AreEqual("GLITCH", f.State.Field(FieldId.GpsHealth).Value);
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.GpsHealth).Tone);

            now = now.AddSeconds(30);
            source.Next = Gps(1.2, 0.2);
            f.RefreshNow();
            Assert.AreEqual("GLITCH", f.State.Field(FieldId.GpsHealth).Value, "still active");

            source.Next = Gps(1.2, 0.2, true, GpsMessage.GlitchCleared);
            f.RefreshNow();
            now = now.AddSeconds(10.5);
            source.Next = Gps(1.2, 0.2);
            f.RefreshNow();
            Assert.AreEqual("±1.20 m", f.State.Field(FieldId.GpsHealth).Value);
        }

        [Test]
        public void PositionJump_ShowsInTheWindow()
        {
            var source = new FakeSource();
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            source.Next = Gps(1.5, 0.2);
            f.RefreshNow();
            now = now.AddSeconds(1);
            source.Next = Gps(1.5, 0.2, lat: 50.45 + (46 / 111195.0));
            f.RefreshNow();
            Assert.AreEqual("JUMP 46 m", f.State.Field(FieldId.GpsHealth).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.GpsHealth).Tone);
        }
    }
}
