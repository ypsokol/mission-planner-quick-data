using System;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class RangeEstimatorTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        // Flies at a steady speed and power; returns the estimator and the last shown range.
        private sealed class Flight
        {
            public readonly RangeEstimator R = new RangeEstimator();
            public double T;
            public double Ah = 100; // charge above the reserve
            public double Shown = double.NaN;

            public void Fly(double seconds, double mps, double volts, double amps, bool armed = true)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    T += 0.1;
                    Ah -= amps * 0.1 / 3600.0;
                    Shown = R.Update(T0.AddSeconds(T), armed, mps, volts, amps, Ah, 47.9);
                }
            }
        }

        [Test]
        public void SteadyCruise_MeasuresEnergyPerKm_AndCountsDownLikeAnOdometer()
        {
            var f = new Flight();
            f.Fly(80, 15, 48, 200); // 9.6 kW at 54 km/h = 177.8 Wh/km
            Assert.AreEqual(9600.0 / 54.0, f.R.WhPerKm, 9600.0 / 54.0 * 0.01, "energy per km within 1 %");
            double before = f.Shown;
            f.Fly(10, 15, 48, 200); // 150 m
            double drop = before - f.Shown;
            Assert.AreEqual(0.150, drop, 0.01, "drops by about the distance flown: " + drop.ToString(CultureInfo.InvariantCulture));
            double raw = f.Ah * ((48 + 47.9) / 2) / f.R.WhPerKm;
            Assert.AreEqual(raw, f.Shown, raw * 0.01, "matches the estimate in steady flight");
        }

        [Test]
        public void Hovering_KeepsEnergyPerKm_AndRangeFallsOnlyAsChargeIsUsed()
        {
            var f = new Flight();
            f.Fly(80, 15, 48, 200);
            double whPerKm = f.R.WhPerKm, km = f.R.FlightKm, before = f.Shown;
            f.Fly(60, 0.5, 48, 150); // hovering for a minute
            Assert.AreEqual(whPerKm, f.R.WhPerKm, 1e-9, "hovering does not change energy per km");
            Assert.AreEqual(km, f.R.FlightKm, 1e-9, "no distance counted while hovering");
            double expected = f.Ah * ((48 + 47.9) / 2) / whPerKm;
            Assert.IsTrue(f.Shown < before, "charge used while hovering shortens the range");
            Assert.AreEqual(expected, f.Shown, expected * 0.02, "follows the shorter range");
        }

        [Test]
        public void WithoutAnEarlierFlight_UnknownUntil200m()
        {
            var f = new Flight();
            f.Fly(12, 15, 48, 200); // 180 m
            Assert.IsTrue(double.IsNaN(f.Shown));
            f.Fly(2, 15, 48, 200);  // 210 m
            Assert.IsFalse(double.IsNaN(f.Shown));
        }

        [Test]
        public void HarderFlying_ShortensTheRange_WithinSeconds()
        {
            var f = new Flight();
            f.Fly(80, 15, 48, 200);
            f.Fly(80, 15, 48, 300); // 50 % more power at the same speed (headwind), 1.2 km
            double raw = f.Ah * ((48 + 47.9) / 2) / f.R.WhPerKm;
            Assert.AreEqual(14400.0 / 54.0, f.R.WhPerKm, 14400.0 / 54.0 * 0.02, "the last km is the new flying");
            Assert.AreEqual(raw, f.Shown, raw * 0.05, "shown range followed");
        }

        [Test]
        public void Headwind_InEnergyPerKmAfterHalfAKm_ShownWithinSeconds()
        {
            var f = new Flight();
            f.Fly(80, 15, 48, 200);   // 1.2 km steady
            f.Fly(20, 15, 48, 300);   // 300 m into a headwind: 50 % more power
            double mixed = ((0.2 * 9600.0 / 54.0) + (0.3 * 14400.0 / 54.0)) / 0.5;
            Assert.AreEqual(mixed, f.R.WhPerKm, mixed * 0.02, "the last 0.5 km: 200 m before, 300 m after");
            f.Fly(14, 15, 48, 300);   // past 0.5 km of headwind
            Assert.AreEqual(14400.0 / 54.0, f.R.WhPerKm, 14400.0 / 54.0 * 0.02, "all headwind");
            f.Fly(6, 15, 48, 300);
            double raw = f.Ah * ((48 + 47.9) / 2) / f.R.WhPerKm;
            Assert.AreEqual(raw, f.Shown, raw * 0.04, "6 s (one time constant) later: within 4 %");
            f.Fly(12, 15, 48, 300);
            raw = f.Ah * ((48 + 47.9) / 2) / f.R.WhPerKm;
            Assert.AreEqual(raw, f.Shown, raw * 0.01, "18 s later: within 1 %");
        }

        [Test]
        public void Tuning_HalfKmWindow_6sWorse_30sBetter_5PercentReserve()
        {
            Assert.AreEqual(0.5, RangeEstimator.WindowKm, 1e-12);
            Assert.AreEqual(6.0, RangeEstimator.WorseSeconds, 1e-12);
            Assert.AreEqual(30.0, RangeEstimator.BetterSeconds, 1e-12);
            Assert.AreEqual(5.0, RangeEstimator.ReservePct, 1e-12);
        }

        [Test]
        public void Disarm_EndsTheFlight_NextFlightStartsFromNothing()
        {
            var f = new Flight();
            f.Fly(80, 15, 48, 200); // 1.2 km
            f.Fly(0.1, 0, 48, 1, armed: false);
            Assert.IsTrue(double.IsNaN(f.Shown), "-- when disarmed");
            Assert.AreEqual(0, f.R.FlightKm, 1e-12);
            f.Fly(10, 15, 48, 200); // 150 m of the next flight
            Assert.IsTrue(double.IsNaN(f.Shown), "nothing carried over: unknown until 200 m again");
            f.Fly(5, 15, 48, 200);
            Assert.IsFalse(double.IsNaN(f.Shown));
        }

        [Test]
        public void AnInvalidReading_HoldsTheValueUpTo3s_ThenBlanks()
        {
            var f = new Flight();
            f.Fly(30, 15, 48, 200);
            double shown = f.Shown;
            double r = double.NaN;
            for (int i = 1; i <= 30; i++)
            {
                f.T += 0.1;
                r = f.R.Update(T0.AddSeconds(f.T), true, 15, double.NaN, 200, f.Ah, 47.9);
            }

            Assert.AreEqual(shown, r, 1e-9, "held for 3 s, not blanked");
            f.Fly(0.1, 15, 48, 200);
            Assert.AreEqual(shown, f.Shown, 0.5, "continues smoothly, no re-snap");
            for (int i = 1; i <= 31; i++)
            {
                f.T += 0.1;
                r = f.R.Update(T0.AddSeconds(f.T), true, 15, double.NaN, 200, f.Ah, 47.9);
            }

            Assert.IsTrue(double.IsNaN(r), "over 3 s: --");
        }

        [Test]
        public void ReserveReached_RangeIsZero_NotNegative()
        {
            var f = new Flight { Ah = 0.4 };
            f.Fly(30, 15, 48, 200); // the charge runs out past the reserve
            Assert.AreEqual(0, f.Shown, 1e-9);
        }

        [Test]
        public void UnknownInputs_ShowNothing()
        {
            var r = new RangeEstimator();
            Assert.IsTrue(double.IsNaN(r.Update(T0, true, 15, double.NaN, 200, 50, 47.9)));
            Assert.IsTrue(double.IsNaN(r.Update(T0.AddSeconds(0.1), true, 15, 48, 200, double.NaN, 47.9)));
            Assert.IsTrue(double.IsNaN(r.Update(T0.AddSeconds(0.2), null, 15, 48, 200, 50, 47.9)));
        }

        [Test]
        public void Countdown_CanRunDownByProgressInsteadOfTime()
        {
            var c = new CountdownSmoother(10, 60, lowerIsWorse: true);
            c.Update(T0, 20, 0);
            Assert.AreEqual(19.9, c.Update(T0.AddSeconds(1), 19.9, 0.1), 1e-9, "odometer: down by 0.1, not by 1 s");
            Assert.AreEqual(18.9, c.Update(T0.AddSeconds(2), 18.9), 1e-9, "clock: down by 1 s");
        }
    }

    [TestFixture]
    public class MenuSettingsOptionsTests
    {
        [TestCase(null, "100|110|120|122|125|128|130|135")]
        [TestCase("120,128", "120|128")]
        [TestCase(" 100 , abc, 0, 3000, 100, 64.5", "100|64.5")]
        [TestCase("1,2,3,4,5,6,7,8,9,10", "1|2|3|4|5|6|7|8")]
        public void CapacityPresets_Validated(string? text, string expected)
        {
            var store = new MemoryStore();
            if (text != null)
            {
                store.Write(QuickDataOptions.KeyCapacityPresets, text);
            }

            var list = QuickDataOptions.Load(store).CapacityPresetsAh;
            Assert.AreEqual(expected, string.Join("|", System.Linq.Enumerable.Select(list, v => v.ToString(CultureInfo.InvariantCulture))));
        }

        [Test]
        public void Capacity_DefaultsToTheParameter_AndAChoiceIsWrittenAlone()
        {
            var store = new MemoryStore();
            Assert.AreEqual(0, QuickDataOptions.Load(store).CapacityAh, 1e-9, "0 = BATT_CAPACITY");
            QuickDataOptions.SaveChoice(store, QuickDataOptions.KeyCapacity, 120);
            Assert.AreEqual(1, store.Values.Count, "only that key");
            Assert.AreEqual("120", store.Values[QuickDataOptions.KeyCapacity]);
            Assert.AreEqual(120, QuickDataOptions.Load(store).CapacityAh, 1e-9);
            store.Write(QuickDataOptions.KeyCapacity, "5000");
            Assert.AreEqual(0, QuickDataOptions.Load(store).CapacityAh, 1e-9, "out of range: the parameter");
        }

        [Test]
        public void NothingAboutRangeIsSaved()
        {
            var store = new MemoryStore();
            new QuickDataOptions().SavePackState(store);
            foreach (string key in store.Values.Keys)
            {
                Assert.IsFalse(key.Contains("Range"), key);
            }
        }

        [Test]
        public void RangeField_KmWithOneDecimal_DashesWhenUnknown()
        {
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            var s = new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 15, 900, 48, 200, "Auto", "SYSID 1", 0, rangeKm: 26.64);
            DisplayField f = p.Build(s).Field(FieldId.Range);
            Assert.AreEqual("26.6", f.Value);
            Assert.AreEqual("km", f.Unit);
            Assert.AreEqual(Tone.Normal, f.Tone);
            DisplayField none = p.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 15, 900, 48, 200, "Auto", "SYSID 1", 0)).Field(FieldId.Range);
            Assert.AreEqual("--", none.Value);
            Assert.AreEqual(Tone.Inactive, none.Tone);
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class NewPackAtZeroCountTests
    {
        [Test]
        public void SavedStartingPoint_ZeroCount_NeedsConfirmationBeforeAManualReset()
        {
            var t = new BatteryPackTracker(baselineMah: 21375);
            Assert.IsFalse(t.CanReset(0), "a bare 0 may be Mission Planner's placeholder");
            Assert.IsFalse(t.ManualReset(0));
            Assert.AreEqual(21375, t.BaselineMah, 1e-9, "unchanged");
            Assert.IsTrue(t.CanReset(0, zeroConfirmed: true));
            Assert.IsTrue(t.ManualReset(0, zeroConfirmed: true));
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
            t.Update(new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc), 0, 50, 0.2, false);
            Assert.AreEqual(0, t.PackUsedMah, 1e-9, "0 is now a known count: Used 0");
            t.Update(new DateTime(2026, 12, 15, 12, 0, 1, DateTimeKind.Utc), 7, 50, 0.2, false);
            Assert.AreEqual(7, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void ConfirmedZero_DoesNotAllowNegativeOrUnknownCounts()
        {
            var t = new BatteryPackTracker(baselineMah: 1000);
            Assert.IsFalse(t.CanReset(double.NaN, true));
            Assert.IsFalse(t.CanReset(-1, true));
            Assert.IsTrue(t.CanReset(1500, false), "a non-zero count as before");
        }
    }
}
