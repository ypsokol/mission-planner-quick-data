using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

#pragma warning disable CA1707 // test names use underscores
namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class NewPackTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private DateTime _now;

        [SetUp]
        public void SetUp()
        {
            _source = new FakeSource();
            _store = new MemoryStore();
            _store.Write(QuickDataOptions.KeyExtraLoad, "0"); // exact Used values: no extra load here
            _now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        }

        private QuickDataForm NewForm() => new QuickDataForm(_source, _store, null, () => _now);

        private static TelemetrySnapshot Live(double fcUsed, bool armed, double volts = 50.1, double amps = 180) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 10, 900, volts, amps, "Loiter", "SYSID 1", 0, 0, fcUsed, 64000, armed, 3);

        [TestCase(false)]
        [TestCase(true)]
        public void NewPack_ArmedOrNot_Restarts_ConfirmsInFooter_ThenFooterReturns(bool armed)
        {
            _source.Next = Live(30000, armed);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.AreEqual("30.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.IsTrue(f.NewPackAvailable);

            f.ConfirmNewPack();
            Assert.AreEqual("0.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual("100.00", f.State.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(QuickDataForm.PackResetText, f.State.FooterRight);
            Assert.AreEqual(Tone.Good, f.State.FooterRightTone);
            Assert.AreEqual("30000", _store.Values[QuickDataOptions.KeyPackBaseline], "saved in the plugin's own settings");

            _now = _now.AddSeconds(2);
            _source.Next = Live(30400, armed);
            f.RefreshNow();
            Assert.AreEqual("0.400", f.State.Field(FieldId.UsedAh).Value.UsedPart());
            Assert.AreEqual(QuickDataForm.PackResetText, f.State.FooterRight);

            _now = _now.AddSeconds(3.5);
            f.RefreshNow();
            Assert.AreNotEqual(QuickDataForm.PackResetText, f.State.FooterRight, "confirmation ends after 5 s");
            Assert.AreEqual(Tone.Normal, f.State.FooterRightTone);
        }

        [Test]
        public void NoData_MenuSaysSo_AndNothingChanges()
        {
            _store.Write(QuickDataOptions.KeyPackBaseline, "12000");
            using QuickDataForm f = NewForm();
            f.RefreshNow(); // disconnected
            Assert.IsFalse(f.NewPackAvailable);
            f.UpdateMenu();
            ToolStripMenuItem newPack = f.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text.StartsWith(QuickDataForm.NewPackText, StringComparison.Ordinal));
            Assert.IsFalse(newPack.Enabled);
            Assert.IsTrue(newPack.Text.EndsWith("(no data)", StringComparison.Ordinal));
            f.ConfirmNewPack();
            Assert.AreEqual("12000", _store.Values[QuickDataOptions.KeyPackBaseline]);
            Assert.AreNotEqual(QuickDataForm.PackResetText, f.State.FooterRight);
        }

        [Test]
        public void LinkLostAfterLiveData_NewPackNoLongerAvailable()
        {
            _source.Next = Live(30000, false);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            Assert.IsTrue(f.NewPackAvailable);
            _source.Next = TelemetrySnapshot.Disconnected;
            f.RefreshNow();
            Assert.IsFalse(f.NewPackAvailable, "no reset from a count that is no longer live");
        }

        [Test]
        public void Menu_HasAlwaysOnTop_AndTwoStepNewPack()
        {
            _source.Next = Live(30000, true);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            f.UpdateMenu();
            ToolStripMenuItem[] items = f.WindowMenu.Items.OfType<ToolStripMenuItem>().ToArray();
            Assert.AreEqual("Always on top", items[0].Text);
            Assert.AreEqual(f.TopMost, items[0].Checked);
            Assert.AreEqual(QuickDataForm.NewPackText, items[1].Text);
            Assert.IsTrue(items[1].Enabled, "allowed while armed");
            Assert.AreEqual(1, items[1].DropDownItems.Count, "a second click is needed");
            Assert.AreEqual("Confirm: battery replaced", items[1].DropDownItems[0].Text);
            Assert.IsNull(f.ContextMenuStrip, "shown by the window itself, not through WinForms' property");

            bool top = f.TopMost;
            items[0].PerformClick();
            Assert.AreEqual(!top, f.TopMost);
            f.UpdateMenu();
            Assert.AreEqual(f.TopMost, items[0].Checked);

            items[1].DropDownItems[0].PerformClick();
            Assert.AreEqual("0.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
        }

        [Test]
        public void MenuIsBuiltOnlyWhenNeeded_AndRightClickShowsIt()
        {
            _source.Next = Live(30000, false);
            using QuickDataForm f = NewForm();
            f.Show();
            f.RefreshNow();
            Assert.IsFalse(f.MenuBuilt, "no menu until the first right-click");
            f.SendTestMessage(0x007B, f.Handle, (IntPtr)((200 << 16) | 100)); // WM_CONTEXTMENU at (100, 200)
            Assert.IsTrue(f.MenuBuilt);
            Assert.IsTrue(f.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == QuickDataForm.NewPackText).Enabled, "brought up to date before showing");
            f.WindowMenu.Close();
            f.Close();
        }

        [Test]
        public void SharedMenu_DisposedAtExit_IsRebuiltOnNextUse()
        {
            _source.Next = Live(30000, false);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            ContextMenuStrip first = f.WindowMenu;
            WindowMenu.DisposeShared();
            Assert.IsFalse(WindowMenu.Built);
            Assert.IsTrue(first.IsDisposed);
            ContextMenuStrip second = f.WindowMenu;
            Assert.IsFalse(second.IsDisposed);
            Assert.IsFalse(ReferenceEquals(first, second));
            Assert.IsTrue(ReferenceEquals(f, WindowMenu.Shared.Target));
        }

        [Test]
        public void ManyWindowsWithMenus_DoNotLeak()
        {
            _source.Next = Live(30000, false);
            for (int i = 0; i < 20; i++)
            {
                using QuickDataForm warm = NewForm();
                warm.UpdateMenu();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long before = GC.GetTotalMemory(true);
            var refs = new System.Collections.Generic.List<WeakReference>();
            for (int i = 0; i < 200; i++)
            {
                QuickDataForm f = NewForm();
                f.UpdateMenu();
                f.WindowMenu.Items[0].PerformClick();
                refs.Add(new WeakReference(f));
                f.Dispose();
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long grown = GC.GetTotalMemory(true) - before;
            Assert.IsNull(WindowMenu.Shared.Target, "the shared menu let go of the closed windows");
            int alive = refs.Count(r => r.IsAlive);
            Assert.IsTrue(alive <= 2, $"{alive} closed windows still reachable");
            Assert.IsTrue(grown < 1_000_000, $"memory grew {grown / 1024} KB over 200 windows");
        }

        [Test]
        public void ManualStart_SurvivesARestart()
        {
            _source.Next = Live(30000, false);
            using (QuickDataForm f = NewForm())
            {
                f.RefreshNow();
                f.ConfirmNewPack();
            }

            _source.Next = Live(31500, false);
            using QuickDataForm g = NewForm();
            g.RefreshNow();
            Assert.AreEqual("1.500", g.State.Field(FieldId.UsedAh).Value.UsedPart());
        }

        [Test]
        public void ConfirmFaults_AreCaught()
        {
            _source.Next = Live(30000, false);
            using QuickDataForm f = NewForm();
            f.RefreshNow();
            f.InjectFault = w => w == "new pack";
            int before = f.CaughtFaults;
            f.ConfirmNewPack(); // must not throw
            Assert.IsTrue(f.CaughtFaults > before);

            f.InjectFault = w => w == "menu";
            before = f.CaughtFaults;
            f.UpdateMenu();
            f.ShowMenu(new Point(10, 10));
            Assert.IsTrue(f.CaughtFaults >= before + 2, "menu faults caught");

            f.InjectFault = null;
            f.RefreshNow();
            Assert.AreEqual("30.000", f.State.Field(FieldId.UsedAh).Value.UsedPart(), "a confirm that failed before resetting changed nothing");

            // The reset done, the display refresh after it fails: the reset stands, nothing escapes.
            f.InjectFault = w => w == "read";
            f.ConfirmNewPack();
            f.InjectFault = null;
            f.RefreshNow();
            Assert.AreEqual("0.000", f.State.Field(FieldId.UsedAh).Value.UsedPart());
        }

        [Test]
        public void MenuButton_LeftClick_OpensTheMenu_NoRightClickNeeded()
        {
            _source.Next = Live(30000, false);
            using QuickDataForm f = NewForm();
            f.Show();
            f.RefreshNow();
            Application.DoEvents();
            Box b = f.CurrentLayout.MenuButton;
            var click = new MouseEventArgs(MouseButtons.Left, 1, (int)(b.X + (b.Width / 2)), (int)(b.Y + (b.Height / 2)), 0);
            Assert.AreEqual(HitZone.MenuButton, f.CurrentLayout.HitTest(click.X, click.Y));
            Mouse(f, "OnMouseDown", click);
            Mouse(f, "OnMouseUp", click);
            Application.DoEvents();
            ContextMenuStrip strip = WindowMenu.Shared.Strip;
            try
            {
                Assert.IsTrue(strip.Visible, "menu open after a left click on the button");
                Assert.IsTrue(strip.Items[2].Enabled, "New pack available with live data");
            }
            finally
            {
                strip.Close();
                f.Close();
            }

            f.InjectFault = w => w == "menu button";
            int before = f.CaughtFaults;
            f.OpenMenuFromButton(); // must not throw
            Assert.IsTrue(f.CaughtFaults > before, "fault caught");
        }

        private static void Mouse(Form f, string method, MouseEventArgs e) =>
            typeof(Form).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, new[] { typeof(MouseEventArgs) }, null)!.Invoke(f, new object[] { e });
    }

    [TestFixture]
    public class GpsHealthWindowTests
    {
        private static readonly TelemetryPresenter Presenter = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Gps(double acc, double speedAcc, bool? healthy = true, GpsMessage msg = GpsMessage.None, double lat = 50.45) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 60, 8, 900, 50, 100, "Loiter", "SYSID 1", 0, 0, 1000, 64000, true, 3,
                gps: new GpsQuality(lat, 30.52, acc, speedAcc, healthy, msg));

        private static bool Near(Color a, Color b, int tol = 8) => Math.Abs(a.R - b.R) <= tol && Math.Abs(a.G - b.G) <= tol && Math.Abs(a.B - b.B) <= tol;

        [TestCase(1.2, 0.2, true, 0x2A, 0x2D, 0x36)]   // calm slate
        [TestCase(4.1, 0.8, true, 0xF5, 0xC5, 0x42)]   // yellow
        [TestCase(7.9, 1.3, true, 0xD6, 0x30, 0x38)]   // red
        [TestCase(1.2, 0.2, false, 0xD6, 0x30, 0x38)]  // GPS BAD
        public void HealthLine_TakesItsColour(double acc, double speedAcc, bool healthy, int r, int g, int b)
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using Bitmap bmp = RendererTests.Render(Presenter.Build(Gps(acc, speedAcc, healthy)));
            Box line = layout.GpsHealthLine;
            int x = (int)line.X + 3;
            for (int y = (int)line.Y + 5; y < (int)line.Bottom - 5; y++)
            {
                Assert.IsTrue(Near(bmp.GetPixel(x, y), Color.FromArgb(r, g, b)), $"y {y}: {bmp.GetPixel(x, y)}");
            }
        }

        [Test]
        public void HealthLine_IsGreyWhenNotLive_AndRepaintsWhenItChanges()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            ViewState held = Presenter.BuildHeld(Gps(6.4, 0.8), TimeSpan.FromSeconds(10), LinkState.Disconnected);
            using Bitmap bmp = RendererTests.Render(held);
            Color c = bmp.GetPixel((int)layout.GpsHealthLine.X + 3, (int)(layout.GpsHealthLine.Y + 10));
            Assert.IsTrue(Math.Abs(c.R - c.G) < 12 && Math.Abs(c.G - c.B) < 16, "grey: " + c);

            Box[] dirty = Invalidation.Dirty(Presenter.Build(Gps(1.2, 0.2)), Presenter.Build(Gps(1.3, 0.2)), layout)!;
            Assert.IsTrue(dirty.Contains(layout.GpsHealthLine), "the line repaints when its text changes");
            Assert.IsFalse(dirty.Contains(layout.GpsStrip), "the GPS strip does not");

            Box[] speedOnly = Invalidation.Dirty(Presenter.Build(Gps(1.2, 0.2)), Presenter.Build(Gps(1.2, 0.3)), layout)!;
            Assert.IsNotNull(speedOnly, "a speed-accuracy change is not a full repaint");
            Assert.AreEqual(1, speedOnly.Length);
            Assert.AreEqual(layout.GpsHealthLine, speedOnly[0]);
        }

        [TestCase("±>99 m", "±-- m/s")]
        [TestCase("GLITCH", "±99.99 m")]
        [TestCase("GPS BAD", "±99.99 m")]
        [TestCase("JUMP 1000000000 m", "±99.99 m")]
        [TestCase("±99.99 m", "99.99 m/s")]
        public void HealthLine_LongestTexts_Fit(string left, string right)
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            using var font = new Font(QuickDataRenderer.TextFamily, l.GpsHealthFontPx, FontStyle.Bold, GraphicsUnit.Pixel);
            using var bmp = new Bitmap(10, 10);
            using Graphics g = Graphics.FromImage(bmp);
            int area = (int)(l.GpsHealthLine.Width - (2 * l.CardPadX));
            int rightW = TextRenderer.MeasureText(g, right, font, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(rightW <= area - 40, $"{right}: {rightW} px leaves the alert at least 40 px");
            int room = area - rightW - 6;
            using var r = new QuickDataRenderer();
            Font fitted = r.FitFont(g, FieldId.GpsHealth, left, l.GpsHealthFontPx, room, 1f);
            int w = TextRenderer.MeasureText(g, left, fitted, Size.Empty, QuickDataRenderer.Flags).Width;
            Assert.IsTrue(w <= room || fitted.Size <= QuickDataRenderer.MinFitPx + 0.01f, $"{left}: {w} px in {room} px at {fitted.Size} px");
        }

        [Test]
        public void GlitchMessage_ShowsInTheWindow_UntilClearedPlus10s()
        {
            var source = new FakeSource();
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            source.Next = Gps(1.2, 0.2, true, GpsMessage.Glitch);
            f.RefreshNow();
            Assert.AreEqual("GLITCH", f.State.Field(FieldId.GpsHealth).Value);
            Assert.AreEqual(Tone.Critical, f.State.Field(FieldId.GpsHealth).Tone);

            now = now.AddSeconds(30);
            source.Next = Gps(1.2, 0.2);
            f.RefreshNow();
            Assert.AreEqual("GLITCH", f.State.Field(FieldId.GpsHealth).Value, "still active");

            source.Next = Gps(1.2, 0.2, true, GpsMessage.GlitchCleared);
            f.RefreshNow();
            now = now.AddSeconds(10.5);
            source.Next = Gps(1.2, 0.2);
            f.RefreshNow();
            Assert.AreEqual("±1.20 m", f.State.Field(FieldId.GpsHealth).Value);
        }

        [Test]
        public void PositionJump_ShowsInTheWindow()
        {
            var source = new FakeSource();
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            source.Next = Gps(1.5, 0.2);
            f.RefreshNow();
            now = now.AddSeconds(1);
            source.Next = Gps(1.5, 0.2, lat: 50.45 + (46 / 111195.0));
            f.RefreshNow();
            Assert.AreEqual("JUMP 46 m", f.State.Field(FieldId.GpsHealth).Value);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.GpsHealth).Tone);
        }
    }

    [TestFixture]
    public class SideBySideSettingsTests
    {
        private string _dir = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qd-seed-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => System.IO.Directory.Delete(_dir, true);

        [Test]
        public void Seed_CopiesTheNormalSettingsOnce_AndNeverChangesThem()
        {
            string main = System.IO.Path.Combine(_dir, "settings.ini"), preview = System.IO.Path.Combine(_dir, "settings-new.ini");
            System.IO.File.WriteAllText(main, "QuickData_BattWarnV=48.5\n");
            DateTime stamp = System.IO.File.GetLastWriteTimeUtc(main);
            Assert.IsTrue(FileSettingsStore.SeedOnce(main, preview), "first start: copied");
            Assert.AreEqual("QuickData_BattWarnV=48.5\n", System.IO.File.ReadAllText(preview));
            System.IO.File.WriteAllText(preview, "own=1\n");
            Assert.IsFalse(FileSettingsStore.SeedOnce(main, preview), "later starts: the preview keeps its own file");
            Assert.AreEqual("own=1\n", System.IO.File.ReadAllText(preview));
            Assert.AreEqual("QuickData_BattWarnV=48.5\n", System.IO.File.ReadAllText(main), "the normal file is never changed");
            Assert.AreEqual(stamp, System.IO.File.GetLastWriteTimeUtc(main));
        }

        [Test]
        public void Seed_NoSourceOrBadPath_DoesNothingAndNeverThrows()
        {
            Assert.IsFalse(FileSettingsStore.SeedOnce(System.IO.Path.Combine(_dir, "missing.ini"), System.IO.Path.Combine(_dir, "new.ini")));
            Assert.IsFalse(System.IO.File.Exists(System.IO.Path.Combine(_dir, "new.ini")));
            string main = System.IO.Path.Combine(_dir, "settings.ini");
            System.IO.File.WriteAllText(main, "x=1\n");
            Assert.IsFalse(FileSettingsStore.SeedOnce(main, System.IO.Path.Combine(_dir, "no-such-dir", "new.ini")));
        }

        [Test]
        public void NormalBuild_UsesTheNormalNames()
        {
            Assert.AreEqual("Quick Data", Edition.PluginName);
            Assert.AreEqual("Quick Data window", Edition.MenuText);
            Assert.AreEqual("settings.ini", Edition.SettingsFile);
            Assert.AreEqual(Edition.WindowTitle, QuickDataForm.WindowTitle);
        }
    }
}

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class ExtraLoadAndSensorLimitTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private DateTime _now;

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

    [TestFixture]
    public class SensorLimitDrawingTests
    {
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Snap(bool atLimit) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 98, 14, 2950, 47.4, 327.67, "Auto", "SYSID 1", 0, 3.1, 21375, 64000, true, 3,
                currentAtLimit: atLimit);

        private static int Count(Bitmap bmp, Rectangle area, Color c, int tol)
        {
            int n = 0;
            for (int y = Math.Max(0, area.Top); y < Math.Min(bmp.Height, area.Bottom); y++)
            {
                for (int x = Math.Max(0, area.Left); x < Math.Min(bmp.Width, area.Right); x++)
                {
                    Color p = bmp.GetPixel(x, y);
                    if (Math.Abs(p.R - c.R) <= tol && Math.Abs(p.G - c.G) <= tol && Math.Abs(p.B - c.B) <= tol)
                    {
                        n++;
                    }
                }
            }

            return n;
        }

        [Test]
        public void Tag_DrawnYellow_LeftOfTheCurrentLabel_OnlyWhenAtLimit()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Box row = layout.Row(FieldId.Current);
            var lowerLeft = Rectangle.Round(new RectangleF(row.X + layout.CardPadX, row.Y + (row.Height * 0.55f), (row.Width / 2f) - layout.CardPadX, row.Height * 0.45f));
            using Bitmap on = RendererTests.Render(P.Build(Snap(true)));
            using Bitmap off = RendererTests.Render(P.Build(Snap(false)));
            Assert.IsTrue(Count(on, lowerLeft, Theme.Yellow, 12) > 40, "yellow tag drawn");
            Assert.AreEqual(0, Count(off, lowerLeft, Theme.Yellow, 12), "no tag once the current dropped");
        }

        [Test]
        public void Tag_ChangesNothingElse_OutsideTheCurrentRow()
        {
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Box row = layout.Row(FieldId.Current);
            using Bitmap on = RendererTests.Render(P.Build(Snap(true)));
            using Bitmap off = RendererTests.Render(P.Build(Snap(false)));
            int differ = 0;
            for (int y = 0; y < on.Height; y++)
            {
                if (y >= row.Y && y < row.Y + row.Height) continue;
                for (int x = 0; x < on.Width; x++)
                {
                    if (on.GetPixel(x, y) != off.GetPixel(x, y)) differ++;
                }
            }

            Assert.AreEqual(0, differ, "battery, time and footer look the same");
        }
    }
}

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class SettingsWriteRaceTests
    {
        private string _dir = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qd-race-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => System.IO.Directory.Delete(_dir, true);

        [Test]
        public void ManyBackgroundSaves_TheNewestAlwaysReachesTheDisk()
        {
            // A save queued just as the writer finishes must not be left behind.
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var store = new FileSettingsStore(path);
            var rnd = new Random(3);
            int stuck = 0;
            for (int round = 0; round < 300; round++)
            {
                for (int i = 0; i < 1 + rnd.Next(3); i++)
                {
                    store.Write("k", round.ToString(CultureInfo.InvariantCulture) + "." + i.ToString(CultureInfo.InvariantCulture));
                    store.FlushInBackground();
                    if (rnd.Next(2) == 0) System.Threading.Thread.SpinWait(rnd.Next(20000));
                }

                if (!store.WaitForBackgroundWrites(2000))
                {
                    stuck++;
                    store.FlushInBackground(); // let the next round carry on
                    store.WaitForBackgroundWrites(2000);
                }
            }

            Assert.AreEqual(0, stuck, "saves left unwritten");
            Assert.IsTrue(System.IO.File.ReadAllText(path).Contains("k=299."), "newest text on disk");
        }

        [Test]
        public void ASaveArrivingAsTheWriterStops_IsStillWritten()
        {
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var store = new FileSettingsStore(path);
            bool once = true;
            store.TestWriterIdle = () =>
            {
                if (!once) return;
                once = false;
                store.Write("k", "late");
                store.FlushInBackground(); // the writer still counts as running here
            };
            store.Write("k", "first");
            store.FlushInBackground();
            Assert.IsTrue(store.WaitForBackgroundWrites(3000), "nothing left waiting");
            Assert.IsTrue(System.IO.File.ReadAllText(path).Contains("k=late"), "the late save reached the disk");
        }

        [Test]
        public void ReopeningRightAfterClosing_ReadsWhatTheClosedWindowSaved()
        {
            // The window opens a new store each time; the old one may still be writing (slow disk).
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var first = FileSettingsStore.Open(path); // as the window does
            first.Write(QuickDataOptions.KeyPackBaseline, "1000");
            first.Flush();
            first.TestWriteDelay = () => System.Threading.Thread.Sleep(300);
            first.Write(QuickDataOptions.KeyPackBaseline, "61030"); // "New pack" just before closing
            first.FlushInBackground();

            var second = FileSettingsStore.Open(path); // reopened at once
            Assert.AreEqual("61030", second.Read(QuickDataOptions.KeyPackBaseline), "the new window sees the newest pack state");
        }

        [Test]
        public void DiskStuckLongerThanTheWait_NewWindowStartsFromTheLastValues()
        {
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var first = FileSettingsStore.Open(path);
            first.Write(QuickDataOptions.KeyPackBaseline, "1000");
            first.Flush();
            var release = new System.Threading.ManualResetEventSlim(false);
            first.TestWriteDelay = () => release.Wait(10000);
            first.Write(QuickDataOptions.KeyPackBaseline, "61030");
            first.FlushInBackground();
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var second = FileSettingsStore.Open(path);
                Assert.IsTrue(sw.ElapsedMilliseconds < FileSettingsStore.OpenWaitMs + 1500, "the wait is bounded");
                Assert.AreEqual("61030", second.Read(QuickDataOptions.KeyPackBaseline), "newest values, not the old file");
            }
            finally
            {
                release.Set();
                first.WaitForBackgroundWrites(5000);
            }
        }
    }
}

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class MenuChoicesAndRangeTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private DateTime _now;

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
