using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    /// <summary>Battery profiles in the ⋯ menu, the battery settings window and the interface size.</summary>
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class BatterySettingsTests
    {
        private FakeSource _source = null!;
        private MemoryStore _store = null!;
        private int _saves;

        [SetUp]
        public void SetUp()
        {
            _source = new FakeSource { Next = Samples.Live(48.2) }; // yellow at 14S: under 49.0 V
            _store = new MemoryStore();
            _saves = 0;
        }

        [TearDown]
        public void TearDown() => WindowMenu.DisposeShared();

        private QuickDataForm Open()
        {
            var f = new QuickDataForm(_source, _store, () => _saves++, () => new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc));
            f.Show();
            Application.DoEvents();
            return f;
        }

        private static BatterySettingsForm Settings(QuickDataForm f)
        {
            f.OpenBatterySettings();
            Application.DoEvents();
            Assert.IsNotNull(f.BatterySettings, "window open");
            return f.BatterySettings!;
        }

        private static BatteryProfile Profile(string name, int cells, double cellWarn, double ah = 0, double load = 50)
        {
            BatteryProfile p = BatteryProfile.From(new QuickDataOptions(), name);
            p.Cells = cells;
            p.WarningV = BatteryProfile.PackVolts(cellWarn, cells);
            p.CriticalV = BatteryProfile.PackVolts(cellWarn - 0.1, cells);
            p.CapacityAh = ah;
            p.ExtraLoadW = load;
            return p;
        }

        private void TwoProfiles()
        {
            BatteryProfile a = Profile("Summer", 14, 3.5);
            _store.Write(QuickDataOptions.KeyProfiles, BatteryProfile.FormatAll(new[] { a, Profile("Test 12S", 12, 3.5, 100, 0) }));
            a.Apply(new QuickDataOptions(), _store);
        }

        [Test]
        public void ProfileMenu_IsGreyWithoutProfiles_AndAClickUsesTheProfileAtOnce()
        {
            using (QuickDataForm none = Open())
            {
                none.UpdateMenu();
                Assert.IsFalse(none.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Profile").Enabled);
                none.Close();
            }

            TwoProfiles();
            using QuickDataForm f = Open();
            f.UpdateMenu();
            Assert.AreEqual("✓Summer | Test 12S", WindowMenu.Shared.ProfileItems);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.BatteryVoltage).Tone);

            WindowMenu.Shared.ClickProfile(1);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.BatteryVoltage).Tone, "48.2 V is a full 12S pack");
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("100.0 / ", StringComparison.Ordinal), f.State.Field(FieldId.UsedAh).Value);
            Assert.AreEqual(0.0, f.Options.ExtraLoadW, 1e-9);
            Assert.AreEqual("Test 12S", _store.Values[QuickDataOptions.KeyProfile]);
            f.UpdateMenu();
            Assert.AreEqual("Summer | ✓Test 12S", WindowMenu.Shared.ProfileItems);
            f.Close();
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void ExtraLoadMenu_UpdatesTheProfileInUse_NotTheOthers()
        {
            TwoProfiles();
            using QuickDataForm f = Open();
            f.ChooseExtraLoad(100);
            var saved = BatteryProfile.ParseAll(_store.Values[QuickDataOptions.KeyProfiles]);
            Assert.AreEqual(100.0, saved[0].ExtraLoadW, 1e-9);
            Assert.AreEqual(0.0, saved[1].ExtraLoadW, 1e-9);
            f.ChooseProfile(1);
            f.ChooseProfile(0);
            Assert.AreEqual(100.0, f.Options.ExtraLoadW, 1e-9, "comes back with its profile");
            f.Close();
        }

        [Test]
        public void HandEditOfTheFile_WinsOverTheProfileInUse_ButNeverLosesIt()
        {
            TwoProfiles();
            _store.Write(QuickDataOptions.KeyCurrentWarning, "200");
            using (QuickDataForm f = Open())
            {
                Assert.AreEqual("200", Settings(f).CurrentWarn.Text);
                f.Close();
            }

            _store.Write(QuickDataOptions.KeyWarning, "500"); // 35 V a cell: a profile cannot hold it
            using QuickDataForm g = Open();
            g.ChooseProfile(1);
            Assert.AreEqual(2, BatteryProfile.ParseAll(_store.Values[QuickDataOptions.KeyProfiles]).Count, "both profiles are still there");
            g.Close();
        }

        [Test]
        public void FirstSave_CreatesAProfile_AppliesIt_AndCancelChangesNothing()
        {
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            Assert.AreEqual("Default", s.ProfileName.Text);
            Assert.AreEqual("14S", s.Series.Text);
            Assert.AreEqual("", s.Capacity.Text, "empty = BATT_CAPACITY");
            s.CurrentWarn.Text = "100";
            s.CancelEdit.PerformClick();
            Assert.IsNull(f.BatterySettings, "closed");
            Assert.IsFalse(_store.Values.ContainsKey(QuickDataOptions.KeyProfiles));
            Assert.AreEqual(250.0, f.Options.CurrentWarningA, 1e-9);

            s = Settings(f);
            s.ProfileName.Text = "Мой 12S";
            s.Series.SelectedIndex = 11;
            s.CellWarn.Text = "3,5"; // a comma works too
            s.CellCrit.Text = "3.42";
            Assert.AreEqual("42.00 / 41.04", s.PackText);
            s.Capacity.Text = "121.5";
            s.CurrentWarn.Text = "10";
            s.SpeedWarn.Text = "8";
            int saves = _saves;
            s.SaveButton.PerformClick();
            Assert.IsNull(f.BatterySettings, "closed after Save");
            Assert.IsTrue(_saves > saves, "written to the file");
            Assert.AreEqual(42.0, f.Options.BatteryWarningV, 1e-9);
            Assert.AreEqual(Tone.Good, f.State.Field(FieldId.BatteryVoltage).Tone);
            Assert.AreEqual(Tone.Warning, f.State.Field(FieldId.GroundSpeed).Tone, "8.44 m/s from 8");
            Assert.IsTrue(f.State.Field(FieldId.UsedAh).Value.StartsWith("121.5 / ", StringComparison.Ordinal));
            QuickDataOptions next = QuickDataOptions.Load(_store);
            Assert.AreEqual("Мой 12S", next.ProfileName);
            Assert.AreEqual(12, next.Cells);
            Assert.AreEqual(10.0, next.CurrentWarningA, 1e-9);
            f.Close();
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void AWrongValue_IsNamed_NotSaved_AndTheWindowStaysOpen()
        {
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            s.CellCrit.Text = "abc";
            Assert.IsTrue(s.PackText.EndsWith("/ --", StringComparison.Ordinal), s.PackText);
            s.SaveButton.PerformClick();
            Assert.IsTrue(s.Error.Text.StartsWith("Cell voltage", StringComparison.Ordinal), s.Error.Text);
            Assert.IsTrue(ReferenceEquals(s, f.BatterySettings), "still open");
            Assert.IsFalse(_store.Values.ContainsKey(QuickDataOptions.KeyProfiles));
            s.CellCrit.Text = "3.4";
            s.SaveButton.PerformClick();
            Assert.IsTrue(_store.Values.ContainsKey(QuickDataOptions.KeyProfiles), "corrected: saved");
            f.Close();
        }

        [Test]
        public void New_Rename_Switch_Delete()
        {
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            Assert.IsFalse(s.DeleteButton.Enabled, "the only profile stays");
            s.NewButton.PerformClick();
            Assert.AreEqual("Profile 2", s.ProfileName.Text);
            s.ProfileName.Text = "default";
            s.SaveButton.PerformClick();
            Assert.AreEqual("This name is already used", s.Error.Text);
            s.ProfileName.Text = "Second";
            s.CurrentWarn.Text = "x";
            s.Profile.SelectedIndex = 0; // refused until the value is right
            Assert.AreEqual(1, s.Profile.SelectedIndex);
            Assert.AreEqual("Second", s.ProfileName.Text);
            s.CurrentWarn.Text = "120";
            s.Profile.SelectedIndex = 0;
            Assert.AreEqual("Default", s.ProfileName.Text);
            Assert.AreEqual("250", s.CurrentWarn.Text);
            Assert.AreEqual("Second", s.Profile.Items[1], "renamed in the list");
            s.Profile.SelectedIndex = 1;
            Assert.AreEqual("120", s.CurrentWarn.Text, "the edit was kept");
            s.SaveButton.PerformClick();
            f.UpdateMenu();
            Assert.AreEqual("Default | ✓Second", WindowMenu.Shared.ProfileItems);

            s = Settings(f);
            Assert.AreEqual("Second", s.ProfileName.Text, "opens on the profile in use");
            s.DeleteButton.PerformClick();
            Assert.AreEqual("Default", s.ProfileName.Text);
            f.UpdateMenu();
            Assert.AreEqual("Default | ✓Second", WindowMenu.Shared.ProfileItems, "not before Save");
            s.SaveButton.PerformClick();
            f.UpdateMenu();
            Assert.AreEqual("✓Default", WindowMenu.Shared.ProfileItems);
            Assert.AreEqual(250.0, f.Options.CurrentWarningA, 1e-9);

            s = Settings(f);
            for (int i = 1; i < BatteryProfile.MaxProfiles; i++)
            {
                s.NewButton.PerformClick();
            }

            Assert.AreEqual(BatteryProfile.MaxProfiles, s.Profile.Items.Count);
            Assert.IsFalse(s.NewButton.Enabled, "ten are the most");
            f.Close();
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void OneWindow_NotOwned_OnScreen_ClosesWithTheMainWindow()
        {
            QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            Assert.IsTrue(ReferenceEquals(s, Settings(f)), "a second click shows the same window");
            Assert.IsNull(s.Owner);
            Assert.IsFalse(s.Modal, "a modal window would block Mission Planner");
            Assert.IsTrue(Screen.FromControl(f).WorkingArea.Contains(s.Bounds), s.Bounds.ToString());
            Assert.IsFalse(s.Bounds.IntersectsWith(f.Bounds), "beside the window, not over it");
            f.ShuttingDown = true;
            f.Close();
            Assert.IsTrue(s.IsDisposed, "Mission Planner's exit leaves no window behind");
            Assert.AreEqual(0, f.CaughtFaults);
            f.Dispose();
        }

        [Test]
        public void FaultsInTheSettingsWindow_AreCaught_AndTheEditsStay()
        {
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            f.InjectFault = w => w == "save battery settings" || w == "battery settings";
            s.SaveButton.PerformClick();
            Assert.AreEqual(1, f.CaughtFaults);
            Assert.IsTrue(ReferenceEquals(s, f.BatterySettings), "not closed without saving");
            f.OpenBatterySettings();
            Assert.AreEqual(2, f.CaughtFaults);
            f.InjectFault = null;
            f.Close();
        }

        [TestCase(75, 0)]
        [TestCase(120, 2)]
        public void InterfaceSize_ScalesTheWindow_KeepsTheDockedSide_AndIsRemembered(int percent, int item)
        {
            Rectangle wa = Screen.PrimaryScreen!.WorkingArea;
            Rectangle shown;
            using (QuickDataForm f = Open())
            {
                float dpi = f.DpiScale;
                f.Location = new Point(wa.Right - f.Width, wa.Top);
                f.UpdateMenu();
                Assert.AreEqual("75 % | ✓100 % | 120 %", WindowMenu.Shared.SizeItems);
                WindowMenu.Shared.ClickSize(item);
                Assert.AreEqual(dpi * percent / 100f, f.DpiScale, 1e-4);
                Assert.AreEqual(WindowLayout.BaseWidth * f.DpiScale, f.Width, 1.01);
                Assert.AreEqual(WindowLayout.BaseHeight * f.DpiScale, f.Height, 1.01);
                Assert.AreEqual(wa.Right, f.Right, "stays docked on the right");
                Assert.AreEqual(wa.Top, f.Top, "the top row stays on the screen");
                Assert.AreEqual(f.DpiScale, f.CurrentLayout.Dpi, 1e-4);
                shown = f.Bounds;
                f.Close();
                Assert.AreEqual(0, f.CaughtFaults);
            }

            using QuickDataForm again = Open();
            Assert.AreEqual(shown, again.Bounds, "the same after a restart");
            again.UpdateMenu();
            Assert.IsTrue(WindowMenu.Shared.SizeItems.Contains("✓" + percent + " %"), WindowMenu.Shared.SizeItems);
            WindowMenu.Shared.ClickSize(1);
            Assert.AreEqual(WindowLayout.BaseWidth * again.DpiScale, again.Width, 2.01, "back to 100 %");
            again.Close();
        }

        [Test]
        public void SaveWithoutEdits_ChangesNoValue_AlsoNotInAProfileOnlyLookedAt()
        {
            BatteryProfile odd = Profile("Odd", 13, 3.5);
            odd.WarningV = 45.55; // 3.50385 V a cell: more decimals than the field shows
            odd.CriticalV = 44.44;
            _store.Write(QuickDataOptions.KeyProfiles, BatteryProfile.FormatAll(new[] { BatteryProfile.From(new QuickDataOptions(), "Default"), odd }));
            _store.Write(QuickDataOptions.KeyProfile, "Default");
            string before = _store.Values[QuickDataOptions.KeyProfiles];
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            Assert.AreEqual("49.00 / 47.90", s.PackText, "the limits in use, exactly");
            s.Profile.SelectedIndex = 1;
            Assert.AreEqual("45.55 / 44.44", s.PackText);
            s.Profile.SelectedIndex = 0;
            s.SaveButton.PerformClick();
            Assert.AreEqual(before, _store.Values[QuickDataOptions.KeyProfiles]);
            Assert.AreEqual(47.9, f.Options.BatteryCriticalV, 1e-9);
            f.Close();
        }

        [Test]
        public void AFullList_WithoutTheProfileInUse_LosesNothing()
        {
            _store.Write(QuickDataOptions.KeyProfiles, BatteryProfile.FormatAll(Enumerable.Range(0, 10).Select(i => Profile("P" + i, 14, 3.5))));
            _store.Write(QuickDataOptions.KeyProfile, "Gone");
            using QuickDataForm f = Open();
            Settings(f).SaveButton.PerformClick();
            var left = BatteryProfile.ParseAll(_store.Values[QuickDataOptions.KeyProfiles]);
            Assert.AreEqual("P0,P1,P2,P3,P4,P5,P6,P7,P8,P9", string.Join(",", left.Select(p => p.Name)));
            f.Close();
        }

        [Test]
        public void MenuChoices_ThatTheOpenSettingsWindowWouldUndo_AreGreyMeanwhile()
        {
            TwoProfiles();
            using QuickDataForm f = Open();
            bool Usable(string text) => f.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == text).Enabled;
            Assert.IsTrue(Usable("Profile") && Usable("Extra load"));
            BatterySettingsForm s = Settings(f);
            Assert.IsFalse(Usable("Profile") || Usable("Extra load"), "one place to change them at a time");
            Assert.IsTrue(Usable("New pack…") && Usable("Theme"), "the rest stays usable");
            s.Close();
            Assert.IsTrue(Usable("Profile") && Usable("Extra load"));
            f.Close();
        }

        [Test]
        public void SettingsWindow_NeverShowsAnywhereButItsPlace()
        {
            var place = new Point(140, 90);
            Point? firstSeen = null;
            using var s = new BatterySettingsForm(Array.Empty<BatteryProfile>(), Profile("A", 14, 3.5), double.NaN,
                (what, action) => action(), (list, selected) => { }, size => place);
            s.VisibleChanged += (o, e) => firstSeen ??= s.Location;
            s.Show();
            Assert.AreEqual(place, firstSeen);
            s.Close();
        }

        [Test]
        public void LimitFields_SayTheirColour_ToAScreenReader()
        {
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            Assert.AreEqual("Cell voltage below, yellow", s.CellWarn.AccessibleName);
            Assert.AreEqual("Current from, red", s.CurrentCrit.AccessibleName);
            Assert.AreEqual("Ground speed from, red", s.SpeedCrit.AccessibleName);
            f.Close();
        }

        [Test]
        [Category("Long")]
        public void OpenAndClose150Times_NoLeak()
        {
            using QuickDataForm f = Open();
            void Cycle()
            {
                BatterySettingsForm s = Settings(f);
                s.NewButton.PerformClick();
                s.Close();
                Application.DoEvents();
            }

            long Memory()
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                return GC.GetTotalMemory(true);
            }

            for (int i = 0; i < 20; i++)
            {
                Cycle();
            }

            long before = Memory();
            for (int i = 0; i < 150; i++)
            {
                Cycle();
            }

            long grown = Memory() - before;
            Assert.IsTrue(grown < 1_000_000, $"memory grew {grown / 1024} KB over 150 windows");
            Assert.AreEqual(1, Application.OpenForms.Count, "only the Quick Data window");
            f.Close();
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [TestCase(120, 1f, 816, true)]
        [TestCase(120, 1f, 815, false)] // for example a 768 px laptop screen
        [TestCase(120, 1.5f, 1040, false)]
        [TestCase(100, 1f, 600, true)]  // never blocks the normal size
        [TestCase(75, 2f, 600, true)]
        public void InterfaceSize_IsOfferedOnlyWhenEveryRowFits(int percent, float monitor, int workHeight, bool fits)
        {
            Assert.AreEqual(fits, QuickDataForm.SizeFits(percent, monitor, workHeight));
        }

        [Test]
        public void SavedSizeTooBigForThisScreen_Uses100_AndKeepsTheSavedChoice()
        {
            _store.Write(QuickDataOptions.KeyInterfaceSize, "200");
            using QuickDataForm f = Open();
            bool fits = Screen.FromControl(f).WorkingArea.Height >= WindowLayout.BaseHeight * 2; // only on a very tall screen
            Assert.AreEqual(fits ? 200 : 100, f.Options.InterfaceSizePct);
            Assert.AreEqual((int)(WindowLayout.BaseHeight * f.DpiScale), f.Height, "every row visible");
            f.Close();
            Assert.AreEqual("200", _store.Values[QuickDataOptions.KeyInterfaceSize], "comes back on a bigger screen");
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void InterfaceSize_WithSeeThroughRoundedEnlargedWindow()
        {
            _store.Write(QuickDataOptions.KeyBackgroundOpacity, "40");
            _store.Write(QuickDataOptions.KeyRoundedCorners, "true");
            using QuickDataForm f = Open();
            f.Size = new Size(f.Width + 60, f.Height + 20);
            Size start = f.Size;
            foreach (int percent in new[] { 75, 120, 50, 100 })
            {
                f.ChooseInterfaceSize(percent);
                for (int i = 0; i < 5; i++)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }

                Assert.AreEqual(start.Width * percent / 100.0, f.Width, 4, percent + " %");
                Assert.AreEqual(start.Height * percent / 100.0, f.Height, 4, percent + " %");
                Assert.IsTrue(f.Height >= (int)(WindowLayout.BaseHeight * f.DpiScale), "no row is cut off");
                Assert.IsNotNull(f.Region, "still rounded");
            }

            Assert.AreEqual(LayeredSurface.Supported, f.IsLayered);
            f.Close();
            Assert.AreEqual(0, f.CaughtFaults);
        }

        /// <summary>Writes a picture of the settings window when QUICKDATA_PREVIEW_DIR is set.</summary>
        [Test]
        public void WriteSettingsPreview()
        {
            string? dir = Environment.GetEnvironmentVariable("QUICKDATA_PREVIEW_DIR");
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }

            TwoProfiles();
            using QuickDataForm f = Open();
            BatterySettingsForm s = Settings(f);
            using var bmp = new Bitmap(s.Width, s.Height);
            s.DrawToBitmap(bmp, new Rectangle(Point.Empty, s.Size));
            Directory.CreateDirectory(dir);
            bmp.Save(Path.Combine(dir, "battery-settings.png"), System.Drawing.Imaging.ImageFormat.Png);
            f.Close();
        }
    }
}
