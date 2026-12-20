using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class SettingsMigrationTests
    {
        [Test]
        public void LegacyAutoSaved4Hz_UsesNew10HzDefault()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "4"); // written by 1.1.1, no version key
            Assert.AreEqual(10, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void Explicit4Hz_WithVersion_IsRespected()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "4");
            store.Write(QuickDataOptions.KeyVersion, "2");
            Assert.AreEqual(4, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void LegacyOtherRate_IsRespected()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "15");
            Assert.AreEqual(15, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void SaveWindowState_WritesOnlyWindowKeys()
        {
            var store = new MemoryStore();
            new QuickDataOptions { TopMost = false, Bounds = new PixelRect(1, 2, 300, 400), RefreshHz = 7, CurrentWarningA = 250, CurrentCriticalA = 300 }.SaveWindowState(store);
            Assert.AreEqual(3, store.Values.Count);
            Assert.AreEqual("false", store.Values[QuickDataOptions.KeyTopMost]);
            Assert.AreEqual("1,2,300,400", store.Values[QuickDataOptions.KeyBounds]);
            Assert.AreEqual("5", store.Values[QuickDataOptions.KeyVersion]);
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyRefresh));
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyCurrentWarning));
        }

        [TestCase(null, null, 25.0, 36.0)]
        [TestCase("20", "40", 20.0, 40.0)]
        [TestCase("30", "30", 25.0, 36.0)]     // yellow not below red: both defaults
        [TestCase("40", null, 25.0, 36.0)]     // 40 not below the default red: both defaults
        [TestCase("0", "500", 25.0, 36.0)]     // out of range 1..200: defaults
        [TestCase("abc", "x", 25.0, 36.0)]
        public void GroundSpeedLimits_ReadValidated_AndSaved(string? warn, string? crit, double expectedWarn, double expectedCrit)
        {
            var store = new MemoryStore();
            if (warn != null)
            {
                store.Write(QuickDataOptions.KeyGroundSpeedWarning, warn);
            }

            if (crit != null)
            {
                store.Write(QuickDataOptions.KeyGroundSpeedCritical, crit);
            }

            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(expectedWarn, o.GroundSpeedWarningMps, 1e-9);
            Assert.AreEqual(expectedCrit, o.GroundSpeedCriticalMps, 1e-9);
        }

        [TestCase(null, true)]
        [TestCase("2", true)]
        [TestCase(" 3 ", false)]   // 1.7.0 to 2.3.x: same compact layout
        [TestCase("4", true)]      // the 2.4.0 tile preview: another shape
        [TestCase("5", false)]
        [TestCase("6", false)]
        [TestCase("garbage", true)]
        public void BoundsFromOlderVersion_KeepOnlyPosition(string? version, bool older)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyBounds, "1600,100,260,476");
            if (version != null)
            {
                store.Write(QuickDataOptions.KeyVersion, version);
            }

            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(new PixelRect(1600, 100, 260, 476), o.Bounds);
            Assert.AreEqual(older, o.BoundsFromOlderLayout);
        }

        [Test]
        public void NoSavedBounds_NothingToMigrate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyVersion, "2");
            Assert.IsFalse(QuickDataOptions.Load(store).BoundsFromOlderLayout);
        }

        [Test]
        public void UserEditedThresholds_SurviveWindowSave()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCurrentWarning, "260");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            QuickDataOptions o = QuickDataOptions.Load(store);
            o.TopMost = false;
            o.SaveWindowState(store);
            QuickDataOptions r = QuickDataOptions.Load(store);
            Assert.AreEqual(260.0, r.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, r.CurrentCriticalA, 1e-9);
            Assert.IsFalse(r.TopMost);
        }
    }
}
