using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class ThemeTests
    {
        private static readonly TelemetryPresenter Presenter = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        // The shared menu belongs to the thread that built it (see MenuChoicesAndRangeTests), and Theme.Current is process-wide.
        [TearDown]
        public void TearDown()
        {
            WindowMenu.DisposeShared();
            Theme.Current = Palettes.Default;
        }

        private static double Lum(Color c)
        {
            double Ch(int v)
            {
                double x = v / 255.0;
                return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
            }

            return (0.2126 * Ch(c.R)) + (0.7152 * Ch(c.G)) + (0.0722 * Ch(c.B));
        }

        private static double Contrast(Color a, Color b)
        {
            double x = Lum(a), y = Lum(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static readonly PropertyInfo[] ColourProperties = typeof(Palette).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.PropertyType == typeof(Color)).ToArray();

        [Test]
        public void ThereAreSixThemes_ImprovedFirst_NamesUnique_AndTheMenuHasRoom()
        {
            Assert.AreEqual(6, Palettes.All.Length);
            Assert.AreEqual("Improved", Palettes.Default.Name);
            Assert.AreEqual(Palettes.All.Length, Palettes.All.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.IsTrue(Palettes.All.Length <= WindowMenu.ThemeSlotCount, "more themes than menu slots");
        }

        [Test]
        public void Find_IsCaseInsensitive_AndFallsBackToTheDefault()
        {
            Assert.AreSame(Palettes.All[1], Palettes.Find(Palettes.All[1].Name.ToUpperInvariant()));
            Assert.AreSame(Palettes.All[1], Palettes.Find("  " + Palettes.All[1].Name + " "));
            Assert.AreSame(Palettes.Default, Palettes.Find("no such theme"));
            Assert.AreSame(Palettes.Default, Palettes.Find(null));
            Assert.AreSame(Palettes.Default, Palettes.Find(string.Empty));
        }

        [Test]
        public void EveryThemeSetsEveryColour()
        {
            Assert.IsTrue(ColourProperties.Length > 40, "colour properties found by reflection");
            foreach (Palette p in Palettes.All)
            {
                foreach (PropertyInfo prop in ColourProperties)
                {
                    Assert.IsFalse(((Color)prop.GetValue(p)!).IsEmpty, p.Name + "." + prop.Name + " is not set");
                }
            }
        }

        [Test]
        public void Labels_AreReadable_OnTheirCards()
        {
            foreach (Palette p in Palettes.All)
            {
                Assert.IsTrue(Contrast(p.TealLabel, p.Teal) >= 4.5, p.Name + " flight labels " + Contrast(p.TealLabel, p.Teal).ToString("0.0", CultureInfo.InvariantCulture));
                Assert.IsTrue(Contrast(Color.White, p.Teal) >= 4.5, p.Name + " flight values");
                Assert.IsTrue(Contrast(p.SlateLabel, p.Slate) >= 4.5, p.Name + " power labels");
                Assert.IsTrue(Contrast(p.NavyLabel, p.Navy) >= 4.5, p.Name + " battery labels");
                Assert.IsTrue(Contrast(Color.White, p.Navy) >= 4.5, p.Name + " battery values");
                Assert.IsTrue(Contrast(Color.White, p.GpsGood) >= 4.5, p.Name + " GPS 3D strip");
                Assert.IsTrue(Contrast(p.HealthCalmText, p.HealthCalm) >= 4.5, p.Name + " GPS health line");
                foreach (Color status in new[] { p.Green, p.Yellow, p.Red, p.Cold })
                {
                    Assert.IsTrue(Contrast(status, p.Slate) >= 4.5, p.Name + " status colour on the power card");
                    Assert.IsTrue(Contrast(status, p.Navy) >= 4.5, p.Name + " status colour on the battery card");
                }
            }
        }

        [Test]
        public void ModeCards_HoldTheirWhiteText_AndNeverRepeatAStatusColour()
        {
            foreach (Palette p in Palettes.All)
            {
                Color[] modes = { p.ModeAuto, p.ModeLoiter, p.ModeDanger, p.ModeRtl, p.ModeAltHoldTop, p.ModeAltHoldBottom, p.ModeAltHold, p.ModeOther };
                foreach (Color m in modes)
                {
                    Assert.IsTrue(Contrast(Color.White, m) >= 3.0, p.Name + " mode text on " + m); // 22 px bold: large text
                    foreach (Color status in new[] { p.Green, p.Yellow, p.Red })
                    {
                        int distance = Math.Abs(m.R - status.R) + Math.Abs(m.G - status.G) + Math.Abs(m.B - status.B);
                        Assert.IsTrue(distance > 120, p.Name + " mode colour " + m + " too close to a status colour " + status);
                    }
                }
            }
        }

        [Test]
        public void TheDefaultTheme_IsTheFormsTheme_WhenNothingIsSaved()
        {
            Theme.Current = Palettes.All[2];
            using var f = new QuickDataForm(new FakeSource(), new MemoryStore(), null, () => new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
            Assert.AreSame(Palettes.Default, Theme.Current);
            Assert.AreEqual(Theme.Background, f.BackColor);
        }

        [Test]
        public void ASavedTheme_IsUsedAtStart_AnUnknownOneIsNot()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyTheme, Palettes.All[3].Name);
            using (new QuickDataForm(new FakeSource(), store, null, () => DateTime.UtcNow))
            {
                Assert.AreSame(Palettes.All[3], Theme.Current);
            }

            store.Write(QuickDataOptions.KeyTheme, "gone");
            using (new QuickDataForm(new FakeSource(), store, null, () => DateTime.UtcNow))
            {
                Assert.AreSame(Palettes.Default, Theme.Current);
            }
        }

        [Test]
        public void Menu_ListsEveryTheme_TicksTheCurrentOne_AndAClickSwitchesAndSavesOnlyThatKey()
        {
            var store = new MemoryStore();
            using var f = new QuickDataForm(new FakeSource(), store, null, () => new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
            f.UpdateMenu();
            Assert.AreEqual("✓Improved | Graphite | Night ops | High contrast | Ocean | Warm sand", WindowMenu.Shared.ThemeItems);
            WindowMenu.Shared.ClickTheme(4); // Ocean
            Assert.AreSame(Palettes.All[4], Theme.Current);
            Assert.AreEqual(Theme.Background, f.BackColor);
            Assert.AreEqual("Ocean", store.Values[QuickDataOptions.KeyTheme]);
            Assert.AreEqual(1, store.Values.Count, "only the theme key is written by the click");
            f.UpdateMenu();
            Assert.AreEqual("Improved | Graphite | Night ops | High contrast | ✓Ocean | Warm sand", WindowMenu.Shared.ThemeItems);
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void ASwitchRepaintsTheCachedLayer_WithTheSameRenderer()
        {
            ViewState state = Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 1, 100, 49, 20, "RTL", "SYSID 1", 0));
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using var r = new QuickDataRenderer();
            var layout = new WindowLayout(bmp.Width, bmp.Height, 1f);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                r.Draw(g, layout, state, "Quick Data", true, HitZone.Client);
            }

            Color probe = bmp.GetPixel(2, bmp.Height / 2);
            Assert.AreEqual(Palettes.Default.Background.ToArgb(), probe.ToArgb(), "default window colour");

            Theme.Current = Palettes.Find("High contrast");
            using (Graphics g = Graphics.FromImage(bmp))
            {
                r.Draw(g, layout, state, "Quick Data", true, HitZone.Client);
            }

            Assert.AreEqual(Color.Black.ToArgb(), bmp.GetPixel(2, bmp.Height / 2).ToArgb(), "the new theme's window colour, from a rebuilt layer");
        }

        [Test]
        public void Temperature_IsDrawnInTheBattRow_AndNothingIsDrawnWithoutIt()
        {
            TelemetrySnapshot Snap(double t, bool held = false) => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 1, 100, 49, 20, "RTL", "SYSID 1", 0, batteryTempC: t, tempColdHeld: held);
            Box row = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f).Row(FieldId.BatteryVoltage);
            var left = new Rectangle((int)row.X + 6, (int)row.Y, (int)(row.Width * 0.4f), (int)row.Height);

            int Ink(ViewState s, Color c)
            {
                using Bitmap b = RendererTests.Render(s);
                int n = 0;
                for (int y = left.Top; y < left.Bottom; y++)
                {
                    for (int x = left.Left; x < left.Right; x++)
                    {
                        Color p = b.GetPixel(x, y);
                        if (Math.Abs(p.R - c.R) < 30 && Math.Abs(p.G - c.G) < 30 && Math.Abs(p.B - c.B) < 30)
                        {
                            n++;
                        }
                    }
                }

                return n;
            }

            Assert.AreEqual(0, Ink(Presenter.Build(Snap(double.NaN)), Theme.SlateUnit), "no sensor: nothing drawn");
            Assert.IsTrue(Ink(Presenter.Build(Snap(24)), Theme.SlateUnit) > 20, "normal temperature in the soft white");
            Assert.IsTrue(Ink(Presenter.Build(Snap(-7)), Theme.Cold) > 20, "cold in the cold colour");
            Assert.IsTrue(Ink(Presenter.Build(Snap(0, held: true)), Theme.Cold) > 20, "held zero in the cold colour");
            Assert.IsTrue(Ink(Presenter.Build(Snap(52)), Theme.Yellow) > 20, "warm in yellow");
            Assert.IsTrue(Ink(Presenter.Build(Snap(63)), Theme.Red) > 20, "hot in red");
        }

        [Test]
        public void SwitchItems_FollowTheSettings_AndAClickWritesOnlyItsKey()
        {
            var store = new MemoryStore();
            var source = new FakeSource();
            using var f = new QuickDataForm(source, store, null, () => new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
            f.UpdateMenu();
            ToolStripMenuItem Item(string text) => f.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == text);
            Assert.IsTrue(Item("Battery temperature").Checked, "on by default");
            Assert.IsFalse(Item("Rounded corners").Checked, "off by default");
            Assert.IsNull(f.Region);

            int before = store.Values.Count;
            Item("Rounded corners").PerformClick();
            Assert.AreEqual("true", store.Values[QuickDataOptions.KeyRoundedCorners]);
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyBattTemp));
            Assert.IsTrue(store.Values.Count <= before + 1 + 1);
            Assert.IsNotNull(f.Region, "the window has a shape");
            Assert.IsTrue(f.Renderer.Rounded);

            Item("Battery temperature").PerformClick();
            Assert.AreEqual("false", store.Values[QuickDataOptions.KeyBattTemp]);
            f.UpdateMenu();
            Assert.IsFalse(Item("Battery temperature").Checked);
            Assert.IsTrue(Item("Rounded corners").Checked);

            Item("Rounded corners").PerformClick();
            Assert.IsNull(f.Region, "square again");
        }

        [Test]
        public void RoundedRegion_CutsTheCorner_AndFollowsAResize()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRoundedCorners, "true");
            using var f = new QuickDataForm(new FakeSource(), store, null, () => new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc));
            f.ApplyShape();
            Assert.IsNotNull(f.Region);
            Assert.IsFalse(f.Region!.IsVisible(0, 0), "corner is cut");
            Assert.IsTrue(f.Region.IsVisible(f.Width / 2, f.Height / 2));
            int w = f.Width;
            f.Width = w + 40;
            f.ApplyShape();
            Assert.IsTrue(f.Region!.IsVisible(w + 20, f.Height / 2), "the region grew with the window");
        }

        [Test]
        public void RoundedBorder_LeavesTheCornerPixelAsWindowColour()
        {
            ViewState state = Presenter.Build(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 1, 100, 49, 20, "RTL", "SYSID 1", 0));
            using var r = new QuickDataRenderer { Rounded = true };
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            var layout = new WindowLayout(bmp.Width, bmp.Height, 1f);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                r.Draw(g, layout, state, "Quick Data", true, HitZone.Client);
            }

            Assert.AreNotEqual(Theme.Border.ToArgb(), bmp.GetPixel(0, 0).ToArgb(), "no square border in the corner");
            Assert.AreEqual(Theme.Border.ToArgb(), bmp.GetPixel(bmp.Width / 2, 0).ToArgb(), "border along the edge");
        }
    }
}
