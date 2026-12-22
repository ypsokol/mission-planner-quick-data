using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class NewPackTests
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

        [Test]
        public void FailedSave_IsShownInYellow_UntilASaveWorks_AndNeverHidesALostLink()
        {
            string dir = Path.Combine(Path.GetTempPath(), "qd-test-" + Guid.NewGuid().ToString("N"));
            bool diskGone = true;
            var store = new FileSettingsStore(Path.Combine(dir, "settings.ini"));
            store.TestWriteDelay = () =>
            {
                if (diskGone)
                {
                    throw new IOException("disk gone");
                }
            };
            try
            {
                using var f = new QuickDataForm(_source, store, null, () => _now);
                _source.Next = Live(30000, armed: true);
                f.RefreshNow();
                string normal = f.State.FooterRight;
                Assert.AreNotEqual(QuickDataForm.NotSavedText, normal);

                store.Flush();
                f.RefreshNow();
                Assert.AreEqual(QuickDataForm.NotSavedText, f.State.FooterRight);
                Assert.AreEqual(Tone.Warning, f.State.FooterRightTone);
                Preview(f);

                f.ConfirmNewPack();
                Assert.AreEqual(QuickDataForm.PackResetText, f.State.FooterRight, "the pilot's own click is answered first");
                _now = _now.AddSeconds(6);
                f.RefreshNow();
                Assert.IsTrue(store.WaitForBackgroundWrites(5000));
                f.RefreshNow();
                Assert.AreEqual(QuickDataForm.NotSavedText, f.State.FooterRight);

                _source.Next = new TelemetrySnapshot(true, TimeSpan.FromSeconds(30), 60, 10, 900, 50.1, 180, "Loiter", "SYSID 1", 0, 0, 30000, 64000, true, 3);
                f.RefreshNow();
                Assert.AreNotEqual(QuickData.Core.LinkState.Ok, f.State.Link);
                Assert.AreNotEqual(QuickDataForm.NotSavedText, f.State.FooterRight, "a lost link is more important");

                _source.Next = Live(30000, armed: true);
                diskGone = false;
                store.Flush();
                f.RefreshNow();
                Assert.AreEqual(normal, f.State.FooterRight);
            }
            finally
            {
                store.WaitForBackgroundWrites(5000);
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, true);
                }
            }
        }

        // For the pilot to look at, when QUICKDATA_PREVIEW_DIR is set.
        private static void Preview(QuickDataForm f)
        {
            string? to = Environment.GetEnvironmentVariable("QUICKDATA_PREVIEW_DIR");
            if (!string.IsNullOrEmpty(to))
            {
                f.Size = new Size((int)(WindowLayout.BaseWidth * f.DpiScale), (int)(WindowLayout.BaseHeight * f.DpiScale));
                using var picture = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(picture, new Rectangle(Point.Empty, f.Size));
                Directory.CreateDirectory(to);
                picture.Save(Path.Combine(to, "not-saved.png"));
            }
        }
    }
}
