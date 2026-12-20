using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class BatteryPackTrackerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        /// <summary>Feeds samples at 10 Hz for the given seconds; returns the events seen.</summary>
        private static List<PackEvent> Run(BatteryPackTracker t, ref DateTime now, double seconds, double mah, double volts, double amps, bool? armed = false)
        {
            var events = new List<PackEvent>();
            for (int i = 0; i < seconds * 10; i++)
            {
                PackEvent e = t.Update(now, mah, volts, amps, armed);
                if (e != PackEvent.None)
                {
                    events.Add(e);
                }

                now = now.AddMilliseconds(100);
            }

            return events;
        }

        [Test]
        public void FreshStart_CountsFromFlightControllerBoot()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 1, 2500, 58.5, 2);
            Assert.AreEqual(2500, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void OnePackAtATime_HotSwap_RestartsTheCount()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 1000, 58.6, 2);                 // ready on the ground
            Assert.AreEqual(58.6, t.ReferenceV, 1e-9);
            Run(t, ref now, 600, 60000, 52.0, 200, true);       // flying: never compared
            Run(t, ref now, 30, 61000, 49.8, 3);                // landed, disarmed, rested
            Run(t, ref now, 60, 61010, 50.9, 3);                // relaxation +1.1 V: not a swap
            Assert.AreEqual(1000 - 1000 + 0, t.BaselineMah, 1e-9);
            Assert.AreEqual(61010, t.PackUsedMah, 1e-9);

            Run(t, ref now, 20, 61020, 49.8, 2);                // pack A out: B alone
            List<PackEvent> e1 = Run(t, ref now, 20, 61030, 54.0, 2);   // fresh A' in parallel with old B
            Assert.Contains(PackEvent.NewPack, e1);
            Assert.AreEqual(61030, t.BaselineMah, 1e-9);
            List<PackEvent> e2 = Run(t, ref now, 20, 61040, 58.7, 2);   // old B out: A' alone
            Assert.Contains(PackEvent.NewPack, e2);
            Run(t, ref now, 20, 61050, 58.7, 2);                // fresh B' in
            Assert.AreEqual(10, t.PackUsedMah, 1e-9, "count restarted for the new packs");
        }

        [Test]
        public void ShortGlitch_IsNotASwap()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2);
            Assert.IsEmpty(Run(t, ref now, 2.5, 5000, 54.0, 2).FindAll(e => e == PackEvent.NewPack), "under 3 s");
            Run(t, ref now, 5, 5000, 50.0, 2);
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
        }

        [Test]
        public void UnderLoadOrArmed_NothingIsCompared()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2);
            Run(t, ref now, 30, 5100, 58.0, 2, true);   // armed
            Run(t, ref now, 30, 5200, 58.0, 40);        // high current
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
        }

        [Test]
        public void ArmedUnknown_CurrentAloneDecidesRest()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2, null);
            Assert.Contains(PackEvent.NewPack, Run(t, ref now, 10, 5010, 58.0, 2, null));
        }

        [Test]
        public void RestNeedsFiveSeconds()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 4.5, 5000, 50.0, 2);
            Assert.IsTrue(double.IsNaN(t.ReferenceV));
            Run(t, ref now, 1, 5000, 50.0, 2);
            Assert.AreEqual(50.0, t.ReferenceV, 1e-9);
        }

        [Test]
        public void Reboot_CountFollowsFlightControllerFromZero()
        {
            var t = new BatteryPackTracker(40000, 50);
            DateTime now = T0;
            Run(t, ref now, 3, 120, 58.6, 2);
            Assert.AreEqual(40000, t.BaselineMah, 1e-9, "not yet: must stay back for 5 s");
            Assert.Contains(PackEvent.CounterReset, Run(t, ref now, 3, 125, 58.6, 2));
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
            Assert.AreEqual(125, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void MissionPlannerInitialZero_IsUnknown_NotAReboot()
        {
            var t = new BatteryPackTracker(40000, 50);
            DateTime now = T0;
            Run(t, ref now, 30, 0, 50.0, 2);
            Assert.AreEqual(40000, t.BaselineMah, 1e-9);
            Assert.IsTrue(double.IsNaN(t.PackUsedMah));
            Assert.IsTrue(double.IsNaN(t.PackShare(0)));
            Run(t, ref now, 1, 41234, 50.0, 2);
            Assert.AreEqual(1234, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void SavedState_IsRestored_AndSwapStillDetected()
        {
            var t = new BatteryPackTracker(30000, 49.5);
            DateTime now = T0;
            Run(t, ref now, 10, 31000, 49.6, 2);
            Assert.AreEqual(1000, t.PackUsedMah, 1e-9);
            Assert.Contains(PackEvent.NewPack, Run(t, ref now, 10, 31005, 58.6, 2), "window was closed during the swap");
        }

        [Test]
        public void LowerReference_IsSavedOnlyInHalfVoltSteps()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Assert.Contains(PackEvent.ReferenceChanged, Run(t, ref now, 6, 1000, 55.0, 2));
            Assert.IsEmpty(Run(t, ref now, 5, 1000, 54.8, 2));
            Assert.Contains(PackEvent.ReferenceChanged, Run(t, ref now, 5, 1000, 54.4, 2));
            Assert.AreEqual(54.4, t.ReferenceV, 1e-9);
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void UnknownCount_ShowsUnknown(double mah)
        {
            var t = new BatteryPackTracker();
            Assert.AreEqual(PackEvent.None, t.Update(T0, mah, 50, 2, false));
            Assert.IsTrue(double.IsNaN(t.PackUsedMah));
        }

        [Test]
        public void InvalidSavedState_IsIgnored()
        {
            var t = new BatteryPackTracker(-5, -1);
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
            Assert.IsTrue(double.IsNaN(t.ReferenceV));
        }

        [Test]
        public void PackState_RoundTripsThroughSettings_AndNothingElseIsWritten()
        {
            var store = new MemoryStore();
            new QuickDataOptions { PackBaselineMah = 61030, PackReferenceV = 54.25, PackExtraMah = 512.5 }.SavePackState(store);
            Assert.AreEqual(3, store.Values.Count, "baseline, resting voltage, extra-load charge");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(61030, o.PackBaselineMah, 1e-9);
            Assert.AreEqual(54.25, o.PackReferenceV, 1e-9);
            Assert.AreEqual(512.5, o.PackExtraMah, 1e-9);
        }

        [Test]
        public void RemainThresholds_LoadAndValidate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRemainWarning, "40");
            store.Write(QuickDataOptions.KeyRemainCritical, "25");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(40, o.RemainWarningPct, 1e-9);
            Assert.AreEqual(25, o.RemainCriticalPct, 1e-9);
            store.Write(QuickDataOptions.KeyRemainCritical, "60"); // not below warning: defaults
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(30, o.RemainWarningPct, 1e-9);
            Assert.AreEqual(20, o.RemainCriticalPct, 1e-9);
        }
    }
}
