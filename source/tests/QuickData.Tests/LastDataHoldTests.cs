using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class LastDataHoldTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        private static TelemetrySnapshot Live(double alt, double ageS = 0.2) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(ageS), alt, 5, 100, 50, 10, "Loiter", "SYSID 1", 0);

        [Test]
        public void Empty_UntilFirstData()
        {
            var h = new LastDataHold();
            h.Observe(TelemetrySnapshot.Disconnected, LinkState.Disconnected, T0);
            h.Observe(new TelemetrySnapshot(true, null, 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Disconnected, T0); // no packet yet
            Assert.IsNull(h.Last);
        }

        [Test]
        public void KeepsLatestData_AndCountsFromItsPacketTime()
        {
            var h = new LastDataHold();
            h.Observe(Live(10), LinkState.Ok, T0);
            h.Observe(Live(20, 0.5), LinkState.Ok, T0.AddSeconds(1));
            h.Observe(TelemetrySnapshot.Disconnected, LinkState.Disconnected, T0.AddSeconds(40));
            Assert.AreEqual(20, h.Last!.AltitudeM, 1e-9);
            Assert.AreEqual(39.5, h.Since(T0.AddSeconds(40)).TotalSeconds, 1e-6);
        }

        [Test]
        public void StaleData_IsKeptToo()
        {
            var h = new LastDataHold();
            h.Observe(Live(30, 8), LinkState.Stale, T0);
            Assert.AreEqual(30, h.Last!.AltitudeM, 1e-9);
            Assert.AreEqual(8, h.Since(T0).TotalSeconds, 1e-6);
        }

        [Test]
        public void ClockGoingBack_NeverNegative()
        {
            var h = new LastDataHold();
            h.Observe(Live(10), LinkState.Ok, T0);
            Assert.AreEqual(TimeSpan.Zero, h.Since(T0.AddHours(-1)));
        }

        [Test]
        public void Null_Throws() =>
            Assert.Throws<ArgumentNullException>(() => new LastDataHold().Observe(null!, LinkState.Ok, T0));

        [Test]
        public void ImpossibleAges_AreIgnored_NotThrown()
        {
            var h = new LastDataHold();
            h.Observe(new TelemetrySnapshot(true, TimeSpan.MaxValue, 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Stale, T0);
            h.Observe(new TelemetrySnapshot(true, TimeSpan.FromSeconds(-5), 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Ok, T0);
            h.Observe(Live(10), LinkState.Ok, DateTime.MinValue);
            Assert.IsNull(h.Last);
        }
    }
}
