using System.Reflection;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class QuickDataFormTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private int _persisted;

        [SetUp]
        public void SetUp()
        {
            _source = new FakeSource();
            _store = new MemoryStore();
            _store.Write(QuickDataOptions.KeyExtraLoad, "0"); // exact Used / Time left values: no extra load here
            _store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            _persisted = 0;
        }

        private QuickDataForm NewForm() =>
            new QuickDataForm(_source, _store, () => _persisted++);

        [Test]
        public void ShowsLiveValues()
        {
            _source.Next = Samples.Live(48.2);
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();

            Assert.IsTrue(_source.Reads >= 1);
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            Assert.AreEqual("48.20", f.State.Field(FieldId.BatteryVoltage).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.BatteryVoltage).Tone);
            f.Close();
        }

        [Test]
        public void FirstRun_DefaultsToDesignSizeAndTopMost()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual((int)(WindowLayout.BaseWidth * dpi), f.Width);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height);
            Assert.IsTrue(f.TopMost);
            f.Close();
        }

        [Test]
        public void ReadFailures_ShowErrorAfterThree_ThenRecover()
        {
            _source.Next = Samples.Live();
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();

            _source.Throw = new InvalidOperationException("link object gone");
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link, "one glitch keeps last frame");
            f.RefreshNow();
            f.RefreshNow();
            Assert.AreEqual(LinkState.Error, f.State.Link);

            _source.Throw = null;
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            f.Close();
        }

        [Test]
        public void PinToggle_FlipsTopMost_AndIsStoredImmediately()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            f.TogglePin();
            Assert.IsFalse(f.TopMost);
            Assert.AreEqual("false", _store.Values[QuickDataOptions.KeyTopMost]);
            Assert.AreEqual(1, _persisted, "own settings file written once");
            Assert.IsFalse(_store.Values.ContainsKey(QuickDataOptions.KeyRefresh), "window must not save tuning options");
            f.TogglePin();
            Assert.IsTrue(f.TopMost);
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyTopMost]);
            f.Close();
        }

        [Test]
        public void WindowHasNoOwner()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.IsNull(f.Owner, "never owned by another window: no z-order coupling");
            f.Close();
        }

        [Test]
        public void SavedUnpinned_StartsUnpinned()
        {
            _store.Write(QuickDataOptions.KeyTopMost, "false");
            using QuickDataForm f = NewForm();
            Assert.IsFalse(f.TopMost);
        }

        [Test]
        public void Close_SavesBounds_AndPersistsOnce()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            int height = f.MinimumSize.Height + 20; // Windows enforces the minimum size (Mono does not)
            f.Bounds = new Rectangle(100, 120, 300, height);
            f.Close();

            Assert.AreEqual(1, _persisted);
            Assert.AreEqual(new PixelRect(100, 120, 300, height), QuickDataOptions.ParseBounds(_store.Values[QuickDataOptions.KeyBounds]));
        }

        [Test]
        public void TopBarDoubleClick_DoesNotMaximize()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            f.Bounds = new Rectangle(100, 120, 268, 680);
            Application.DoEvents();
            Rectangle before = f.Bounds;
            Assert.IsFalse(f.MaximizeBox, "not maximizable: no double-click or snap maximize");
            var m = Message.Create(f.Handle, 0x00A3, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDBLCLK on the caption
            typeof(QuickDataForm).GetMethod("WndProc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(f, new object[] { m });
            Application.DoEvents();
            Assert.AreEqual(FormWindowState.Normal, f.WindowState);
            Assert.AreEqual(before, f.Bounds);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void FirstOpen_WritesTheOpenStateAtOnce_OnlyWhenItChanges()
        {
            _store.Write(QuickDataOptions.KeyOpenAtStart, "false");
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual("true", _store.Values[QuickDataOptions.KeyOpenAtStart]);
            Assert.AreEqual(1, _persisted, "written now: Mission Planner's exit may never let the close run");
            f.Hide();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual(1, _persisted, "already true: no second write");
            f.ShuttingDown = true;
            f.Close();
            f.Dispose();
        }

        [Test]
        public void ProgrammaticMove_WritesNothingUntilMoveEndsOrClose()
        {
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.Bounds = new Rectangle(50, 60, 300, 480);
            Application.DoEvents();
            f.RefreshNow();
            Assert.IsFalse(_store.Values.Keys.Any(k => k != QuickDataOptions.KeyExtraLoad && k != QuickDataOptions.KeyOpenAtStart),
                "nothing but the test's own setting and the open state (in memory: not persisted)");
            Assert.AreEqual(0, _persisted);
            f.Close();
            Assert.AreEqual(1, _persisted);
        }

        [Test]
        public void UkrainianWindowsSettings_StillShowDots()
        {
            CultureInfo before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("uk-UA");
                _source.Next = Samples.Live(48.2);
                using QuickDataForm f = NewForm();
                f.RefreshNow();
                Assert.AreEqual("48.20", f.State.Field(FieldId.BatteryVoltage).Value);
                Assert.AreEqual("42.66", f.State.Field(FieldId.Altitude).Value);
                Assert.AreEqual("\u2191 1.50", f.State.Field(FieldId.VerticalSpeed).Value);
                foreach (DisplayField field in f.State.Fields)
                {
                    Assert.IsFalse(field.Value.Contains(","), field.ToString());
                }
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void BoundsFromVersion16_KeepPositionButTakeNewSize()
        {
            Rectangle wa = Screen.PrimaryScreen!.WorkingArea;
            var old = new Rectangle(wa.Right - 260 - 16, wa.Top + 64, 260, 476); // 1.6.1 default spot
            _store.Write(QuickDataOptions.KeyBounds, $"{old.X},{old.Y},{old.Width},{old.Height}");
            _store.Write(QuickDataOptions.KeyVersion, "2");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual((int)(WindowLayout.BaseWidth * dpi), f.Width);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height);
            Assert.AreEqual(old.Right, f.Right, "stays docked on the right");
            Assert.AreEqual(old.Top, f.Top);
            f.Close();
            Assert.AreEqual("5", _store.Values[QuickDataOptions.KeyVersion]);
            Assert.AreEqual(new PixelRect(f.Left, f.Top, f.Width, f.Height), QuickDataOptions.ParseBounds(_store.Values[QuickDataOptions.KeyBounds]));
        }

        [Test]
        public void BoundsFromVersion17_AreUsedAsSaved()
        {
            _store.Write(QuickDataOptions.KeyBounds, "100,120,300,800");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Assert.AreEqual(new Rectangle(100, 120, 300, 800), f.Bounds);
            f.Close();
        }

        [Test]
        public void WindowSavedBy17_GrowsToFitTheFourthFlightRow()
        {
            _store.Write(QuickDataOptions.KeyBounds, "100,120,134,406");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.AreEqual(new Point(100, 120), f.Location);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * dpi), f.Height, "no row is cut off");
            f.Close();
        }

        [Test]
        public void HugeSavedWindow_IsCappedAtTheMaximum()
        {
            _store.Write(QuickDataOptions.KeyBounds, "10,10,9000,9000");
            _store.Write(QuickDataOptions.KeyVersion, "3");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            float dpi = f.DpiScale;
            Assert.IsTrue(f.Width <= (int)(WindowLayout.MaxWidth * dpi) && f.Height <= (int)(WindowLayout.MaxHeight * dpi), $"{f.Width} x {f.Height}");
            f.Close();
        }

        [Test]
        public void SavedBoundsOffScreen_AreBroughtBack()
        {
            _store.Write(QuickDataOptions.KeyBounds, "-9000,-9000,300,480");
            using QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            Rectangle wa = Screen.PrimaryScreen!.WorkingArea;
            Assert.IsTrue(wa.Contains(f.Location), $"{f.Location} inside {wa}");
            f.Close();
        }

        [Test]
        public void CorruptSettings_UseDefaults()
        {
            _store.Write(QuickDataOptions.KeyBounds, "garbage");
            _store.Write(QuickDataOptions.KeyCritical, "oops");
            _store.Write(QuickDataOptions.KeyRefresh, "-5");
            using QuickDataForm f = NewForm();
            Assert.AreEqual(47.9, f.Options.BatteryCriticalV, 1e-9);
            Assert.AreEqual(10, f.Options.RefreshHz);
        }

        [Test]
        public void SettingsStoreThatThrows_DoesNotBreakWindow()
        {
            using var f = new QuickDataForm(_source, new ThrowingStore());
            f.Show();
            Application.DoEvents();
            f.TogglePin();
            f.Close(); // saving fails inside, must not throw
            Assert.IsTrue(f.IsDisposed || !f.Visible);
        }

        [Test]
        public void CurrentSpike_StaysGreen_SustainedLoad_TurnsRed()
        {
            DateTime now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            TelemetrySnapshot At(double amps) => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 40, 8, 300, 50.2, amps, "AUTO", "COM5", 57600);

            for (int i = 0; i < 12; i++) { _source.Next = At(200); now = now.AddMilliseconds(250); f.RefreshNow(); }
            _source.Next = At(420); now = now.AddMilliseconds(250); f.RefreshNow();
            Assert.AreEqual("420.00", f.State.Field(FieldId.Current).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.Current).Tone, "single spike stays green");

            for (int i = 0; i < 12; i++) { _source.Next = At(360); now = now.AddMilliseconds(250); f.RefreshNow(); }
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.Current).Tone, "3 s at 360 A turns red");

            _source.Next = TelemetrySnapshot.Disconnected; f.RefreshNow();
            _source.Next = At(200); now = now.AddMilliseconds(250); f.RefreshNow();
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.Current).Tone, "average restarts after link loss");
            f.Close();
        }

        [Test]
        public void LinkLoss_KeepsLastValues_Greyed_WithAge_ThenLiveAgain()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 64.25, 3.2, 812.4, 48.6, 296.4, "Loiter", "SYSID 1", 0, -0.8);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);

            // Mission Planner gives up on the link (port closed, or no packet for over 30 s).
            _source.Next = TelemetrySnapshot.Disconnected;
            now = now.AddSeconds(45);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Disconnected, f.State.Link);
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value, "value kept, not cleared");
            Assert.AreEqual("\u2193 0.80", f.State.Field(FieldId.VerticalSpeed).Value);
            Assert.AreEqual("48.60", f.State.Field(FieldId.BatteryVoltage).Value);
            Assert.AreEqual("Loiter", f.State.Field(FieldId.Mode).Value);
            Assert.IsTrue(f.State.Fields.All(x => x.Tone == Tone.Inactive), "kept values are grey");
            Assert.AreEqual("SYSID 1", f.State.FooterLeft);
            Assert.AreEqual("No data 45 s", f.State.FooterRight);
            Assert.AreEqual(500, f.PollingInterval, "2 Hz while no vehicle");

            now = now.AddMinutes(10);
            f.RefreshNow();
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value, "still kept after 10 min");
            Assert.AreEqual("No data 10 min", f.State.FooterRight);

            // Reconnecting, no packet yet: still no vehicle, the kept values stay.
            _source.Next = new TelemetrySnapshot(true, null, 0, 0, null, 0, 0, null, "COM5", 57600);
            f.RefreshNow();
            Assert.AreEqual(LinkState.Disconnected, f.State.Link);
            Assert.AreEqual("64.25", f.State.Field(FieldId.Altitude).Value);

            _source.Next = Samples.Live();
            f.RefreshNow();
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            Assert.AreEqual("42.66", f.State.Field(FieldId.Altitude).Value);
            Assert.AreEqual(Tone.Normal, f.State.Field(FieldId.Altitude).Tone);
            f.Close();
        }

        [Test]
        public void HotSwap_RestartsUsedCount_AndIsSavedInOwnSettings()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, () => _persisted++, () => now);
            f.Show();
            void Feed(double seconds, double mah, double volts)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, volts, 2, "Loiter", "SYSID 1", 0, 0, mah, 64000, false);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                }
            }

            Feed(10, 51000, 49.8);   // landed, depleted
            Assert.AreEqual("51.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("20.31", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.RemainingPercent).Tone);
            int before = _persisted;

            Feed(10, 51010, 54.1);   // first fresh pack in parallel
            Feed(10, 51020, 58.7);   // old pack out
            Feed(2, 51025, 58.7);
            Assert.AreEqual("0.005", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("99.99", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.RemainingPercent).Tone);
            Assert.IsTrue(_persisted > before, "saved when the swap was detected");
            Assert.AreEqual("51020", _store.Values[QuickDataOptions.KeyPackBaseline]);
            f.Close();
        }

        [Test]
        public void TimeLeftAndMargin_AppearAfter30sArmed_AndClearOnDisarm()
        {
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            double used = 21375;
            void Feed(double seconds, bool armed, double amps)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 98.03, 14, 2950.75, 50.1, amps, "Auto", "SYSID 1", 0, 0.4, used, double.NaN, armed, 3, RendererTests.Rtl);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                    used += amps * 1000.0 / 36000.0; // the used count grows with the current, as in flight
                }
            }

            Feed(20, true, 200);
            Assert.AreEqual("--", f.State.Field(FieldId.TimeLeft).Value, "not yet 30 s armed");
            Feed(15, true, 200);
            // Steady 200 A: the smoothed countdown matches the plain estimate exactly (no lag).
            string shown = f.State.Field(FieldId.TimeLeft).Value;
            double lastUsed = used - (200 * 1000.0 / 36000.0);
            double plain = TelemetryPresenter.TimeLeftSeconds(lastUsed, RendererTests.Rtl.CapacityMah, 200);
            Assert.AreEqual(TelemetryPresenter.FormatDuration(plain), shown);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.TimeLeft).Tone, "over 10 min");
            Assert.AreEqual("3D", f.State.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.GpsFix).Tone);
            Feed(1, false, 2);
            Assert.AreEqual("--", f.State.Field(FieldId.TimeLeft).Value, "disarmed");
            f.Close();
        }

        [Test]
        public void ManualReturnInAltHold_ShowsEtaThroughTheWindow_AndGreysWithoutGps()
        {
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(_source, _store, null, () => now);
            f.Show();
            double dist = 3200;
            void Feed(double seconds, double fix)
            {
                for (int i = 0; i < seconds * 10; i++)
                {
                    _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 61.2, 13.8, dist, 49.2, 195, "AltHold", "SYSID 1", 0, 0, 26815, double.NaN, true, fix, RendererTests.Rtl);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                    dist -= 1.38; // 13.8 m/s towards home
                }
            }

            Feed(40, 3);
            Assert.AreEqual(LinkState.Ok, f.State.Link);
            string eta = f.State.Field(FieldId.ManualEta).Value;
            Assert.IsTrue(eta != "--", "ETA shown: " + eta);
            Assert.AreNotEqual(Tone.Inactive, f.State.Field(FieldId.ManualEta).Tone);
            Feed(2, 1); // GPS fix lost
            Assert.AreNotEqual("--", f.State.Field(FieldId.ManualEta).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, f.State.Field(FieldId.ManualEta).Tone, "but grey");
            Assert.AreEqual("NO FIX", f.State.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.GpsFix).Tone);
            Assert.AreEqual("10 Hz", f.State.FooterRight, "GPS state only in the strip");
            f.Close();
        }

        [Test]
        public void SavedPackState_IsUsedOnNextStart()
        {
            _store.Write(QuickDataOptions.KeyPackBaseline, "40000");
            _store.Write(QuickDataOptions.KeyPackReference, "58.5");
            _source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, 57.9, 2, "Loiter", "SYSID 1", 0, 0, 41234, 64000, false);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.AreEqual("1.234", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("98.07", f.State.Field(FieldId.RemainingPercent).Value);
        }

        [Test]
        public void NeverConnected_StillShowsDashes()
        {
            _source.Next = TelemetrySnapshot.Disconnected;
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.AreEqual("--", f.State.Field(FieldId.Altitude).Value);
            Assert.AreEqual("No vehicle", f.State.FooterLeft);
        }

        [Test]
        public void Polls10HzWithVehicle_2HzWithout()
        {
            using QuickDataForm f = NewForm();
            _source.Next = TelemetrySnapshot.Disconnected;
            f.Show();
            Application.DoEvents();
            f.RefreshNow();
            Assert.AreEqual(500, f.PollingInterval, "no vehicle: 2 Hz");
            _source.Next = Samples.Live();
            f.RefreshNow();
            Assert.AreEqual(100, f.PollingInterval, "vehicle: 10 Hz");
            f.Close();
        }

        [Test]
        public void TimerKeepsPolling()
        {
            _source.Next = Samples.Live();
            using QuickDataForm f = NewForm();
            f.Show();
            int before = _source.Reads;
            DateTime end = DateTime.UtcNow.AddMilliseconds(1300);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Assert.IsTrue(_source.Reads - before >= 8, $"reads in 1.3 s at 10 Hz: {_source.Reads - before}");
            f.Close();
        }

        [Test]
        public void AfterClose_TimerStops()
        {
            _source.Next = Samples.Live();
            QuickDataForm f = NewForm();
            f.Show();
            Application.DoEvents();
            f.Close();
            int reads = _source.Reads;
            DateTime end = DateTime.UtcNow.AddMilliseconds(600);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Assert.AreEqual(reads, _source.Reads);
        }

        internal sealed class ThrowingStore : ISettingsStore
        {
            public string? Read(string key) => throw new IOException("config.xml locked");
            public void Write(string key, string value) => throw new IOException("config.xml locked");
        }
    }
}
