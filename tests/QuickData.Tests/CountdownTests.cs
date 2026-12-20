using System;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class CountdownSmootherTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        private static CountdownSmoother TimeLeft() => new CountdownSmoother(8.0, 60.0, lowerIsWorse: true);

        [Test]
        public void SteadyFlight_CountsDownLikeAClock_NoLag()
        {
            var c = TimeLeft();
            for (int i = 0; i <= 1200; i++)
            {
                double t = i * 0.1;
                double shown = c.Update(T0.AddSeconds(t), 600 - t);
                Assert.AreEqual(600 - t, shown, 1e-6, "at " + t.ToString(CultureInfo.InvariantCulture));
            }
        }

        [Test]
        public void NoisyEstimate_ShownValueRunsDownEvenly_RawJumps()
        {
            // ±4 % noise on the estimate at 10 Hz (a wobbling average current), for five minutes.
            var rnd = new Random(7);
            var c = TimeLeft();
            double rawWorst = 0, shownWorst = 0, prevRaw = double.NaN, prevShown = double.NaN;
            for (int i = 0; i <= 3000; i++)
            {
                double t = i * 0.1;
                double raw = (900 - t) * (1 + ((rnd.NextDouble() - 0.5) * 0.08));
                double shown = c.Update(T0.AddSeconds(t), raw);
                if (i % 10 == 0 && i > 0)
                {
                    // change per second beyond the one-second countdown
                    rawWorst = Math.Max(rawWorst, Math.Abs(raw - prevRaw + 1));
                    shownWorst = Math.Max(shownWorst, Math.Abs(shown - prevShown + 1));
                }

                if (i % 10 == 0)
                {
                    prevRaw = raw;
                    prevShown = shown;
                }
            }

            Assert.IsTrue(rawWorst > 30, "the raw estimate jumps by tens of seconds");
            Assert.IsTrue(shownWorst < 3.5, "the shown value moves at most a few seconds off its countdown per second");
        }

        [Test]
        public void LessTimeLeft_FollowedQuickly_MoreTimeLeft_Slowly()
        {
            var down = TimeLeft();
            down.Update(T0, 600);
            double shown = 0;
            for (int i = 1; i <= 80; i++)
            {
                shown = down.Update(T0.AddSeconds(i * 0.1), 480 - (i * 0.1)); // 20 % less: below the snap step
            }

            Assert.IsTrue(shown - (480 - 8) < 0.4 * 120, "most of a drop shown within 8 s");

            var up = TimeLeft();
            up.Update(T0, 480);
            for (int i = 1; i <= 80; i++)
            {
                shown = up.Update(T0.AddSeconds(i * 0.1), 600 - (i * 0.1));
            }

            double gained = shown - (480 - 8);
            Assert.IsTrue(gained > 0);
            Assert.IsTrue(gained < 0.15 * 120, "a gain is shown only slowly");
        }

        [Test]
        public void BigStepForTheWorse_ShownAtOnce()
        {
            var c = TimeLeft();
            c.Update(T0, 600);
            Assert.AreEqual(300, c.Update(T0.AddSeconds(0.1), 300), 1e-9);
        }

        [Test]
        public void UnknownGapOrClockJump_StartsOverFromTheNewEstimate()
        {
            var c = TimeLeft();
            c.Update(T0, 600);
            Assert.IsTrue(double.IsNaN(c.Update(T0.AddSeconds(0.1), double.NaN)));
            Assert.AreEqual(700, c.Update(T0.AddSeconds(0.2), 700), 1e-9, "after unknown: shown as is");
            Assert.AreEqual(900, c.Update(T0.AddSeconds(6), 900), 1e-9, "after a gap: shown as is");
            Assert.AreEqual(800, c.Update(T0.AddSeconds(1), 800), 1e-9, "clock went back: shown as is");
            Assert.IsTrue(double.IsNaN(c.Update(T0.AddSeconds(2), -5)));
            Assert.IsTrue(double.IsNaN(c.Update(T0.AddSeconds(3), double.PositiveInfinity)));
            c.Update(T0.AddSeconds(4), 100);
            c.Reset();
            Assert.IsTrue(double.IsNaN(c.Value));
        }

        [Test]
        public void NeverBelowZero()
        {
            var c = TimeLeft();
            c.Update(T0, 2);
            for (int i = 1; i < 100; i++)
            {
                Assert.IsTrue(c.Update(T0.AddSeconds(i * 0.1), 0) >= 0);
            }
        }

        [Test]
        public void BadArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CountdownSmoother(0, 10, true));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CountdownSmoother(5, double.NaN, true));
        }
    }

    [TestFixture]
    public class ManualEtaTrackerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void HeadingHome_CountsDownSteadily_ThroughSpeedWobble()
        {
            var rnd = new Random(5);
            var e = new ManualEtaTracker();
            double prev = double.NaN, worst = 0;
            for (int i = 0; i <= 1200; i++)
            {
                double t = i * 0.1;
                double d = 3000 - (15 * t);
                double speed = 15 + ((rnd.NextDouble() - 0.5) * 3); // ±1.5 m/s
                double shown = e.Update(T0.AddSeconds(t), d, speed);
                if (i % 10 == 0 && !double.IsNaN(prev))
                {
                    worst = Math.Max(worst, Math.Abs(shown - prev + 1));
                }

                if (i % 10 == 0)
                {
                    prev = shown;
                }
            }

            Assert.IsTrue(worst < 4.5, "a few seconds off the countdown per second at most, with ±1.5 m/s speed noise");
        }

        // Seconds until the shown ETA is within 10 % of the true one after the speed changes at 30 s.
        private static double CatchUp(double fromMps, double toMps)
        {
            var c = new ClosingSpeed();
            var e = new ManualEtaTracker();
            double d = 6000;
            for (int i = 0; i <= 900; i++)
            {
                double t = i * 0.1;
                double v = t < 30 ? fromMps : toMps;
                if (i > 0)
                {
                    d -= v * 0.1;
                }

                c.Update(T0.AddSeconds(t), d);
                double shown = e.Update(T0.AddSeconds(t), d, c.Mps);
                double truth = d / v;
                if (t >= 30 && Math.Abs(shown - truth) <= 0.1 * truth)
                {
                    return t - 30;
                }
            }

            return double.PositiveInfinity;
        }

        [Test]
        public void SpeedChange_ShownWithinAFewSeconds()
        {
            double faster = CatchUp(10, 20), slower = CatchUp(20, 10);
            Console.WriteLine("catch-up: faster " + faster.ToString(CultureInfo.InvariantCulture) + " s, slower " + slower.ToString(CultureInfo.InvariantCulture) + " s");
            Assert.IsTrue(faster <= 7, "speeding up: within 7 s (54 s in 2.5.5), was " + faster.ToString(CultureInfo.InvariantCulture));
            Assert.IsTrue(slower <= 5, "slowing down (a longer ETA): within 5 s (14 s in 2.5.5), was " + slower.ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void ShortTurn_KeepsTheEta_LongerTurn_HidesIt()
        {
            var e = new ManualEtaTracker();
            e.Update(T0, 2000, 10);
            double held = e.Update(T0.AddSeconds(0.1), 2000, 10);
            for (int i = 1; i <= 20; i++)
            {
                Assert.AreEqual(held, e.Update(T0.AddSeconds(0.1 + (i * 0.1)), 2000, 0.2), 1e-9, "held through a 2 s turn");
            }

            Assert.IsFalse(double.IsNaN(e.Update(T0.AddSeconds(2.3), 2000, 10)), "back on course");
            for (int i = 1; i <= 29; i++)
            {
                Assert.IsFalse(double.IsNaN(e.Update(T0.AddSeconds(2.3 + (i * 0.1)), 2000, -3)));
            }

            Assert.IsTrue(double.IsNaN(e.Update(T0.AddSeconds(5.4), 2000, -3)), "flying away for 3 s: not heading home");
        }

        [Test]
        public void AppearsOnlyFromOneMetrePerSecond()
        {
            var e = new ManualEtaTracker();
            Assert.IsTrue(double.IsNaN(e.Update(T0, 1000, 0.8)));
            Assert.AreEqual(1000, e.Update(T0.AddSeconds(0.1), 1000, 1.0), 1e-9);
            Assert.IsFalse(double.IsNaN(e.Update(T0.AddSeconds(0.2), 1000, 0.7)), "kept above 0.5 m/s once shown");
        }

        [Test]
        public void UnknownDistance_Resets()
        {
            var e = new ManualEtaTracker();
            e.Update(T0, 1000, 10);
            Assert.IsTrue(double.IsNaN(e.Update(T0.AddSeconds(0.1), double.NaN, 10)));
            Assert.IsTrue(double.IsNaN(e.Update(T0.AddSeconds(0.2), -1, 10)));
            Assert.AreEqual(50, e.Update(T0.AddSeconds(0.3), 500, 10), 1e-9, "starts over");
            e.Reset();
            Assert.IsTrue(double.IsNaN(e.Seconds));
        }

        [Test]
        public void ClosingSpeed_FitsALine_GpsNoiseBarelyMovesIt()
        {
            var rnd = new Random(11);
            var c = new ClosingSpeed();
            double worst = 0;
            for (int i = 0; i <= 600; i++)
            {
                double t = i * 0.1;
                c.Update(T0.AddSeconds(t), 4000 - (12 * t) + ((rnd.NextDouble() - 0.5) * 6)); // ±3 m position noise
                if (t >= ClosingSpeed.WindowSeconds)
                {
                    worst = Math.Max(worst, Math.Abs(c.Mps - 12));
                }
            }

            Assert.IsTrue(worst < 1.2, "within 1.2 m/s of the true 12 m/s with ±3 m random position noise");
        }
    }

    [TestFixture]
    public class SmoothedCountdownPresenterTests
    {
        [Test]
        public void WindowFilledValues_AreShown_InsteadOfWorkingThemOut()
        {
            var p = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);
            var s = new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 10, 3000, 50, 100, "Loiter", "COM5", 57600,
                usedMah: 20000, capacityMah: 120000, armed: true, gpsFix: 3, flightCurrentA: 100, closingSpeedMps: 10);
            Assert.AreEqual(3600, TelemetryPresenter.TimeLeftOf(s), 1e-6, "worked out: 100 Ah ÷ 100 A");
            Assert.AreEqual(300, TelemetryPresenter.ManualEtaSeconds(s), 1e-6);

            TelemetrySnapshot smoothed = s.With(s.CurrentA, s.UsedMah, s.CapacityMah, s.FlightCurrentA, s.ClosingSpeedMps, GpsAlert.None, 754.4, 245.9, false, null);
            Assert.AreEqual(754.4, TelemetryPresenter.TimeLeftOf(smoothed), 1e-9);
            Assert.AreEqual(245.9, TelemetryPresenter.ManualEtaSeconds(smoothed), 1e-9);
            Assert.AreEqual(754.4, TelemetryPresenter.TimeLeftOf(smoothed.WithGps(GpsQuality.Unknown)), 1e-9, "kept by later copies");
            ViewState v = p.Build(smoothed);
            Assert.AreEqual("12:34", v.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual("4:05", v.Field(FieldId.ManualEta).Value);
            Assert.IsTrue(double.IsNaN(TelemetryPresenter.TimeLeftOf(s.With(s.CurrentA, s.UsedMah, s.CapacityMah, s.FlightCurrentA, s.ClosingSpeedMps, GpsAlert.None, double.NaN, double.NaN, false, null))), "NaN means not known");
        }
    }
}
