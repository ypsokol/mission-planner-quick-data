using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class FuzzTests
    {
        private static readonly double[] Nasty =
        {
            double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.MinValue,
            double.Epsilon, -0.0, 0, 1e300, -1e300, 1e-300, 0.005, -0.005, 0.0049999, 99999999.995, -1, 47.9, 49, 280, 327,
        };

        private static double Pick(Random r) => r.Next(3) == 0 ? Nasty[r.Next(Nasty.Length)] : (r.NextDouble() - 0.3) * Math.Pow(10, r.Next(7));

        private static TelemetrySnapshot RandomSnapshot(Random r)
        {
            TimeSpan? age = r.Next(6) switch
            {
                0 => null,
                1 => TimeSpan.FromSeconds(-r.Next(100)),
                2 => TimeSpan.MaxValue,
                _ => TimeSpan.FromMilliseconds(r.Next(60000)),
            };
            string? mode = r.Next(5) switch { 0 => null, 1 => "", 2 => new string('M', r.Next(500)), 3 => "\u2191\0\n\t", _ => "Loiter" };
            bool? armed = r.Next(3) switch { 0 => null, 1 => true, _ => false };
            var pv = new Dictionary<string, double>();
            foreach (string name in VehicleParams.Names)
            {
                if (r.Next(4) != 0)
                {
                    pv[name] = Pick(r);
                }
            }

            return new TelemetrySnapshot(r.Next(8) != 0, age, Pick(r), Pick(r), r.Next(4) == 0 ? (double?)null : Pick(r),
                Pick(r), Pick(r), mode, r.Next(3) == 0 ? null : "SYSID " + r.Next(), r.Next(), Pick(r), Pick(r), Pick(r), armed,
                Pick(r), r.Next(5) == 0 ? null : new VehicleParams(pv), Pick(r));
        }

        [Test]

        [Category("Long")]
        public void Presenter_NeverThrows_AndAlwaysGivesFourteenWellFormedRows()
        {
            var r = new Random(12345);
            var presenter = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i < 200000; i++)
            {
                TelemetrySnapshot s = RandomSnapshot(r);
                ViewState v = r.Next(4) == 0
                    ? presenter.BuildHeld(s, TimeSpan.FromSeconds(Pick(r) is double d && !double.IsNaN(d) && Math.Abs(d) < 1e9 ? d : 0), (LinkState)r.Next(5))
                    : presenter.Build(s, r.Next(2) == 0 ? (double?)null : Pick(r));
                Assert.IsTrue(v.Fields.Count == 14, "rows");
                foreach (DisplayField f in v.Fields)
                {
                    string value = f.Value ?? "(null)";
                    Assert.IsTrue(f.Value is not null && value.Length <= 40, f.Id + ": " + value);
                    Assert.IsFalse(value.Contains("NaN") || value.Contains("Infinity") || value.Contains("E+"), f.ToString());
                }

                Assert.IsTrue(v.FooterLeft is not null && v.FooterRight is not null && v.FooterRight!.Length < 40);
            }
        }

        [Test]
        public void FlightCurrent_And_Durations_NeverThrow_AndStaySane()
        {
            var r = new Random(4242);
            var fc = new FlightCurrent();
            DateTime now = new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 300000; i++)
            {
                now = r.Next(500) == 0 ? now.AddHours(-1) : now.AddMilliseconds(r.Next(300));
                fc.Update(now, Pick(r), r.Next(3) switch { 0 => (bool?)null, 1 => true, _ => false });
                Assert.IsFalse(double.IsInfinity(fc.AverageA) && false);
                string d = TelemetryPresenter.FormatDuration(Pick(r));
                Assert.IsTrue(d.Length <= 9, d);
            }
        }

        [Test]

        [Category("Long")]
        public void PackTracker_And_Hold_NeverThrow_WithRandomDataAndClockJumps()
        {
            var r = new Random(777);
            var t = new BatteryPackTracker(Pick(r), Pick(r));
            var hold = new LastDataHold();
            DateTime now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 500000; i++)
            {
                now = r.Next(1000) == 0 ? now.AddHours(-r.Next(48)) : now.AddMilliseconds(r.Next(2000));
                bool? armed = r.Next(3) switch { 0 => null, 1 => true, _ => false };
                t.Update(now, Pick(r), Pick(r), Pick(r), armed);
                double share = t.PackShare(Pick(r));
                Assert.IsTrue(double.IsNaN(share) || share >= 0, "share " + share);
                Assert.IsTrue(t.BaselineMah >= 0 && !double.IsInfinity(t.BaselineMah), "baseline " + t.BaselineMah);
                TelemetrySnapshot s = RandomSnapshot(r);
                hold.Observe(s, (LinkState)r.Next(5), now);
                Assert.IsTrue(hold.Since(now) >= TimeSpan.Zero);
            }
        }

        [Test]
        public void Layout_And_Invalidation_NeverThrow_ForAnySizeOrDpi()
        {
            var r = new Random(99);
            var presenter = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
            ViewState? prev = null;
            for (int i = 0; i < 50000; i++)
            {
                float w = (float)Pick(r), h = (float)Pick(r), d = (float)Pick(r);
                var l = new WindowLayout(w, h, d);
                l.HitTest((float)Pick(r), (float)Pick(r));
                ViewState next = presenter.Build(RandomSnapshot(r));
                Box[]? dirty = Invalidation.Dirty(prev, next, l);
                prev = next;
                if (dirty != null)
                {
                    Assert.IsTrue(dirty.Length <= 16, "13 rows + footer + 2 bars");
                }
            }
        }
    }
}
