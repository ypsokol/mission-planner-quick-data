using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class BackgroundOpacityTests
    {
        private static readonly Func<DateTime> Clock = () => new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

        [TearDown]
        public void TearDown()
        {
            WindowMenu.DisposeShared();
            LayeredSurface.Failed = false;
        }

        [Test]
        public void BackgroundArgb_IsPremultiplied_AndNeverFullyClear()
        {
            var bg = Color.FromArgb(0x20, 0x40, 0x80);
            Assert.AreEqual(unchecked((int)0xFF204080), LayeredSurface.BackgroundArgb(bg, 100));
            int half = LayeredSurface.BackgroundArgb(bg, 50);
            Assert.AreEqual(128, (half >> 24) & 0xFF);
            Assert.AreEqual(((0x20 * 128) + 127) / 255, (half >> 16) & 0xFF, "colour is multiplied by alpha");
            Assert.AreEqual(1, (LayeredSurface.BackgroundArgb(bg, 0) >> 24) & 0xFF, "0 % keeps alpha 1: alpha 0 would let the mouse through");
        }

        [Test]
        public void KeyRow_OnlyTheBackgroundColourGetsTheOpacity()
        {
            int bg = 0x204080;
            int clear = LayeredSurface.BackgroundArgb(Color.FromArgb(bg), 20);
            int[] row = { bg, 0x00FFFFFF & 0x8BD45B, bg | unchecked((int)0xFF000000) & 0x7FFFFFFF, 0x204081 };
            LayeredSurface.KeyRow(row, row.Length, bg, clear);
            Assert.AreEqual(clear, row[0]);
            Assert.AreEqual(unchecked((int)0xFF8BD45B), row[1], "a card or text pixel is solid");
            Assert.AreEqual(clear, row[2], "the unused top byte of the picture is ignored");
            Assert.AreEqual(unchecked((int)0xFF204081), row[3], "one step off the background colour is already solid");
        }

        [Test]
        public void Menu_HasSixSteps_TickFollowsTheSetting_AClickWritesOnlyItsKey()
        {
            var store = new MemoryStore();
            using var f = new QuickDataForm(new FakeSource(), store, null, Clock);
            f.UpdateMenu();
            ToolStripMenuItem Parent() => f.WindowMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Background opacity");
            Assert.AreEqual("✓100 % (solid) | 80 % | 60 % | 40 % | 20 % | 0 %", Describe(Parent()));
            Assert.IsFalse(f.IsLayered, "solid by default");

            int before = store.Values.Count;
            Parent().DropDownItems.OfType<ToolStripMenuItem>().Single(i => i.Text == "40 %").PerformClick();
            Assert.AreEqual("40", store.Values[QuickDataOptions.KeyBackgroundOpacity]);
            Assert.AreEqual(before + 1, store.Values.Count);
            Assert.AreEqual(40, f.Options.BackgroundOpacityPct);
            Assert.AreEqual(LayeredSurface.Supported, f.IsLayered);
            f.UpdateMenu();
            Assert.AreEqual("100 % (solid) | 80 % | 60 % | ✓40 % | 20 % | 0 %", Describe(Parent()));
            Assert.AreEqual(0, f.CaughtFaults);
        }

        private static string Describe(ToolStripMenuItem parent) =>
            string.Join(" | ", parent.DropDownItems.OfType<ToolStripMenuItem>().Select(i => (i.Checked ? "✓" : string.Empty) + i.Text));

        private static bool Pump(Func<bool> done)
        {
            for (int i = 0; i < 200 && !done(); i++)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }

            return done();
        }

        [Test]
        public void SeeThroughWindow_ShowsAPicture_AndGoesBackToPlain()
        {
            if (!LayeredSurface.Supported)
            {
                return; // Windows only
            }

            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyBackgroundOpacity, "40");
            using var f = new QuickDataForm(new FakeSource(), store, null, Clock);
            f.Show();
            Assert.IsTrue(f.IsLayered);
            Assert.AreNotEqual(0, f.ExtendedStyle & 0x00080000, "layered style");
            Assert.IsTrue(Pump(() => f.LayeredPresents > 0), "a picture was handed to Windows");

            long shown = f.LayeredPresents;
            f.Invalidate(new Rectangle(0, 0, 40, 20));
            Assert.IsTrue(Pump(() => f.LayeredPresents > shown), "a change makes a new picture");

            f.ChooseBackgroundOpacity(100);
            Assert.IsFalse(f.IsLayered);
            Assert.AreEqual(0, f.ExtendedStyle & 0x00080000, "plain again");
            Assert.IsTrue(f.IsHandleCreated, "the window was recreated, not lost");
            Assert.AreEqual(0, f.CaughtFaults);
        }

        [Test]
        public void SeeThroughWindow_AFailedPicture_GivesTheSolidWindowBack()
        {
            if (!LayeredSurface.Supported)
            {
                return;
            }

            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyBackgroundOpacity, "20");
            using var f = new QuickDataForm(new FakeSource(), store, null, Clock);
            f.InjectFault = where => where == "present";
            f.Show();
            Assert.IsTrue(Pump(() => !f.IsLayered), "fell back to the plain window");
            Assert.IsTrue(LayeredSurface.Failed);
            Assert.IsTrue(f.CaughtFaults >= 1);
            Assert.AreEqual(20, f.Options.BackgroundOpacityPct, "the choice itself is kept");
        }
    }
}
