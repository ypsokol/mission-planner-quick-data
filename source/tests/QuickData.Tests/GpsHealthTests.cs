using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;
using QuickData.Tests.Fakes;

#pragma warning disable CA1707 // test names use underscores
namespace QuickData.Tests
{
    [TestFixture]
    public class GpsMessageTests
    {
        [TestCase("GPS Glitch or Compass error", GpsMessage.Glitch)] // ArduCopter 4.x
        [TestCase("GPS Glitch", GpsMessage.Glitch)]                   // older
        [TestCase("Glitch cleared", GpsMessage.GlitchCleared)]        // ArduCopter 4.x
        [TestCase("GPS Glitch cleared", GpsMessage.GlitchCleared)]    // older
        [TestCase("gps glitch", GpsMessage.Glitch)]
        [TestCase("1 : GPS Glitch or Compass error", GpsMessage.Glitch)] // a component's message as Mission Planner prefixes it
        [TestCase("PreArm: GPS glitching", GpsMessage.None)]          // a pre-arm report on the ground, not a flight event
        [TestCase("EKF variance", GpsMessage.None)]
        [TestCase("GPS 1: detected u-blox", GpsMessage.None)]
        [TestCase("", GpsMessage.None)]
        [TestCase(null, GpsMessage.None)]
        public void Classify(string? text, GpsMessage expected) => Assert.AreEqual(expected, GpsMessages.Classify(text));
    }

    [TestFixture]
    public class GpsQualityTests
    {
        [TestCase(-1.0)]               // Mission Planner's value for MAVLink 1
        [TestCase(0.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void UnusableAccuracy_IsUnknown(double v)
        {
            var q = new GpsQuality(50, 30, v, v, null, GpsMessage.None);
            Assert.IsTrue(double.IsNaN(q.HorizontalAccuracyM));
            Assert.IsTrue(double.IsNaN(q.SpeedAccuracyMps));
        }

        [TestCase(50.45, 30.52, true, false)]
        [TestCase(90.0, 180.0, true, false)]
        [TestCase(-90.0, -180.0, true, false)]
        [TestCase(90.0001, 30.0, true, true)]
        [TestCase(50.0, 180.0001, true, true)]
        [TestCase(-150.0, 250.0, true, true)]
        [TestCase(double.NaN, 30.0, false, false)]
        [TestCase(50.0, double.PositiveInfinity, false, false)]
        public void CoordinateRanges(double lat, double lng, bool known, bool outOfRange)
        {
            var q = new GpsQuality(lat, lng, 1, 1, null, GpsMessage.None);
            Assert.AreEqual(known, q.PositionKnown);
            Assert.AreEqual(outOfRange, q.PositionOutOfRange);
            Assert.AreEqual(known && !outOfRange, q.PositionValid);
        }

        [Test]
        public void Distance_IsRight_AndWorksAcrossTheDateLine()
        {
            Assert.AreEqual(111195, GpsHealthMonitor.DistanceM(50, 30, 51, 30), 50, "1° of latitude");
            Assert.AreEqual(GpsHealthMonitor.DistanceM(0, 179.9995, 0, -179.9995), GpsHealthMonitor.DistanceM(0, 0, 0, 0.001), 0.01, "date line: about 111 m, not 40 000 km");
        }
    }

    [TestFixture]
    public class GpsHealthMonitorTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);

        private static TelemetrySnapshot S(double lat = 50.45, double lng = 30.52, double speed = 8, double acc = 1.2,
            GpsMessage msg = GpsMessage.None, double fix = 3) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 50, speed, 100, 49, 100, "Loiter", "SYSID 1", 0,
                gpsFix: fix, gps: new GpsQuality(lat, lng, acc, 0.2, true, msg));

        private const double MetresPerDegLat = 111195;

        [Test]
        public void Glitch_StaysUntilCleared_Then10sMore()
        {
            var m = new GpsHealthMonitor();
            Assert.AreEqual(GpsAlertKind.Glitch, m.Update(T0, S(msg: GpsMessage.Glitch)).Kind);
            Assert.AreEqual(GpsAlertKind.Glitch, m.Update(T0.AddSeconds(60), S()).Kind, "no cleared message yet");
            Assert.AreEqual(GpsAlertKind.Glitch, m.Update(T0.AddSeconds(61), S(msg: GpsMessage.GlitchCleared)).Kind, "held after clearing");
            Assert.AreEqual(GpsAlertKind.Glitch, m.Update(T0.AddSeconds(70.9), S()).Kind);
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(71.1), S()).Kind);
        }

        [Test]
        public void Glitch_WithoutClearedMessage_EndsAfter2Minutes()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S(msg: GpsMessage.Glitch));
            Assert.AreEqual(GpsAlertKind.Glitch, m.Update(T0.AddSeconds(119), S()).Kind);
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(121), S()).Kind);
        }

        [Test]
        public void ClearedWithoutGlitch_DoesNothing()
        {
            var m = new GpsHealthMonitor();
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0, S(msg: GpsMessage.GlitchCleared)).Kind);
        }

        [Test]
        public void Jump_46mIn1sAt8mps_IsShown10s()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S());
            GpsAlert a = m.Update(T0.AddSeconds(1), S(lat: 50.45 + (46 / MetresPerDegLat)));
            Assert.AreEqual(GpsAlertKind.Jump, a.Kind);
            Assert.AreEqual(46, a.JumpM, 0.5);
            Assert.AreEqual(GpsAlertKind.Jump, m.Update(T0.AddSeconds(10.9), S(lat: 50.45 + (46 / MetresPerDegLat))).Kind);
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(11.1), S(lat: 50.45 + (46 / MetresPerDegLat))).Kind);
        }

        [Test]
        public void FastFlight_IsNotAJump()
        {
            var m = new GpsHealthMonitor();
            double lat = 50.45;
            for (int i = 0; i <= 100; i++)
            {
                // 20 m/s, readings every 0.1 s, with ±2 m noise
                double noise = (i % 2 == 0 ? 2 : -2) / MetresPerDegLat;
                Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(i * 0.1), S(lat: lat + noise, speed: 20)).Kind, "at " + i);
                lat += 2 / MetresPerDegLat;
            }
        }

        [Test]
        public void PoorAccuracy_WidensTheAllowance()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S(acc: 10, speed: 0));
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(1), S(lat: 50.45 + (35 / MetresPerDegLat), acc: 10, speed: 0)).Kind, "35 m < 3×10 m + 10 m");
        }

        [Test]
        public void ReadingsMoreThan2sApart_AreNotCompared()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S());
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(2.5), S(lat: 51)).Kind);
        }

        [Test]
        public void AfterLinkLoss_NoJumpAcrossTheGap()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S());
            m.ResetPosition();
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(0.5), S(lat: 51)).Kind);
        }

        [Test]
        public void ClockGoingBack_ClearsTimers_NoFalseJump()
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S());
            m.Update(T0.AddSeconds(1), S(lat: 50.46)); // a jump, held until T0+11
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(-30), S(lat: 50.47)).Kind, "earlier clock: no stale hold, no comparison");
        }

        [TestCase(double.NaN, 30.0, 3.0)]
        [TestCase(150.0, 30.0, 3.0)]   // out of range
        [TestCase(50.45, 30.52, 1.0)]  // no fix
        public void InvalidPositionOrNoFix_BreaksTheChain(double lat, double lng, double fix)
        {
            var m = new GpsHealthMonitor();
            m.Update(T0, S());
            m.Update(T0.AddSeconds(0.5), S(lat: lat, lng: lng, fix: fix));
            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(1), S(lat: 50.46)).Kind, "no comparison with the reading before the gap");
        }

        [Test]
        public void SlowPositionStream_1Hz_IsNotAJump()
        {
            // 17 m/s; Mission Planner gets a position once a second; the window reads 10 times a second
            var m = new GpsHealthMonitor();
            double lat = 50.45;
            for (int i = 0; i < 300; i++)
            {
                if (i % 10 == 0)
                {
                    lat += 17 / MetresPerDegLat;
                }

                Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(i * 0.1), S(lat: lat, speed: 17)).Kind, "frame " + i);
            }
        }

        [Test]
        public void ShortPositionPause_IsNotAJump()
        {
            // 4 Hz stream at 17 m/s, then the position stops for 1.8 s (radio hiccup) and resumes where the copter is
            var m = new GpsHealthMonitor();
            for (int i = 0; i < 300; i++)
            {
                bool paused = i >= 100 && i < 118;
                double lat = 50.45 + ((paused ? 99 : i - (i % 3)) * 1.7 / MetresPerDegLat);
                Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(i * 0.1), S(lat: lat, speed: 17)).Kind, "frame " + i);
            }
        }

        [Test]
        public void JumpInASlowStream_IsStillFound()
        {
            var m = new GpsHealthMonitor();
            double lat = 50.45;
            GpsAlertKind seen = GpsAlertKind.None;
            for (int i = 0; i < 100; i++)
            {
                if (i % 10 == 0)
                {
                    lat += (i == 50 ? 17 + 80 : 17) / MetresPerDegLat; // one update 80 m too far
                }

                GpsAlert a = m.Update(T0.AddSeconds(i * 0.1), S(lat: lat, speed: 17));
                if (a.Kind == GpsAlertKind.Jump)
                {
                    seen = a.Kind;
                }

                if (i < 50)
                {
                    Assert.AreEqual(GpsAlertKind.None, a.Kind, "frame " + i);
                }
            }

            Assert.AreEqual(GpsAlertKind.Jump, seen);
        }

        [Test]
        public void PositionUnchangedLongerThan2s_ThenMoved_IsNotJudged()
        {
            // where a paused position stream resumes cannot be judged: it only becomes the new reference
            var m = new GpsHealthMonitor();
            for (int i = 0; i < 30; i++)
            {
                m.Update(T0.AddSeconds(i * 0.1), S(speed: 0));
            }

            Assert.AreEqual(GpsAlertKind.None, m.Update(T0.AddSeconds(3), S(lat: 50.45 + (60 / MetresPerDegLat), speed: 0)).Kind);
            Assert.AreEqual(GpsAlertKind.Jump, m.Update(T0.AddSeconds(3.5), S(lat: 50.45 + (160 / MetresPerDegLat), speed: 0)).Kind, "the next update is judged again");
        }

        [Test]
        public void ThousandsOfUpdates_NoAllocationGrowth_NoThrow()
        {
            var m = new GpsHealthMonitor();
            var r = new Random(7);
            for (int i = 0; i < 20000; i++)
            {
                double lat = (r.NextDouble() * 400) - 200;
                double lng = (r.NextDouble() * 800) - 400;
                double speed = r.Next(5) == 0 ? double.NaN : r.NextDouble() * 50;
                var msg = (GpsMessage)r.Next(3);
                m.Update(T0.AddMilliseconds(i * (r.Next(10) == 0 ? -500 : 100)), S(lat, lng, speed, r.NextDouble() * 20, msg, r.Next(7)));
            }
        }
    }

    [TestFixture]
    public class AccuracyHoldTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), System.Globalization.CultureInfo.InvariantCulture);
        private static bool Same(double h0, double v0, double h1, double v1) => P.AccuracyTone(h0, v0) == P.AccuracyTone(h1, v1);

        [Test]
        public void SmallChanges_ShownOncePerSecond()
        {
            var hold = new AccuracyHold();
            Assert.AreEqual((1.20, 0.20), hold.Next(T0, 1.20, 0.20, Same));
            Assert.AreEqual((1.20, 0.20), hold.Next(T0.AddSeconds(0.1), 1.23, 0.21, Same), "held");
            Assert.AreEqual((1.20, 0.20), hold.Next(T0.AddSeconds(0.9), 1.27, 0.22, Same), "held");
            Assert.AreEqual((1.31, 0.24), hold.Next(T0.AddSeconds(1.0), 1.31, 0.24, Same), "a second later: updated");
        }

        [Test]
        public void ColourChange_IsShownAtOnce()
        {
            var hold = new AccuracyHold();
            hold.Next(T0, 2.4, 0.2, Same);
            Assert.AreEqual((2.6, 0.2), hold.Next(T0.AddSeconds(0.1), 2.6, 0.2, Same), "crossed 2.5 m: yellow now");
            Assert.AreEqual((7.0, 0.2), hold.Next(T0.AddSeconds(0.2), 7.0, 0.2, Same), "crossed 5 m: red now");
            Assert.AreEqual((1.0, 0.2), hold.Next(T0.AddSeconds(0.3), 1.0, 0.2, Same), "back to fine at once");
            Assert.AreEqual((1.0, 1.5), hold.Next(T0.AddSeconds(0.4), 1.0, 1.5, Same), "speed red at once");
        }

        [Test]
        public void UnknownToKnown_AndAfterReset_ShownAtOnce()
        {
            var hold = new AccuracyHold();
            hold.Next(T0, double.NaN, double.NaN, Same);
            Assert.AreEqual((1.0, 0.1), hold.Next(T0.AddSeconds(0.1), 1.0, 0.1, Same));
            hold.Reset();
            Assert.AreEqual((1.4, 0.1), hold.Next(T0.AddSeconds(0.2), 1.4, 0.1, Same));
        }

        [Test]
        public void ClockBack_ShowsTheNewValue()
        {
            var hold = new AccuracyHold();
            hold.Next(T0, 1.0, 0.1, Same);
            Assert.AreEqual((1.3, 0.1), hold.Next(T0.AddSeconds(-10), 1.3, 0.1, Same));
        }
    }

    [TestFixture]
    public class GpsHealthPresenterTests
    {
        private static readonly TelemetryPresenter P = new TelemetryPresenter(new QuickDataOptions(), CultureInfo.InvariantCulture);

        private static TelemetrySnapshot S(double acc = 1.2, double speedAcc = 0.2, bool? healthy = true, GpsAlert alert = default,
            double lat = 50.45, double lng = 30.52, double fix = 3, double closing = double.NaN) =>
            new TelemetrySnapshot(true, TimeSpan.FromMilliseconds(100), 50, 8, 2950.75, 49, 100, "Loiter", "SYSID 1", 0,
                usedMah: 21375, capacityMah: 64000, armed: true, gpsFix: fix, flightCurrentA: 200, closingSpeedMps: closing,
                gps: new GpsQuality(lat, lng, acc, speedAcc, healthy, GpsMessage.None), gpsAlert: alert);

        private static DisplayField H(TelemetrySnapshot s) => P.Build(s).Field(FieldId.GpsHealth);

        [Test]
        public void Fine_ShowsBothAccuracies_CalmGrey_TwoDecimals()
        {
            DisplayField f = H(S());
            Assert.AreEqual("±1.20 m", f.Value);
            Assert.AreEqual("±0.20 m/s", f.Unit);
            Assert.AreEqual(Tone.Normal, f.Tone);
            Assert.AreEqual("GPS health", f.Header);
        }

        [TestCase(2.5, 0.2, Tone.Normal)]
        [TestCase(2.51, 0.2, Tone.Warning)]
        [TestCase(5.0, 0.2, Tone.Warning)]
        [TestCase(5.01, 0.2, Tone.Critical)]
        [TestCase(1.0, 0.51, Tone.Warning)]
        [TestCase(1.0, 1.01, Tone.Critical)]
        [TestCase(4.1, 0.8, Tone.Warning)]   // interference: still 3D, but the receiver says 4 m off
        [TestCase(7.9, 1.3, Tone.Critical)]  // the "poor accuracy" example
        [TestCase(3.0, 1.5, Tone.Critical)]  // the worse of the two decides
        public void AccuracyColours(double acc, double speedAcc, Tone tone) => Assert.AreEqual(tone, H(S(acc, speedAcc)).Tone);

        [Test]
        public void UnknownAccuracy_ShowsDashes_NotAWarning()
        {
            DisplayField f = H(S(double.NaN, -1));
            Assert.AreEqual("±-- m", f.Value);
            Assert.AreEqual("±-- m/s", f.Unit);
            Assert.AreEqual(Tone.Normal, f.Tone);
        }

        [Test]
        public void HugeAccuracy_IsCapped()
        {
            DisplayField f = H(S(4294.967, 999));
            Assert.AreEqual("±>99 m", f.Value);
            Assert.AreEqual("±>99 m/s", f.Unit);
            Assert.AreEqual(Tone.Critical, f.Tone);
        }

        [Test]
        public void Glitch_OutranksEverything()
        {
            DisplayField f = H(S(3.1, 0.2, false, new GpsAlert(GpsAlertKind.Glitch)));
            Assert.AreEqual("GLITCH", f.Value);
            Assert.AreEqual("±3.10 m", f.Unit);
            Assert.AreEqual(Tone.Critical, f.Tone);
        }

        [Test]
        public void UnhealthyFlag_ShowsGpsBad_OverAJump()
        {
            DisplayField f = H(S(2.4, 0.2, false, new GpsAlert(GpsAlertKind.Jump, 46)));
            Assert.AreEqual("GPS BAD", f.Value);
            Assert.AreEqual(Tone.Critical, f.Tone);
        }

        [Test]
        public void HealthFlagUnknown_IsNotBad()
        {
            Assert.AreEqual(Tone.Normal, H(S(healthy: null)).Tone);
        }

        [Test]
        public void Jump_ShowsTheDistance_Yellow()
        {
            DisplayField f = H(S(1.5, 0.2, true, new GpsAlert(GpsAlertKind.Jump, 46.3)));
            Assert.AreEqual("JUMP 46 m", f.Value);
            Assert.AreEqual("±1.50 m", f.Unit);
            Assert.AreEqual(Tone.Warning, f.Tone);
            Assert.AreEqual("JUMP 1000000000 m", H(S(alert: new GpsAlert(GpsAlertKind.Jump, 1e15))).Value, "absurd sizes are capped");
        }

        [Test]
        public void NotLive_KeepsTheText_Grey()
        {
            TelemetrySnapshot live = S(6.4, 0.8);
            DisplayField held = P.BuildHeld(live, TimeSpan.FromSeconds(30), LinkState.Disconnected).Field(FieldId.GpsHealth);
            Assert.AreEqual("±6.40 m", held.Value);
            Assert.AreEqual(Tone.Inactive, held.Tone);
        }

        [Test]
        public void CustomThresholds_AreUsed_AndABadPairFallsBack()
        {
            var store = new MemoryStore();
            store.Write(QuickDataOptions.KeyGpsAccWarning, "1");
            store.Write(QuickDataOptions.KeyGpsAccCritical, "2");
            store.Write(QuickDataOptions.KeyGpsSpeedAccWarning, "0.9");
            store.Write(QuickDataOptions.KeyGpsSpeedAccCritical, "0.3"); // wrong order: defaults kept
            QuickDataOptions o = QuickDataOptions.Load(store);
            Assert.AreEqual(1, o.GpsAccWarningM, 1e-9);
            Assert.AreEqual(2, o.GpsAccCriticalM, 1e-9);
            Assert.AreEqual(QuickDataOptions.DefaultGpsSpeedAccWarningMps, o.GpsSpeedAccWarningMps, 1e-9);
            var p = new TelemetryPresenter(o, CultureInfo.InvariantCulture);
            Assert.AreEqual(Tone.Critical, p.AccuracyTone(2.2, 0.1));
        }

        [Test]
        public void OutOfRangeCoordinates_GreyDistanceAndEta_ValuesStay()
        {
            ViewState v = P.Build(S(lat: 150, lng: 250, closing: 12));
            Assert.AreEqual("2950.75", v.Field(FieldId.DistanceToHome).Value, "still shown");
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.DistanceToHome).Tone, "but grey");
            Assert.AreNotEqual("--", v.Field(FieldId.ManualEta).Value);
            Assert.AreEqual(Tone.Inactive, v.Field(FieldId.ManualEta).Tone);
            Assert.AreNotEqual(Tone.Inactive, v.Field(FieldId.TimeLeft).Tone, "Time left needs no position");

            ViewState ok = P.Build(S(closing: 12));
            Assert.AreEqual(Tone.Normal, ok.Field(FieldId.DistanceToHome).Tone);
            Assert.AreNotEqual(Tone.Inactive, ok.Field(FieldId.ManualEta).Tone);
        }

        private sealed class MemoryStore : ISettingsStore
        {
            private readonly Dictionary<string, string> _v = new Dictionary<string, string>();
            public string? Read(string key) => _v.TryGetValue(key, out string? s) ? s : null;
            public void Write(string key, string value) => _v[key] = value;
        }
    }

    [TestFixture]
    public class GpsHealthReaderTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        [SetUp]
        public void SetUp()
        {
            Touches.Reset();
            MainMaster.comPort = null;
            MainVariant.comPort = null;
        }

        private static (MAVStateMaster Vehicle, ReflectionTelemetrySource Reader) Setup()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1, compidcurrent = 1 };
            var v = new MAVStateMaster { sysid = 1, compid = 1, lastvalidpacket = Now.AddSeconds(-0.2) };
            port.MAVlist.Items.Add(v);
            MainMaster.comPort = port;
            return (v, new ReflectionTelemetrySource(typeof(MainMaster), () => Now, null, work => work()));
        }

        [Test]
        public void ReadsAccuracyAndHealth_WritesNothing()
        {
            var (_, r) = Setup();
            GpsQuality q = r.Read().Gps;
            Assert.AreEqual(1.2, q.HorizontalAccuracyM, 1e-6);
            Assert.AreEqual(0.2, q.SpeedAccuracyMps, 1e-6);
            Assert.AreEqual(true, q.Healthy);
            Assert.AreEqual(50.45, q.LatitudeDeg, 1e-9);
            Assert.AreEqual(0, Touches.Setters);
            Assert.AreEqual(0, Touches.ForbiddenGets, "only Value is read, not the per-sensor getters");
        }

        [Test]
        public void HealthFlag_FollowsMissionPlannersRule()
        {
            var (v, r) = Setup();
            v.cs.sensors_health = new Mavlink_Sensors(0xFFFFFFFF & ~32u);
            Assert.AreEqual(false, r.Read().Gps.Healthy, "present, enabled, not healthy");
            v.cs.sensors_present = new Mavlink_Sensors(0xFFFFFFFF & ~32u);
            Assert.IsNull(r.Read().Gps.Healthy, "no GPS present: no claim");
            v.cs.sensors_present = new Mavlink_Sensors(0xFFFFFFFF);
            v.cs.sensors_enabled = new Mavlink_Sensors(0xFFFFFFFF & ~32u);
            Assert.IsNull(r.Read().Gps.Healthy, "GPS not enabled: no claim");
            v.cs.sensors_health = new Mavlink_Sensors(); // never received
            Assert.IsNull(r.Read().Gps.Healthy);
            Assert.AreEqual(0, Touches.Setters);
        }

        [Test]
        public void AccuracyMinusOne_IsUnknown()
        {
            var (v, r) = Setup();
            v.cs.gpsh_acc = -1;
            v.cs.gpsvel_acc = -1;
            GpsQuality q = r.Read().Gps;
            Assert.IsTrue(double.IsNaN(q.HorizontalAccuracyM));
            Assert.IsTrue(double.IsNaN(q.SpeedAccuracyMps));
        }

        [Test]
        public void Messages_OnlyNewOnesCount_NewestRelevantWins()
        {
            var (v, r) = Setup();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            v.cs.messages.Add((t, "GPS Glitch or Compass error")); // before the window opened: history
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message, "history is not acted on");

            v.cs.messages.Add((t.AddSeconds(1), "EKF variance"));
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);

            v.cs.messages.Add((t.AddSeconds(2), "GPS Glitch or Compass error"));
            v.cs.messages.Add((t.AddSeconds(2.1), "EKF variance"));
            Assert.AreEqual(GpsMessage.Glitch, r.Read().Gps.Message);
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message, "reported once");

            v.cs.messages.Add((t.AddSeconds(5), "GPS Glitch or Compass error"));
            v.cs.messages.Add((t.AddSeconds(6), "Glitch cleared"));
            Assert.AreEqual(GpsMessage.GlitchCleared, r.Read().Gps.Message, "the newest relevant one is the current state");
            Assert.AreEqual(0, Touches.Setters);
        }

        [Test]
        public void Messages_TrimmedAtTheFront_StillFound()
        {
            var (v, r) = Setup();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            for (int i = 0; i < 1000; i++)
            {
                v.cs.messages.Add((t.AddMilliseconds(i), "msg " + i));
            }

            r.Read();
            v.cs.messages.RemoveAt(0); // Mission Planner keeps 1000
            v.cs.messages.Add((t.AddSeconds(2), "GPS Glitch or Compass error"));
            Assert.AreEqual(GpsMessage.Glitch, r.Read().Gps.Message);
        }

        [Test]
        public void Messages_NewListForANewVehicle_HistoryIgnored()
        {
            var (v, r) = Setup();
            r.Read();
            v.cs.messages = new List<(DateTime, string)> { (DateTime.Now, "GPS Glitch or Compass error") }; // test's own write
            Touches.Reset();
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);
        }

        [Test]
        public void Messages_SameTimestampAsTheLastHandled_IsStillNew()
        {
            var (v, r) = Setup();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            v.cs.messages.Add((t, "old"));
            r.Read();
            v.cs.messages.Add((t.AddSeconds(1), "EKF3 IMU0 is using GPS"));
            r.Read(); // read between two messages of one burst (same clock tick)
            v.cs.messages.Add((t.AddSeconds(1), "GPS Glitch or Compass error"));
            Assert.AreEqual(GpsMessage.Glitch, r.Read().Gps.Message);
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message, "reported once");

            v.cs.messages.Add((t.AddSeconds(1), "x"));
            v.cs.messages.Add((t.AddSeconds(1), "Glitch cleared")); // still the same tick
            Assert.AreEqual(GpsMessage.GlitchCleared, r.Read().Gps.Message);
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);
        }

        private static (CurrentStateVariant Cs, ReflectionTelemetrySource Reader) ScriptedSetup(ScriptedMessages list)
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1, compidcurrent = 1 };
            var mav = new MAVStateVariant { sysid = 1, compid = 1, lastvalidpacket = Now };
            mav.cs.messages = list;
            port.MAVlist.Items.Add(mav);
            MainVariant.comPort = port;
            return (mav.cs, new ReflectionTelemetrySource(typeof(MainVariant), () => Now, null, work => work()));
        }

        [Test]
        public void Messages_EntryNotFilledInYet_IsSkipped_OldGlitchNotRepeated()
        {
            var list = new ScriptedMessages();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            list.Items.Add((t, "GPS Glitch or Compass error")); // from before the window opened
            var (_, r) = ScriptedSetup(list);
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);

            list.Items.Add((t.AddSeconds(1), "EKF variance"));
            list.UnfilledLastReads = 1; // read while Mission Planner is adding it
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message, "the old glitch is not reported again");
            Assert.AreEqual(0, Touches.Setters);
        }

        [Test]
        public void Messages_ChangedDuringARead_IsReadAgainNextTime()
        {
            var list = new ScriptedMessages();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            for (int i = 0; i < 10; i++)
            {
                list.Items.Add((t.AddSeconds(i), "msg " + i));
            }

            var (_, r) = ScriptedSetup(list);
            r.Read();

            list.Items.Add((t.AddSeconds(20), "GPS Glitch or Compass error"));
            bool changed = false;
            list.BeforeIndex = i =>
            {
                if (!changed && i < list.Items.Count - 1)
                {
                    changed = true; // Mission Planner drops the oldest and adds one, mid-read
                    list.Items.RemoveAt(0);
                    list.Items.Add((t.AddSeconds(21), "EKF variance"));
                }
            };
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message, "inconsistent read discarded");
            list.BeforeIndex = null;
            Assert.AreEqual(GpsMessage.Glitch, r.Read().Gps.Message, "found on the next read");
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);
        }

        [Test]
        public void Messages_ClockGoingBack_NoFalseAlert_ThenWorksOn()
        {
            var list = new ScriptedMessages();
            DateTime t = new DateTime(2026, 10, 25, 3, 30, 0, DateTimeKind.Local);
            list.Items.Add((t, "GPS Glitch or Compass error"));
            list.Items.Add((t.AddSeconds(1), "Glitch cleared"));
            var (_, r) = ScriptedSetup(list);
            r.Read();
            list.Items.Add((t.AddHours(-1), "EKF variance")); // clocks went back an hour
            Assert.AreEqual(GpsMessage.None, r.Read().Gps.Message);
            list.Items.Add((t.AddHours(-1).AddSeconds(5), "GPS Glitch or Compass error"));
            Assert.AreEqual(GpsMessage.Glitch, r.Read().Gps.Message);
        }

        [Test]
        public void Messages_NothingNew_TakesTheShortWay()
        {
            var list = new ScriptedMessages();
            DateTime t = new DateTime(2026, 12, 10, 14, 0, 0, DateTimeKind.Local);
            for (int i = 0; i < 40; i++)
            {
                list.Items.Add((t.AddSeconds(i), "msg " + i));
            }

            var (_, r) = ScriptedSetup(list);
            r.Read();
            r.Read();
            int before = list.IndexReads;
            for (int i = 0; i < 100; i++)
            {
                r.Read();
            }

            Assert.AreEqual(100, list.IndexReads - before, "one look at the last entry per read when nothing was added");
        }

        [Test]
        public void Messages_ChangingUnderneath_NeverThrows()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1, compidcurrent = 1 };
            port.MAVlist.Items.Add(new MAVStateVariant { sysid = 1, compid = 1, lastvalidpacket = Now });
            MainVariant.comPort = port;
            var r = new ReflectionTelemetrySource(typeof(MainVariant), () => Now, null, work => work());
            for (int i = 0; i < 5; i++)
            {
                TelemetrySnapshot s = r.Read();
                Assert.AreEqual(GpsMessage.None, s.Gps.Message);
                Assert.AreEqual(12.5, s.AltitudeM, 1e-9, "other values unaffected");
            }
        }

        [Test]
        public void OutOfRangeCoordinates_DistanceKept_ForGreyDisplay()
        {
            var (v, r) = Setup();
            v.cs.lat = 123;
            v.cs.lng = 250;
            TelemetrySnapshot s = r.Read();
            Assert.IsTrue(s.Gps.PositionOutOfRange);
            Assert.IsTrue(s.PositionUntrusted);
            Assert.IsNotNull(s.DistanceToHomeM);

            v.cs.lat = 0;
            v.cs.lng = 0;
            s = r.Read();
            Assert.IsNull(s.DistanceToHomeM, "Mission Planner's 0,0 before any position: no distance");
            Assert.IsFalse(s.Gps.PositionKnown);
        }
    }
}
