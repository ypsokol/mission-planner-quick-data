using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class ManualReturnTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 13, 0, 0, DateTimeKind.Utc);

        private static ClosingSpeed Feed(double startM, double mps, double seconds, double hz = 10, ClosingSpeed? c = null, Func<int, double>? jitter = null)
        {
            c ??= new ClosingSpeed();
            int n = (int)(seconds * hz);
            for (int i = 0; i <= n; i++)
            {
                c.Update(T0.AddSeconds(i / hz), startM - (mps * i / hz) + (jitter?.Invoke(i) ?? 0));
            }

            return c;
        }

        [Test]
        public void Approaching_GivesClosingSpeed()
        {
            Assert.AreEqual(13.8, Feed(3000, 13.8, 5).Mps, 1e-6);
        }

        [Test]
        public void FlyingAway_IsNegative_NoEta()
        {
            ClosingSpeed c = Feed(1000, -10, 5);
            Assert.AreEqual(-10, c.Mps, 1e-6);
            Assert.IsTrue(double.IsNaN(ClosingSpeed.EtaSeconds(1000, c.Mps)));
        }

        [Test]
        public void GpsJitter_IsSmoothed()
        {
            var rnd = new Random(4);
            ClosingSpeed c = Feed(3000, 12, 10, 10, null, i => (rnd.NextDouble() - 0.5) * 2.0); // ±1 m noise
            Assert.AreEqual(12, c.Mps, 1.0, "within 1 m/s despite ±1 m position noise");
        }

        [Test]
        public void NeedsTwoSeconds()
        {
            Assert.IsTrue(double.IsNaN(Feed(3000, 13.8, 1.8).Mps));
            Assert.IsFalse(double.IsNaN(Feed(3000, 13.8, 2.1).Mps));
        }

        [Test]
        public void Jump_ClockBack_Gap_UnknownDistance_AllStartOver()
        {
            ClosingSpeed c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(5.1), 100);              // 2900 m in 0.1 s: home moved / glitch
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(-10), 2900);             // clock back
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(30), 2500);              // 25 s gap
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(5.1), double.NaN);       // distance unknown
            Assert.IsTrue(double.IsNaN(c.Mps));
        }

        [Test]
        public void SameInstantTwice_IsIgnored()
        {
            ClosingSpeed c = Feed(3000, 13.8, 5);
            double before = c.Mps;
            c.Update(T0.AddSeconds(5), 0); // duplicate timestamp with a wild value
            Assert.AreEqual(before, c.Mps, 1e-9);
        }

        [Test]
        public void HighRate_FixedMemory_StillCorrect()
        {
            ClosingSpeed c = Feed(5000, 10, 60, 50); // 50 Hz for a minute: more samples than the buffer holds
            Assert.AreEqual(10, c.Mps, 1e-6);
        }

        [TestCase(3000.0, 13.8, 217.39)]
        [TestCase(3000.0, 0.99, double.NaN)]  // not heading home
        [TestCase(3000.0, double.NaN, double.NaN)]
        [TestCase(double.NaN, 13.8, double.NaN)]
        [TestCase(-1.0, 13.8, double.NaN)]
        [TestCase(3000.0, double.PositiveInfinity, double.NaN)]
        [TestCase(0.0, 5.0, 0.0)]
        public void Eta(double dist, double mps, double expected)
        {
            double eta = ClosingSpeed.EtaSeconds(dist, mps);
            if (double.IsNaN(expected))
            {
                Assert.IsTrue(double.IsNaN(eta));
            }
            else
            {
                Assert.AreEqual(expected, eta, 0.01);
            }
        }

        // --- presenter ---

        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static VehicleParams Cap() => new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000 });

        private static TelemetrySnapshot S(double used, double avg, double dist, double closing, double fix = 3, double age = 0.1) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), 61.2, 13.9, dist, 49.2, avg, "AltHold", "SYSID 1", 0, 0, used, double.NaN, true, fix, Cap(), avg, closing);

        [Test]
        public void ManualReturn_ShowsEta_ColouredByManualMargin()
        {
            DisplayField f = P.Build(S(26815, 195.1, 3000.2, 13.8)).Field(FieldId.ManualEta);
            Assert.AreEqual("3:37", f.Value);
            Assert.AreEqual("Manual ETA", f.Header);
            // time left ≈ 11:23, minus 3:37 ≈ 7:46 → under 10 min → yellow
            Assert.AreEqual(Tone.Warning, f.Tone);
        }

        [Test]
        public void ManualEta_Red_WhenManualMarginUnder5Min()
        {
            Assert.AreEqual(Tone.Critical, P.Build(S(55000, 200, 3000, 6)).Field(FieldId.ManualEta).Tone);
        }

        [Test]
        public void ManualEta_White_WhenTimeLeftNotKnownYet()
        {
            DisplayField f = P.Build(S(1000, double.NaN, 500, 10)).Field(FieldId.ManualEta);
            Assert.AreEqual("0:50", f.Value);
            Assert.AreEqual(Tone.Normal, f.Tone);
        }

        [TestCase(0.5)]
        [TestCase(-8.0)]
        [TestCase(double.NaN)]
        public void NotHeadingHome_Dashes(double closing)
        {
            DisplayField f = P.Build(S(20000, 200, 3000, closing)).Field(FieldId.ManualEta);
            Assert.AreEqual("--", f.Value);
            Assert.AreEqual(Tone.Inactive, f.Tone);
        }

        [TestCase(0.0)]
        [TestCase(1.0)]
        [TestCase(2.0)]
        public void BelowA3DFix_HomeValuesStayButGoGrey_FooterUnchanged(double fix)
        {
            ViewState v = P.Build(S(26815, 195.1, 3000.2, 13.8, fix));
            Assert.AreEqual("3000.20", v.Field(FieldId.DistanceToHome).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.DistanceToHome).Tone);
            Assert.AreEqual("3:37", v.Field(FieldId.ManualEta).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.ManualEta).Tone);
            Assert.AreNotEqual(Tone.Inactive, v.Field(FieldId.TimeLeft).Tone, "time left needs no GPS: stays live");
            Assert.AreNotEqual(Tone.Inactive, v.Field(FieldId.RemainingPercent).Tone);
            Assert.AreEqual("10 Hz", v.FooterRight, "GPS state is shown in the GPS strip only");
            Assert.AreEqual(Tone.Critical == v.Field(FieldId.GpsFix).Tone || Tone.Warning == v.Field(FieldId.GpsFix).Tone, true);
        }

        [TestCase(3.0)]
        [TestCase(6.0)]
        [TestCase(double.NaN)] // fix not known (older Mission Planner): never greyed on a guess
        public void With3DFixOrUnknown_Normal(double fix)
        {
            ViewState v = P.Build(S(26815, 195.1, 3000.2, 13.8, fix));
            Assert.AreEqual(Tone.Normal, v.Field(FieldId.DistanceToHome).Tone);
            Assert.AreEqual(Tone.Warning, v.Field(FieldId.ManualEta).Tone);
            Assert.AreEqual("10 Hz", v.FooterRight);
        }

        [Test]
        public void Held_AllGrey_EtaKept()
        {
            ViewState v = P.BuildHeld(S(26815, 195.1, 3000.2, 13.8), TimeSpan.FromSeconds(40), LinkState.Disconnected);
            Assert.AreEqual("3:37", v.Field(FieldId.ManualEta).Value);
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.ManualEta).Tone);
        }
    }
}
