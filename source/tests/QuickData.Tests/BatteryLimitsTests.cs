using System;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class CurrentLimitWatchTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

        private static int Feed(CurrentLimitWatch w, double fromS, double toS, double amps)
        {
            int appeared = 0;
            for (double t = fromS; t <= toS + 1e-9; t += 0.1)
            {
                appeared += w.Update(T0.AddSeconds(t), amps) ? 1 : 0;
            }

            return appeared;
        }

        [Test]
        public void BelowTheLimit_Nothing()
        {
            var w = new CurrentLimitWatch();
            Assert.AreEqual(0, Feed(w, 0, 30, 326.9));
            Assert.IsFalse(w.Active);
        }

        [Test]
        public void AShortTouch_DoesNotCount()
        {
            var w = new CurrentLimitWatch();
            Assert.AreEqual(0, Feed(w, 0, 0.8, 327.67));
            Feed(w, 0.9, 5, 250);
            Assert.IsFalse(w.Active, "under a second at the limit");
        }

        [Test]
        public void OneSecondAtTheLimit_TagAppears_ReportedOncePerEpisode()
        {
            var w = new CurrentLimitWatch();
            Assert.AreEqual(0, Feed(w, 0, 0.9, 327.67));
            Assert.IsTrue(w.Update(T0.AddSeconds(1.0), 327.67), "appears at 1 s");
            Assert.IsTrue(w.Active);
            Assert.AreEqual(0, Feed(w, 1.1, 20, 327.67), "reported once while it stays");
            Feed(w, 20.1, 26, 250);
            Assert.IsFalse(w.Active);
            Assert.AreEqual(1, Feed(w, 26.1, 28, 327.67), "a new episode is reported again");
        }

        [Test]
        public void TagClears5sAfterDropping()
        {
            var w = new CurrentLimitWatch();
            Feed(w, 0, 2, 327.67);
            Feed(w, 2.1, 6.9, 200);
            Assert.IsTrue(w.Active, "still shown under 5 s");
            Feed(w, 7.0, 7.2, 200);
            Assert.IsFalse(w.Active, "gone 5 s after dropping");
        }

        [Test]
        public void Pause_HidesTheTag()
        {
            var w = new CurrentLimitWatch();
            Feed(w, 0, 2, 330);
            w.Pause();
            Assert.IsFalse(w.Active);
        }

        [Test]
        public void UnknownReadings_DoNotCount()
        {
            var w = new CurrentLimitWatch();
            Feed(w, 0, 5, double.NaN);
            Feed(w, 5.1, 9, double.PositiveInfinity);
            Assert.IsFalse(w.Active);
        }
    }

    [TestFixture]
    public class ExtraLoadCounterTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void HundredWattsAtFiftyVolts_ForAnHour_IsTwoAh()
        {
            var c = new ExtraLoadCounter();
            for (int i = 0; i <= 36000; i++)
            {
                c.Update(T0.AddSeconds(i * 0.1), 100, 50);
            }

            Assert.AreEqual(2000, c.Mah, 0.01);
            Assert.AreEqual(2.0, c.Amps, 1e-9);
        }

        [Test]
        public void FollowsTheVoltage_MoreAmpsAsItDrops()
        {
            var c = new ExtraLoadCounter();
            c.Update(T0, 100, 40);
            Assert.AreEqual(2.5, c.Amps, 1e-9);
            c.Update(T0.AddSeconds(1), 100, 40);
            Assert.AreEqual(2.5 / 3.6, c.Mah, 1e-9, "2.5 A for 1 s");
        }

        [Test]
        public void Gaps_AreCappedAtOneSecond_PauseStartsAFreshStep()
        {
            var c = new ExtraLoadCounter();
            c.Update(T0, 100, 50);
            c.Update(T0.AddSeconds(30), 100, 50);
            Assert.AreEqual(2.0 / 3.6, c.Mah, 1e-9, "a 30 s gap counts as 1 s");
            c.Pause();
            Assert.AreEqual(0, c.Amps, 1e-9);
            c.Update(T0.AddSeconds(60), 100, 50);
            Assert.AreEqual(2.0 / 3.6, c.Mah, 1e-9, "nothing added for the paused time");
            c.Update(T0.AddSeconds(59), 100, 50);
            Assert.AreEqual(2.0 / 3.6, c.Mah, 1e-9, "clock went back: nothing added");
        }

        [Test]
        public void OffOrNoVoltage_AddsNothing()
        {
            var c = new ExtraLoadCounter();
            for (int i = 0; i < 100; i++)
            {
                c.Update(T0.AddSeconds(i), 0, 50);
            }

            for (int i = 100; i < 200; i++)
            {
                c.Update(T0.AddSeconds(i), 100, double.NaN);
            }

            for (int i = 200; i < 300; i++)
            {
                c.Update(T0.AddSeconds(i), 100, 1.0);
            }

            Assert.AreEqual(0, c.Mah, 1e-12);
            Assert.AreEqual(0, c.Amps, 1e-12);
        }

        [Test]
        public void NewPack_StartsAt0_SavedChargeRestored()
        {
            var c = new ExtraLoadCounter(512.5);
            Assert.AreEqual(512.5, c.Mah, 1e-9);
            c.NewPack();
            Assert.AreEqual(0, c.Mah, 1e-9);
            Assert.AreEqual(0, new ExtraLoadCounter(double.NaN).Mah, 1e-9);
            Assert.AreEqual(0, new ExtraLoadCounter(-5).Mah, 1e-9);
        }

        [Test]
        public void TheWindowNeverWritesTheExtraLoadSetting_SoTheDefaultApplies()
        {
            // Only window position, "always on top" and the battery state are saved by the window.
            var store = new MemoryStore();
            var o = QuickDataOptions.Load(store);
            o.SaveWindowState(store);
            o.SavePackState(store);
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyExtraLoad));
            Assert.AreEqual(50, QuickDataOptions.Load(store).ExtraLoadW, 1e-9);
        }

        [Test]
        public void Setting_DefaultsTo50W_Validated()
        {
            var store = new MemoryStore();
            Assert.AreEqual(50, QuickDataOptions.Load(store).ExtraLoadW, 1e-9);
            store.Write(QuickDataOptions.KeyExtraLoad, "0");
            Assert.AreEqual(0, QuickDataOptions.Load(store).ExtraLoadW, 1e-9);
            store.Write(QuickDataOptions.KeyExtraLoad, "250");
            Assert.AreEqual(250, QuickDataOptions.Load(store).ExtraLoadW, 1e-9);
            store.Write(QuickDataOptions.KeyExtraLoad, "5000");
            Assert.AreEqual(50, QuickDataOptions.Load(store).ExtraLoadW, 1e-9, "out of range: default");
            store.Write(QuickDataOptions.KeyExtraLoad, "-1");
            Assert.AreEqual(50, QuickDataOptions.Load(store).ExtraLoadW, 1e-9);
        }
    }

    [TestFixture]
    public class OverLimitPresenterTests
    {
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Snap(double usedMah, bool atLimit) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.1), 50, 10, 900, 47.4, 327.67, "Auto", "SYSID 1", 0,
                usedMah: usedMah, capacityMah: 64000, armed: true, gpsFix: 3, flightCurrentA: 300,
                currentAtLimit: atLimit);

        [Test]
        public void AtTheLimit_OnlyTheTag_BatteryValuesAndFooterUnchanged()
        {
            ViewState plain = P.Build(Snap(21375, false));
            ViewState v = P.Build(Snap(21375, true));
            Assert.IsTrue(v.CurrentAtLimit, "tag");
            Assert.IsFalse(plain.CurrentAtLimit);
            for (int i = 0; i < v.Fields.Count; i++)
            {
                Assert.AreEqual(plain.Fields[i].Value, v.Fields[i].Value, plain.Fields[i].Header);
                Assert.AreEqual(plain.Fields[i].Tone, v.Fields[i].Tone, plain.Fields[i].Header);
            }

            Assert.AreEqual("SYSID 1", v.FooterLeft);
            Assert.IsTrue(v.Bars.Equals(plain.Bars), "bars unchanged");
            Assert.IsFalse(v.Field(FieldId.RemainingPercent).Value.Contains("\u2248"), "no approximate mark");
        }

        [Test]
        public void HeldAfterLinkLoss_NoTag()
        {
            ViewState v = P.BuildHeld(Snap(21375, true), TimeSpan.FromSeconds(12), LinkState.Disconnected);
            Assert.IsFalse(v.CurrentAtLimit);
            Assert.AreEqual("SYSID 1", v.FooterLeft);
        }

        [Test]
        public void Repaint_TagChangeRepaintsAll()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            ViewState a = P.Build(Snap(21375, false));
            ViewState b = P.Build(Snap(21375, true));
            Assert.IsNull(Invalidation.Dirty(a, b, layout), "the tag sits in the cached label line");
            Assert.IsFalse(a.SameAs(b));
            Assert.IsTrue(a.SameAs(P.Build(Snap(21375, false))));
        }
    }
}
