using System;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{

    [TestFixture]
    public class PerfMonitorTests
    {
        private const long Hz = 1_000_000; // 1 tick = 1 us

        [Test]
        public void FirstSummaryAfter30s_ThenEvery5Min()
        {
            var p = new PerfMonitor(Hz);
            Assert.IsNull(p.Poll(0));
            Assert.IsNull(p.Poll(29 * Hz));
            Assert.IsNotNull(p.Poll(30 * Hz));
            Assert.IsNull(p.Poll(30 * Hz + (299 * Hz)));
            Assert.IsNotNull(p.Poll(30 * Hz + (300 * Hz)));
        }

        [Test]
        public void SummaryHasAveragesMaxAndUiThreadShare()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            for (int i = 0; i < 300; i++)
            {
                p.AddUpdate(i == 7 ? 1500 : 15);   // one slow update: 1.50 ms
            }

            for (int i = 0; i < 100; i++)
            {
                p.AddPaint(i == 50 ? 900 : 100); // avg 0.108 ms, max 0.90 ms
            }

            string s = p.Poll(30 * Hz)!;
            StringAssertContains("300 updates avg 0.020 ms max 1.50 ms", s);
            StringAssertContains("100 repaints avg 0.108 ms max 0.90 ms", s);
            // (5.985 ms + 10.8 ms) / 30 s = 0.056 %
            StringAssertContains("UI-thread time 0.06 %", s);
        }

        [Test]
        public void CountersResetAfterEachSummary()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            p.AddPaint(1000);
            p.Poll(30 * Hz);
            string s = p.Poll(330 * Hz)!;
            StringAssertContains("0 repaints", s);
        }

        [Test]
        public void NegativeDurations_AreIgnored()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            p.AddPaint(-5);
            p.AddUpdate(-5);
            StringAssertContains("avg 0.000 ms", p.Poll(30 * Hz)!);
        }

        [Test]
        public void InvalidFrequency_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => new PerfMonitor(0));

        private static void StringAssertContains(string expected, string actual) =>
            Assert.IsTrue(actual.Contains(expected), $"'{actual}' should contain '{expected}'");
    }
}
