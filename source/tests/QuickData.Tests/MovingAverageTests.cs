using System;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class MovingAverageTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Empty_IsNull() => Assert.IsNull(new MovingAverage(TimeSpan.FromSeconds(3)).Value);

        [Test]
        public void SingleSample_IsThatSample()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 200);
            Assert.AreEqual(200.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void ShortSpike_DoesNotReachRed()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 40; i++)
            {
                double amps = i >= 20 && i < 24 ? 420 : 200; // 1 s punch-out to 420 A at 4 Hz
                a.Add(T0.AddMilliseconds(250 * i), amps);
                Assert.IsTrue(a.Value!.Value < QuickDataOptions.DefaultCurrentCriticalA, $"t={i * 0.25}s avg={a.Value}");
            }
        }

        [Test]
        public void SustainedOverload_TurnsRedWithinWindow()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 20; i++)
            {
                a.Add(T0.AddMilliseconds(250 * i), 200);
            }

            int steps = 0;
            while (a.Value!.Value < QuickDataOptions.DefaultCurrentCriticalA)
            {
                steps++;
                a.Add(T0.AddMilliseconds(250 * (20 + steps)), 360);
            }

            Assert.IsTrue(steps * 0.25 <= 3.0, $"red after {steps * 0.25} s");
        }

        [Test]
        public void OldSamples_Expire()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 1000);
            a.Add(T0.AddSeconds(3.5), 100);
            Assert.AreEqual(100.0, a.Value!.Value, 1e-9);
            Assert.AreEqual(1, a.Count);
        }

        [Test]
        public void ZeroWindow_IsInstant()
        {
            var a = new MovingAverage(TimeSpan.Zero);
            a.Add(T0, 100);
            a.Add(T0.AddMilliseconds(250), 300);
            Assert.AreEqual(300.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void NaN_IsIgnored_AndResetClears()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 100);
            a.Add(T0.AddMilliseconds(250), double.NaN);
            Assert.AreEqual(100.0, a.Value!.Value, 1e-9);
            a.Reset();
            Assert.IsNull(a.Value);
        }

        [Test]
        public void ClockGoingBackwards_Resets()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 100);
            a.Add(T0.AddSeconds(-10), 300);
            Assert.AreEqual(300.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void LongRun_NoDrift()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 100000; i++)
            {
                a.Add(T0.AddMilliseconds(250 * i), 0.1 * (i % 7));
            }

            for (int i = 100000; i < 100012; i++)
            {
                a.Add(T0.AddMilliseconds(250 * i), 5.0);
            }

            Assert.AreEqual(5.0, a.Value!.Value, 1e-6);
        }

        [Test]
        public void NegativeWindow_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => new MovingAverage(TimeSpan.FromSeconds(-1)));
    }
}
