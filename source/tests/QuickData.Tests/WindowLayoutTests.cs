using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class WindowLayoutTests
    {
        private static readonly FieldId[] All =
            { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome, FieldId.BatteryVoltage, FieldId.Current, FieldId.UsedAh, FieldId.RemainingPercent, FieldId.TimeLeft, FieldId.ManualEta, FieldId.Mode, FieldId.GpsFix, FieldId.GpsHealth };

        [Test]
        public void DesignSize_MatchesMockup()
        {
            // Compact layout (1.7.0); four flight rows since 1.8.0, four power rows since 1.9.0.
            Assert.AreEqual(134f, WindowLayout.BaseWidth, 0.001);
            Assert.AreEqual(680f, WindowLayout.BaseHeight, 0.001); // 2.5.14: + the Range line (18)
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(20f, l.Title.Height, 0.001);
            Assert.AreEqual(18f, l.Footer.Height, 0.001);
            Assert.AreEqual(56f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(56f, l.ModeCard.Height, 0.001);
            Assert.AreEqual(122f, l.FlightCard.Width, 0.001);
            Assert.AreEqual(18f, l.ValueFontPx, 0.001);
            Assert.AreEqual(9.5f, l.LabelFontPx, 0.001);
            Assert.AreEqual(18f, l.ModeFontPx, 0.001);
            Assert.AreEqual(11f, l.ChromeFontPx, 0.001);
            Assert.AreEqual(9.5f, l.FooterFontPx, 0.001);
            Assert.AreEqual(8f, l.CardPadX, 0.001);
            Assert.AreEqual(7f, l.CardRadius, 0.001);
        }

        [Test]
        public void CardsStackWithoutOverlap_AndFitAboveFooter()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(l.Title.Bottom + 6f, l.FlightCard.Y, 0.001);
            Assert.AreEqual(l.FlightCard.Bottom + 6f, l.PowerCard.Y, 0.001);
            Assert.AreEqual(l.PowerCard.Bottom + 6f, l.BatteryCard.Y, 0.001);
            Assert.AreEqual(l.BatteryCard.Bottom + 6f, l.TimeCard.Y, 0.001);
            Assert.AreEqual(l.TimeCard.Bottom + 6f, l.ModeCard.Y, 0.001);
            Assert.AreEqual(62f, l.BatteryCard.Height, 0.001);
            Assert.AreEqual(80f, l.TimeCard.Height, 0.001, "62 + the Range line (18)");
            Assert.AreEqual(l.BatteryCard.Height + WindowLayout.BaseRangeRow, l.TimeCard.Height, 0.001);
            Assert.AreEqual(l.Row(FieldId.ManualEta).Y + 18f, l.Row(FieldId.Range).Y, 0.001, "Range one line under Manual ETA");
            Assert.IsTrue(l.Row(FieldId.Range).Bottom <= l.TimeCard.Bottom);
            Assert.AreEqual(l.Row(FieldId.UsedAh).Y - l.BatteryCard.Y, l.Row(FieldId.ManualEta).Y - l.TimeCard.Y, 0.001, "Manual ETA where Used is");
            Assert.IsTrue(l.Row(FieldId.ManualEta).Bottom <= l.TimeCard.Bottom);
            Assert.AreEqual(l.ModeCard.Bottom + 6f, l.GpsStrip.Y, 0.001);
            Assert.AreEqual(30f, l.GpsStrip.Height, 0.001);
            Assert.AreEqual(l.GpsStrip.Bottom + 6f, l.GpsHealthLine.Y, 0.001);
            Assert.AreEqual(22f, l.GpsHealthLine.Height, 0.001);
            Assert.AreEqual(l.GpsHealthLine, l.Row(FieldId.GpsHealth));
            Assert.AreEqual(l.Footer.Y - 6f, l.GpsHealthLine.Bottom, 0.01);
            Assert.AreEqual(l.TimeCard.Y + 6f, l.Row(FieldId.TimeLeft).Y, 0.001);
            Assert.IsTrue(l.Row(FieldId.TimeLeft).Bottom <= l.TimeBar.Y && l.TimeBar.Bottom <= l.Row(FieldId.ManualEta).Y, "head, bar, sub in order");
            Assert.IsTrue(l.Row(FieldId.RemainingPercent).Bottom <= l.BatteryBar.Y && l.BatteryBar.Bottom <= l.Row(FieldId.UsedAh).Y);
            Assert.IsTrue(l.Row(FieldId.ManualEta).Bottom <= l.TimeCard.Bottom && l.Row(FieldId.UsedAh).Bottom <= l.BatteryCard.Bottom);
            Assert.AreEqual(l.GpsStrip.Y, l.Row(FieldId.GpsFix).Y, 0.001);
        }

        [Test]
        public void TitleButtons_FitInTitleBar_RightOfTitleText()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.IsTrue(l.CloseButton.Y >= 0 && l.CloseButton.Bottom <= l.Title.Bottom);
            Assert.AreEqual(l.CloseButton.X, l.PinButton.Right, 0.001);
            Assert.AreEqual(WindowLayout.BaseWidth - 2f, l.CloseButton.Right, 0.001);
            Assert.IsTrue(l.PinButton.X > l.ChromePadX + l.StatusDot + 60f, "room for the title");
        }

        [Test]
        public void EachFieldSitsInItsCard()
        {
            var l = new WindowLayout(300, 600, 1f);
            foreach (FieldId id in new[] { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome })
            {
                Box r = l.Row(id);
                Assert.IsTrue(r.Y >= l.FlightCard.Y && r.Bottom <= l.FlightCard.Bottom + 0.01, id.ToString());
            }

            foreach (FieldId id in new[] { FieldId.BatteryVoltage, FieldId.Current })
            {
                Box r = l.Row(id);
                Assert.IsTrue(r.Y >= l.PowerCard.Y && r.Bottom <= l.PowerCard.Bottom + 0.01, id.ToString());
            }

            Assert.AreEqual(l.ModeCard.Y, l.Row(FieldId.Mode).Y, 0.001);
        }

        [Test]
        public void RowsInACardAreContiguous()
        {
            var l = new WindowLayout(260, 700, 1f);
            Assert.AreEqual(l.Row(FieldId.Altitude).Bottom, l.Row(FieldId.GroundSpeed).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.GroundSpeed).Bottom, l.Row(FieldId.VerticalSpeed).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.VerticalSpeed).Bottom, l.Row(FieldId.DistanceToHome).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.BatteryVoltage).Bottom, l.Row(FieldId.Current).Y, 0.01);
        }

        [Test]
        public void ExtraHeight_IsSharedByRowsAndModeCard()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight + 70, 1f);
            Assert.AreEqual(66f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(66f, l.ModeCard.Height, 0.001);
            Assert.AreEqual(80f, l.TimeCard.Height, 0.001, "bar cards keep their height");
            Assert.AreEqual(30f, l.GpsStrip.Height, 0.001, "the GPS strip keeps its height");
            Assert.AreEqual(22f, l.GpsHealthLine.Height, 0.001, "the health line keeps its height");
            Assert.AreEqual(l.Footer.Y - 6f, l.GpsHealthLine.Bottom, 0.01);
        }

        [Test]
        public void WiderWindow_WiderCards()
        {
            var l = new WindowLayout(400, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(388f, l.FlightCard.Width, 0.001);
            Assert.AreEqual(388f, l.ModeCard.Width, 0.001);
        }

        [Test]
        public void HighDpi_ScalesEverything()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth * 1.5f, WindowLayout.BaseHeight * 1.5f, 1.5f);
            Assert.AreEqual(30f, l.Title.Height, 0.001);
            Assert.AreEqual(84f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(1.5f, l.ContentScale, 0.001);
            Assert.AreEqual(16.5f, l.ChromeFontPx, 0.001);
            Assert.AreEqual(l.Footer.Y - 9f, l.GpsHealthLine.Bottom, 0.01);
        }

        [TestCase(134f, 642f)]
        [TestCase(100f, 300f)]
        [TestCase(520f, 900f)]
        [TestCase(5000f, 9000f)]
        public void FontSize_DoesNotChangeWithWindowSize(float w, float h)
        {
            var l = new WindowLayout(w, h, 1f);
            Assert.AreEqual(1f, l.ContentScale, 0.001);
            Assert.AreEqual(18f, l.ValueFontPx, 0.001);
            Assert.AreEqual(9.5f, l.LabelFontPx, 0.001);
            Assert.AreEqual(18f, l.ModeFontPx, 0.001);
        }

        [Test]
        public void FontSize_FollowsDpiOnly()
        {
            Assert.AreEqual(27f, new WindowLayout(201, 963, 1.5f).ValueFontPx, 0.001);
            Assert.AreEqual(27f, new WindowLayout(2000, 3000, 1.5f).ValueFontPx, 0.001);
        }

        [Test]
        public void MinimumSize_IsTheDesignSize_SoTextNeverHasToShrink()
        {
            Assert.AreEqual(WindowLayout.BaseWidth, WindowLayout.MinWidth, 0.001);
            Assert.AreEqual(WindowLayout.BaseHeight, WindowLayout.MinHeight, 0.001);
        }

        [Test]
        public void TinyWindow_DoesNotThrow()
        {
            var l = new WindowLayout(1, 1, 1f);
            foreach (FieldId id in All)
            {
                Assert.IsTrue(l.Row(id).Width > 0);
            }
        }

        [Test]
        public void InvalidDpi_TreatedAsOne()
        {
            Assert.AreEqual(1f, new WindowLayout(134, 642, 0f).Dpi, 0.001);
            Assert.AreEqual(1f, new WindowLayout(134, 642, float.NaN).Dpi, 0.001);
        }

        [TestCase(50f, 10f, HitZone.Caption)]
        [TestCase(123f, 10f, HitZone.CloseButton)]
        [TestCase(105f, 10f, HitZone.PinButton)]
        [TestCase(87f, 10f, HitZone.MenuButton)]
        [TestCase(67f, 200f, HitZone.Client)]
        [TestCase(1f, 1f, HitZone.TopLeft)]
        [TestCase(133f, 1f, HitZone.TopRight)]
        [TestCase(1f, 641f, HitZone.BottomLeft)]
        [TestCase(133f, 641f, HitZone.BottomRight)]
        [TestCase(67f, 1f, HitZone.Top)]
        [TestCase(67f, 641f, HitZone.Bottom)]
        [TestCase(1f, 200f, HitZone.Left)]
        [TestCase(133f, 200f, HitZone.Right)]
        public void HitTest(float x, float y, HitZone expected)
        {
            Assert.AreEqual(expected, new WindowLayout(134, 642, 1f).HitTest(x, y));
        }
    }
}
