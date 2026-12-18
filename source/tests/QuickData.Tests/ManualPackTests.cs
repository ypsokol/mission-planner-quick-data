using System;
using NUnit.Framework;
using QuickData.Core;

#pragma warning disable CA1707 // test names use underscores
namespace QuickData.Tests
{
    [TestFixture]
    public class ManualPackTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void ResetInFlight_RestartsTheCount()
        {
            var p = new BatteryPackTracker(10000, 57.0);
            p.Update(T0, 30000, 50.1, 180, armed: true);
            Assert.AreEqual(20000, p.PackUsedMah, 1e-9);
            Assert.IsTrue(p.ManualReset(30000));
            Assert.AreEqual(30000, p.BaselineMah, 1e-9);
            Assert.AreEqual(0, p.PackUsedMah, 1e-9);
            Assert.IsTrue(double.IsNaN(p.ReferenceV), "reference cleared");
            p.Update(T0.AddSeconds(60), 33000, 49.8, 185, armed: true);
            Assert.AreEqual(3000, p.PackUsedMah, 1e-9);
        }

        [Test]
        public void ResetInFlight_VoltageRecoveryAfterLanding_IsNotAnotherSwap()
        {
            var p = new BatteryPackTracker(0, 56.0);
            p.Update(T0, 20000, 49.0, 190, armed: true);  // sagging under load
            p.ManualReset(20000);
            DateTime t = T0;
            PackEvent seen = PackEvent.None;
            for (int i = 0; i < 300; i++)
            {
                t = t.AddMilliseconds(100);
                double volts = i < 100 ? 49.0 : 54.2; // landed, disarmed: the voltage recovers by 5 V
                PackEvent e = p.Update(t, 20100, volts, i < 100 ? 190 : 2, armed: i < 100);
                if (e == PackEvent.NewPack)
                {
                    seen = e;
                }
            }

            Assert.AreNotEqual(PackEvent.NewPack, seen, "the recovery is not taken as a new pack");
            Assert.AreEqual(20000, p.BaselineMah, 1e-9);
            Assert.AreEqual(54.2, p.ReferenceV, 1e-9, "the first resting voltage after the reset becomes the reference");
        }

        [Test]
        public void AfterAManualReset_AutomaticSwapDetectionStillWorks()
        {
            var p = new BatteryPackTracker(0, double.NaN);
            p.ManualReset(15000);
            DateTime t = T0;
            void Rest(double volts, double seconds, double used)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    t = t.AddMilliseconds(100);
                    p.Update(t, used, volts, 1, armed: false);
                }
            }

            Rest(52.0, 8, 25000);           // landed: reference 52.0 V
            Rest(58.5, 10, 25000);          // fresh pack fitted
            Assert.AreEqual(25000, p.BaselineMah, 1e-9, "detected as before");
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(-5.0)]
        public void UnknownCount_NothingChanges(double count)
        {
            var p = new BatteryPackTracker(12000, 55.0);
            Assert.IsFalse(p.CanReset(count));
            Assert.IsFalse(p.ManualReset(count));
            Assert.AreEqual(12000, p.BaselineMah, 1e-9);
            Assert.AreEqual(55.0, p.ReferenceV, 1e-9);
        }

        [Test]
        public void MissionPlannersInitialZero_WithASavedStart_IsNotAValidCount()
        {
            var p = new BatteryPackTracker(12000, 55.0);
            Assert.IsFalse(p.ManualReset(0), "0 before the first battery message is 'not known yet'");
            var fresh = new BatteryPackTracker();
            Assert.IsTrue(fresh.ManualReset(0), "without a saved start, 0 is a real count");
        }

        [Test]
        public void RebootDetection_StillWorksAfterAManualReset()
        {
            var p = new BatteryPackTracker();
            p.ManualReset(30000);
            PackEvent last = PackEvent.None;
            for (int i = 0; i <= 60; i++)
            {
                PackEvent e = p.Update(T0.AddMilliseconds(i * 100), 150, 57, 1, armed: false); // the count dropped: reboot
                if (e != PackEvent.None)
                {
                    last = e;
                }
            }

            Assert.AreEqual(PackEvent.CounterReset, last);
            Assert.AreEqual(0, p.BaselineMah, 1e-9);
        }
    }
}
