using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class BarTests
    {
        // --- arithmetic ---------------------------------------------------------------------------

        [TestCase(0.5, 0.5)]
        [TestCase(-0.2, 0.0)]
        [TestCase(1.7, 1.0)]
        [TestCase(double.NaN, double.NaN)]
        [TestCase(double.PositiveInfinity, double.NaN)]
        [TestCase(double.NegativeInfinity, double.NaN)]
        public void Clamp01(double v, double expected)
        {
            double c = BarMath.Clamp01(v);
            if (double.IsNaN(expected))
            {
                Assert.IsTrue(double.IsNaN(c));
            }
            else
            {
                Assert.AreEqual(expected, c, 1e-12);
            }
        }

        [TestCase(0.5, 106, 53)]
        [TestCase(1.0, 106, 106)]
        [TestCase(1.5, 106, 106)]        // over 100 %: full, never past the end
        [TestCase(0.0, 106, 0)]
        [TestCase(-0.1, 106, 0)]         // over capacity: empty, never negative
        [TestCase(0.003, 106, 1)]        // 0.3 %: still 1 px, never vanishes while charge remains
        [TestCase(1e-9, 106, 1)]
        [TestCase(double.NaN, 106, -1)]  // unknown: nothing drawn
        [TestCase(double.PositiveInfinity, 106, -1)]
        [TestCase(0.5, 0, -1)]           // no track
        [TestCase(0.5, -5, -1)]
        public void FillPixels(double f, int track, int expected) => Assert.AreEqual(expected, BarMath.FillPixels(f, track));

        [TestCase(0.25, 106, 27)]
        [TestCase(0.0, 106, 0)]
        [TestCase(2.0, 106, 106)]        // RTL needs more than a full pack: pinned at the end
        [TestCase(-1.0, 106, 0)]
        [TestCase(double.NaN, 106, -1)]
        [TestCase(0.5, 0, -1)]
        public void TickPixel(double f, int track, int expected) => Assert.AreEqual(expected, BarMath.TickPixel(f, track));

        [Test]
        public void BarState_ClampsOnCreation_AndComparesNaNAsEqual()
        {
            var a = new BarState(1.4, Tone.Good, -3, Tone.Good);
            Assert.AreEqual(1.0, a.BatteryFill, 1e-12);
            Assert.AreEqual(0.0, a.TimeFill, 1e-12);
            Assert.IsTrue(double.IsNaN(new BarState(double.PositiveInfinity, Tone.Good, double.NaN, Tone.Good).BatteryFill));
            Assert.IsTrue(BarState.Empty.Equals(new BarState(double.NaN, Tone.Inactive, double.NaN, Tone.Inactive)));
            Assert.IsFalse(a.Equals(null));
            Assert.IsFalse(a!.Equals(new BarState(1, Tone.Good, 0, Tone.Critical)));
        }

        // --- presenter --------------------------------------------------------------------------------

        private static VehicleParams Cap() => new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000 });

        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static TelemetrySnapshot S(double used, double avgA, double dist, double alt = 98, VehicleParams? p = null, double capacity = double.NaN) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14, dist, 50, avgA, "Auto", "SYSID 1", 0, 0, used, capacity, true, 3, p ?? Cap(), avgA);

        [Test]
        public void Normal_FillIsRemainingShare_ColouredAsTimeLeft()
        {
            ViewState v = P.Build(S(21375, 200.4, 2950.75, 98.03));
            BarState b = v.Bars;
            Assert.AreEqual(1 - (21375 / 64000.0), b.BatteryFill, 1e-9);
            Assert.AreEqual(b.BatteryFill, b.TimeFill, 1e-12, "time left ÷ full-pack time = remaining share");
            Assert.AreEqual(Tone.Good, b.BatteryTone);
            Assert.AreEqual(v.Field(FieldId.TimeLeft).Tone, b.TimeTone);
            Assert.AreEqual(Tone.Good, b.TimeTone, "12:47 left");
        }

        [Test]
        public void TimeBar_YellowUnder10Min_RedUnder5Min()
        {
            // 64 Ah at 200 A is 19:12 for a full pack; remaining share sets the time left
            double UsedFor(double secondsLeft) => 64000 - (secondsLeft / 3600.0 * 200 * 1000);
            Assert.AreEqual(Tone.Good, P.Build(S(UsedFor(601), 200, 1000)).Bars.TimeTone);
            Assert.AreEqual(Tone.Warning, P.Build(S(UsedFor(598), 200, 1000)).Bars.TimeTone);
            Assert.AreEqual(Tone.Critical, P.Build(S(UsedFor(298), 200, 1000)).Bars.TimeTone);
        }

        [Test]
        public void OverCapacity_BarsEmpty_TextStillTellsTheTruth()
        {
            ViewState v = P.Build(S(70400, 200, 1000));
            Assert.AreEqual(0.0, v.Bars.BatteryFill, 1e-12);
            Assert.AreEqual(0.0, v.Bars.TimeFill, 1e-12);
            Assert.AreEqual("-10.00", v.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Critical, v.Bars.BatteryTone);
            Assert.AreEqual(Tone.Critical, v.Bars.TimeTone);
        }

        [Test]
        public void UnknownPosition_DoesNotAffectTheTimeBar()
        {
            BarState b = P.Build(S(21375, 200, double.NaN)).Bars;
            Assert.IsFalse(double.IsNaN(b.TimeFill));
            Assert.AreEqual(P.Build(S(21375, 200, 1000)).Bars, b);
        }

        [TestCase(double.NaN)]
        [TestCase(0.2)]
        [TestCase(0.0)]
        [TestCase(-50.0)]
        [TestCase(double.PositiveInfinity)]
        public void NoUsableFlyingCurrent_TimeBarEmpty_BatteryBarStays(double avg)
        {
            BarState b = P.Build(S(21375, avg, 1000)).Bars;
            Assert.IsTrue(double.IsNaN(b.TimeFill));
            Assert.IsFalse(double.IsNaN(b.BatteryFill));
        }

        [TestCase(double.NaN)]
        [TestCase(0.0)]
        [TestCase(-64000.0)]
        public void NoCapacity_BothBarsEmpty(double capacity)
        {
            var p = new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = capacity });
            BarState b = P.Build(S(1000, 200, 1000, 98, p, capacity)).Bars;
            Assert.IsTrue(double.IsNaN(b.BatteryFill));
            Assert.IsTrue(double.IsNaN(b.TimeFill));
        }

        [Test]
        public void NegativeUsed_ClampsToFull()
        {
            BarState b = P.Build(S(-5000, 200, 1000)).Bars;
            Assert.AreEqual(1.0, b.BatteryFill, 1e-12);
        }

        [Test]
        public void StaleOrHeld_AllGrey_ValuesKept()
        {
            TelemetrySnapshot live = S(21375, 200, 2950);
            BarState held = P.BuildHeld(live, TimeSpan.FromSeconds(40), LinkState.Disconnected).Bars;
            Assert.AreEqual(Tone.Inactive, held.BatteryTone);
            Assert.AreEqual(Tone.Inactive, held.TimeTone);
            Assert.AreEqual(P.Build(live).Bars.BatteryFill, held.BatteryFill, 1e-12);
            Assert.IsTrue(P.Build(TelemetrySnapshot.Disconnected).Bars.Equals(BarState.Empty));
            Assert.IsTrue(TelemetryPresenter.BuildError("x").Bars.Equals(BarState.Empty));
        }

        // --- repaint check -----------------------------------------------------------------------------

        private static readonly WindowLayout L = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);

        private static ViewState V(BarState bars) => new ViewState(P.Build(TelemetrySnapshot.Disconnected).Fields, LinkState.Ok, "SYSID 1", "10 Hz", bars);

        [Test]
        public void SubPixelChange_RepaintsNothing_PixelChange_RepaintsOnlyThatBar()
        {
            int w = WindowLayout.TrackPixels(L.BatteryBar);
            var a = new BarState(0.5, Tone.Good, 0.5, Tone.Good);
            var tiny = new BarState(0.5 + (0.2 / w), Tone.Good, 0.5, Tone.Good);
            var moved = new BarState(0.5 + (1.5 / w), Tone.Good, 0.5, Tone.Good);
            Assert.AreEqual(0, Invalidation.Dirty(V(a), V(tiny), L)!.Length, "under a pixel: nothing");
            Box[] d = Invalidation.Dirty(V(a), V(moved), L)!;
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.BatteryBar, d[0]);
        }

        [Test]
        public void TimeFillOrColourChange_RepaintsTheTimeBar()
        {
            int w = WindowLayout.TrackPixels(L.TimeBar);
            var a = new BarState(0.5, Tone.Good, 0.5, Tone.Good);
            Assert.AreEqual(L.TimeBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Good, 0.5 + (2.0 / w), Tone.Good)), L)![0]);
            Assert.AreEqual(L.TimeBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Good, 0.5, Tone.Warning)), L)![0]);
            Assert.AreEqual(L.BatteryBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Warning, 0.5, Tone.Good)), L)![0]);
        }

        [Test]
        public void Tracks_AreWholePixels_AndFitInsideTheirCards()
        {
            foreach (float d in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
            {
                var l = new WindowLayout(WindowLayout.BaseWidth * d, WindowLayout.BaseHeight * d, d);
                foreach ((Box bar, Box card) in new[] { (l.BatteryBar, l.BatteryCard), (l.TimeBar, l.TimeCard) })
                {
                    Assert.AreEqual(Math.Round(bar.X), bar.X, 1e-6, $"x at {d}");
                    Assert.AreEqual(Math.Round(bar.Width), bar.Width, 1e-6, $"width at {d}");
                    Assert.IsTrue(bar.X >= card.X && bar.Right <= card.Right && bar.Y >= card.Y && bar.Bottom <= card.Bottom, $"inside at {d}");
                    Assert.IsTrue(WindowLayout.TrackPixels(bar) > 50, $"usable width at {d}");
                }
            }
        }
    }
}
