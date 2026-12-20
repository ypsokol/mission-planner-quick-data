using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    [TestFixture]
    public class TelemetryPresenterTests
    {
        private static readonly TimeSpan Fresh = TimeSpan.FromMilliseconds(200);

        private static TelemetryPresenter Presenter(CultureInfo? culture = null, QuickDataOptions? options = null) =>
            new TelemetryPresenter(options ?? new QuickDataOptions(), culture ?? CultureInfo.InvariantCulture);

        private static TelemetrySnapshot Snap(
            double alt = 42.66, double speed = 8.44, double? home = 326.4, double volts = 50.123,
            double amps = 18.55, string? mode = "auto", TimeSpan? age = null, bool open = true,
            string? port = "COM5", int baud = 57600, bool noPacket = false, double climb = 1.504) =>
            new TelemetrySnapshot(open, noPacket ? (TimeSpan?)null : (age ?? Fresh), alt, speed, home, volts, amps, mode, port, baud, climb);

        private static DisplayField F(ViewState v, FieldId id) => v.Fields.Single(f => f.Id == id);

        [Test]
        public void Disconnected_ShowsDashesEverywhere()
        {
            ViewState v = Presenter().Build(TelemetrySnapshot.Disconnected);

            Assert.AreEqual(LinkState.Disconnected, v.Link);
            Assert.AreEqual(14, v.Fields.Count);
            Assert.IsTrue(v.Fields.All(f => (f.Value == "--" || (f.Id == FieldId.GpsHealth && f.Value == "\u00B1-- m")) && f.Tone == Tone.Inactive));
            Assert.AreEqual("No vehicle", v.FooterLeft);
        }

        [Test]
        public void NoPacketYet_CountsAsNoVehicle()
        {
            // Mission Planner creates a vehicle only when its packets arrive and the plugin never
            // looks at the serial port, so "connected but waiting" cannot be told apart from
            // "not connected": both are shown as no vehicle.
            ViewState v = Presenter().Build(Snap(noPacket: true));

            Assert.AreEqual(LinkState.Disconnected, v.Link);
            Assert.IsTrue(v.Fields.All(f => f.Value == "--" || (f.Id == FieldId.GpsHealth && f.Value == "\u00B1-- m")));
            Assert.AreEqual("No vehicle", v.FooterLeft);
            Assert.AreEqual(string.Empty, v.FooterRight);
        }

        [Test]
        public void Connected_FormatsAllFourteenFieldsInOrder()
        {
            ViewState v = Presenter().Build(Snap());

            Assert.AreEqual(LinkState.Ok, v.Link);
            CollectionOrder(v);
            Assert.AreEqual("42.66", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("m", F(v, FieldId.Altitude).Unit);
            Assert.AreEqual("8.44", F(v, FieldId.GroundSpeed).Value);
            Assert.AreEqual("m/s", F(v, FieldId.GroundSpeed).Unit);
            Assert.AreEqual("\u2191 1.50", F(v, FieldId.VerticalSpeed).Value);
            Assert.AreEqual("m/s", F(v, FieldId.VerticalSpeed).Unit);
            Assert.AreEqual("326.40", F(v, FieldId.DistanceToHome).Value);
            Assert.AreEqual("50.12", F(v, FieldId.BatteryVoltage).Value);
            Assert.AreEqual("V", F(v, FieldId.BatteryVoltage).Unit);
            Assert.AreEqual("18.55", F(v, FieldId.Current).Value);
            Assert.AreEqual("A", F(v, FieldId.Current).Unit);
            Assert.AreEqual("auto", F(v, FieldId.Mode).Value); // shown exactly as Mission Planner reports it
            Assert.AreEqual("10 Hz", v.FooterRight);
        }

        [Test]
        public void Connected_HeadersMatchDesign()
        {
            ViewState v = Presenter().Build(Snap());
            string[] headers = v.Fields.Select(f => f.Header).ToArray();
            Assert.AreEqual("Altitude|Ground speed|Vertical speed|Distance|Batt|Current|Used|Remaining|Time left|Manual ETA|Range|Mode|GPS|GPS health", string.Join("|", headers));
        }

        [Test]
        public void Connected_ModeAndNormalCurrentGreen_OthersWhite()
        {
            ViewState v = Presenter().Build(Snap());
            Assert.AreEqual(Tone.Good, F(v, FieldId.Mode).Tone);
            Assert.AreEqual(Tone.Normal, F(v, FieldId.Altitude).Tone);
            Assert.AreEqual(Tone.Normal, F(v, FieldId.GroundSpeed).Tone);
            Assert.AreEqual(Tone.Normal, F(v, FieldId.VerticalSpeed).Tone);
            Assert.AreEqual(Tone.Normal, F(v, FieldId.DistanceToHome).Tone);
            Assert.AreEqual(Tone.Good, F(v, FieldId.Current).Tone);
        }

        // Spec: red < 47.9 V, yellow < 49 V, otherwise green.
        [TestCase(40.0, Tone.Critical)]
        [TestCase(47.89, Tone.Critical)]
        [TestCase(47.8999, Tone.Critical)]
        [TestCase(47.9, Tone.Warning)]
        [TestCase(48.5, Tone.Warning)]
        [TestCase(48.999, Tone.Warning)]
        [TestCase(49.0, Tone.Good)]
        [TestCase(50.4, Tone.Good)]
        [TestCase(58.8, Tone.Good)]
        public void VoltageColour_FollowsThresholds(double volts, Tone expected)
        {
            Assert.AreEqual(expected, Presenter().VoltageTone(volts));
            Assert.AreEqual(expected, F(Presenter().Build(Snap(volts: volts)), FieldId.BatteryVoltage).Tone);
        }

        [TestCase(0.0)]
        [TestCase(0.04)]
        [TestCase(-1.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void VoltageWithoutMonitor_ShowsDashesGrey(double volts)
        {
            DisplayField f = F(Presenter().Build(Snap(volts: volts)), FieldId.BatteryVoltage);
            Assert.AreEqual("--", f.Value);
            Assert.AreEqual(Tone.Inactive, f.Tone);
        }

        [Test]
        public void CustomThresholds_AreUsed()
        {
            var o = new QuickDataOptions { BatteryCriticalV = 21.0, BatteryWarningV = 22.2 };
            Assert.AreEqual(Tone.Critical, Presenter(options: o).VoltageTone(20.9));
            Assert.AreEqual(Tone.Warning, Presenter(options: o).VoltageTone(22.0));
            Assert.AreEqual(Tone.Good, Presenter(options: o).VoltageTone(22.2));
        }

        [Test]
        public void StaleLink_KeepsLastValuesButGreysThem()
        {
            ViewState v = Presenter().Build(Snap(age: TimeSpan.FromSeconds(5.7), volts: 47.0));

            Assert.AreEqual(LinkState.Stale, v.Link);
            Assert.AreEqual("42.66", F(v, FieldId.Altitude).Value);
            Assert.IsTrue(v.Fields.All(f => f.Tone == Tone.Inactive), "all values grey when stale, even a red battery");
            Assert.AreEqual("No data 5 s", v.FooterRight);
        }

        [TestCase(2.99, LinkState.Ok)]
        [TestCase(3.0, LinkState.Ok)]
        [TestCase(3.01, LinkState.Stale)]
        [TestCase(120.0, LinkState.Stale)]
        public void StaleBoundary(double seconds, LinkState expected)
        {
            Assert.AreEqual(expected, Presenter().ClassifyLink(Snap(age: TimeSpan.FromSeconds(seconds))));
        }

        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void NonFiniteNumbers_ShowDashes(double bad)
        {
            ViewState v = Presenter().Build(Snap(alt: bad, speed: bad, amps: bad, climb: bad));
            Assert.AreEqual("--", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("--", F(v, FieldId.GroundSpeed).Value);
            Assert.AreEqual("--", F(v, FieldId.VerticalSpeed).Value);
            Assert.AreEqual(Tone.Inactive, F(v, FieldId.VerticalSpeed).Tone);
            Assert.AreEqual("--", F(v, FieldId.Current).Value);
            Assert.AreEqual(Tone.Inactive, F(v, FieldId.Altitude).Tone);
        }

        [TestCase(1e9)]
        [TestCase(-1e9)]
        [TestCase(1e300)]
        public void AbsurdMagnitudes_ShowDashes_NotHugeText(double bad)
        {
            ViewState v = Presenter().Build(Snap(alt: bad, amps: bad, climb: bad));
            Assert.AreEqual("--", v.Field(FieldId.Altitude).Value);
            Assert.AreEqual("--", v.Field(FieldId.Current).Value);
            Assert.AreEqual("--", v.Field(FieldId.VerticalSpeed).Value);
            Assert.AreEqual("999999999.99", Presenter().FormatNumber(999999999.99, 2), "largest still shown");
        }

        [Test]
        public void NegativeZero_IsNotShown()
        {
            ViewState v = Presenter().Build(Snap(alt: -0.004, amps: -0.001));
            Assert.AreEqual("0.00", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("0.00", F(v, FieldId.Current).Value);
        }

        [Test]
        public void NegativeValues_AreKept()
        {
            ViewState v = Presenter().Build(Snap(alt: -3.256, amps: -2.0));
            Assert.AreEqual("-3.26", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("-2.00", F(v, FieldId.Current).Value);
        }

        [Test]
        public void UnknownHome_ShowsDashes()
        {
            DisplayField f = F(Presenter().Build(Snap(home: null)), FieldId.DistanceToHome);
            Assert.AreEqual("--", f.Value);
            Assert.AreEqual(Tone.Inactive, f.Tone);
        }

        [Test]
        public void Rounding_IsAwayFromZero()
        {
            ViewState v = Presenter().Build(Snap(alt: 10.125, home: 2.375, speed: 0.625));
            Assert.AreEqual("10.13", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("2.38", F(v, FieldId.DistanceToHome).Value);
            Assert.AreEqual("0.63", F(v, FieldId.GroundSpeed).Value);
        }

        [Test]
        public void PresenterHonoursGivenCulture_TheWindowAlwaysPassesInvariant()
        {
            ViewState v = Presenter(new CultureInfo("uk-UA")).Build(Snap());
            Assert.AreEqual("42,66", F(v, FieldId.Altitude).Value);
            Assert.AreEqual("50,12", F(v, FieldId.BatteryVoltage).Value);
        }

        [Test]
        public void NullMode_ShowsDashes() => MissingMode_ShowsDashes(null);

        [TestCase("")]
        [TestCase("   ")]
        public void MissingMode_ShowsDashes(string? mode)
        {
            DisplayField f = F(Presenter().Build(Snap(mode: mode)), FieldId.Mode);
            Assert.AreEqual("--", f.Value);
            Assert.AreEqual(Tone.Inactive, f.Tone);
        }

        [Test]
        public void LongMode_IsTruncated()
        {
            DisplayField f = F(Presenter().Build(Snap(mode: new string('x', 60))), FieldId.Mode);
            Assert.AreEqual(24, f.Value.Length);
        }

        [TestCase(" Guided ", "Guided")]
        [TestCase("Loiter", "Loiter")]
        [TestCase("RTL", "RTL")]
        [TestCase("Smart_RTL", "Smart_RTL")]
        [TestCase("Auto", "Auto")]
        public void Mode_IsTrimmed_AndShownAsMissionPlannerNamesIt(string mode, string expected)
        {
            Assert.AreEqual(expected, F(Presenter().Build(Snap(mode: mode)), FieldId.Mode).Value);
        }

        [TestCase("COM5", 57600, "COM5 · 57600")]
        [TestCase("UDP", 0, "UDP")]
        [TestCase(null, 0, "Connected")]
        [TestCase("  ", 115200, "Connected · 115200")]
        public void FooterPortText(string? port, int baud, string expected)
        {
            Assert.AreEqual(expected, Presenter().Build(Snap(port: port, baud: baud)).FooterLeft);
        }

        [Test]
        public void SameAs_IdenticalSnapshots()
        {
            Assert.IsTrue(Presenter().Build(Snap()).SameAs(Presenter().Build(Snap())));
            Assert.IsTrue(TelemetryPresenter.BuildError().SameAs(TelemetryPresenter.BuildError()));
        }

        [Test]
        public void SameAs_TinyChangeBelowDisplayPrecision_IsSame()
        {
            Assert.IsTrue(Presenter().Build(Snap(alt: 42.661)).SameAs(Presenter().Build(Snap(alt: 42.664))), "both show 42.66");
        }

        [Test]
        public void SameAs_DetectsEveryVisibleChange()
        {
            ViewState a = Presenter().Build(Snap());
            Assert.IsFalse(a.SameAs(null));
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(alt: 50))), "value");
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(volts: 48.5))), "value and tone");
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(mode: "RTL"))), "mode");
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(age: TimeSpan.FromSeconds(5)))), "link state");
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(port: "COM9"))), "footer");
            Assert.IsFalse(a.SameAs(Presenter().Build(Snap(), 300.0)), "current colour only");
        }

        [TestCase(8.444, "8.44")]
        [TestCase(0.0, "0.00")]
        [TestCase(25.005, "25.01")]
        [TestCase(double.NaN, "--")]
        public void GroundSpeed_IsShownOnItsOwn(double gs, string expected)
        {
            DisplayField f = F(Presenter().Build(Snap(speed: gs, climb: 3.0)), FieldId.GroundSpeed);
            Assert.AreEqual(expected, f.Value, "never combined with the vertical speed");
            Assert.AreEqual("Ground speed", f.Header);
            Assert.AreEqual("m/s", f.Unit);
        }

        [TestCase(1.504, "\u2191 1.50")]
        [TestCase(0.005, "\u2191 0.01")]
        [TestCase(12.345, "\u2191 12.35")]
        [TestCase(-2.5, "\u2193 2.50")]
        [TestCase(-0.005, "\u2193 0.01")]
        [TestCase(-0.004, "0.00")]
        [TestCase(0.004, "0.00")]
        [TestCase(0.0, "0.00")]
        [TestCase(double.NaN, "--")]
        public void VerticalSpeed_ShowsSizeWithUpOrDownArrow(double climb, string expected)
        {
            DisplayField f = F(Presenter().Build(Snap(climb: climb)), FieldId.VerticalSpeed);
            Assert.AreEqual(expected, f.Value);
            Assert.AreEqual("Vertical speed", f.Header);
            Assert.AreEqual("m/s", f.Unit);
            Assert.AreEqual(double.IsNaN(climb) ? Tone.Inactive : Tone.Normal, f.Tone);
        }

        [Test]
        public void VerticalSpeed_UsesGivenCulture()
        {
            DisplayField f = F(Presenter(new CultureInfo("uk-UA")).Build(Snap(climb: -1.25)), FieldId.VerticalSpeed);
            Assert.AreEqual("\u2193 1,25", f.Value);
        }

        [Test]
        public void EveryNumber_HasTwoDecimals()
        {
            ViewState v = Presenter().Build(Snap(alt: 5, speed: 6, home: 7, volts: 50, amps: 9, climb: -1));
            foreach (FieldId id in new[] { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome, FieldId.BatteryVoltage, FieldId.Current })
            {
                string value = v.Field(id).Value;
                int dot = value.IndexOf('.');
                Assert.IsTrue(dot > 0 && value.Length - dot - 1 == 2, $"{id}: {value}");
            }
        }

        [Test]
        public void Held_ShowsLastValuesGreyed_WithAge()
        {
            ViewState v = Presenter().BuildHeld(Snap(volts: 47.0, mode: "RTL", port: "SYSID 1", baud: 0), TimeSpan.FromSeconds(45.8), LinkState.Disconnected);
            Assert.AreEqual(LinkState.Disconnected, v.Link);
            Assert.AreEqual("42.66", v.Field(FieldId.Altitude).Value);
            Assert.AreEqual("47.00", v.Field(FieldId.BatteryVoltage).Value);
            Assert.AreEqual("RTL", v.Field(FieldId.Mode).Value);
            Assert.IsTrue(v.Fields.All(f => f.Tone == Tone.Inactive), "all grey, even a red battery");
            Assert.AreEqual("SYSID 1", v.FooterLeft);
            Assert.AreEqual("No data 45 s", v.FooterRight);
        }

        [Test]
        public void Held_NullSnapshot_Throws() =>
            Assert.Throws<ArgumentNullException>(() => Presenter().BuildHeld(null!, TimeSpan.Zero, LinkState.Disconnected));

        private static TelemetrySnapshot Battery(double usedMah, double capacityMah, double age = 0.2) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(age), 10, 1, 10, 50, 10, "Loiter", "SYSID 1", 0, 0, usedMah, capacityMah);

        [TestCase(12345.0, 64000.0, "64.0 / 12.345")]
        [TestCase(0.0, 64000.0, "64.0 / 0.000")]
        [TestCase(1.0, 64000.0, "64.0 / 0.001")]
        [TestCase(63999.6, 64000.0, "64.0 / 64.000")]
        [TestCase(21375.0, 120000.0, "120.0 / 21.375")]
        [TestCase(21375.0, 12345.0, "12.3 / 21.375")]
        [TestCase(21375.0, 128000.0, "128.0 / 21.375")]
        [TestCase(21375.0, double.NaN, "-- / 21.375")]
        [TestCase(21375.0, 0.0, "-- / 21.375")]
        [TestCase(double.NaN, 64000.0, "--")]
        public void Used_IsCapacityOneDecimal_SlashUsedThreeDecimals(double mah, double capacityMah, string expected)
        {
            DisplayField f = Presenter().Build(Battery(mah, capacityMah)).Field(FieldId.UsedAh);
            Assert.AreEqual(expected, f.Value);
            Assert.AreEqual(string.Empty, f.Unit, "both numbers are Ah; no room for the unit at the default width");
            Assert.AreEqual("Used", f.Header);
            Assert.AreEqual(double.IsNaN(mah) ? Tone.Inactive : Tone.Normal, f.Tone);
        }

        [TestCase(0.0, 64000.0, "100.00", Tone.Good)]
        [TestCase(12345.0, 64000.0, "80.71", Tone.Good)]
        [TestCase(44800.0, 64000.0, "30.00", Tone.Good)]
        [TestCase(44801.0, 64000.0, "30.00", Tone.Warning)] // 29.998 % shows as 30.00 but is below 30
        [TestCase(48000.0, 64000.0, "25.00", Tone.Warning)]
        [TestCase(51200.0, 64000.0, "20.00", Tone.Warning)]
        [TestCase(51300.0, 64000.0, "19.84", Tone.Critical)]
        [TestCase(70400.0, 64000.0, "-10.00", Tone.Critical)]
        [TestCase(1000.0, double.NaN, "--", Tone.Inactive)]
        [TestCase(1000.0, 0.0, "--", Tone.Inactive)]
        [TestCase(double.NaN, 64000.0, "--", Tone.Inactive)]
        public void Remaining_IsPercentOfCapacity_WithColours(double used, double capacity, string text, Tone tone)
        {
            DisplayField f = Presenter().Build(Battery(used, capacity)).Field(FieldId.RemainingPercent);
            Assert.AreEqual(text, f.Value);
            Assert.AreEqual(tone, f.Tone);
            Assert.AreEqual("%", f.Unit);
            Assert.AreEqual("Remaining", f.Header);
        }

        [Test]
        public void Remaining_CustomThresholds()
        {
            var o = new QuickDataOptions { RemainWarningPct = 50, RemainCriticalPct = 40 };
            Assert.AreEqual(Tone.Warning, Presenter(options: o).RemainingTone(45));
            Assert.AreEqual(Tone.Critical, Presenter(options: o).RemainingTone(39.9));
            Assert.AreEqual(Tone.Good, Presenter(options: o).RemainingTone(50));
        }

        [Test]
        public void Remaining_GreyWhenStaleOrHeld()
        {
            Assert.AreEqual(Tone.Inactive, Presenter().Build(Battery(60000, 64000, 8)).Field(FieldId.RemainingPercent).Tone);
            ViewState held = Presenter().BuildHeld(Battery(60000, 64000), TimeSpan.FromSeconds(50), LinkState.Disconnected);
            Assert.AreEqual("6.25", held.Field(FieldId.RemainingPercent).Value);
            Assert.AreEqual(Tone.Inactive, held.Field(FieldId.RemainingPercent).Tone);
        }

        [TestCase(0.0, "No data 0 s")]
        [TestCase(-5.0, "No data 0 s")]
        [TestCase(59.9, "No data 59 s")]
        [TestCase(119.9, "No data 119 s")]
        [TestCase(120.0, "No data 2 min")]
        [TestCase(7199.0, "No data 119 min")]
        [TestCase(7200.0, "No data 2 h")]
        [TestCase(90000.0, "No data 25 h")]
        public void NoDataText_StaysShort(double seconds, string expected) =>
            Assert.AreEqual(expected, TelemetryPresenter.NoDataText(TimeSpan.FromSeconds(seconds)));

        [Test]
        public void Field_FindsRowById_OrThrows()
        {
            ViewState v = Presenter().Build(Snap());
            Assert.AreEqual(FieldId.Current, v.Field(FieldId.Current).Id);
            var empty = new ViewState(Array.Empty<DisplayField>(), LinkState.Ok, "", "");
            Assert.Throws<System.Collections.Generic.KeyNotFoundException>(() => empty.Field(FieldId.Mode));
        }

        [TestCase(0.0, Tone.Normal)]
        [TestCase(24.99, Tone.Normal)]
        [TestCase(24.994, Tone.Normal)]     // shown as 24.99: white
        [TestCase(25.0, Tone.Warning)]      // from exactly 25: yellow
        [TestCase(30.0, Tone.Warning)]
        [TestCase(35.99, Tone.Warning)]
        [TestCase(35.996, Tone.Critical)]   // shown as 36.00: red
        [TestCase(36.0, Tone.Critical)]     // from exactly 36: red
        [TestCase(48.7, Tone.Critical)]
        [TestCase(-40.0, Tone.Normal)]      // nonsense negative speed is never coloured
        public void GroundSpeed_YellowFrom25_RedFrom36(double mps, Tone expected)
        {
            DisplayField f = F(Presenter().Build(Snap(speed: mps)), FieldId.GroundSpeed);
            Assert.AreEqual(expected, f.Tone, f.Text);
        }

        [Test]
        public void GroundSpeed_NotRed_WhenUnknownOrNotLive()
        {
            Assert.AreEqual(Tone.Inactive, F(Presenter().Build(Snap(speed: double.NaN)), FieldId.GroundSpeed).Tone);
            Assert.AreEqual(Tone.Inactive, F(Presenter().Build(Snap(speed: double.PositiveInfinity)), FieldId.GroundSpeed).Tone);
            Assert.AreEqual(Tone.Inactive, F(Presenter().Build(Snap(speed: 50, age: TimeSpan.FromSeconds(8))), FieldId.GroundSpeed).Tone, "stale: grey");
        }

        [Test]
        public void GroundSpeed_LimitFromSettings()
        {
            var o = new QuickDataOptions { GroundSpeedWarningMps = 15, GroundSpeedCriticalMps = 20 };
            Assert.AreEqual(Tone.Normal, F(Presenter(options: o).Build(Snap(speed: 14.99)), FieldId.GroundSpeed).Tone);
            Assert.AreEqual(Tone.Warning, F(Presenter(options: o).Build(Snap(speed: 15.0)), FieldId.GroundSpeed).Tone);
            Assert.AreEqual(Tone.Critical, F(Presenter(options: o).Build(Snap(speed: 20.0)), FieldId.GroundSpeed).Tone);
        }

        [TestCase("RTL", Tone.Info)]
        [TestCase("rtl", Tone.Info)]
        [TestCase("Loiter", Tone.Warning)]
        [TestCase("LOITER", Tone.Warning)]
        [TestCase("Auto", Tone.Good)]
        [TestCase("Stabilize", Tone.Critical)]
        [TestCase("STABILIZE", Tone.Critical)]
        [TestCase("AltHold", Tone.Accent)]
        [TestCase("ALT_HOLD", Tone.Accent)]
        [TestCase("Alt Hold", Tone.Accent)]
        [TestCase("althold", Tone.Accent)]
        [TestCase("Guided", Tone.Critical)]
        [TestCase("guided", Tone.Critical)]
        [TestCase("Land", Tone.Normal)]
        [TestCase("PosHold", Tone.Normal)]
        [TestCase("Smart_RTL", Tone.Normal)]
        [TestCase("Auto RTL", Tone.Normal)]
        public void ModeColours(string mode, Tone expected)
        {
            Assert.AreEqual(expected, TelemetryPresenter.ModeTone(mode));
            Assert.AreEqual(expected, F(Presenter().Build(Snap(mode: mode)), FieldId.Mode).Tone);
        }

        [Test]
        public void ModeColour_GreyWhenStale()
        {
            ViewState v = Presenter().Build(Snap(mode: "RTL", age: TimeSpan.FromSeconds(8)));
            Assert.AreEqual(Tone.Inactive, F(v, FieldId.Mode).Tone);
        }

        [Test]
        public void ErrorFrame()
        {
            ViewState v = TelemetryPresenter.BuildError();
            Assert.AreEqual(LinkState.Error, v.Link);
            Assert.AreEqual(14, v.Fields.Count);
            Assert.IsTrue(v.Fields.All(f => f.Value == "--" || (f.Id == FieldId.GpsHealth && f.Value == "\u00B1-- m")));
        }

        [Test]
        public void NullArguments_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => new TelemetryPresenter(null!, CultureInfo.InvariantCulture));
            Assert.Throws<ArgumentNullException>(() => new TelemetryPresenter(new QuickDataOptions(), null!));
            Assert.Throws<ArgumentNullException>(() => Presenter().Build(null!));
        }

        private static void CollectionOrder(ViewState v)
        {
            FieldId[] expected = { FieldId.Altitude, FieldId.GroundSpeed, FieldId.VerticalSpeed, FieldId.DistanceToHome, FieldId.BatteryVoltage, FieldId.Current, FieldId.UsedAh, FieldId.RemainingPercent, FieldId.TimeLeft, FieldId.ManualEta, FieldId.Range, FieldId.Mode, FieldId.GpsFix, FieldId.GpsHealth };
            Assert.AreEqual(string.Join(",", expected), string.Join(",", v.Fields.Select(f => f.Id)));
        }
    }

    [TestFixture]
    public class UnitNormaliserTests
    {
        [Test]
        public void MetresAreUnchanged() => Assert.AreEqual(42.0, UnitNormaliser.ToSi(42.0, 1.0), 1e-9);

        [Test]
        public void FeetAreConvertedBack() => Assert.AreEqual(100.0, UnitNormaliser.ToSi(328.084, 3.28084), 1e-6);

        [Test]
        public void KmhAreConvertedBack() => Assert.AreEqual(10.0, UnitNormaliser.ToSi(36.0, 3.6), 1e-9);

        [TestCase(0.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void InvalidMultiplier_IsIgnored(double m) => Assert.AreEqual(5.0, UnitNormaliser.ToSi(5.0, m), 1e-9);
    }
}
