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
    public class MenuChoicesAndRangeTests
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
            _now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        }

        private QuickDataForm NewForm() => new QuickDataForm(_source, _store, null, () => _now);

        private static TelemetrySnapshot Snap(double fcUsed, double mps, double amps, bool armed, double capacityMah = 64000) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, mps, 900, 48, amps, "Auto", "SYSID 1", 0, 0, fcUsed, capacityMah, armed, 3);

        private void Run(QuickDataForm f, double seconds, ref double fcUsed, double mps, double amps, bool armed)
        {
            for (int i = 0; i < seconds * 10; i++)
            {
                fcUsed += amps * 0.1 / 3.6;
                _source.Next = Snap(fcUsed, mps, amps, armed);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }
        }

        [Test]
        public void RebootedCopter_CountStuckAt0_NewPackEnabledAfter3s_StartsThePack()
        {
            _store.Write(QuickDataOptions.KeyPackBaseline, "21375"); // the last pack's starting point
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            double used = 0;
            using QuickDataForm f = NewForm();
            for (int i = 0; i < 10; i++) // 1 s at exactly 0, on the ground
            {
                _source.Next = Snap(0, 0, 0.2, false);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            Assert.AreEqual("--", f.State.Field(FieldId.RemainingPercent).Value, "not known yet");
            f.UpdateMenu();
            Assert.IsFalse(f.NewPackAvailable, "a 0 under 3 s may be Mission Planner's placeholder");
            f.ConfirmNewPack();
            Assert.AreEqual("21375", _store.Values[QuickDataOptions.KeyPackBaseline], "nothing changed");

            for (int i = 0; i < 25; i++)
            {
                _source.Next = Snap(0, 0, 0.2, false);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            Assert.IsTrue(f.NewPackAvailable, "0 for 3.5 s on a live link: a real count");
            f.ConfirmNewPack();
            Assert.AreEqual("0", _store.Values[QuickDataOptions.KeyPackBaseline]);
            Assert.AreEqual("100.00", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual("64.0 / 0.000", f.State.Field(FieldId.UsedAh).Value);
            Run(f, 10, ref used, 0, 18, false); // 18 A for 10 s = 50 mAh
            Assert.AreEqual("64.0 / 0.050", f.State.Field(FieldId.UsedAh).Value, "counts from then on");
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void MissionPlannersBrief0AfterConnecting_NeverEnablesNewPackAt0()
        {
            _store.Write(QuickDataOptions.KeyPackBaseline, "21375");
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            using QuickDataForm f = NewForm();
            for (int i = 0; i < 8; i++)
            {
                _source.Next = Snap(0, 0, 0.2, false);
                f.RefreshNow();
                _now = _now.AddMilliseconds(100);
            }

            _source.Next = Snap(23000, 0, 0.2, false); // the real count arrives
            f.RefreshNow();
            _now = _now.AddSeconds(5);
            _source.Next = Snap(23000, 0, 0.2, false);
            f.RefreshNow();
            Assert.IsTrue(f.NewPackAvailable, "a non-zero count as before");
            Assert.AreEqual("1.625", f.State.Field(FieldId.UsedAh).Value.Substring(7), "same pack continues");
        }

        [Test]
        public void OpenState_ShownWritesTrue_PilotCloseWritesFalse()
        {
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart], "open: opens at the next start");
            f.Close(); // the ✕ button calls Close()
            Assert.AreEqual("false", _store.Values[QuickDataOptions.KeyOpenAtStart], "closed by the pilot: stays closed");
            f.Dispose();
        }

        [Test]
        public void OpenState_MissionPlannerClosing_KeepsTrue()
        {
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.ShuttingDown = true; // what Exit() sets before closing the window
            f.Close();
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart], "Mission Planner closed it: open again at start");
            f.Dispose();
        }

        [Test]
        public void OpenState_WindowsShutdown_KeepsTrue()
        {
            _store.Write(QuickDataOptions.KeyOpenAtStart, "true");
            using QuickDataForm f = NewForm();
            Assert.IsTrue(f.Options.OpenAtStart);
            f.CloseForTest(CloseReason.WindowsShutDown);
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart]);
            f.CloseForTest(CloseReason.ApplicationExitCall);
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart]);
        }

        [Test]
        public void ExtraLoadMenu_OffTo100W_ChoiceUsedAndWrittenAlone()
        {
            double used = 10000;
            using QuickDataForm f = NewForm();
            Run(f, 0.2, ref used, 0, 1, false);
            f.UpdateMenu();
            Assert.AreEqual("Off | 20 W | 30 W | ✓50 W | 60 W | 100 W", WindowMenu.Shared.ExtraLoadItems);
            WindowMenu.Shared.ClickExtraLoad(1); // 20 W
            Assert.IsTrue(_store.Values.ContainsKey(QuickDataOptions.KeyPackExtra), "the extra mAh so far is saved with the choice");
            f.UpdateMenu();
            Assert.AreEqual("Off | ✓20 W | 30 W | 50 W | 60 W | 100 W", WindowMenu.Shared.ExtraLoadItems);
            Assert.AreEqual("20", _store.Values[QuickDataOptions.KeyExtraLoad]);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void ExtraLoadMenu_AValueTypedInTheFile_ShownAndTicked()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "75");
            double used = 10000;
            using QuickDataForm f = NewForm();
            Run(f, 0.2, ref used, 0, 1, false);
            f.UpdateMenu();
            Assert.AreEqual("Off | 20 W | 30 W | 50 W | 60 W | 100 W | ✓75 W (settings file)", WindowMenu.Shared.ExtraLoadItems);
        }

        [Test]
        public void CapacityMenu_AValueTypedInTheFile_ShownAndTicked_EvenWithSixPresets()
        {
            _store.Write(QuickDataOptions.KeyCapacity, "125");
            double used = 10000;
            using QuickDataForm f = NewForm();
            Run(f, 0.2, ref used, 0, 1, false);
            f.UpdateMenu();
            Assert.AreEqual("From BATT_CAPACITY (64.0 Ah) | 100.0 Ah | 110.0 Ah | 120.0 Ah | 128.0 Ah | 130.0 Ah | 135.0 Ah | ✓125.0 Ah (settings file)",
                WindowMenu.Shared.CapacityItems);
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("125.0 / ", StringComparison.Ordinal));
            WindowMenu.Shared.ClickCapacity(7); // the typed line: choosing it keeps 125
            Assert.AreEqual("125", _store.Values[QuickDataOptions.KeyCapacity]);
        }

        [Test]
        public void CapacityMenu_ParameterOrPresets_ChangesOnlyThePluginsMaths()
        {
            double used = 21375;
            using QuickDataForm f = NewForm();
            Run(f, 0.2, ref used, 0, 1, false);
            f.UpdateMenu();
            Assert.AreEqual("✓From BATT_CAPACITY (64.0 Ah) | 100.0 Ah | 110.0 Ah | 120.0 Ah | 128.0 Ah | 130.0 Ah | 135.0 Ah", WindowMenu.Shared.CapacityItems);
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("64.0 / ", StringComparison.Ordinal));

            WindowMenu.Shared.ClickCapacity(3); // 120 Ah
            Run(f, 0.2, ref used, 0, 1, false);
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("120.0 / ", StringComparison.Ordinal), f.State.Field(FieldId.UsedAh).Value);
            Assert.AreEqual("82.19", f.State.Field(FieldId.RemainingPercent).Value, "100 − 21.375 ÷ 120");
            Assert.AreEqual("120", _store.Values[QuickDataOptions.KeyCapacity]);
            f.UpdateMenu();
            Assert.AreEqual("From BATT_CAPACITY (64.0 Ah) | 100.0 Ah | 110.0 Ah | ✓120.0 Ah | 128.0 Ah | 130.0 Ah | 135.0 Ah", WindowMenu.Shared.CapacityItems);

            WindowMenu.Shared.ClickCapacity(0); // back to the parameter
            Run(f, 0.2, ref used, 0, 1, false);
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("64.0 / ", StringComparison.Ordinal));
            Assert.AreEqual("0", _store.Values[QuickDataOptions.KeyCapacity]);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void Range_ShownInFlight_CountsDown_DashesWhenDisarmed_NothingSaved()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            double used = 5000;
            using QuickDataForm f = NewForm();
            Run(f, 1, ref used, 0, 1, false);
            Assert.AreEqual("--", f.State.Field(FieldId.Range).Value, "disarmed");
            Run(f, 80, ref used, 15, 200, true); // 1.2 km at 9.6 kW
            string a = f.State.Field(FieldId.Range).Value;
            Run(f, 20, ref used, 15, 200, true);
            string b = f.State.Field(FieldId.Range).Value;
            double ka = double.Parse(a, CultureInfo.InvariantCulture), kb = double.Parse(b, CultureInfo.InvariantCulture);
            // 64 Ah × 0.95 to the 5 % reserve, minus used, at about 47.95 V and 177.8 Wh/km
            double expected = ((64.0 * 0.95) - (used / 1000.0)) * 47.95 / (9600.0 / 54.0);
            Assert.AreEqual(expected, kb, 0.2, "range " + b);
            Assert.AreEqual(0.3, ka - kb, 0.1, "300 m flown: about 0.3 km less");
            Assert.AreEqual("km", f.State.Field(FieldId.Range).Unit);
            Run(f, 0.3, ref used, 0, 1, false);
            Assert.AreEqual("--", f.State.Field(FieldId.Range).Value, "disarmed");
            foreach (string key in _store.Values.Keys)
            {
                Assert.IsFalse(key.Contains("Range"), "nothing learned or saved: " + key);
            }
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void Range_RunsTo5PercentLeft_NotTo20()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            double used = 64000 * 0.85; // 15 % left: under the battery's red 20 %, range still left
            using QuickDataForm f = NewForm();
            Run(f, 30, ref used, 15, 200, true);
            double km = double.Parse(f.State.Field(FieldId.Range).Value, CultureInfo.InvariantCulture);
            double expected = ((64.0 * 0.95) - (used / 1000.0)) * 47.95 / (9600.0 / 54.0);
            Assert.IsTrue(km > 1, "range left below 20 %: " + km.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(expected, km, 0.3);
            used = 64000 * 0.96; // 4 % left: past the 5 % end
            Run(f, 10, ref used, 15, 200, true);
            Assert.AreEqual("0.0", f.State.Field(FieldId.Range).Value);
        }

        [Test]
        public void Range_UsesTheChosenCapacity()
        {
            _store.Write(QuickDataOptions.KeyExtraLoad, "0");
            _store.Write(QuickDataOptions.KeyCapacity, "120");
            double used = 0;
            using QuickDataForm f = NewForm();
            Run(f, 30, ref used, 15, 200, true); // 450 m
            double km = double.Parse(f.State.Field(FieldId.Range).Value, CultureInfo.InvariantCulture);
            Assert.AreEqual(((120 * 0.95) - (used / 1000.0)) * 47.95 / (9600.0 / 54.0), km, 0.5, "120 Ah at this flight's Wh/km");
        }
    }
}
