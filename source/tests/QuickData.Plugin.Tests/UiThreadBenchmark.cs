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
    /// <summary>Measurements, printed when QUICKDATA_BENCH is set (not pass/fail).</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class UiThreadBenchmark
    {
        [Test]
        public void TenMinutesOfFlight_ThenOneMinuteLinkLost()
        {
            if (Environment.GetEnvironmentVariable("QUICKDATA_BENCH") is null) return;
            DateTime now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            f.Show();
            Application.DoEvents();
            var r = new Random(1);
            double alt = 0, dist = 0, used = 1000, volts = 58.6;
            void Tick(TelemetrySnapshot s)
            {
                source.Next = s;
                f.RefreshNow();
                Application.DoEvents(); // let WM_PAINT run, as Mission Planner's message loop would
                now = now.AddMilliseconds(100);
            }

            int builds0 = f.Renderer.StaticBuilds;
            var allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
            long Alloc() => allocated != null ? (long)allocated.Invoke(null, null)! : -1;
            long alloc0 = Alloc();
            int gc0 = GC.CollectionCount(0);
            for (int i = 0; i < 6000; i++)
            {
                alt += (r.NextDouble() - 0.45) * 0.3; dist += 1.4; used += 200.0 / 36; volts -= 0.0015;
                double amps = 200 + (r.NextDouble() - 0.5) * 20;
                // GPS accuracy changes every reading: the health line repaints each time (worst case)
                Tick(new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14 + r.NextDouble() * 0.2, dist, volts, amps, "Auto", "SYSID 1", 0,
                    (r.NextDouble() - 0.5) * 0.6, used, double.NaN, true, 3, RendererTests.Rtl,
                    gps: new GpsQuality(50.45 + (dist / 111195.0), 30.52, 1 + (r.NextDouble() * 0.5), 0.1 + (r.NextDouble() * 0.2), true, GpsMessage.None)));
            }

            long flightAlloc = Alloc() - alloc0;
            int flightGc = GC.CollectionCount(0) - gc0;
            long flightRefresh = f.RefreshTicks, flightPaint = f.PaintTicks, flightPaints = f.PaintCount, flightPixels = f.PaintedPixels;
            int flightBuilds = f.Renderer.StaticBuilds - builds0;
            for (int i = 0; i < 600; i++)
            {
                Tick(i < 30 ? new TelemetrySnapshot(true, TimeSpan.FromSeconds(i / 10.0), alt, 14, dist, volts, 200, "Auto", "SYSID 1", 0, 0, used, double.NaN, true, 3, RendererTests.Rtl)
                            : TelemetrySnapshot.Disconnected);
            }

            double ms(long t) => t * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            int windowPixels = f.ClientSize.Width * f.ClientSize.Height;
            Console.WriteLine($"BENCH flight 10 min: refresh avg {ms(flightRefresh) / 6000 * 1000:0.0} us, paints {flightPaints}, paint avg {ms(flightPaint) / Math.Max(1, flightPaints):0.000} ms, " +
                $"painted {100.0 * flightPixels / Math.Max(1, flightPaints) / windowPixels:0}% of window per paint, static rebuilds {flightBuilds}, UI time {(ms(flightRefresh) + ms(flightPaint)) / 600000 * 100:0.000}%");
            Console.WriteLine($"BENCH allocations: {(flightAlloc < 0 ? "n/a" : (flightAlloc / 6000.0 / 1024).ToString("0.0") + " KB per update (incl. test data)")}, gen0 collections in 10 min: {flightGc}");
                        Console.WriteLine($"BENCH link lost 1 min: paints {f.PaintCount - flightPaints}, paint total {ms(f.PaintTicks - flightPaint):0.0} ms, static rebuilds {f.Renderer.StaticBuilds - builds0 - flightBuilds}");
            f.Close();
        }
    }
}
