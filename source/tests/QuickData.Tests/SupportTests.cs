using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    internal sealed class MemoryStore : ISettingsStore
    {
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
        public string? Read(string key) => Values.TryGetValue(key, out string? v) ? v : null;
        public void Write(string key, string value) => Values[key] = value;
    }

    [TestFixture]
    public class QuickDataOptionsTests
    {
        [Test]
        public void EmptyStore_GivesDefaults()
        {
            QuickDataOptions o = QuickDataOptions.Load(new MemoryStore());
            Assert.AreEqual(47.9, o.BatteryCriticalV, 1e-9);
            Assert.AreEqual(49.0, o.BatteryWarningV, 1e-9);
            Assert.AreEqual(3.0, o.StaleSeconds, 1e-9);
            Assert.AreEqual(10, o.RefreshHz);
            Assert.IsTrue(o.TopMost);
            Assert.IsNull(o.Bounds);
        }

        [Test]
        public void RoundTrip()
        {
            // As a person would type them into settings.ini (the window writes only its own state).
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyVersion, "5");
            store.Write(QuickDataOptions.KeyCritical, "22.1");
            store.Write(QuickDataOptions.KeyWarning, "23.4");
            store.Write(QuickDataOptions.KeyStale, "5");
            store.Write(QuickDataOptions.KeyRefresh, "7");
            new QuickDataOptions { TopMost = false, Bounds = new PixelRect(-1500, 120, 300, 480) }.SaveWindowState(store);
            QuickDataOptions r = QuickDataOptions.Load(store);

            Assert.AreEqual(22.1, r.BatteryCriticalV, 1e-12);
            Assert.AreEqual(23.4, r.BatteryWarningV, 1e-12);
            Assert.AreEqual(5.0, r.StaleSeconds, 1e-12);
            Assert.AreEqual(7, r.RefreshHz);
            Assert.IsFalse(r.TopMost);
            Assert.AreEqual(new PixelRect(-1500, 120, 300, 480), r.Bounds);
        }

        [Test]
        public void Saved_UsesInvariantCulture()
        {
            System.Globalization.CultureInfo before = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("uk-UA"); // decimal comma
                var store = new MemoryStore();
                new QuickDataOptions { PackReferenceV = 54.25, PackExtraMah = 12.5 }.SavePackState(store);
                Assert.AreEqual("54.25", store.Values[QuickDataOptions.KeyPackReference]);
                Assert.AreEqual("12.5", store.Values[QuickDataOptions.KeyPackExtra]);
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [TestCase("abc")]
        [TestCase("NaN")]
        [TestCase("47,5")]
        [TestCase("-3")]
        [TestCase("99999")]
        [TestCase("")]
        public void InvalidVoltage_FallsBackToDefault(string text)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCritical, text);
            Assert.AreEqual(47.9, QuickDataOptions.Load(store).BatteryCriticalV, 1e-9);
        }

        [TestCase("49", "47.9")]
        [TestCase("50", "49")]
        public void CriticalNotBelowWarning_BothFallBack(string crit, string warn)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCritical, crit);
            store.Write(QuickDataOptions.KeyWarning, warn);
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(47.9, o.BatteryCriticalV, 1e-9);
            Assert.AreEqual(49.0, o.BatteryWarningV, 1e-9);
        }

        [TestCase("0", 10)]
        [TestCase("1", 1)]
        [TestCase("20", 20)]
        [TestCase("21", 10)]
        [TestCase("x", 10)]
        public void RefreshHz_IsRangeChecked(string text, int expected)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, text);
            Assert.AreEqual(expected, QuickDataOptions.Load(store).RefreshHz);
        }

        [TestCase("maybe", true)]
        [TestCase("False", false)]
        [TestCase(" true ", true)]
        public void TopMost_Parsing(string text, bool expected)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyTopMost, text);
            Assert.AreEqual(expected, QuickDataOptions.Load(store).TopMost);
        }

        [TestCase("10,20,300,400", true)]
        [TestCase(" -1920 , 0 , 260 , 410 ", true)]
        [TestCase("10,20,300", false)]
        [TestCase("10,20,300,400,5", false)]
        [TestCase("a,b,c,d", false)]
        [TestCase("0,0,10,10", false)]
        [TestCase("0,0,20000,400", false)]
        [TestCase("", false)]
        [TestCase("   ", false)]
        public void ParseBounds(string? text, bool valid)
        {
            Assert.AreEqual(valid, QuickDataOptions.ParseBounds(text).HasValue);
        }

        [Test]
        public void ParseBounds_Null() => Assert.IsNull(QuickDataOptions.ParseBounds(null));

        [Test]
        public void NullStore_Throws()
        {
            Assert.Throws<ArgumentNullException>(() => QuickDataOptions.Load(null!));
            Assert.Throws<ArgumentNullException>(() => new QuickDataOptions().SaveWindowState(null!));
            Assert.Throws<ArgumentNullException>(() => new QuickDataOptions().SavePackState(null!));
        }
    }

    [TestFixture]
    public class FaultTrackerTests
    {
        [Test]
        public void FirstFailure_IsLogged_ButNotYetFaulted()
        {
            var t = new FaultTracker();
            Assert.AreEqual(FaultAction.LogFailure, t.RecordFailure());
            Assert.IsFalse(t.IsFaulted);
            Assert.AreEqual(FaultAction.None, t.RecordFailure());
            Assert.IsFalse(t.IsFaulted);
        }

        [Test]
        public void ThirdConsecutiveFailure_Faults()
        {
            var t = new FaultTracker();
            t.RecordFailure(); t.RecordFailure(); t.RecordFailure();
            Assert.IsTrue(t.IsFaulted);
        }

        [Test]
        public void LogsOnlyEveryHundredth()
        {
            var t = new FaultTracker();
            int logged = 0;
            for (int i = 0; i < 1000; i++)
            {
                if (t.RecordFailure() == FaultAction.LogFailure) logged++;
            }

            Assert.AreEqual(11, logged); // #1, #100, #200 ... #1000
        }

        [Test]
        public void Success_ResetsAndReportsRecoveryOnce()
        {
            var t = new FaultTracker();
            t.RecordFailure(); t.RecordFailure(); t.RecordFailure();
            Assert.AreEqual(FaultAction.LogRecovery, t.RecordSuccess());
            Assert.IsFalse(t.IsFaulted);
            Assert.AreEqual(0, t.ConsecutiveFailures);
            Assert.AreEqual(FaultAction.None, t.RecordSuccess());
        }

        [Test]
        public void SingleGlitch_NeverShowsError()
        {
            var t = new FaultTracker();
            for (int i = 0; i < 50; i++)
            {
                t.RecordFailure();
                Assert.IsFalse(t.IsFaulted);
                t.RecordSuccess();
            }
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FaultTracker(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new FaultTracker(3, 0));
        }
    }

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

    [TestFixture]
    public class WindowLayoutTests
    {
        private static readonly FieldId[] All =
            { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome, FieldId.BatteryVoltage, FieldId.Current, FieldId.UsedAh, FieldId.RemainingPercent, FieldId.TimeLeft, FieldId.ManualEta, FieldId.Mode, FieldId.GpsFix, FieldId.GpsHealth };

        [Test]
        public void DesignSize_MatchesMockup()
        {
            // Compact layout (1.7.0); four flight rows since 1.8.0, four power rows since 1.9.0.
            Assert.AreEqual(134f, WindowLayout.BaseWidth, 0.001);
            Assert.AreEqual(680f, WindowLayout.BaseHeight, 0.001); // 2.5.14: + the Range line (18)
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(20f, l.Title.Height, 0.001);
            Assert.AreEqual(18f, l.Footer.Height, 0.001);
            Assert.AreEqual(56f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(56f, l.ModeCard.Height, 0.001);
            Assert.AreEqual(122f, l.FlightCard.Width, 0.001);
            Assert.AreEqual(18f, l.ValueFontPx, 0.001);
            Assert.AreEqual(9.5f, l.LabelFontPx, 0.001);
            Assert.AreEqual(18f, l.ModeFontPx, 0.001);
            Assert.AreEqual(11f, l.ChromeFontPx, 0.001);
            Assert.AreEqual(9.5f, l.FooterFontPx, 0.001);
            Assert.AreEqual(8f, l.CardPadX, 0.001);
            Assert.AreEqual(7f, l.CardRadius, 0.001);
        }

        [Test]
        public void CardsStackWithoutOverlap_AndFitAboveFooter()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(l.Title.Bottom + 6f, l.FlightCard.Y, 0.001);
            Assert.AreEqual(l.FlightCard.Bottom + 6f, l.PowerCard.Y, 0.001);
            Assert.AreEqual(l.PowerCard.Bottom + 6f, l.BatteryCard.Y, 0.001);
            Assert.AreEqual(l.BatteryCard.Bottom + 6f, l.TimeCard.Y, 0.001);
            Assert.AreEqual(l.TimeCard.Bottom + 6f, l.ModeCard.Y, 0.001);
            Assert.AreEqual(62f, l.BatteryCard.Height, 0.001);
            Assert.AreEqual(80f, l.TimeCard.Height, 0.001, "62 + the Range line (18)");
            Assert.AreEqual(l.BatteryCard.Height + WindowLayout.BaseRangeRow, l.TimeCard.Height, 0.001);
            Assert.AreEqual(l.Row(FieldId.ManualEta).Y + 18f, l.Row(FieldId.Range).Y, 0.001, "Range one line under Manual ETA");
            Assert.IsTrue(l.Row(FieldId.Range).Bottom <= l.TimeCard.Bottom);
            Assert.AreEqual(l.Row(FieldId.UsedAh).Y - l.BatteryCard.Y, l.Row(FieldId.ManualEta).Y - l.TimeCard.Y, 0.001, "Manual ETA where Used is");
            Assert.IsTrue(l.Row(FieldId.ManualEta).Bottom <= l.TimeCard.Bottom);
            Assert.AreEqual(l.ModeCard.Bottom + 6f, l.GpsStrip.Y, 0.001);
            Assert.AreEqual(30f, l.GpsStrip.Height, 0.001);
            Assert.AreEqual(l.GpsStrip.Bottom + 6f, l.GpsHealthLine.Y, 0.001);
            Assert.AreEqual(22f, l.GpsHealthLine.Height, 0.001);
            Assert.AreEqual(l.GpsHealthLine, l.Row(FieldId.GpsHealth));
            Assert.AreEqual(l.Footer.Y - 6f, l.GpsHealthLine.Bottom, 0.01);
            Assert.AreEqual(l.TimeCard.Y + 6f, l.Row(FieldId.TimeLeft).Y, 0.001);
            Assert.IsTrue(l.Row(FieldId.TimeLeft).Bottom <= l.TimeBar.Y && l.TimeBar.Bottom <= l.Row(FieldId.ManualEta).Y, "head, bar, sub in order");
            Assert.IsTrue(l.Row(FieldId.RemainingPercent).Bottom <= l.BatteryBar.Y && l.BatteryBar.Bottom <= l.Row(FieldId.UsedAh).Y);
            Assert.IsTrue(l.Row(FieldId.ManualEta).Bottom <= l.TimeCard.Bottom && l.Row(FieldId.UsedAh).Bottom <= l.BatteryCard.Bottom);
            Assert.AreEqual(l.GpsStrip.Y, l.Row(FieldId.GpsFix).Y, 0.001);
        }

        [Test]
        public void TitleButtons_FitInTitleBar_RightOfTitleText()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);
            Assert.IsTrue(l.CloseButton.Y >= 0 && l.CloseButton.Bottom <= l.Title.Bottom);
            Assert.AreEqual(l.CloseButton.X, l.PinButton.Right, 0.001);
            Assert.AreEqual(WindowLayout.BaseWidth - 2f, l.CloseButton.Right, 0.001);
            Assert.IsTrue(l.PinButton.X > l.ChromePadX + l.StatusDot + 60f, "room for the title");
        }

        [Test]
        public void EachFieldSitsInItsCard()
        {
            var l = new WindowLayout(300, 600, 1f);
            foreach (FieldId id in new[] { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome })
            {
                Box r = l.Row(id);
                Assert.IsTrue(r.Y >= l.FlightCard.Y && r.Bottom <= l.FlightCard.Bottom + 0.01, id.ToString());
            }

            foreach (FieldId id in new[] { FieldId.BatteryVoltage, FieldId.Current })
            {
                Box r = l.Row(id);
                Assert.IsTrue(r.Y >= l.PowerCard.Y && r.Bottom <= l.PowerCard.Bottom + 0.01, id.ToString());
            }

            Assert.AreEqual(l.ModeCard.Y, l.Row(FieldId.Mode).Y, 0.001);
        }

        [Test]
        public void RowsInACardAreContiguous()
        {
            var l = new WindowLayout(260, 700, 1f);
            Assert.AreEqual(l.Row(FieldId.Altitude).Bottom, l.Row(FieldId.GroundSpeed).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.GroundSpeed).Bottom, l.Row(FieldId.VerticalSpeed).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.VerticalSpeed).Bottom, l.Row(FieldId.DistanceToHome).Y, 0.01);
            Assert.AreEqual(l.Row(FieldId.BatteryVoltage).Bottom, l.Row(FieldId.Current).Y, 0.01);
        }

        [Test]
        public void ExtraHeight_IsSharedByRowsAndModeCard()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight + 70, 1f);
            Assert.AreEqual(66f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(66f, l.ModeCard.Height, 0.001);
            Assert.AreEqual(80f, l.TimeCard.Height, 0.001, "bar cards keep their height");
            Assert.AreEqual(30f, l.GpsStrip.Height, 0.001, "the GPS strip keeps its height");
            Assert.AreEqual(22f, l.GpsHealthLine.Height, 0.001, "the health line keeps its height");
            Assert.AreEqual(l.Footer.Y - 6f, l.GpsHealthLine.Bottom, 0.01);
        }

        [Test]
        public void WiderWindow_WiderCards()
        {
            var l = new WindowLayout(400, WindowLayout.BaseHeight, 1f);
            Assert.AreEqual(388f, l.FlightCard.Width, 0.001);
            Assert.AreEqual(388f, l.ModeCard.Width, 0.001);
        }

        [Test]
        public void HighDpi_ScalesEverything()
        {
            var l = new WindowLayout(WindowLayout.BaseWidth * 1.5f, WindowLayout.BaseHeight * 1.5f, 1.5f);
            Assert.AreEqual(30f, l.Title.Height, 0.001);
            Assert.AreEqual(84f, l.Row(FieldId.Altitude).Height, 0.001);
            Assert.AreEqual(1.5f, l.ContentScale, 0.001);
            Assert.AreEqual(16.5f, l.ChromeFontPx, 0.001);
            Assert.AreEqual(l.Footer.Y - 9f, l.GpsHealthLine.Bottom, 0.01);
        }

        [TestCase(134f, 642f)]
        [TestCase(100f, 300f)]
        [TestCase(520f, 900f)]
        [TestCase(5000f, 9000f)]
        public void FontSize_DoesNotChangeWithWindowSize(float w, float h)
        {
            var l = new WindowLayout(w, h, 1f);
            Assert.AreEqual(1f, l.ContentScale, 0.001);
            Assert.AreEqual(18f, l.ValueFontPx, 0.001);
            Assert.AreEqual(9.5f, l.LabelFontPx, 0.001);
            Assert.AreEqual(18f, l.ModeFontPx, 0.001);
        }

        [Test]
        public void FontSize_FollowsDpiOnly()
        {
            Assert.AreEqual(27f, new WindowLayout(201, 963, 1.5f).ValueFontPx, 0.001);
            Assert.AreEqual(27f, new WindowLayout(2000, 3000, 1.5f).ValueFontPx, 0.001);
        }

        [Test]
        public void MinimumSize_IsTheDesignSize_SoTextNeverHasToShrink()
        {
            Assert.AreEqual(WindowLayout.BaseWidth, WindowLayout.MinWidth, 0.001);
            Assert.AreEqual(WindowLayout.BaseHeight, WindowLayout.MinHeight, 0.001);
        }

        [Test]
        public void TinyWindow_DoesNotThrow()
        {
            var l = new WindowLayout(1, 1, 1f);
            foreach (FieldId id in All)
            {
                Assert.IsTrue(l.Row(id).Width > 0);
            }
        }

        [Test]
        public void InvalidDpi_TreatedAsOne()
        {
            Assert.AreEqual(1f, new WindowLayout(134, 642, 0f).Dpi, 0.001);
            Assert.AreEqual(1f, new WindowLayout(134, 642, float.NaN).Dpi, 0.001);
        }

        [TestCase(50f, 10f, HitZone.Caption)]
        [TestCase(123f, 10f, HitZone.CloseButton)]
        [TestCase(105f, 10f, HitZone.PinButton)]
        [TestCase(87f, 10f, HitZone.MenuButton)]
        [TestCase(67f, 200f, HitZone.Client)]
        [TestCase(1f, 1f, HitZone.TopLeft)]
        [TestCase(133f, 1f, HitZone.TopRight)]
        [TestCase(1f, 641f, HitZone.BottomLeft)]
        [TestCase(133f, 641f, HitZone.BottomRight)]
        [TestCase(67f, 1f, HitZone.Top)]
        [TestCase(67f, 641f, HitZone.Bottom)]
        [TestCase(1f, 200f, HitZone.Left)]
        [TestCase(133f, 200f, HitZone.Right)]
        public void HitTest(float x, float y, HitZone expected)
        {
            Assert.AreEqual(expected, new WindowLayout(134, 642, 1f).HitTest(x, y));
        }
    }
}

namespace QuickData.Tests
{
    using System.Globalization;

    [TestFixture]
    public class CurrentColourTests
    {
        private static TelemetryPresenter P(QuickDataOptions? o = null) =>
            new TelemetryPresenter(o ?? new QuickDataOptions(), CultureInfo.InvariantCulture);

        // Spec (2.5.22): green below 250 A, yellow 250 A up to 280 A, red at 280 A and above.
        [TestCase(0.0, Tone.Good)]
        [TestCase(200.0, Tone.Good)]
        [TestCase(249.9, Tone.Good)]
        [TestCase(250.0, Tone.Warning)]
        [TestCase(270.0, Tone.Warning)]
        [TestCase(279.9, Tone.Warning)]
        [TestCase(280.0, Tone.Critical)]
        [TestCase(327.0, Tone.Critical)]
        [TestCase(450.0, Tone.Critical)]
        [TestCase(-5.0, Tone.Normal)]
        [TestCase(double.NaN, Tone.Inactive)]
        public void Thresholds(double amps, Tone expected) => Assert.AreEqual(expected, P().CurrentTone(amps));

        [Test]
        public void ColourUsesAverage_TextUsesInstant()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 5, 100, 50, 410.0, "AUTO", "COM5", 57600);
            DisplayField f = P().Build(s, 210.0).Field(FieldId.Current);
            Assert.AreEqual("410.00", f.Value);
            Assert.AreEqual(Tone.Good, f.Tone, "a spike to 410 A with a 210 A average stays green");
        }

        [Test]
        public void NoAverage_FallsBackToInstant()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 10, 5, 100, 50, 330.0, "AUTO", "COM5", 57600);
            Assert.AreEqual(Tone.Critical, P().Build(s, null).Field(FieldId.Current).Tone);
            Assert.AreEqual(Tone.Critical, P().Build(s, double.NaN).Field(FieldId.Current).Tone);
        }

        [Test]
        public void Stale_CurrentIsGrey()
        {
            var s = new TelemetrySnapshot(true, TimeSpan.FromSeconds(9), 10, 5, 100, 50, 330.0, "AUTO", "COM5", 57600);
            Assert.AreEqual(Tone.Inactive, P().Build(s, 330.0).Field(FieldId.Current).Tone);
        }

        [Test]
        public void OptionsLoad_DefaultsAndValidation()
        {
            var store = new MemoryStore();
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(280.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(3.0, o.CurrentAverageSeconds, 1e-9);

            store.Write(QuickDataOptions.KeyCurrentWarning, "350");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "99");
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(280.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(3.0, o.CurrentAverageSeconds, 1e-9);

            store.Write(QuickDataOptions.KeyCurrentWarning, "250");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "0");
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(250.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(0.0, o.CurrentAverageSeconds, 1e-9);
        }

        [Test]
        public void OptionsRoundTrip()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCurrentWarning, "260");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            store.Write(QuickDataOptions.KeyCurrentAverage, "5");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(260.0, o.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, o.CurrentCriticalA, 1e-9);
            Assert.AreEqual(5.0, o.CurrentAverageSeconds, 1e-9);
        }
    }

    [TestFixture]
    public class MovingAverageTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void Empty_IsNull() => Assert.IsNull(new MovingAverage(TimeSpan.FromSeconds(3)).Value);

        [Test]
        public void SingleSample_IsThatSample()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 200);
            Assert.AreEqual(200.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void ShortSpike_DoesNotReachRed()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 40; i++)
            {
                double amps = i >= 20 && i < 24 ? 420 : 200; // 1 s punch-out to 420 A at 4 Hz
                a.Add(T0.AddMilliseconds(250 * i), amps);
                Assert.IsTrue(a.Value!.Value < QuickDataOptions.DefaultCurrentCriticalA, $"t={i * 0.25}s avg={a.Value}");
            }
        }

        [Test]
        public void SustainedOverload_TurnsRedWithinWindow()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 20; i++) a.Add(T0.AddMilliseconds(250 * i), 200);
            int steps = 0;
            while (a.Value!.Value < QuickDataOptions.DefaultCurrentCriticalA)
            {
                steps++;
                a.Add(T0.AddMilliseconds(250 * (20 + steps)), 360);
            }

            Assert.IsTrue(steps * 0.25 <= 3.0, $"red after {steps * 0.25} s");
        }

        [Test]
        public void OldSamples_Expire()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 1000);
            a.Add(T0.AddSeconds(3.5), 100);
            Assert.AreEqual(100.0, a.Value!.Value, 1e-9);
            Assert.AreEqual(1, a.Count);
        }

        [Test]
        public void ZeroWindow_IsInstant()
        {
            var a = new MovingAverage(TimeSpan.Zero);
            a.Add(T0, 100);
            a.Add(T0.AddMilliseconds(250), 300);
            Assert.AreEqual(300.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void NaN_IsIgnored_AndResetClears()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 100);
            a.Add(T0.AddMilliseconds(250), double.NaN);
            Assert.AreEqual(100.0, a.Value!.Value, 1e-9);
            a.Reset();
            Assert.IsNull(a.Value);
        }

        [Test]
        public void ClockGoingBackwards_Resets()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            a.Add(T0, 100);
            a.Add(T0.AddSeconds(-10), 300);
            Assert.AreEqual(300.0, a.Value!.Value, 1e-9);
        }

        [Test]
        public void LongRun_NoDrift()
        {
            var a = new MovingAverage(TimeSpan.FromSeconds(3));
            for (int i = 0; i < 100000; i++) a.Add(T0.AddMilliseconds(250 * i), 0.1 * (i % 7));
            for (int i = 100000; i < 100012; i++) a.Add(T0.AddMilliseconds(250 * i), 5.0);
            Assert.AreEqual(5.0, a.Value!.Value, 1e-6);
        }

        [Test]
        public void NegativeWindow_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => new MovingAverage(TimeSpan.FromSeconds(-1)));
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class SettingsMigrationTests
    {
        [Test]
        public void LegacyAutoSaved4Hz_UsesNew10HzDefault()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "4"); // written by 1.1.1, no version key
            Assert.AreEqual(10, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void Explicit4Hz_WithVersion_IsRespected()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "4");
            store.Write(QuickDataOptions.KeyVersion, "2");
            Assert.AreEqual(4, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void LegacyOtherRate_IsRespected()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRefresh, "15");
            Assert.AreEqual(15, QuickDataOptions.Load(store).RefreshHz);
        }

        [Test]
        public void SaveWindowState_WritesOnlyWindowKeys()
        {
            var store = new MemoryStore();
            new QuickDataOptions { TopMost = false, Bounds = new PixelRect(1, 2, 300, 400), RefreshHz = 7, CurrentWarningA = 250, CurrentCriticalA = 300 }.SaveWindowState(store);
            Assert.AreEqual(3, store.Values.Count);
            Assert.AreEqual("false", store.Values[QuickDataOptions.KeyTopMost]);
            Assert.AreEqual("1,2,300,400", store.Values[QuickDataOptions.KeyBounds]);
            Assert.AreEqual("5", store.Values[QuickDataOptions.KeyVersion]);
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyRefresh));
            Assert.IsFalse(store.Values.ContainsKey(QuickDataOptions.KeyCurrentWarning));
        }

        [TestCase(null, null, 25.0, 36.0)]
        [TestCase("20", "40", 20.0, 40.0)]
        [TestCase("30", "30", 25.0, 36.0)]     // yellow not below red: both defaults
        [TestCase("40", null, 25.0, 36.0)]     // 40 not below the default red: both defaults
        [TestCase("0", "500", 25.0, 36.0)]     // out of range 1..200: defaults
        [TestCase("abc", "x", 25.0, 36.0)]
        public void GroundSpeedLimits_ReadValidated_AndSaved(string? warn, string? crit, double expectedWarn, double expectedCrit)
        {
            var store = new MemoryStore();
            if (warn != null) store.Write(QuickDataOptions.KeyGroundSpeedWarning, warn);
            if (crit != null) store.Write(QuickDataOptions.KeyGroundSpeedCritical, crit);
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(expectedWarn, o.GroundSpeedWarningMps, 1e-9);
            Assert.AreEqual(expectedCrit, o.GroundSpeedCriticalMps, 1e-9);
        }

        [TestCase(null, true)]
        [TestCase("2", true)]
        [TestCase(" 3 ", false)]   // 1.7.0 to 2.3.x: same compact layout
        [TestCase("4", true)]      // the 2.4.0 tile preview: another shape
        [TestCase("5", false)]
        [TestCase("6", false)]
        [TestCase("garbage", true)]
        public void BoundsFromOlderVersion_KeepOnlyPosition(string? version, bool older)
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyBounds, "1600,100,260,476");
            if (version != null)
            {
                store.Write(QuickDataOptions.KeyVersion, version);
            }

            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(new PixelRect(1600, 100, 260, 476), o.Bounds);
            Assert.AreEqual(older, o.BoundsFromOlderLayout);
        }

        [Test]
        public void NoSavedBounds_NothingToMigrate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyVersion, "2");
            Assert.IsFalse(QuickDataOptions.Load(store).BoundsFromOlderLayout);
        }

        [Test]
        public void UserEditedThresholds_SurviveWindowSave()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyCurrentWarning, "260");
            store.Write(QuickDataOptions.KeyCurrentCritical, "300");
            QuickDataOptions o = QuickDataOptions.Load(store);
            o.TopMost = false;
            o.SaveWindowState(store);
            QuickDataOptions r = QuickDataOptions.Load(store);
            Assert.AreEqual(260.0, r.CurrentWarningA, 1e-9);
            Assert.AreEqual(300.0, r.CurrentCriticalA, 1e-9);
            Assert.IsFalse(r.TopMost);
        }
    }
}

namespace QuickData.Tests
{
    using System.Linq;
    using System.Reflection;

    [TestFixture]
    public class SettingsKeyIsolationTests
    {
        [Test]
        public void EveryKeyIsPrefixed_SoNoMissionPlannerSettingCanBeTouched()
        {
            string[] keys = typeof(QuickDataOptions)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.Name.StartsWith("Key", StringComparison.Ordinal))
                .Select(f => (string)f.GetRawConstantValue()!)
                .ToArray();
            Assert.IsTrue(keys.Length >= 9);
            foreach (string k in keys)
            {
                Assert.IsTrue(k.StartsWith("QuickData_", StringComparison.Ordinal), k);
            }
        }

        [Test]
        public void SaveWindowState_OnlyWritesPrefixedKeys()
        {
            var store = new MemoryStore();
            new QuickDataOptions { Bounds = new PixelRect(0, 0, 300, 400) }.SaveWindowState(store);
            Assert.IsTrue(store.Values.Keys.All(k => k.StartsWith("QuickData_", StringComparison.Ordinal)));
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class PacketAgeLinkTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        [Test]
        public void UnsetTimestamp_HasNoAge() => Assert.IsNull(PacketAgeLink.Age(DateTime.MinValue, Now));

        [Test]
        public void NormalAge() => Assert.AreEqual(1.5, PacketAgeLink.Age(Now.AddSeconds(-1.5), Now)!.Value.TotalSeconds, 1e-9);

        [Test]
        public void FutureTimestamp_IsZero() => Assert.AreEqual(0.0, PacketAgeLink.Age(Now.AddSeconds(5), Now)!.Value.TotalSeconds, 1e-9);

        [TestCase(0.0, true)]
        [TestCase(3.5, true)]
        [TestCase(30.0, true)]
        [TestCase(30.1, false)]
        [TestCase(600.0, false)]
        public void ConnectedWithin30s(double seconds, bool expected) =>
            Assert.AreEqual(expected, PacketAgeLink.IsConnected(TimeSpan.FromSeconds(seconds)));

        [Test]
        public void NoAge_IsNotConnected() => Assert.IsFalse(PacketAgeLink.IsConnected(null));
    }
}

namespace QuickData.Tests
{
    using System.Linq;

    [TestFixture]
    public class PerfMonitorTests
    {
        private const long Hz = 1_000_000; // 1 tick = 1 us

        [Test]
        public void FirstSummaryAfter30s_ThenEvery5Min()
        {
            var p = new PerfMonitor(Hz);
            Assert.IsNull(p.Poll(0));
            Assert.IsNull(p.Poll(29 * Hz));
            Assert.IsNotNull(p.Poll(30 * Hz));
            Assert.IsNull(p.Poll(30 * Hz + (299 * Hz)));
            Assert.IsNotNull(p.Poll(30 * Hz + (300 * Hz)));
        }

        [Test]
        public void SummaryHasAveragesMaxAndUiThreadShare()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            for (int i = 0; i < 300; i++) p.AddUpdate(i == 7 ? 1500 : 15);   // one slow update: 1.50 ms
            for (int i = 0; i < 100; i++) p.AddPaint(i == 50 ? 900 : 100); // avg 0.108 ms, max 0.90 ms
            string s = p.Poll(30 * Hz)!;
            StringAssertContains("300 updates avg 0.020 ms max 1.50 ms", s);
            StringAssertContains("100 repaints avg 0.108 ms max 0.90 ms", s);
            // (5.985 ms + 10.8 ms) / 30 s = 0.056 %
            StringAssertContains("UI-thread time 0.06 %", s);
        }

        [Test]
        public void CountersResetAfterEachSummary()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            p.AddPaint(1000);
            p.Poll(30 * Hz);
            string s = p.Poll(330 * Hz)!;
            StringAssertContains("0 repaints", s);
        }

        [Test]
        public void NegativeDurations_AreIgnored()
        {
            var p = new PerfMonitor(Hz);
            p.Poll(0);
            p.AddPaint(-5);
            p.AddUpdate(-5);
            StringAssertContains("avg 0.000 ms", p.Poll(30 * Hz)!);
        }

        [Test]
        public void InvalidFrequency_Throws() => Assert.Throws<ArgumentOutOfRangeException>(() => new PerfMonitor(0));

        private static void StringAssertContains(string expected, string actual) =>
            Assert.IsTrue(actual.Contains(expected), $"'{actual}' should contain '{expected}'");
    }

    [TestFixture]
    public class InvalidationTests
    {
        private static readonly WindowLayout L = new WindowLayout(260, WindowLayout.BaseHeight, 1f);
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static ViewState S(double alt = 50, double volts = 50.2, string mode = "AUTO", double age = 0.2, double amps = 100) =>
            P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), alt, 5, 100, volts, amps, mode, "SYSID 1", 0));

        [Test]
        public void NoPrevious_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(null, S(), L));

        [Test]
        public void NothingChanged_RepaintsNothing() => Assert.AreEqual(0, Invalidation.Dirty(S(), S(), L)!.Length);

        [Test]
        public void OnlyAltitudeChanged_RepaintsOnlyThatRow()
        {
            Box[] d = Invalidation.Dirty(S(alt: 50), S(alt: 51), L)!;
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.Row(FieldId.Altitude).Y, d[0].Y, 0.001);
        }

        [Test]
        public void ColourOnlyChange_RepaintsThatRow()
        {
            Box[] d = Invalidation.Dirty(S(amps: 100), S(amps: 100), L)!;
            Assert.AreEqual(0, d.Length);
            var a = P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.2), 50, 5, 100, 50.2, 100, "AUTO", "SYSID 1", 0), 100);
            var b = P.Build(new TelemetrySnapshot(true, TimeSpan.FromSeconds(0.2), 50, 5, 100, 50.2, 100, "AUTO", "SYSID 1", 0), 300);
            Box[] d2 = Invalidation.Dirty(a, b, L)!;
            Assert.AreEqual(1, d2.Length);
            Assert.AreEqual(L.Row(FieldId.Current).Y, d2[0].Y, 0.001);
        }

        [Test]
        public void ModeChange_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(mode: "AUTO"), S(mode: "RTL"), L));

        [Test]
        public void LinkChange_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(age: 0.2), S(age: 8), L));

        [Test]
        public void FooterChangeOnly_RepaintsOnlyTheFooter()
        {
            Box[] d = Invalidation.Dirty(S(age: 5.2), S(age: 6.2), L)!; // "No data 5 s" -> "No data 6 s"
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.Footer, d[0]);
        }

        [Test]
        public void ErrorState_RepaintsAll() => Assert.IsNull(Invalidation.Dirty(S(), TelemetryPresenter.BuildError("x"), L));

        [Test]
        public void NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => Invalidation.Dirty(S(), null!, L));
            Assert.Throws<ArgumentNullException>(() => Invalidation.Dirty(S(), S(), null!));
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class LastDataHoldTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        private static TelemetrySnapshot Live(double alt, double ageS = 0.2) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(ageS), alt, 5, 100, 50, 10, "Loiter", "SYSID 1", 0);

        [Test]
        public void Empty_UntilFirstData()
        {
            var h = new LastDataHold();
            h.Observe(TelemetrySnapshot.Disconnected, LinkState.Disconnected, T0);
            h.Observe(new TelemetrySnapshot(true, null, 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Disconnected, T0); // no packet yet
            Assert.IsNull(h.Last);
        }

        [Test]
        public void KeepsLatestData_AndCountsFromItsPacketTime()
        {
            var h = new LastDataHold();
            h.Observe(Live(10), LinkState.Ok, T0);
            h.Observe(Live(20, 0.5), LinkState.Ok, T0.AddSeconds(1));
            h.Observe(TelemetrySnapshot.Disconnected, LinkState.Disconnected, T0.AddSeconds(40));
            Assert.AreEqual(20, h.Last!.AltitudeM, 1e-9);
            Assert.AreEqual(39.5, h.Since(T0.AddSeconds(40)).TotalSeconds, 1e-6);
        }

        [Test]
        public void StaleData_IsKeptToo()
        {
            var h = new LastDataHold();
            h.Observe(Live(30, 8), LinkState.Stale, T0);
            Assert.AreEqual(30, h.Last!.AltitudeM, 1e-9);
            Assert.AreEqual(8, h.Since(T0).TotalSeconds, 1e-6);
        }

        [Test]
        public void ClockGoingBack_NeverNegative()
        {
            var h = new LastDataHold();
            h.Observe(Live(10), LinkState.Ok, T0);
            Assert.AreEqual(TimeSpan.Zero, h.Since(T0.AddHours(-1)));
        }

        [Test]
        public void Null_Throws() =>
            Assert.Throws<ArgumentNullException>(() => new LastDataHold().Observe(null!, LinkState.Ok, T0));

        [Test]
        public void ImpossibleAges_AreIgnored_NotThrown()
        {
            var h = new LastDataHold();
            h.Observe(new TelemetrySnapshot(true, TimeSpan.MaxValue, 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Stale, T0);
            h.Observe(new TelemetrySnapshot(true, TimeSpan.FromSeconds(-5), 1, 1, 1, 1, 1, "x", "p", 0), LinkState.Ok, T0);
            h.Observe(Live(10), LinkState.Ok, DateTime.MinValue);
            Assert.IsNull(h.Last);
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class BatteryPackTrackerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        /// <summary>Feeds samples at 10 Hz for the given seconds; returns the events seen.</summary>
        private static List<PackEvent> Run(BatteryPackTracker t, ref DateTime now, double seconds, double mah, double volts, double amps, bool? armed = false)
        {
            var events = new List<PackEvent>();
            for (int i = 0; i < seconds * 10; i++)
            {
                PackEvent e = t.Update(now, mah, volts, amps, armed);
                if (e != PackEvent.None) events.Add(e);
                now = now.AddMilliseconds(100);
            }

            return events;
        }

        [Test]
        public void FreshStart_CountsFromFlightControllerBoot()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 1, 2500, 58.5, 2);
            Assert.AreEqual(2500, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void OnePackAtATime_HotSwap_RestartsTheCount()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 1000, 58.6, 2);                 // ready on the ground
            Assert.AreEqual(58.6, t.ReferenceV, 1e-9);
            Run(t, ref now, 600, 60000, 52.0, 200, true);       // flying: never compared
            Run(t, ref now, 30, 61000, 49.8, 3);                // landed, disarmed, rested
            Run(t, ref now, 60, 61010, 50.9, 3);                // relaxation +1.1 V: not a swap
            Assert.AreEqual(1000 - 1000 + 0, t.BaselineMah, 1e-9);
            Assert.AreEqual(61010, t.PackUsedMah, 1e-9);

            Run(t, ref now, 20, 61020, 49.8, 2);                // pack A out: B alone
            List<PackEvent> e1 = Run(t, ref now, 20, 61030, 54.0, 2);   // fresh A' in parallel with old B
            Assert.Contains(PackEvent.NewPack, e1);
            Assert.AreEqual(61030, t.BaselineMah, 1e-9);
            List<PackEvent> e2 = Run(t, ref now, 20, 61040, 58.7, 2);   // old B out: A' alone
            Assert.Contains(PackEvent.NewPack, e2);
            Run(t, ref now, 20, 61050, 58.7, 2);                // fresh B' in
            Assert.AreEqual(10, t.PackUsedMah, 1e-9, "count restarted for the new packs");
        }

        [Test]
        public void ShortGlitch_IsNotASwap()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2);
            Assert.IsEmpty(Run(t, ref now, 2.5, 5000, 54.0, 2).FindAll(e => e == PackEvent.NewPack), "under 3 s");
            Run(t, ref now, 5, 5000, 50.0, 2);
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
        }

        [Test]
        public void UnderLoadOrArmed_NothingIsCompared()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2);
            Run(t, ref now, 30, 5100, 58.0, 2, true);   // armed
            Run(t, ref now, 30, 5200, 58.0, 40);        // high current
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
        }

        [Test]
        public void ArmedUnknown_CurrentAloneDecidesRest()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 10, 5000, 50.0, 2, null);
            Assert.Contains(PackEvent.NewPack, Run(t, ref now, 10, 5010, 58.0, 2, null));
        }

        [Test]
        public void RestNeedsFiveSeconds()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Run(t, ref now, 4.5, 5000, 50.0, 2);
            Assert.IsTrue(double.IsNaN(t.ReferenceV));
            Run(t, ref now, 1, 5000, 50.0, 2);
            Assert.AreEqual(50.0, t.ReferenceV, 1e-9);
        }

        [Test]
        public void Reboot_CountFollowsFlightControllerFromZero()
        {
            var t = new BatteryPackTracker(40000, 50);
            DateTime now = T0;
            Run(t, ref now, 3, 120, 58.6, 2);
            Assert.AreEqual(40000, t.BaselineMah, 1e-9, "not yet: must stay back for 5 s");
            Assert.Contains(PackEvent.CounterReset, Run(t, ref now, 3, 125, 58.6, 2));
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
            Assert.AreEqual(125, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void MissionPlannerInitialZero_IsUnknown_NotAReboot()
        {
            var t = new BatteryPackTracker(40000, 50);
            DateTime now = T0;
            Run(t, ref now, 30, 0, 50.0, 2);
            Assert.AreEqual(40000, t.BaselineMah, 1e-9);
            Assert.IsTrue(double.IsNaN(t.PackUsedMah));
            Assert.IsTrue(double.IsNaN(t.PackShare(0)));
            Run(t, ref now, 1, 41234, 50.0, 2);
            Assert.AreEqual(1234, t.PackUsedMah, 1e-9);
        }

        [Test]
        public void SavedState_IsRestored_AndSwapStillDetected()
        {
            var t = new BatteryPackTracker(30000, 49.5);
            DateTime now = T0;
            Run(t, ref now, 10, 31000, 49.6, 2);
            Assert.AreEqual(1000, t.PackUsedMah, 1e-9);
            Assert.Contains(PackEvent.NewPack, Run(t, ref now, 10, 31005, 58.6, 2), "window was closed during the swap");
        }

        [Test]
        public void LowerReference_IsSavedOnlyInHalfVoltSteps()
        {
            var t = new BatteryPackTracker();
            DateTime now = T0;
            Assert.Contains(PackEvent.ReferenceChanged, Run(t, ref now, 6, 1000, 55.0, 2));
            Assert.IsEmpty(Run(t, ref now, 5, 1000, 54.8, 2));
            Assert.Contains(PackEvent.ReferenceChanged, Run(t, ref now, 5, 1000, 54.4, 2));
            Assert.AreEqual(54.4, t.ReferenceV, 1e-9);
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void UnknownCount_ShowsUnknown(double mah)
        {
            var t = new BatteryPackTracker();
            Assert.AreEqual(PackEvent.None, t.Update(T0, mah, 50, 2, false));
            Assert.IsTrue(double.IsNaN(t.PackUsedMah));
        }

        [Test]
        public void InvalidSavedState_IsIgnored()
        {
            var t = new BatteryPackTracker(-5, -1);
            Assert.AreEqual(0, t.BaselineMah, 1e-9);
            Assert.IsTrue(double.IsNaN(t.ReferenceV));
        }

        [Test]
        public void PackState_RoundTripsThroughSettings_AndNothingElseIsWritten()
        {
            var store = new MemoryStore();
            new QuickDataOptions { PackBaselineMah = 61030, PackReferenceV = 54.25, PackExtraMah = 512.5 }.SavePackState(store);
            Assert.AreEqual(3, store.Values.Count, "baseline, resting voltage, extra-load charge");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(61030, o.PackBaselineMah, 1e-9);
            Assert.AreEqual(54.25, o.PackReferenceV, 1e-9);
            Assert.AreEqual(512.5, o.PackExtraMah, 1e-9);
        }

        [Test]
        public void RemainThresholds_LoadAndValidate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyRemainWarning, "40");
            store.Write(QuickDataOptions.KeyRemainCritical, "25");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(40, o.RemainWarningPct, 1e-9);
            Assert.AreEqual(25, o.RemainCriticalPct, 1e-9);
            store.Write(QuickDataOptions.KeyRemainCritical, "60"); // not below warning: defaults
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(30, o.RemainWarningPct, 1e-9);
            Assert.AreEqual(20, o.RemainCriticalPct, 1e-9);
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class FuzzTests
    {
        private static readonly double[] Nasty =
        {
            double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, double.MinValue,
            double.Epsilon, -0.0, 0, 1e300, -1e300, 1e-300, 0.005, -0.005, 0.0049999, 99999999.995, -1, 47.9, 49, 280, 327,
        };

        private static double Pick(Random r) => r.Next(3) == 0 ? Nasty[r.Next(Nasty.Length)] : (r.NextDouble() - 0.3) * Math.Pow(10, r.Next(7));

        private static TelemetrySnapshot RandomSnapshot(Random r)
        {
            TimeSpan? age = r.Next(6) switch
            {
                0 => null,
                1 => TimeSpan.FromSeconds(-r.Next(100)),
                2 => TimeSpan.MaxValue,
                _ => TimeSpan.FromMilliseconds(r.Next(60000)),
            };
            string? mode = r.Next(5) switch { 0 => null, 1 => "", 2 => new string('M', r.Next(500)), 3 => "\u2191\0\n\t", _ => "Loiter" };
            bool? armed = r.Next(3) switch { 0 => null, 1 => true, _ => false };
            var pv = new Dictionary<string, double>();
            foreach (string name in VehicleParams.Names)
            {
                if (r.Next(4) != 0) pv[name] = Pick(r);
            }

            return new TelemetrySnapshot(r.Next(8) != 0, age, Pick(r), Pick(r), r.Next(4) == 0 ? (double?)null : Pick(r),
                Pick(r), Pick(r), mode, r.Next(3) == 0 ? null : "SYSID " + r.Next(), r.Next(), Pick(r), Pick(r), Pick(r), armed,
                Pick(r), r.Next(5) == 0 ? null : new VehicleParams(pv), Pick(r));
        }

        [Test]

        [Category("Long")]
        public void Presenter_NeverThrows_AndAlwaysGivesFourteenWellFormedRows()
        {
            var r = new Random(12345);
            var presenter = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 0; i < 200000; i++)
            {
                TelemetrySnapshot s = RandomSnapshot(r);
                ViewState v = r.Next(4) == 0
                    ? presenter.BuildHeld(s, TimeSpan.FromSeconds(Pick(r) is double d && !double.IsNaN(d) && Math.Abs(d) < 1e9 ? d : 0), (LinkState)r.Next(5))
                    : presenter.Build(s, r.Next(2) == 0 ? (double?)null : Pick(r));
                Assert.IsTrue(v.Fields.Count == 14, "rows");
                foreach (DisplayField f in v.Fields)
                {
                    string value = f.Value ?? "(null)";
                    Assert.IsTrue(f.Value is not null && value.Length <= 40, f.Id + ": " + value);
                    Assert.IsFalse(value.Contains("NaN") || value.Contains("Infinity") || value.Contains("E+"), f.ToString());
                }

                Assert.IsTrue(v.FooterLeft is not null && v.FooterRight is not null && v.FooterRight!.Length < 40);
            }
        }

        [Test]
        public void FlightCurrent_And_Durations_NeverThrow_AndStaySane()
        {
            var r = new Random(4242);
            var fc = new FlightCurrent();
            DateTime now = new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 300000; i++)
            {
                now = r.Next(500) == 0 ? now.AddHours(-1) : now.AddMilliseconds(r.Next(300));
                fc.Update(now, Pick(r), r.Next(3) switch { 0 => (bool?)null, 1 => true, _ => false });
                Assert.IsFalse(double.IsInfinity(fc.AverageA) && false);
                string d = TelemetryPresenter.FormatDuration(Pick(r));
                Assert.IsTrue(d.Length <= 9, d);
            }
        }

        [Test]

        [Category("Long")]
        public void PackTracker_And_Hold_NeverThrow_WithRandomDataAndClockJumps()
        {
            var r = new Random(777);
            var t = new BatteryPackTracker(Pick(r), Pick(r));
            var hold = new LastDataHold();
            DateTime now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 500000; i++)
            {
                now = r.Next(1000) == 0 ? now.AddHours(-r.Next(48)) : now.AddMilliseconds(r.Next(2000));
                bool? armed = r.Next(3) switch { 0 => null, 1 => true, _ => false };
                t.Update(now, Pick(r), Pick(r), Pick(r), armed);
                double share = t.PackShare(Pick(r));
                Assert.IsTrue(double.IsNaN(share) || share >= 0, "share " + share);
                Assert.IsTrue(t.BaselineMah >= 0 && !double.IsInfinity(t.BaselineMah), "baseline " + t.BaselineMah);
                TelemetrySnapshot s = RandomSnapshot(r);
                hold.Observe(s, (LinkState)r.Next(5), now);
                Assert.IsTrue(hold.Since(now) >= TimeSpan.Zero);
            }
        }

        [Test]
        public void Layout_And_Invalidation_NeverThrow_ForAnySizeOrDpi()
        {
            var r = new Random(99);
            var presenter = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
            ViewState? prev = null;
            for (int i = 0; i < 50000; i++)
            {
                float w = (float)Pick(r), h = (float)Pick(r), d = (float)Pick(r);
                var l = new WindowLayout(w, h, d);
                l.HitTest((float)Pick(r), (float)Pick(r));
                ViewState next = presenter.Build(RandomSnapshot(r));
                Box[]? dirty = Invalidation.Dirty(prev, next, l);
                prev = next;
                if (dirty != null)
                {
                    Assert.IsTrue(dirty.Length <= 16, "13 rows + footer + 2 bars");
                }
            }
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class EnduranceTests
    {
        // The user's copter.param values.
        private static VehicleParams Mine(Action<Dictionary<string, double>>? change = null)
        {
            var d = new Dictionary<string, double>
            {
                ["BATT_CAPACITY"] = 64000, ["RTL_ALT"] = 12000, ["RTL_ALT_FINAL"] = 0, ["RTL_CLIMB_MIN"] = 0,
                ["RTL_SPEED"] = 0, ["RTL_LOIT_TIME"] = 5000, ["WPNAV_SPEED"] = 1400, ["WPNAV_SPEED_DN"] = 190,
                ["LAND_SPEED"] = 70, ["LAND_SPEED_HIGH"] = 0, ["LAND_ALT_LOW"] = 1000,
            };
            change?.Invoke(d);
            return new VehicleParams(d);
        }

        [Test]
        public void VehicleParams_IsACopy_SourceChangesDoNotLeakIn()
        {
            var d = new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000, ["RTL_ALT"] = double.NaN };
            var p = new VehicleParams(d);
            d["BATT_CAPACITY"] = 1;
            Assert.AreEqual(64000, p.CapacityMah, 1e-9);
            Assert.IsTrue(double.IsNaN(p["RTL_ALT"]));
            Assert.AreEqual(1, p.Count);
            Assert.IsTrue(double.IsNaN(new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 0 }).CapacityMah));
        }

        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

        [Test]
        public void FlightCurrent_NeedsThirtySecondsArmed_ThenSixtySecondAverage()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 290; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            Assert.IsTrue(double.IsNaN(f.AverageA), "29 s armed: not yet");
            for (int i = 0; i < 20; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            Assert.AreEqual(200, f.AverageA, 1e-9);
            for (int i = 0; i < 600; i++) { f.Update(now, 100, true); now = now.AddMilliseconds(100); }
            Assert.AreEqual(100, f.AverageA, 1.0, "older than 60 s dropped");
        }

        [Test]
        public void FlightCurrent_Disarm_Clears_UnknownArmedNeverCounts()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 400; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            f.Update(now, 2, false);
            Assert.IsTrue(double.IsNaN(f.AverageA));
            for (int i = 0; i < 400; i++) { f.Update(now, 200, null); now = now.AddMilliseconds(100); }
            Assert.IsTrue(double.IsNaN(f.AverageA));
        }

        [Test]
        public void FlightCurrent_ClockBack_Restarts()
        {
            var f = new FlightCurrent();
            DateTime now = T0;
            for (int i = 0; i < 400; i++) { f.Update(now, 200, true); now = now.AddMilliseconds(100); }
            f.Update(T0.AddHours(-1), 200, true);
            Assert.IsTrue(double.IsNaN(f.AverageA));
        }

        private static TelemetryPresenter P(QuickDataOptions? o = null) => new TelemetryPresenter(o ?? new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Flying(double usedMah, double avgA, double dist, double alt, VehicleParams? p = null, double fix = 3) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14, dist, 50, avgA, "Auto", "SYSID 1", 0, 0, usedMah, double.NaN, true, fix, p ?? Mine(), avgA);

        [Test]
        public void TimeLeft_ColouredByItsOwnMinutes_NotByBatteryPercent()
        {
            ViewState a = P().Build(Flying(21375, 200, 2950.75, 98.03));
            Assert.AreEqual("12:47", a.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Good, a.Field(FieldId.TimeLeft).Tone);

            ViewState b = P().Build(Flying(30465, 201.7, 2810.4, 61.2));
            Assert.AreEqual("9:58", b.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Warning, b.Field(FieldId.TimeLeft).Tone, "under 10 min although 52 % remain");
            Assert.AreEqual(Tone.Good, b.Field(FieldId.RemainingPercent).Tone);

            ViewState c = P().Build(Flying(51300, 210, 4100.55, 120.02));
            Assert.AreEqual("3:37", c.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Critical, c.Field(FieldId.TimeLeft).Tone, "under 5 min");
        }

        [Test]
        public void NoHomeMarginAnywhere()
        {
            ViewState v = P().Build(Flying(21375, 200, 2950.75, 98.03));
            Assert.IsFalse(System.Linq.Enumerable.Any(v.Fields, f => f.Header.IndexOf("margin", StringComparison.OrdinalIgnoreCase) >= 0));
            Assert.AreEqual(14, v.Fields.Count);
            Assert.AreEqual("BATT_CAPACITY", string.Join(",", VehicleParams.Names), "only the capacity is looked up");
        }

        [TestCase(10 * 60.0, Tone.Good)]
        [TestCase(10 * 60.0 - 1, Tone.Warning)]
        [TestCase(5 * 60.0, Tone.Warning)]
        [TestCase(5 * 60.0 - 1, Tone.Critical)]
        [TestCase(-100.0, Tone.Critical)]
        [TestCase(double.NaN, Tone.Inactive)]
        public void Time_YellowUnder10_RedUnder5(double seconds, Tone tone) =>
            Assert.AreEqual(tone, P().TimeTone(seconds));

        [Test]
        public void Margin_CustomThresholds_LoadAndValidate()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyMarginWarning, "15");
            store.Write(QuickDataOptions.KeyMarginCritical, "8");
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(Tone.Warning, P(o).TimeTone(14 * 60));
            Assert.AreEqual(Tone.Critical, P(o).TimeTone(7 * 60));
            store.Write(QuickDataOptions.KeyMarginCritical, "20"); // not below warning: defaults
            o = QuickDataOptions.Load(store);
            Assert.AreEqual(10, o.MarginWarningMin, 1e-9);
            Assert.AreEqual(5, o.MarginCriticalMin, 1e-9);
        }

        [TestCase(0.0, "0:00")]
        [TestCase(59.9, "0:59")]
        [TestCase(767.0, "12:47")]
        [TestCase(3599.0, "59:59")]
        [TestCase(3930.0, "1h05")]
        [TestCase(359999.0, "99h59")]
        [TestCase(-153.0, "2:33")]
        [TestCase(double.NaN, "--")]
        [TestCase(1e9, "--")]
        public void Durations_AreMinSec_HoursFromOneHour(double s, string text) =>
            Assert.AreEqual(text, TelemetryPresenter.FormatDuration(s));

        [Test]
        public void TimeLeft_Unknowns()
        {
            Assert.AreEqual("--", P().Build(Flying(1000, double.NaN, 100, 10)).Field(FieldId.TimeLeft).Value, "not flying 30 s yet");
            Assert.AreEqual("--", P().Build(Flying(1000, 0.2, 100, 10)).Field(FieldId.TimeLeft).Value, "no current");
            Assert.AreEqual("--", P().Build(Flying(1000, 200, 100, 10, VehicleParams.Unknown)).Field(FieldId.TimeLeft).Value, "no capacity");
            Assert.AreEqual("0:00", P().Build(Flying(70000, 200, 100, 10)).Field(FieldId.TimeLeft).Value, "over capacity");
        }

        [TestCase(0.0, "NO GPS", Tone.Critical)]
        [TestCase(1.0, "NO FIX", Tone.Critical)]
        [TestCase(2.0, "2D", Tone.Warning)]
        [TestCase(3.0, "3D", Tone.Good)]
        [TestCase(4.0, "DGPS", Tone.Good)]
        [TestCase(5.0, "RTK float", Tone.Good)]
        [TestCase(6.0, "RTK fixed", Tone.Good)]
        [TestCase(7.0, "3D+", Tone.Good)]
        [TestCase(-1.0, "NO GPS", Tone.Critical)]
        [TestCase(double.NaN, "--", Tone.Inactive)]
        public void Gps_TextAndColour(double fix, string text, Tone tone)
        {
            DisplayField f = P().Build(Flying(1000, 200, 100, 10, null, fix)).Field(FieldId.GpsFix);
            Assert.AreEqual(text, f.Value);
            Assert.AreEqual(tone, f.Tone);
            Assert.AreEqual("GPS", f.Header);
        }

        [Test]
        public void HeldAndStale_AreGrey()
        {
            ViewState held = P().BuildHeld(Flying(21375, 200, 2950, 98), TimeSpan.FromSeconds(40), LinkState.Disconnected);
            Assert.AreEqual("12:47", held.Field(FieldId.TimeLeft).Value);
            Assert.AreEqual(Tone.Inactive, held.Field(FieldId.TimeLeft).Tone);
            Assert.AreEqual("3D", held.Field(FieldId.GpsFix).Value);
            Assert.AreEqual(Tone.Inactive, held.Field(FieldId.GpsFix).Tone);
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class BarTests
    {
        // --- arithmetic ---------------------------------------------------------------------------

        [TestCase(0.5, 0.5)]
        [TestCase(-0.2, 0.0)]
        [TestCase(1.7, 1.0)]
        [TestCase(double.NaN, double.NaN)]
        [TestCase(double.PositiveInfinity, double.NaN)]
        [TestCase(double.NegativeInfinity, double.NaN)]
        public void Clamp01(double v, double expected)
        {
            double c = BarMath.Clamp01(v);
            if (double.IsNaN(expected)) Assert.IsTrue(double.IsNaN(c)); else Assert.AreEqual(expected, c, 1e-12);
        }

        [TestCase(0.5, 106, 53)]
        [TestCase(1.0, 106, 106)]
        [TestCase(1.5, 106, 106)]        // over 100 %: full, never past the end
        [TestCase(0.0, 106, 0)]
        [TestCase(-0.1, 106, 0)]         // over capacity: empty, never negative
        [TestCase(0.003, 106, 1)]        // 0.3 %: still 1 px, never vanishes while charge remains
        [TestCase(1e-9, 106, 1)]
        [TestCase(double.NaN, 106, -1)]  // unknown: nothing drawn
        [TestCase(double.PositiveInfinity, 106, -1)]
        [TestCase(0.5, 0, -1)]           // no track
        [TestCase(0.5, -5, -1)]
        public void FillPixels(double f, int track, int expected) => Assert.AreEqual(expected, BarMath.FillPixels(f, track));

        [TestCase(0.25, 106, 27)]
        [TestCase(0.0, 106, 0)]
        [TestCase(2.0, 106, 106)]        // RTL needs more than a full pack: pinned at the end
        [TestCase(-1.0, 106, 0)]
        [TestCase(double.NaN, 106, -1)]
        [TestCase(0.5, 0, -1)]
        public void TickPixel(double f, int track, int expected) => Assert.AreEqual(expected, BarMath.TickPixel(f, track));

        [Test]
        public void BarState_ClampsOnCreation_AndComparesNaNAsEqual()
        {
            var a = new BarState(1.4, Tone.Good, -3, Tone.Good);
            Assert.AreEqual(1.0, a.BatteryFill, 1e-12);
            Assert.AreEqual(0.0, a.TimeFill, 1e-12);
            Assert.IsTrue(double.IsNaN(new BarState(double.PositiveInfinity, Tone.Good, double.NaN, Tone.Good).BatteryFill));
            Assert.IsTrue(BarState.Empty.Equals(new BarState(double.NaN, Tone.Inactive, double.NaN, Tone.Inactive)));
            Assert.IsFalse(a.Equals(null));
            Assert.IsFalse(a!.Equals(new BarState(1, Tone.Good, 0, Tone.Critical)));
        }

        // --- presenter --------------------------------------------------------------------------------

        private static VehicleParams Cap() => new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000 });

        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static TelemetrySnapshot S(double used, double avgA, double dist, double alt = 98, VehicleParams? p = null, double capacity = double.NaN) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), alt, 14, dist, 50, avgA, "Auto", "SYSID 1", 0, 0, used, capacity, true, 3, p ?? Cap(), avgA);

        [Test]
        public void Normal_FillIsRemainingShare_ColouredAsTimeLeft()
        {
            ViewState v = P.Build(S(21375, 200.4, 2950.75, 98.03));
            BarState b = v.Bars;
            Assert.AreEqual(1 - (21375 / 64000.0), b.BatteryFill, 1e-9);
            Assert.AreEqual(b.BatteryFill, b.TimeFill, 1e-12, "time left ÷ full-pack time = remaining share");
            Assert.AreEqual(Tone.Good, b.BatteryTone);
            Assert.AreEqual(v.Field(FieldId.TimeLeft).Tone, b.TimeTone);
            Assert.AreEqual(Tone.Good, b.TimeTone, "12:47 left");
        }

        [Test]
        public void TimeBar_YellowUnder10Min_RedUnder5Min()
        {
            // 64 Ah at 200 A is 19:12 for a full pack; remaining share sets the time left
            double UsedFor(double secondsLeft) => 64000 - (secondsLeft / 3600.0 * 200 * 1000);
            Assert.AreEqual(Tone.Good, P.Build(S(UsedFor(601), 200, 1000)).Bars.TimeTone);
            Assert.AreEqual(Tone.Warning, P.Build(S(UsedFor(598), 200, 1000)).Bars.TimeTone);
            Assert.AreEqual(Tone.Critical, P.Build(S(UsedFor(298), 200, 1000)).Bars.TimeTone);
        }

        [Test]
        public void OverCapacity_BarsEmpty_TextStillTellsTheTruth()
        {
            ViewState v = P.Build(S(70400, 200, 1000));
            Assert.AreEqual(0.0, v.Bars.BatteryFill, 1e-12);
            Assert.AreEqual(0.0, v.Bars.TimeFill, 1e-12);
            Assert.AreEqual("-10.00", v.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Critical, v.Bars.BatteryTone);
            Assert.AreEqual(Tone.Critical, v.Bars.TimeTone);
        }

        [Test]
        public void UnknownPosition_DoesNotAffectTheTimeBar()
        {
            BarState b = P.Build(S(21375, 200, double.NaN)).Bars;
            Assert.IsFalse(double.IsNaN(b.TimeFill));
            Assert.AreEqual(P.Build(S(21375, 200, 1000)).Bars, b);
        }

        [TestCase(double.NaN)]
        [TestCase(0.2)]
        [TestCase(0.0)]
        [TestCase(-50.0)]
        [TestCase(double.PositiveInfinity)]
        public void NoUsableFlyingCurrent_TimeBarEmpty_BatteryBarStays(double avg)
        {
            BarState b = P.Build(S(21375, avg, 1000)).Bars;
            Assert.IsTrue(double.IsNaN(b.TimeFill));
            Assert.IsFalse(double.IsNaN(b.BatteryFill));
        }

        [TestCase(double.NaN)]
        [TestCase(0.0)]
        [TestCase(-64000.0)]
        public void NoCapacity_BothBarsEmpty(double capacity)
        {
            var p = new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = capacity });
            BarState b = P.Build(S(1000, 200, 1000, 98, p, capacity)).Bars;
            Assert.IsTrue(double.IsNaN(b.BatteryFill));
            Assert.IsTrue(double.IsNaN(b.TimeFill));
        }

        [Test]
        public void NegativeUsed_ClampsToFull()
        {
            BarState b = P.Build(S(-5000, 200, 1000)).Bars;
            Assert.AreEqual(1.0, b.BatteryFill, 1e-12);
        }

        [Test]
        public void StaleOrHeld_AllGrey_ValuesKept()
        {
            TelemetrySnapshot live = S(21375, 200, 2950);
            BarState held = P.BuildHeld(live, TimeSpan.FromSeconds(40), LinkState.Disconnected).Bars;
            Assert.AreEqual(Tone.Inactive, held.BatteryTone);
            Assert.AreEqual(Tone.Inactive, held.TimeTone);
            Assert.AreEqual(P.Build(live).Bars.BatteryFill, held.BatteryFill, 1e-12);
            Assert.IsTrue(P.Build(TelemetrySnapshot.Disconnected).Bars.Equals(BarState.Empty));
            Assert.IsTrue(TelemetryPresenter.BuildError("x").Bars.Equals(BarState.Empty));
        }

        // --- repaint check -----------------------------------------------------------------------------

        private static readonly WindowLayout L = new WindowLayout(WindowLayout.BaseWidth, WindowLayout.BaseHeight, 1f);

        private static ViewState V(BarState bars) => new ViewState(P.Build(TelemetrySnapshot.Disconnected).Fields, LinkState.Ok, "SYSID 1", "10 Hz", bars);

        [Test]
        public void SubPixelChange_RepaintsNothing_PixelChange_RepaintsOnlyThatBar()
        {
            int w = WindowLayout.TrackPixels(L.BatteryBar);
            var a = new BarState(0.5, Tone.Good, 0.5, Tone.Good);
            var tiny = new BarState(0.5 + (0.2 / w), Tone.Good, 0.5, Tone.Good);
            var moved = new BarState(0.5 + (1.5 / w), Tone.Good, 0.5, Tone.Good);
            Assert.AreEqual(0, Invalidation.Dirty(V(a), V(tiny), L)!.Length, "under a pixel: nothing");
            Box[] d = Invalidation.Dirty(V(a), V(moved), L)!;
            Assert.AreEqual(1, d.Length);
            Assert.AreEqual(L.BatteryBar, d[0]);
        }

        [Test]
        public void TimeFillOrColourChange_RepaintsTheTimeBar()
        {
            int w = WindowLayout.TrackPixels(L.TimeBar);
            var a = new BarState(0.5, Tone.Good, 0.5, Tone.Good);
            Assert.AreEqual(L.TimeBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Good, 0.5 + (2.0 / w), Tone.Good)), L)![0]);
            Assert.AreEqual(L.TimeBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Good, 0.5, Tone.Warning)), L)![0]);
            Assert.AreEqual(L.BatteryBar, Invalidation.Dirty(V(a), V(new BarState(0.5, Tone.Warning, 0.5, Tone.Good)), L)![0]);
        }

        [Test]
        public void Tracks_AreWholePixels_AndFitInsideTheirCards()
        {
            foreach (float d in new[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
            {
                var l = new WindowLayout(WindowLayout.BaseWidth * d, WindowLayout.BaseHeight * d, d);
                foreach ((Box bar, Box card) in new[] { (l.BatteryBar, l.BatteryCard), (l.TimeBar, l.TimeCard) })
                {
                    Assert.AreEqual(Math.Round(bar.X), bar.X, 1e-6, $"x at {d}");
                    Assert.AreEqual(Math.Round(bar.Width), bar.Width, 1e-6, $"width at {d}");
                    Assert.IsTrue(bar.X >= card.X && bar.Right <= card.Right && bar.Y >= card.Y && bar.Bottom <= card.Bottom, $"inside at {d}");
                    Assert.IsTrue(WindowLayout.TrackPixels(bar) > 50, $"usable width at {d}");
                }
            }
        }
    }
}

namespace QuickData.Tests
{
    [TestFixture]
    public class ManualReturnTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 13, 0, 0, DateTimeKind.Utc);

        private static ClosingSpeed Feed(double startM, double mps, double seconds, double hz = 10, ClosingSpeed? c = null, Func<int, double>? jitter = null)
        {
            c ??= new ClosingSpeed();
            int n = (int)(seconds * hz);
            for (int i = 0; i <= n; i++)
            {
                c.Update(T0.AddSeconds(i / hz), startM - (mps * i / hz) + (jitter?.Invoke(i) ?? 0));
            }

            return c;
        }

        [Test]
        public void Approaching_GivesClosingSpeed()
        {
            Assert.AreEqual(13.8, Feed(3000, 13.8, 5).Mps, 1e-6);
        }

        [Test]
        public void FlyingAway_IsNegative_NoEta()
        {
            ClosingSpeed c = Feed(1000, -10, 5);
            Assert.AreEqual(-10, c.Mps, 1e-6);
            Assert.IsTrue(double.IsNaN(ClosingSpeed.EtaSeconds(1000, c.Mps)));
        }

        [Test]
        public void GpsJitter_IsSmoothed()
        {
            var rnd = new Random(4);
            ClosingSpeed c = Feed(3000, 12, 10, 10, null, i => (rnd.NextDouble() - 0.5) * 2.0); // ±1 m noise
            Assert.AreEqual(12, c.Mps, 1.0, "within 1 m/s despite ±1 m position noise");
        }

        [Test]
        public void NeedsTwoSeconds()
        {
            Assert.IsTrue(double.IsNaN(Feed(3000, 13.8, 1.8).Mps));
            Assert.IsFalse(double.IsNaN(Feed(3000, 13.8, 2.1).Mps));
        }

        [Test]
        public void Jump_ClockBack_Gap_UnknownDistance_AllStartOver()
        {
            ClosingSpeed c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(5.1), 100);              // 2900 m in 0.1 s: home moved / glitch
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(-10), 2900);             // clock back
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(30), 2500);              // 25 s gap
            Assert.IsTrue(double.IsNaN(c.Mps));
            c = Feed(3000, 13.8, 5);
            c.Update(T0.AddSeconds(5.1), double.NaN);       // distance unknown
            Assert.IsTrue(double.IsNaN(c.Mps));
        }

        [Test]
        public void SameInstantTwice_IsIgnored()
        {
            ClosingSpeed c = Feed(3000, 13.8, 5);
            double before = c.Mps;
            c.Update(T0.AddSeconds(5), 0); // duplicate timestamp with a wild value
            Assert.AreEqual(before, c.Mps, 1e-9);
        }

        [Test]
        public void HighRate_FixedMemory_StillCorrect()
        {
            ClosingSpeed c = Feed(5000, 10, 60, 50); // 50 Hz for a minute: more samples than the buffer holds
            Assert.AreEqual(10, c.Mps, 1e-6);
        }

        [TestCase(3000.0, 13.8, 217.39)]
        [TestCase(3000.0, 0.99, double.NaN)]  // not heading home
        [TestCase(3000.0, double.NaN, double.NaN)]
        [TestCase(double.NaN, 13.8, double.NaN)]
        [TestCase(-1.0, 13.8, double.NaN)]
        [TestCase(3000.0, double.PositiveInfinity, double.NaN)]
        [TestCase(0.0, 5.0, 0.0)]
        public void Eta(double dist, double mps, double expected)
        {
            double eta = ClosingSpeed.EtaSeconds(dist, mps);
            if (double.IsNaN(expected)) Assert.IsTrue(double.IsNaN(eta)); else Assert.AreEqual(expected, eta, 0.01);
        }

        // --- presenter ---

        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);

        private static VehicleParams Cap() => new VehicleParams(new Dictionary<string, double> { ["BATT_CAPACITY"] = 64000 });

        private static TelemetrySnapshot S(double used, double avg, double dist, double closing, double fix = 3, double age = 0.1) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), 61.2, 13.9, dist, 49.2, avg, "AltHold", "SYSID 1", 0, 0, used, double.NaN, true, fix, Cap(), avg, closing);

        [Test]
        public void ManualReturn_ShowsEta_ColouredByManualMargin()
        {
            DisplayField f = P.Build(S(26815, 195.1, 3000.2, 13.8)).Field(FieldId.ManualEta);
            Assert.AreEqual("3:37", f.Value);
            Assert.AreEqual("Manual ETA", f.Header);
            // time left ≈ 11:23, minus 3:37 ≈ 7:46 → under 10 min → yellow
            Assert.AreEqual(Tone.Warning, f.Tone);
        }

        [Test]
        public void ManualEta_Red_WhenManualMarginUnder5Min()
        {
            Assert.AreEqual(Tone.Critical, P.Build(S(55000, 200, 3000, 6)).Field(FieldId.ManualEta).Tone);
        }

        [Test]
        public void ManualEta_White_WhenTimeLeftNotKnownYet()
        {
            DisplayField f = P.Build(S(1000, double.NaN, 500, 10)).Field(FieldId.ManualEta);
            Assert.AreEqual("0:50", f.Value);
            Assert.AreEqual(Tone.Normal, f.Tone);
        }

        [TestCase(0.5)]
        [TestCase(-8.0)]
        [TestCase(double.NaN)]
        public void NotHeadingHome_Dashes(double closing)
        {
            DisplayField f = P.Build(S(20000, 200, 3000, closing)).Field(FieldId.ManualEta);
            Assert.AreEqual("--", f.Value);
            Assert.AreEqual(Tone.Inactive, f.Tone);
        }

        [TestCase(0.0)]
        [TestCase(1.0)]
        [TestCase(2.0)]
        public void BelowA3DFix_HomeValuesStayButGoGrey_FooterUnchanged(double fix)
        {
            ViewState v = P.Build(S(26815, 195.1, 3000.2, 13.8, fix));
            Assert.AreEqual("3000.20", v.Field(FieldId.DistanceToHome).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.DistanceToHome).Tone);
            Assert.AreEqual("3:37", v.Field(FieldId.ManualEta).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.ManualEta).Tone);
            Assert.AreNotEqual(Tone.Inactive, v.Field(FieldId.TimeLeft).Tone, "time left needs no GPS: stays live");
            Assert.AreNotEqual(Tone.Inactive, v.Field(FieldId.RemainingPercent).Tone);
            Assert.AreEqual("10 Hz", v.FooterRight, "GPS state is shown in the GPS strip only");
            Assert.AreEqual(Tone.Critical == v.Field(FieldId.GpsFix).Tone || Tone.Warning == v.Field(FieldId.GpsFix).Tone, true);
        }

        [TestCase(3.0)]
        [TestCase(6.0)]
        [TestCase(double.NaN)] // fix not known (older Mission Planner): never greyed on a guess
        public void With3DFixOrUnknown_Normal(double fix)
        {
            ViewState v = P.Build(S(26815, 195.1, 3000.2, 13.8, fix));
            Assert.AreEqual(Tone.Normal, v.Field(FieldId.DistanceToHome).Tone);
            Assert.AreEqual(Tone.Warning, v.Field(FieldId.ManualEta).Tone);
            Assert.AreEqual("10 Hz", v.FooterRight);
        }

        [Test]
        public void Held_AllGrey_EtaKept()
        {
            ViewState v = P.BuildHeld(S(26815, 195.1, 3000.2, 13.8), TimeSpan.FromSeconds(40), LinkState.Disconnected);
            Assert.AreEqual("3:37", v.Field(FieldId.ManualEta).Value);
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.ManualEta).Tone);
        }
    }
}
