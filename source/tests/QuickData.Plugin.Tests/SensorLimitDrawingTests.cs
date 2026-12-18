using System;
using System.Drawing;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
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
                if (y >= row.Y && y < row.Y + row.Height)
                {
                    continue;
                }

                for (int x = 0; x < on.Width; x++)
                {
                    if (on.GetPixel(x, y) != off.GetPixel(x, y))
                    {
                        differ++;
                    }
                }
            }

            Assert.AreEqual(0, differ, "battery, time and footer look the same");
        }
    }
}
