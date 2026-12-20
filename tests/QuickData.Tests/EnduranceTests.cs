using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class EnduranceTests
    {
        // The user's copter.param values.
        private static VehicleParams Mine(Action<Dictionary<string, double>>? change = null)
        {
            var d = new Dictionary<string, double>
            {
                ["BATT_CAPACITY"] = 64000,
                ["RTL_ALT"] = 12000,
                ["RTL_ALT_FINAL"] = 0,
                ["RTL_CLIMB_MIN"] = 0,
                ["RTL_SPEED"] = 0,
                ["RTL_LOIT_TIME"] = 5000,
                ["WPNAV_SPEED"] = 1400,
                ["WPNAV_SPEED_DN"] = 190,
                ["LAND_SPEED"] = 70,
                ["LAND_SPEED_HIGH"] = 0,
                ["LAND_ALT_LOW"] = 1000,
            };
            change?.Invoke(d);
            return new VehicleParams(d);
        }

        [Test]
        public void VehicleParams_IsACopy_SourceChangesDoNotLeakIn()
        {
            var d = new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000, ["RTL_ALT"] = double.NaN };
            var p = new VehicleParams(d);
            d["BATT_CAPACITY"] = 1;
            Assert.AreEqual(64000, p.CapacityMah, 1e-9);
            Assert.IsTrue(double.IsNaN(p["RTL_ALT"]));
            Assert.AreEqual(1, p.Count);
            Assert.IsTrue(double.IsNaN(new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 0 }).CapacityMah));
        }

        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

        [Test]
        public void FlightCurrent_NeedsThirtySecondsArmed_ThenSixtySecondAverage()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 290; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            Assert.IsTrue(double.IsNaN(f.AverageA), "29 s armed: not yet");
            for (int i = 0; i < 20; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            Assert.AreEqual(200, f.AverageA, 1e-9);
            for (int i = 0; i < 600; i++) { f.Update(now, 100, true); now = now.AddMilliseconds(100); }
            Assert.AreEqual(100, f.AverageA, 1.0, "older than 60 s dropped");
        }

        [Test]
        public void FlightCurrent_Disarm_Clears_UnknownArmedNeverCounts()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 400; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            f.Update(now, 2, false);
            Assert.IsTrue(double.IsNaN(f.AverageA));
            for (int i = 0; i < 400; i++) { f.Update(now, 200, null); now = now.AddMilliseconds(100); }
            Assert.IsTrue(double.IsNaN(f.AverageA));
        }

        [Test]
        public void FlightCurrent_ClockBack_Restarts()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 400; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            f.Update(T0.AddHours(-1), 200, true);
            Assert.IsTrue(double.IsNaN(f.AverageA));
        }

        private static TelemetryPresenter P(QuickDataOptions? o = null) => new TelemetryPresenter(o ?? new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Flying(double usedMah, double avgA, double dist, double alt, VehicleParams? p = null, double fix = 3) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14, dist, 50, avgA, "Auto", "SYSID 1", 0, 0, usedMah, double.NaN, true, fix, p ?? Mine(), avgA);

        [Test]
        public void TimeLeft_ColouredByItsOwnMinutes_NotByBatteryPercent()
        {
            ViewState a = P().Build(Flying(21375, 200, 2950.75, 98.03));
            Assert.AreEqual("12:47", a.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Good, a.Field(FieldId.TimeLeft).Tone);

            ViewState b = P().Build(Flying(30465, 201.7, 2810.4, 61.2));
            Assert.AreEqual("9:58", b.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Warning, b.Field(FieldId.TimeLeft).Tone, "under 10 min although 52 % remain");
            Assert.AreEqual(Tone.Good, b.Field(FieldId.RemainingPercent).Tone);

            ViewState c = P().Build(Flying(51300, 210, 4100.55, 120.02));
            Assert.AreEqual("3:37", c.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Critical, c.Field(FieldId.TimeLeft).Tone, "under 5 min");
        }

        [Test]
        public void NoHomeMarginAnywhere()
        {
            ViewState v = P().Build(Flying(21375, 200, 2950.75, 98.03));
            Assert.IsFalse(System.Linq.Enumerable.Any(v.Fields, f => f.Header.IndexOf("margin", StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.AreEqual(14, v.Fields.Count);
            Assert.AreEqual("BATT_CAPACITY", string.Join(",", VehicleParams.Names), "only the capacity is looked up");
        }

        [TestCase(10 * 60.0, Tone.Good)]
        [TestCase(10 * 60.0 - 1, Tone.Warning)]
        [TestCase(5 * 60.0, Tone.Warning)]
        [TestCase(5 * 60.0 - 1, Tone.Critical)]
        [TestCase(-100.0, Tone.Critical)]
        [TestCase(double.NaN, Tone.Inactive)]
        public void Time_YellowUnder10_RedUnder5(double seconds, Tone tone) =>
            Assert.AreEqual(tone, P().TimeTone(seconds));

        [Test]
        public void Margin_CustomThresholds_LoadAndValidate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyMarginWarning, "15");
            store.Write(QuickDataOptions.KeyMarginCritical, "8");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(Tone.Warning, P(o).TimeTone(14 * 60));
            Assert.AreEqual(Tone.Critical, P(o).TimeTone(7 * 60));
            store.Write(QuickDataOptions.KeyMarginCritical, "20"); // not below warning: defaults
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(10, o.MarginWarningMin, 1e-9);
            Assert.AreEqual(5, o.MarginCriticalMin, 1e-9);
        }

        [TestCase(0.0, "0:00")]
        [TestCase(59.9, "0:59")]
        [TestCase(767.0, "12:47")]
        [TestCase(3599.0, "59:59")]
        [TestCase(3930.0, "1h05")]
        [TestCase(359999.0, "99h59")]
        [TestCase(-153.0, "2:33")]
        [TestCase(double.NaN, "--")]
        [TestCase(1e9, "--")]
        public void Durations_AreMinSec_HoursFromOneHour(double s, string text) =>
            Assert.AreEqual(text, TelemetryPresenter.FormatDuration(s));

        [Test]
        public void TimeLeft_Unknowns()
        {
            Assert.AreEqual("--", P().Build(Flying(1000, double.NaN, 100, 10)).Field(FieldId.TimeLeft).Value, "not flying 30 s yet");
            Assert.AreEqual("--", P().Build(Flying(1000, 0.2, 100, 10)).Field(FieldId.TimeLeft).Value, "no current");
            Assert.AreEqual("--", P().Build(Flying(1000, 200, 100, 10, VehicleParams.Unknown)).Field(FieldId.TimeLeft).Value, "no capacity");
            Assert.AreEqual("0:00", P().Build(Flying(70000, 200, 100, 10)).Field(FieldId.TimeLeft).Value, "over capacity");
        }

        [TestCase(0.0, "NO GPS", Tone.Critical)]
        [TestCase(1.0, "NO FIX", Tone.Critical)]
        [TestCase(2.0, "2D", Tone.Warning)]
        [TestCase(3.0, "3D", Tone.Good)]
        [TestCase(4.0, "DGPS", Tone.Good)]
        [TestCase(5.0, "RTK float", Tone.Good)]
        [TestCase(6.0, "RTK fixed", Tone.Good)]
        [TestCase(7.0, "3D+", Tone.Good)]
        [TestCase(-1.0, "NO GPS", Tone.Critical)]
        [TestCase(double.NaN, "--", Tone.Inactive)]
        public void Gps_TextAndColour(double fix, string text, Tone tone)
        {
            DisplayField f = P().Build(Flying(1000, 200, 100, 10, null, fix)).Field(FieldId.GpsFix);
            Assert.AreEqual(text, f.Value);
            Assert.AreEqual(tone, f.Tone);
            Assert.AreEqual("GPS", f.Header);
        }

        [Test]
        public void HeldAndStale_AreGrey()
        {
            ViewState held = P().BuildHeld(Flying(21375, 200, 2950, 98), TimeSpan.FromSeconds(40), LinkState.Disconnected);
            Assert.AreEqual("12:47", held.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Inactive, held.Field(FieldId.TimeLeft).Tone);
            Assert.AreEqual("3D", held.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Inactive, held.Field(FieldId.GpsFix).Tone);
        }
    }
}
