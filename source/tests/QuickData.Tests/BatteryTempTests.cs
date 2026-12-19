using System;
using System.Linq;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class BatteryTempTrackerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void ZeroBeforeAnyRealReading_ShowsNothing()
        {
            var t = new BatteryTempTracker();
            for (int i = 0; i < 100; i++)
            {
                t.Update(T0.AddSeconds(i), 0);
            }

            Assert.IsTrue(double.IsNaN(t.ValueC), "no sensor looks like 0");
            Assert.IsFalse(t.ColdHeld);
        }

        [Test]
        public void ZeroAfterARealReading_IsShownAsZero_ThenAsColdAfter3s()
        {
            var t = new BatteryTempTracker();
            t.Update(T0, 4.0);
            Assert.AreEqual(4.0, t.ValueC, 1e-9);
            t.Update(T0.AddSeconds(1), 0);
            Assert.AreEqual(0.0, t.ValueC, 1e-9);
            Assert.IsFalse(t.ColdHeld, "0 for an instant is a real 0");
            t.Update(T0.AddSeconds(3.9), 0);
            Assert.IsFalse(t.ColdHeld, "2.9 s");
            t.Update(T0.AddSeconds(4.0), 0);
            Assert.IsTrue(t.ColdHeld, "3 s");
        }

        [Test]
        public void ARealReadingEndsTheHold()
        {
            var t = new BatteryTempTracker();
            t.Update(T0, 2.0);
            t.Update(T0.AddSeconds(1), 0);
            t.Update(T0.AddSeconds(10), 0);
            Assert.IsTrue(t.ColdHeld);
            t.Update(T0.AddSeconds(11), 1.0);
            Assert.IsFalse(t.ColdHeld);
            Assert.AreEqual(1.0, t.ValueC, 1e-9);
            t.Update(T0.AddSeconds(12), 0);
            t.Update(T0.AddSeconds(14), 0);
            Assert.IsFalse(t.ColdHeld, "the 3 s start again");
        }

        [Test]
        public void NegativeReading_IsKept()
        {
            var t = new BatteryTempTracker();
            t.Update(T0, -7.4);
            Assert.AreEqual(-7.4, t.ValueC, 1e-9);
            Assert.IsFalse(t.ColdHeld);
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(151.0)]
        [TestCase(-151.0)]
        public void NotATemperature_ShowsNothing(double raw)
        {
            var t = new BatteryTempTracker();
            t.Update(T0, 20);
            t.Update(T0.AddSeconds(1), raw);
            Assert.IsTrue(double.IsNaN(t.ValueC));
            Assert.IsFalse(t.ColdHeld);
        }

        [Test]
        public void LinkLoss_ShowsNothing_AndAZeroNeedsTheFullHoldAgain()
        {
            var t = new BatteryTempTracker();
            t.Update(T0, 3);
            t.Update(T0.AddSeconds(1), 0);
            t.Update(T0.AddSeconds(5), 0);
            Assert.IsTrue(t.ColdHeld);
            t.Pause();
            Assert.IsTrue(double.IsNaN(t.ValueC));
            Assert.IsFalse(t.ColdHeld);
            t.Update(T0.AddSeconds(20), 0);
            Assert.IsFalse(t.ColdHeld);
            t.Update(T0.AddSeconds(23), 0);
            Assert.IsTrue(t.ColdHeld);
        }

        [Test]
        public void Log_WhenTheReadingBecomesZero_OrChangesSign_OnceEach()
        {
            var t = new BatteryTempTracker();
            t.Update(T0, 0);
            Assert.IsNotNull(t.Note, "first 0");
            t.Update(T0.AddSeconds(1), 0);
            Assert.IsNull(t.Note, "still 0");
            t.Update(T0.AddSeconds(2), 5);
            Assert.IsNull(t.Note, "0 to plus is not a sign change we log");
            t.Update(T0.AddSeconds(3), 0);
            Assert.IsNotNull(t.Note, "became 0 again");
            t.Update(T0.AddSeconds(4), -2);
            Assert.IsNull(t.Note);
            t.Update(T0.AddSeconds(5), 2);
            Assert.IsNotNull(t.Note, "sign changed");
            t.Update(T0.AddSeconds(6), 3);
            Assert.IsNull(t.Note);
        }
    }

    [TestFixture]
    public class BatteryTempPresenterTests
    {
        private static TelemetrySnapshot Snap(double temp, bool held = false) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 1, 100, 49, 20, "Auto", "SYSID 1", 0, batteryTempC: temp, tempColdHeld: held);

        [TestCase(24.0, "24\u00B0", Tone.Normal)]
        [TestCase(10.0, "10\u00B0", Tone.Normal)]
        [TestCase(9.4, "9\u00B0", Tone.Cold)]
        [TestCase(9.5, "10\u00B0", Tone.Normal)]
        [TestCase(44.4, "44\u00B0", Tone.Normal)]
        [TestCase(45.0, "45\u00B0", Tone.Warning)]
        [TestCase(60.0, "60\u00B0", Tone.Warning)]
        [TestCase(60.5, "61\u00B0", Tone.Critical)]
        [TestCase(63.0, "63\u00B0", Tone.Critical)]
        [TestCase(-7.0, "\u22127\u00B0", Tone.Cold)]
        [TestCase(0.0, "0\u00B0", Tone.Cold)]
        public void TextAndColour(double temp, string text, Tone tone)
        {
            TempState t = TelemetryPresenter.Temperature(Snap(temp), live: true);
            Assert.AreEqual(text, t.Text);
            Assert.AreEqual(tone, t.Tone);
            Assert.IsTrue(t.Visible);
        }

        [Test]
        public void HeldZero_IsZeroOrColder_Cold()
        {
            TempState t = TelemetryPresenter.Temperature(Snap(0, held: true), live: true);
            Assert.AreEqual("\u22640\u00B0", t.Text);
            Assert.AreEqual(Tone.Cold, t.Tone);
            Assert.IsTrue(t.IsCold);
        }

        [Test]
        public void Unknown_ShowsNothing()
        {
            Assert.IsFalse(TelemetryPresenter.Temperature(Snap(double.NaN), live: true).Visible);
            Assert.IsFalse(TelemetryPresenter.Temperature(TelemetrySnapshot.Disconnected, live: true).Visible);
        }

        [Test]
        public void NotLive_IsGrey_AndColdIconStays()
        {
            Assert.AreEqual(Tone.Inactive, TelemetryPresenter.Temperature(Snap(52), live: false).Tone);
            Assert.AreEqual("24\u00B0", TelemetryPresenter.Temperature(Snap(24), live: false).Text);
        }

        [Test]
        public void ViewState_CarriesTheTemperature_AndATemperatureChangeIsADifferentPicture()
        {
            var p = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
            ViewState a = p.Build(Snap(24));
            ViewState b = p.Build(Snap(25));
            Assert.AreEqual("24\u00B0", a.Temp.Text);
            Assert.IsFalse(a.SameAs(b));
            Assert.IsTrue(a.SameAs(p.Build(Snap(24))));
            Box[]? dirty = Invalidation.Dirty(a, b, new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f));
            Assert.IsNotNull(dirty);
            Assert.AreEqual(1, dirty!.Length, "only the BATT row");
        }

        [Test]
        public void FlightTracking_ZeroWithoutARealReading_IsNotShown_AndALaterZeroIsCold()
        {
            var o = new QuickDataOptions();
            var tracking = new FlightTracking(o, (a, b, c, d) => true);
            DateTime now = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
            TelemetrySnapshot s = tracking.Update(now, Snap(0), LinkState.Ok);
            Assert.IsTrue(double.IsNaN(s.BatteryTempC));
            s = tracking.Update(now.AddSeconds(1), Snap(6), LinkState.Ok);
            Assert.AreEqual(6, s.BatteryTempC, 1e-9);
            s = tracking.Update(now.AddSeconds(2), Snap(0), LinkState.Ok);
            Assert.IsFalse(s.TempColdHeld);
            s = tracking.Update(now.AddSeconds(6), Snap(0), LinkState.Ok);
            Assert.IsTrue(s.TempColdHeld);
            s = tracking.Update(now.AddSeconds(7), Snap(0), LinkState.Disconnected);
            Assert.IsFalse(s.TempColdHeld);
        }
    }

    [TestFixture]
    public class ThemeOptionTests
    {
        [Test]
        public void MissingOrBlank_IsNull()
        {
            var store = new MemoryStore();
            Assert.IsNull(QuickDataOptions.Load(store).ThemeName);
            store.Write(QuickDataOptions.KeyTheme, "   ");
            Assert.IsNull(QuickDataOptions.Load(store).ThemeName);
        }

        [Test]
        public void SavedName_IsRead_AndOnlyThatKeyIsWritten()
        {
            var store = new MemoryStore();
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyTheme, "Graphite");
            Assert.AreEqual(1, store.Values.Count);
            Assert.AreEqual("Graphite", QuickDataOptions.Load(store).ThemeName);
        }

        [Test]
        public void ThemeKey_IsPrefixed()
        {
            Assert.IsTrue(QuickDataOptions.KeyTheme.StartsWith("QuickData_", StringComparison.Ordinal));
        }
    }
}
