using System;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class FlightTrackingTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        private static FlightTracking Tracking(QuickDataOptions o) => new FlightTracking(o, (h0, v0, h1, v1) => true);

        private static TelemetrySnapshot Live(double usedMah, double amps = 50, bool armed = false) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 0, 100, 48, amps, "Loiter", "SYSID 1", 0,
                usedMah: usedMah, capacityMah: 100000, armed: armed);

        [Test]
        public void CountGoesBack_ReportsCounterResetOnce_AndRestartsTheExtraCount()
        {
            var o = new QuickDataOptions { PackBaselineMah = 5000, PackExtraMah = 400, ExtraLoadW = 0 };
            FlightTracking t = Tracking(o);
            int resets = 0;
            for (int i = 0; i <= 80; i++) // 8 s at 10 Hz of a count below the starting point (a reboot)
            {
                t.Update(T0.AddSeconds(i * 0.1), Live(100), LinkState.Ok);
                if (t.PackEvent == PackEvent.CounterReset)
                {
                    resets++;
                }
            }

            Assert.AreEqual(1, resets);
            Assert.AreEqual(0, t.Pack.BaselineMah, 1e-9);
            Assert.AreEqual(0, t.Extra.Mah, 1e-9, "the extra count restarts with the pack");
        }

        [Test]
        public void ExtraLoadOn_SaveDueOnceAMinute_OffNever()
        {
            foreach (double watts in new[] { 50.0, 0.0 })
            {
                FlightTracking t = Tracking(new QuickDataOptions { ExtraLoadW = watts });
                int saves = 0;
                for (int i = 0; i <= 125; i++) // just over two minutes, one read a second
                {
                    t.Update(T0.AddSeconds(i), Live(1000), LinkState.Ok);
                    saves += t.SaveDue ? 1 : 0;
                }

                Assert.AreEqual(watts > 0 ? 2 : 0, saves, watts + " W");
            }
        }

        [Test]
        public void ZeroCount_AllowsNewPackAfter3s_LinkLossForgetsIt()
        {
            FlightTracking t = Tracking(new QuickDataOptions { PackBaselineMah = 5000 });
            Assert.IsFalse(t.ManualNewPack(T0), "no live count yet");
            for (int i = 0; i <= 40; i++)
            {
                t.Update(T0.AddSeconds(i * 0.1), Live(0), LinkState.Ok);
            }

            Assert.IsTrue(t.CanResetPack(T0.AddSeconds(4)), "a count of exactly 0 for over 3 s is real");
            t.Update(T0.AddSeconds(4.1), Live(0), LinkState.Disconnected);
            Assert.IsFalse(t.CanResetPack(T0.AddSeconds(4.1)), "forgotten after a link loss");
        }

        [Test]
        public void Stale_KeepsTheLastCombinedCurrent_DisconnectedClearsTheAverages()
        {
            FlightTracking t = Tracking(new QuickDataOptions());
            var withEsc = new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 0, 100, 48, 327.67, "Loiter", "SYSID 1", 0,
                usedMah: 1000, capacityMah: 100000, escCurrentA: 410);
            Assert.AreEqual(410, t.Update(T0, withEsc, LinkState.Ok).CurrentA, 1e-9, "ESC total above the battery's 327 A cap");
            Assert.AreEqual(410, t.Update(T0.AddSeconds(4), withEsc, LinkState.Stale).CurrentA, 1e-9, "held while stale");
            Assert.IsTrue(t.AverageCurrentA.HasValue);
            t.Update(T0.AddSeconds(40), withEsc, LinkState.Disconnected);
            Assert.IsFalse(t.AverageCurrentA.HasValue, "never coloured by data from before a link loss");
        }
    }
}
