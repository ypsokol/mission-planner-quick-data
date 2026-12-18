using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class WindowPlacementTests
    {
        private static readonly PixelRect Primary = new PixelRect(0, 0, 1920, 1040);
        private static readonly PixelRect Left = new PixelRect(-1920, 0, 1920, 1040);

        [Test]
        public void VisibleWindow_IsUnchanged()
        {
            var r = new PixelRect(1500, 100, 260, 410);
            Assert.AreEqual(r, WindowPlacement.EnsureVisible(r, new[] { Primary }, 26));
        }

        [Test]
        public void WindowOnSecondMonitor_IsKeptWhenThatMonitorExists()
        {
            var r = new PixelRect(-600, 200, 260, 410);
            Assert.AreEqual(r, WindowPlacement.EnsureVisible(r, new[] { Primary, Left }, 26));
        }

        [Test]
        public void MonitorUnplugged_WindowMovesToPrimary()
        {
            var r = new PixelRect(-600, 200, 260, 410);
            PixelRect p = WindowPlacement.EnsureVisible(r, new[] { Primary }, 26);
            Assert.IsTrue(p.X >= 0 && p.Right <= 1920 && p.Y >= 0 && p.Bottom <= 1040, p.ToString());
            Assert.AreEqual(260, p.Width);
        }

        [Test]
        public void TitleBarAboveScreen_IsPulledDown()
        {
            var r = new PixelRect(500, -200, 260, 410);
            PixelRect p = WindowPlacement.EnsureVisible(r, new[] { Primary }, 26);
            Assert.AreEqual(0, p.Y);
            Assert.AreEqual(500, p.X);
        }

        [Test]
        public void MostlyOffRightEdgeButTitleReachable_IsKept()
        {
            var r = new PixelRect(1800, 100, 260, 410); // 120 px of title still visible
            Assert.AreEqual(r, WindowPlacement.EnsureVisible(r, new[] { Primary }, 26));
        }

        [Test]
        public void TooLargeForScreen_IsShrunk()
        {
            var small = new PixelRect(0, 0, 800, 600);
            PixelRect p = WindowPlacement.EnsureVisible(new PixelRect(5000, 5000, 1000, 900), new[] { small }, 26);
            Assert.AreEqual(new PixelRect(0, 0, 800, 600), p);
        }

        [Test]
        public void NoScreens_ReturnsInput()
        {
            var r = new PixelRect(1, 2, 300, 400);
            Assert.AreEqual(r, WindowPlacement.EnsureVisible(r, Array.Empty<PixelRect>(), 26));
        }

        [Test]
        public void Default_IsTopRightInsideWorkArea()
        {
            PixelRect p = WindowPlacement.Default(Primary, 260, 410, 16);
            Assert.AreEqual(1920 - 260 - 16, p.X);
            Assert.AreEqual(64, p.Y);
        }

        [Test]
        public void NullAreas_Throws() =>
            Assert.Throws<ArgumentNullException>(() => WindowPlacement.EnsureVisible(new PixelRect(0, 0, 100, 100), null!, 26));

        [Test]
        public void Resize_RightDockedWindow_KeepsRightEdgeAndTop()
        {
            var old = new PixelRect(1920 - 260 - 16, 64, 260, 476);
            PixelRect p = WindowPlacement.Resize(old, 134, 406, new[] { Primary });
            Assert.AreEqual(new PixelRect(old.Right - 134, 64, 134, 406), p);
        }

        [Test]
        public void Resize_LeftSideWindow_KeepsLeftEdgeAndTop()
        {
            var old = new PixelRect(40, 300, 290, 520);
            Assert.AreEqual(new PixelRect(40, 300, 134, 406), WindowPlacement.Resize(old, 134, 406, new[] { Primary }));
        }

        [Test]
        public void Resize_UsesTheMonitorTheWindowIsOn()
        {
            var old = new PixelRect(-300, 100, 260, 476); // right half of the left monitor
            PixelRect p = WindowPlacement.Resize(old, 134, 406, new[] { Primary, Left });
            Assert.AreEqual(old.Right, p.Right);
        }

        [Test]
        public void Resize_NoScreens_KeepsTopLeft() =>
            Assert.AreEqual(new PixelRect(5, 6, 134, 406), WindowPlacement.Resize(new PixelRect(5, 6, 260, 476), 134, 406, Array.Empty<PixelRect>()));

        [TestCase(134, 462, 134, 642)]
        [TestCase(300, 700, 300, 700)]
        [TestCase(100, 900, 134, 900)]
        public void AtLeast_GrowsButNeverShrinks_KeepingTopLeft(int w, int h, int ew, int eh) =>
            Assert.AreEqual(new PixelRect(7, 8, ew, eh), WindowPlacement.AtLeast(new PixelRect(7, 8, w, h), 134, 642));

        [TestCase(5000, 9000, 536, 1605)]
        [TestCase(300, 700, 300, 700)]
        public void AtMost_ShrinksButNeverGrows_KeepingTopLeft(int w, int h, int ew, int eh) =>
            Assert.AreEqual(new PixelRect(7, 8, ew, eh), WindowPlacement.AtMost(new PixelRect(7, 8, w, h), 536, 1605));

        [Test]
        public void MaximumSize_IsAFewTimesTheDesign() 
        {
            Assert.AreEqual(WindowLayout.BaseWidth * 4, WindowLayout.MaxWidth, 0.001);
            Assert.AreEqual(WindowLayout.BaseHeight * 2.5f, WindowLayout.MaxHeight, 0.001);
        }

        [Test]
        public void Resize_NullAreas_Throws() =>
            Assert.Throws<ArgumentNullException>(() => WindowPlacement.Resize(new PixelRect(0, 0, 100, 100), 10, 10, null!));
    }
}
