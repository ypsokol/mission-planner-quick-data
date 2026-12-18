using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class QuickDataOptionsTests
    {
        [Test]
        public void EmptyStore_GivesDefaults()
        {
            QuickDataOptions o = QuickDataOptions.Load(new MemoryStore());
            Assert.AreEqual(47.9, o.BatteryCriticalV, 1e-9);
            Assert.AreEqual(49.0, o.BatteryWarningV, 1e-9);
            Assert.AreEqual(3.0, o.StaleSeconds, 1e-9);
            Assert.AreEqual(10, o.RefreshHz);
            Assert.IsTrue(o.TopMost);
            Assert.IsNull(o.Bounds);
        }

        [Test]
        public void RoundTrip()
        {
            // As a person would type them into settings.ini (the window writes only its own state).
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyVersion, "5");
            store.Write(QuickDataOptions.KeyCritical, "22.1");
            store.Write(QuickDataOptions.KeyWarning, "23.4");
            store.Write(QuickDataOptions.KeyStale, "5");
            store.Write(QuickDataOptions.KeyRefresh, "7");
            new QuickDataOptions { TopMost = false, Bounds = new PixelRect(-1500, 120, 300, 480) }.SaveWindowState(store);
            QuickDataOptions r = QuickDataOptions.Load(store);

            Assert.AreEqual(22.1, r.BatteryCriticalV, 1e-12);
            Assert.AreEqual(23.4, r.BatteryWarningV, 1e-12);
            Assert.AreEqual(5.0, r.StaleSeconds, 1e-12);
            Assert.AreEqual(7, r.RefreshHz);
            Assert.IsFalse(r.TopMost);
            Assert.AreEqual(new PixelRect(-1500, 120, 300, 480), r.Bounds);
        }

        [Test]
        public void Saved_UsesInvariantCulture()
        {
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("uk-UA"); // decimal comma
                var store = new MemoryStore();
                new QuickDataOptions { PackReferenceV = 54.25, PackExtraMah = 12.5 }.SavePackState(store);
                Assert.AreEqual("54.25", store.Values[QuickDataOptions.KeyPackReference]);
                Assert.AreEqual("12.5", store.Values[QuickDataOptions.KeyPackExtra]);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [TestCase("abc")]
        [TestCase("NaN")]
        [TestCase("47,5")]
        [TestCase("-3")]
        [TestCase("99999")]
        [TestCase("")]
        public void InvalidVoltage_FallsBackToDefault(string text)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCritical, text);
            Assert.AreEqual(47.9, QuickDataOptions.Load(store).BatteryCriticalV, 1e-9);
        }

        [TestCase("49", "47.9")]
        [TestCase("50", "49")]
        public void CriticalNotBelowWarning_BothFallBack(string crit, string warn)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCritical, crit);
            store.Write(QuickDataOptions.KeyWarning, warn);
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(47.9, o.BatteryCriticalV, 1e-9);
            Assert.AreEqual(49.0, o.BatteryWarningV, 1e-9);
        }

        [TestCase("0", 10)]
        [TestCase("1", 1)]
        [TestCase("20", 20)]
        [TestCase("21", 10)]
        [TestCase("x", 10)]
        public void RefreshHz_IsRangeChecked(string text, int expected)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, text);
            Assert.AreEqual(expected, QuickDataOptions.Load(store).RefreshHz);
        }

        [TestCase("maybe", true)]
        [TestCase("False", false)]
        [TestCase(" true ", true)]
        public void TopMost_Parsing(string text, bool expected)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyTopMost, text);
            Assert.AreEqual(expected, QuickDataOptions.Load(store).TopMost);
        }

        [TestCase("10,20,300,400", true)]
        [TestCase(" -1920 , 0 , 260 , 410 ", true)]
        [TestCase("10,20,300", false)]
        [TestCase("10,20,300,400,5", false)]
        [TestCase("a,b,c,d", false)]
        [TestCase("0,0,10,10", false)]
        [TestCase("0,0,20000,400", false)]
        [TestCase("", false)]
        [TestCase("   ", false)]
        public void ParseBounds(string? text, bool valid)
        {
            Assert.AreEqual(valid, QuickDataOptions.ParseBounds(text).HasValue);
        }

        [Test]
        public void ParseBounds_Null() => Assert.IsNull(QuickDataOptions.ParseBounds(null));

        [Test]
        public void NullStore_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => QuickDataOptions.Load(null!));
            Assert.Throws<ArgumentNullException>(() => new QuickDataOptions().SaveWindowState(null!));
            Assert.Throws<ArgumentNullException>(() => new QuickDataOptions().SavePackState(null!));
        }
    }
}
