using System;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class CombinedCurrentTests
    {
        [TestCase(200.0, double.NaN, 200.0)]
        [TestCase(200.0, 150.0, 200.0)]
        [TestCase(327.67, 410.0, 410.0)]
        [TestCase(300.0, 300.0, 300.0)]
        [TestCase(double.NaN, 300.0, 300.0)]
        [TestCase(200.0, -5.0, 200.0)]
        [TestCase(double.PositiveInfinity, 100.0, 100.0)]
        public void HigherOfBatteryAndEscs(double battery, double esc, double expected)
        {
            Assert.AreEqual(expected, TelemetryPresenter.CombinedCurrent(battery, esc), 1e-9);
        }

        [Test]
        public void BothUnknown_Unknown()
        {
            Assert.IsTrue(double.IsNaN(TelemetryPresenter.CombinedCurrent(double.NaN, double.NaN)));
            Assert.IsTrue(double.IsNaN(TelemetryPresenter.CombinedCurrent(double.NaN, double.PositiveInfinity)));
        }
    }

    [TestFixture]
    public class EscCurrentTotalTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void LiveValues_PassThrough()
        {
            var e = new EscCurrentTotal();
            for (int i = 0; i < 100; i++)
            {
                double a = 350 + (i % 7);
                Assert.AreEqual(a, e.Update(T0.AddSeconds(i * 0.1), a), 1e-9);
            }
        }

        [Test]
        public void SlowEscMessages_StillLive()
        {
            // Mission Planner updates the value only when an ESC message arrives (here once a second).
            var e = new EscCurrentTotal();
            for (int i = 0; i < 100; i++)
            {
                double a = 350 + (i / 10);
                Assert.IsFalse(double.IsNaN(e.Update(T0.AddSeconds(i * 0.1), a)), "at " + i);
            }
        }

        [Test]
        public void FrozenTotal_IgnoredAfterThreeSeconds_UntilItMovesAgain()
        {
            var e = new EscCurrentTotal();
            e.Update(T0, 400);
            Assert.AreEqual(400, e.Update(T0.AddSeconds(2.9), 400), 1e-9, "still believed");
            Assert.IsTrue(double.IsNaN(e.Update(T0.AddSeconds(3.0), 400)), "ESC telemetry stopped: old value not used");
            Assert.IsTrue(double.IsNaN(e.Update(T0.AddSeconds(10), 400)));
            Assert.AreEqual(380, e.Update(T0.AddSeconds(10.1), 380), 1e-9, "moving again");
        }

        [Test]
        public void Implausible_Unknown_AndReset()
        {
            var e = new EscCurrentTotal();
            Assert.IsTrue(double.IsNaN(e.Update(T0, double.NaN)));
            Assert.IsTrue(double.IsNaN(e.Update(T0, -1)));
            Assert.IsTrue(double.IsNaN(e.Update(T0, 5000)));
            Assert.IsTrue(double.IsNaN(e.Update(T0, double.PositiveInfinity)));
            Assert.AreEqual(10, e.Update(T0.AddSeconds(1), 10), 1e-9);
            e.Reset();
            Assert.AreEqual(10, e.Update(T0.AddSeconds(9), 10), 1e-9, "after a reset the same value counts as new");
            Assert.AreEqual(10, e.Update(T0.AddSeconds(5), 10), 1e-9, "clock went back: counts as new");
        }
    }

    [TestFixture]
    public class SnapshotCurrentTests
    {
        [Test]
        public void CombinedCurrent_SetByTheWindowCopy_EscTotalKeptInEveryCopy()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 10, 100, 50, 327.67, "Loiter", "COM5", 0,
                escCurrentA: 410);
            TelemetrySnapshot w = s.With(410, 1000, 300, 0.5, GpsAlert.None, null, null);
            Assert.AreEqual(410, w.CurrentA, 1e-9);
            Assert.AreEqual(410, w.EscCurrentA, 1e-9);
            Assert.AreEqual(410, w.WithUsedMah(2).CurrentA, 1e-9);
            Assert.AreEqual(410, w.WithGps(GpsQuality.Unknown).EscCurrentA, 1e-9);
            Assert.AreEqual(410, w.With(1000, 300).EscCurrentA, 1e-9);
            Assert.AreEqual(327.67, s.With(1000, 300).CurrentA, 1e-9, "the short copy keeps the current as it is");
        }
    }
}
