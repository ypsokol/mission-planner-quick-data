using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    /// <summary>
    /// Proves that nothing the window does can throw into Mission Planner's message loop, that it
    /// survives a day of hostile data, and that opening and closing it leaks nothing.
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class RobustnessTests
    {
        private const int WmNcHitTest = 0x0084, WmDpiChanged = 0x02E0;
        private int _threadExceptions;

        private void OnThreadException(object sender, ThreadExceptionEventArgs e) => _threadExceptions++;

        [SetUp]
        public void SetUp()
        {
            _threadExceptions = 0;
            Application.ThreadException += OnThreadException;
        }

        [TearDown]
        public void TearDown() => Application.ThreadException -= OnThreadException;

        private static void Invoke(Form f, string method, params object[] args) =>
            typeof(Form).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                null, args.Select(a => a.GetType()).ToArray(), null)!.Invoke(f, args);

        private static readonly string[] EntryPoints =
        {
            "refresh", "read", "paint", "hit test", "dpi change", "mouse move", "mouse leave",
            "mouse down", "mouse up", "pin", "resize end", "closing", "placement",
        };

        [Test]
        public void EveryEntryPoint_ContainsAFault_AndTheWindowKeepsWorking()
        {
            foreach (string target in EntryPoints)
            {
                var source = new FakeSource { Next = Samples.Live() };
                var f = new QuickDataForm(source, new MemoryStore());
                f.InjectFault = w => w == target;
                try
                {
                    f.Show();
                    Application.DoEvents();
                    f.RefreshNow();
                    f.Invalidate();
                    f.Update();
                    f.SendTestMessage(WmNcHitTest, IntPtr.Zero, (IntPtr)((50 << 16) | 10));
                    f.SendTestMessage(WmDpiChanged, (IntPtr)((144 << 16) | 144), IntPtr.Zero);
                    var down = new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0);
                    Invoke(f, "OnMouseMove", down);
                    Invoke(f, "OnMouseDown", down);
                    Invoke(f, "OnMouseUp", down);
                    Invoke(f, "OnMouseLeave", EventArgs.Empty);
                    Invoke(f, "OnResizeEnd", EventArgs.Empty);
                    f.TogglePin();
                    Application.DoEvents();

                    if (target != "read" && target != "closing")
                    {
                        Assert.IsTrue(f.CaughtFaults >= 1, target + ": fault was hit and contained");
                    }

                    f.InjectFault = null; // the problem goes away: the window must recover by itself
                    source.Next = Samples.Live(47.0);
                    f.RefreshNow();
                    Assert.AreEqual(LinkState.Ok, f.State.Link, target + ": recovers");
                    Assert.AreEqual("47.00", f.State.Field(FieldId.BatteryVoltage).Value);
                    int caught = f.CaughtFaults;
                    f.InjectFault = w => w == target;
                    f.Close(); // closing with the fault active must not throw either
                    if (target == "closing")
                    {
                        Assert.IsTrue(f.CaughtFaults > caught, "closing: fault was hit and contained");
                    }
                }
                finally
                {
                    f.InjectFault = null;
                    f.Dispose();
                }
            }

            Application.DoEvents();
            Assert.AreEqual(0, _threadExceptions, "nothing reached the message loop's error handler");
        }

        [Test]
        public void ReadAlwaysFailing_ShowsErrorButNeverThrows()
        {
            var source = new FakeSource { Throw = new System.Reflection.TargetInvocationException(new InvalidCastException()) };
            using var f = new QuickDataForm(source, new MemoryStore());
            f.Show();
            for (int i = 0; i < 1000; i++)
            {
                f.RefreshNow();
            }

            Application.DoEvents();
            Assert.AreEqual(LinkState.Error, f.State.Link);
            Assert.AreEqual(500, f.PollingInterval, "2 Hz while every read fails");
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]

        [Category("Long")]
        public void OneDayOfHostileData_At10Hz_NoFault_NoGrowth()
        {
            var r = new Random(2026);
            DateTime now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new MemoryStore(), null, () => now);
            f.Show();
            Application.DoEvents();
            using var bmp = new Bitmap((int)WindowLayout.BaseWidth, (int)WindowLayout.BaseHeight);
            using var g = Graphics.FromImage(bmp);
            using var renderer = new QuickDataRenderer();
            var layout = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            double[] nasty = { double.NaN, double.PositiveInfinity, -1e300, 0, -0.0, 1e12 };
            double Num(double typical) => r.Next(50) == 0 ? nasty[r.Next(nasty.Length)] : typical * (0.5 + r.NextDouble());

            long before = 0;
            const int ticks = 864000; // 24 h at 10 Hz
            for (int i = 0; i < ticks; i++)
            {
                now = r.Next(20000) == 0 ? now.AddMinutes(-r.Next(120)) : now.AddMilliseconds(100); // occasional clock jump back
                int phase = (i / 3000) % 10;
                source.Next = phase switch
                {
                    0 => TelemetrySnapshot.Disconnected,
                    1 => new TelemetrySnapshot(true, null, 0, 0, null, 0, 0, null, "COM5", 57600),
                    2 => new TelemetrySnapshot(true, TimeSpan.FromSeconds(r.Next(40)), Num(50), Num(8), Num(300), Num(50), Num(200), "RTL", "SYSID 1", 0, Num(1), Num(30000), 64000, false),
                    _ => new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(r.Next(300)), Num(50), Num(8), Num(300), Num(50), Num(200),
                        r.Next(3) == 0 ? new string('x', r.Next(100)) : "Loiter", "SYSID 1", 0, Num(1), Num(30000), r.Next(10) == 0 ? double.NaN : 64000, r.Next(4) != 0,
                        r.Next(20) == 0 ? double.NaN : r.Next(-1, 9), r.Next(10) == 0 ? VehicleParams.Unknown : RendererTests.Rtl),
                };
                if (r.Next(100000) == 0)
                {
                    source.Throw = new InvalidOperationException("MP hiccup");
                }
                else
                {
                    source.Throw = null;
                }

                f.RefreshNow();
                if (i % 2000 == 0)
                {
                    renderer.Draw(g, layout, f.State, "Quick Data", true, HitZone.Client);
                    Application.DoEvents();
                }

                if (i == 20000)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    before = GC.GetTotalMemory(true);
                }
            }

            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long after = GC.GetTotalMemory(true);
            Assert.AreEqual(0, f.CaughtFaults, "no internal error in 24 h of hostile data");
            Assert.IsTrue(after - before < 2_000_000, $"memory grew {(after - before) / 1024} KB over a day");
            Assert.IsTrue(renderer.CachedFontCount <= 16, "fonts: " + renderer.CachedFontCount);
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]

        [Category("Long")]
        public void OpenAndClose300Times_NoLeak()
        {
            var store = new MemoryStore();
            long before = 0;
            for (int i = 0; i < 300; i++)
            {
                using (var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store))
                {
                    f.Show();
                    f.RefreshNow();
                    Application.DoEvents();
                    f.Close();
                }

                Application.DoEvents();
                if (i == 30)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                    before = GC.GetTotalMemory(true);
                }
            }

            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long after = GC.GetTotalMemory(true);
            Assert.IsTrue(after - before < 3_000_000, $"memory grew {(after - before) / 1024} KB over 270 cycles");
            Assert.AreEqual(0, Application.OpenForms.Count, "no window left behind");
            Assert.AreEqual(0, _threadExceptions);
        }

        [Test]

        [Category("Long")]
        public void ResizeAndDpiStorm_NeverThrows()
        {
            var r = new Random(5);
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, new MemoryStore());
            f.Show();
            for (int i = 0; i < 400; i++)
            {
                f.Size = new Size(r.Next(-50, 3000), r.Next(-50, 3000));
                if (i % 7 == 0)
                {
                    f.SendTestMessage(WmDpiChanged, (IntPtr)((r.Next(1, 400) << 16) | r.Next(1, 400)), IntPtr.Zero);
                }

                f.SendTestMessage(WmNcHitTest, IntPtr.Zero, (IntPtr)r.Next());
                f.RefreshNow();
                f.Update();
            }

            Application.DoEvents();
            Assert.AreEqual(0, f.CaughtFaults);
            Assert.AreEqual(0, _threadExceptions);
            f.Close();
        }

        [Test]
        public void WhileOpen_AndOnClose_SettingsAreWrittenOffTheUiThread()
        {
            int now = 0, soon = 0;
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store, () => now++, null, () => soon++);
            f.Show();
            f.TogglePin();
            typeof(Form).GetMethod("OnResizeEnd", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(f, new object[] { EventArgs.Empty });
            Assert.AreEqual(2, soon, "pin and resize use the background write");
            Assert.AreEqual(0, now);
            f.Close();
            Assert.AreEqual(0, now, "closing the window by hand also writes in the background");
            Assert.AreEqual(3, soon);
        }

        [Test]
        public void MissionPlannerShutdown_WritesOnThisThread_SoNothingIsLost()
        {
            int now = 0, soon = 0;
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyOpenAtStart, "true"); // already open before: opening writes nothing extra
            using var f = new QuickDataForm(new FakeSource { Next = Samples.Live() }, store, () => now++, null, () => soon++);
            f.Show();
            f.ShuttingDown = true;
            f.Close();
            Assert.AreEqual(1, now);
            Assert.AreEqual(0, soon);
        }

        [Test]
        public void SettingsFileBroken_PackSwapStillWorks()
        {
            DateTime now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
            var source = new FakeSource();
            using var f = new QuickDataForm(source, new QuickDataFormTests.ThrowingStore(), () => throw new System.IO.IOException("disk full"), () => now);
            f.Show();
            foreach ((double v, double mah) in new[] { (49.8, 51000.0), (58.7, 51010.0), (58.7, 51015.0) })
            {
                for (int i = 0; i < 100; i++)
                {
                    source.Next = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 0, 0, 0, v, 2, "Loiter", "SYSID 1", 0, 0, mah, 64000, false);
                    f.RefreshNow();
                    now = now.AddMilliseconds(100);
                }
            }

            // 0.005 Ah since the swap, plus the default 50 W extra load over the last 10 s (settings unreadable: defaults).
            double used = double.Parse(f.State.Field(FieldId.UsedAh).Value.UsedPart(), System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(used >= 0.005 && used < 0.05, "swap detected even though it could not be saved: " + used.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(0, f.CaughtFaults);
            f.Close();
        }
    }
}
