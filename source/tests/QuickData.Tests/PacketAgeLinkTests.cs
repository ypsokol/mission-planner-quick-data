using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class PacketAgeLinkTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void UnsetTimestamp_HasNoAge() => Assert.IsNull(PacketAgeLink.Age(DateTime.MinValue, Now));

        [Test]
        public void NormalAge() => Assert.AreEqual(1.5, PacketAgeLink.Age(Now.AddSeconds(-1.5), Now)!.Value.TotalSeconds, 1e-9);

        [Test]
        public void FutureTimestamp_IsZero() => Assert.AreEqual(0.0, PacketAgeLink.Age(Now.AddSeconds(5), Now)!.Value.TotalSeconds, 1e-9);

        [TestCase(0.0, true)]
        [TestCase(3.5, true)]
        [TestCase(30.0, true)]
        [TestCase(30.1, false)]
        [TestCase(600.0, false)]
        public void ConnectedWithin30s(double seconds, bool expected) =>
            Assert.AreEqual(expected, PacketAgeLink.IsConnected(TimeSpan.FromSeconds(seconds)));

        [Test]
        public void NoAge_IsNotConnected() => Assert.IsFalse(PacketAgeLink.IsConnected(null));
    }
}
