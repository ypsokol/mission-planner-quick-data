using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class ExtraLoadAndSensorLimitTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private DateTime _now;

        // The ⋯ menu is built once per process on the thread that first uses it; Windows cannot use it
        // from another test thread (it hangs), so each test lets go of it.
        [TearDown]
        public void TearDown() => WindowMenu.DisposeShared();

        [SetUp]
        public void SetUp()
        {
            _source = new FakeSource();
            _store = new MemoryStore();
            _now = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
        }

        private QuickDataForm NewForm() => new QuickDataForm(_source, _store, null, () => _now);

        private static TelemetrySnapshot Live(double fcUsed, double amps, double volts = 50.0, bool armed = true) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 10, 900, volts, amps, "Auto", "SYSID 1", 0, 0, fcUsed, 64000, armed, 3);

        private void Run(QuickDataForm f, double seconds, double fcUsed, double amps, double volts = 50.0, bool stale = false)
        {
            for (int i = 0; i < seconds * 10; i++)
            {
                _source.Next = stale
                    ? new TelemetrySnapshot(true, TimeSpan.FromSeconds(6), 60, 10, 900, volts, amps, "Auto", "SYSID 1", 0, 0, fcUsed, 64000, true, 3)
                    : Live(fcUsed, amps, volts);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }
        }

        private static double Ah(QuickDataForm f) =>
            double.Parse(f.State.Field(FieldId.UsedAh).Value.UsedPart(), CultureInfo.InvariantCulture);

        [Test]
        public void DefaultFiftyWatts_AddedToUsed_WhileLive_NotWhileStale_ResetByNewPack()
        {
            _source.Next = Live(10000, 50);
            using QuickDataForm f = NewForm();
            Run(f, 36, 10000, 50); // 50 W at 50 V = 1 A for 36 s = 10 mAh
            Assert.AreEqual(10.010, Ah(f), 0.0011, "flight controller's 10 Ah + 10 mAh extra");
            Run(f, 30, 10000, 50, stale: true);
            Assert.AreEqual(10.010, Ah(f), 0.0011, "nothing added while data is stale");
            Run(f, 0.1, 10000, 50); // "New pack…" needs live data
            f.ConfirmNewPack();
            Assert.AreEqual(0.000, Ah(f), 0.0011, "new pack: extra count restarts");
            Run(f, 18, 10000, 50);
            Assert.AreEqual(0.005, Ah(f), 0.0011);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void ExtraLoad_CountsDisarmedToo_Off_WhenSetTo0()
        {
            _source.Next = Live(5000, 1, armed: false);
            using (QuickDataForm f = NewForm())
            {
                for (int i = 0; i < 360; i++)
                {
                    _source.Next = Live(5000, 1, armed: false);
                    f.RefreshNow();
                    _now = _now.AddMilliseconds(100);
                }

                Assert.AreEqual(5.010, Ah(f), 0.0011, "counted on the ground too (battery connected, data live)");
            }

            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            _store.Write(QuickDataOptions.KeyPackExtra, "0");
            using (QuickDataForm f = NewForm())
            {
                Run(f, 36, 5000, 50);
                Assert.AreEqual(5.000, Ah(f), 1e-9, "0 W: off");
            }
        }

        [Test]
        public void ExtraCharge_SavedOnClose_AndRestoredOnReopen()
        {
            _source.Next = Live(10000, 50);
            using (QuickDataForm f = NewForm())
            {
                f.Show();
                Run(f, 36, 10000, 50);
                f.Close();
            }

            double saved = double.Parse(_store.Values[QuickDataOptions.KeyPackExtra], CultureInfo.InvariantCulture);
            Assert.AreEqual(10, saved, 1.1);
            using (QuickDataForm f = NewForm())
            {
                Run(f, 0.1, 10000, 50);
                Assert.AreEqual(10.010, Ah(f), 0.0011, "restored with the pack");
            }
        }

        [Test]
        public void ExtraLoad_ShortensTimeLeft()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            _source.Next = Live(4000, 100);
            string without, with;
            using (QuickDataForm f = NewForm())
            {
                Run(f, 40, 4000, 100);
                without = f.State.Field(FieldId.TimeLeft).Value;
            }

            _store.Write(QuickDataOptions.KeyExtraLoad, "1000"); // 20 A at 50 V: easy to see
            _store.Write(QuickDataOptions.KeyPackExtra, "0");
            using (QuickDataForm f = NewForm())
            {
                Run(f, 40, 4000, 100);
                with = f.State.Field(FieldId.TimeLeft).Value;
            }

            Assert.AreNotEqual(without, with);
            Assert.IsTrue(TimeSpan.ParseExact(with, @"m\:ss", CultureInfo.InvariantCulture) < TimeSpan.ParseExact(without, @"m\:ss", CultureInfo.InvariantCulture) ||
                          with.Length < without.Length, "more load: less time left (" + with + " vs " + without + ")");
        }

        [Test]
        public void SensorAtLimit_ShowsTheTag_ClearsAfter5s_BatteryValuesStayPlain()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            _source.Next = Live(10000, 200);
            using QuickDataForm f = NewForm();
            Run(f, 2, 10000, 200);
            Assert.IsFalse(f.State.CurrentAtLimit);

            Run(f, 1.5, 10500, 327.67);
            Assert.IsTrue(f.State.CurrentAtLimit, "tag while at the limit");
            Assert.AreEqual("SYSID 1", f.State.FooterLeft, "no footer message");
            Assert.AreEqual("10.500", f.State.Field(FieldId.UsedAh).Value.UsedPart(), "values as given, no marks");

            Run(f, 4.5, 11000, 250);
            Assert.IsTrue(f.State.CurrentAtLimit, "still shown under 5 s");
            Run(f, 1, 11000, 250);
            Assert.IsFalse(f.State.CurrentAtLimit, "tag gone 5 s after dropping");

            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void RestingOnTheGround_KeepsTheExtraCount()
        {
            _source.Next = Live(10000, 200);
            using QuickDataForm f = NewForm();
            Run(f, 2, 10000, 200);
            for (int i = 0; i < 600; i++) // a minute disarmed at rest: the resting-voltage reference updates
            {
                _source.Next = Live(10100, 0.5, 49.9 - (i * 0.0005), armed: false);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            Assert.IsTrue(Ah(f) > 10.105, "extra count kept: " + Ah(f).ToString(CultureInfo.InvariantCulture));
        }

        [Test]
        public void StaleLink_KeepsTheLastCombinedCurrent_NotTheCappedBatteryValue()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            using QuickDataForm f = NewForm();
            for (int i = 0; i < 20; i++)
            {
                _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 10, 900, 50, 327.67, "Auto", "SYSID 1", 0, 0, 10000, 64000, true, 3,
                    escCurrentA: 380 + (i % 2));
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            string live = f.State.Field(FieldId.Current).Value;
            Assert.IsTrue(live.StartsWith("38", StringComparison.Ordinal), live);
            _source.Next = new TelemetrySnapshot(true, TimeSpan.FromSeconds(4), 60, 10, 900, 50, 327.67, "Auto", "SYSID 1", 0, 0, 10000, 64000, true, 3,
                escCurrentA: 381);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Stale, f.State.Link);
            Assert.AreEqual(live, f.State.Field(FieldId.Current).Value, "greyed, but still the real current");
        }

        [Test]
        public void EscTotalAboveTheLimit_DoesNotTriggerByItself()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            using QuickDataForm f = NewForm();
            for (int i = 0; i < 30; i++)
            {
                _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 10, 900, 50, 300, "Auto", "SYSID 1", 0, 0, 10000, 64000, true, 3,
                    escCurrentA: 360 + (i % 3));
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            Assert.AreEqual("SYSID 1", f.State.FooterLeft, "the battery sensor itself never reached its limit");
            Assert.IsTrue(f.State.Field(FieldId.Current).Value.StartsWith("36", StringComparison.Ordinal), "ESC total shown");
        }
    }
}
