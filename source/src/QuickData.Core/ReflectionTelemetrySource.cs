using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace QuickData.Core
{
    /// <summary>
    /// Reads the vehicle values from Mission Planner by member name, so it keeps working when a
    /// Mission Planner build changes a member's numeric type or turns a field into a property
    /// (for example <c>sysidcurrent</c> changed from int to uint, and <c>MAVState.sysid</c> from
    /// byte to uint, after 1.3.83).
    ///
    /// Read-only by construction: it only reads public fields and calls public property
    /// getters named in <see cref="MemberNames"/>, plus one indexer getter: the parameter list's
    /// <c>[string]</c> getter for <see cref="CapacityParam"/>. It never calls setters or methods, never
    /// uses the <c>comPort.MAV</c> indexer (which can create a hidden list entry) and never
    /// touches the telemetry link object (<c>BaseStream</c>). Every name was checked in the
    /// Mission Planner source to be a plain read without side effects.
    /// </summary>
    public sealed partial class ReflectionTelemetrySource : ITelemetrySource
    {
        /// <summary>The complete list of Mission Planner members this reader may access.</summary>
        public static readonly IReadOnlyList<string> MemberNames = new[]
        {
            // MainV2 (static)
            "comPort",
            // MAVLinkInterface
            "MAVlist", "sysidcurrent", "compidcurrent",
            // MAVState (enumerated from MAVlist)
            "sysid", "compid", "cs", "lastvalidpacket",
            // CurrentState ("climbrate" is used for vertical speed; "verticalspeed" is NOT
            // allowed because its getter writes to Mission Planner's backing field)
            "alt", "groundspeed", "climbrate", "DistToHome", "battery_voltage", "current", "mode", "lat", "lng",
            "battery_usedmah", "armed", "gpsstatus",
            // CurrentState: battery temperature (float auto-property, °C; set from BATTERY_STATUS)
            "battery_temp",
            // CurrentState: GPS quality. gpsh_acc / gpsvel_acc are auto-property getters;
            // sensors_* are fields holding Mission Planner's Mavlink_Sensors, whose Value getter
            // copies the bits out (no side effect) and whose "seen" is a plain field; messages is an
            // auto-property list of (time, text) that is only read (Count and the indexer).
            "gpsh_acc", "gpsvel_acc", "sensors_health", "sensors_enabled", "sensors_present", "seen", "messages",
            // CurrentState: ESC telemetry currents (float auto-properties, amps; set from ESC_TELEMETRY_x_TO_y)
            "esc1_curr", "esc2_curr", "esc3_curr", "esc4_curr", "esc5_curr", "esc6_curr", "esc7_curr", "esc8_curr", "esc9_curr", "esc10_curr", "esc11_curr", "esc12_curr", "esc13_curr", "esc14_curr", "esc15_curr", "esc16_curr",
            // CurrentState (static unit multipliers)
            "multiplieralt", "multiplierdist", "multiplierspeed",
            // MAVState.param (the parameter list Mission Planner already holds) and MAVLinkParam.Value
            "param", "Value",
        };

        private static readonly HashSet<string> Allowed = new HashSet<string>(MemberNames, StringComparer.Ordinal);

        private readonly Type _mainType;
        private readonly Func<DateTime> _utcNow;
        private readonly Action<string>? _onMissingOptional;
        private readonly Action<Action> _runInBackground;

        /// <summary>Creates a reader.</summary>
        /// <param name="mainType">Mission Planner's <c>MainV2</c> type (holds static <c>comPort</c>).</param>
        /// <param name="utcNow">Clock; defaults to <see cref="DateTime.UtcNow"/>.</param>
        /// <param name="onMissingOptional">Called once per display value whose member is missing.</param>
        /// <param name="runInBackground">Runs the parameter lookup off the caller's thread; defaults to the thread pool.</param>
        public ReflectionTelemetrySource(Type mainType, Func<DateTime>? utcNow = null, Action<string>? onMissingOptional = null, Action<Action>? runInBackground = null)
        {
            _runInBackground = runInBackground ?? (work => ThreadPool.QueueUserWorkItem(_ => work()));
            _mainType = mainType ?? throw new ArgumentNullException(nameof(mainType));
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _onMissingOptional = onMissingOptional;
        }

        /// <inheritdoc />
        public TelemetrySnapshot Read()
        {
            object? port = Required(_mainType, null, "comPort", isStatic: true);
            if (port is null)
            {
                return TelemetrySnapshot.Disconnected;
            }

            if (!(Required(port.GetType(), port, "MAVlist") is IEnumerable list))
            {
                return TelemetrySnapshot.Disconnected;
            }

            long sysid = RequiredInteger(port, "sysidcurrent");
            long compid = RequiredInteger(port, "compidcurrent");

            object? mav = null;
            foreach (object? candidate in list)
            {
                if (candidate != null &&
                    RequiredInteger(candidate, "sysid") == sysid &&
                    RequiredInteger(candidate, "compid") == compid)
                {
                    mav = candidate;
                    break;
                }
            }

            if (mav is null)
            {
                return TelemetrySnapshot.Disconnected;
            }

            object? cs = Required(mav.GetType(), mav, "cs");
            if (cs is null)
            {
                return TelemetrySnapshot.Disconnected;
            }

            object? last = Required(mav.GetType(), mav, "lastvalidpacket");
            DateTime lastUtc = last is DateTime d ? d : DateTime.MinValue;
            TimeSpan? age = PacketAgeLink.Age(lastUtc, _utcNow());
            if (!PacketAgeLink.IsConnected(age))
            {
                return TelemetrySnapshot.Disconnected;
            }

            Type csType = cs.GetType();
            double altMul = OptionalNumber(csType, null, "multiplieralt", isStatic: true, fallback: 1);
            double distMul = OptionalNumber(csType, null, "multiplierdist", isStatic: true, fallback: 1);
            double speedMul = OptionalNumber(csType, null, "multiplierspeed", isStatic: true, fallback: 1);

            double lat = OptionalNumber(csType, cs, "lat");
            double lng = OptionalNumber(csType, cs, "lng");
            // (0, 0) is Mission Planner's value before any position; out-of-range coordinates are
            // kept so the distance can be shown greyed (see GpsQuality.PositionOutOfRange).
            bool noPosition = (lat == 0 && lng == 0) || !Numbers.IsFinite(lat) || !Numbers.IsFinite(lng);
            var gps = new GpsQuality(
                noPosition ? double.NaN : lat,
                noPosition ? double.NaN : lng,
                OptionalNumber(csType, cs, "gpsh_acc"),
                OptionalNumber(csType, cs, "gpsvel_acc"),
                GpsHealthy(csType, cs),
                NewGpsMessage(csType, cs));
            double dist = OptionalNumber(csType, cs, "DistToHome");

            string? mode = Optional(csType, cs, "mode") is object m ? Convert.ToString(m, CultureInfo.InvariantCulture) : null;
            bool? armed = Optional(csType, cs, "armed") is bool a ? a : (bool?)null;

            return new TelemetrySnapshot(
                portOpen: true,
                timeSinceLastPacket: age,
                altitudeM: UnitNormaliser.ToSi(OptionalNumber(csType, cs, "alt"), altMul),
                groundSpeedMps: UnitNormaliser.ToSi(OptionalNumber(csType, cs, "groundspeed"), speedMul),
                distanceToHomeM: noPosition || double.IsNaN(dist) ? (double?)null : UnitNormaliser.ToSi(dist, distMul),
                batteryVoltageV: OptionalNumber(csType, cs, "battery_voltage"),
                currentA: OptionalNumber(csType, cs, "current"),
                mode: mode,
                portName: "SYSID " + sysid.ToString(CultureInfo.InvariantCulture),
                baudRate: 0,
                // climbrate, not verticalspeed: verticalspeed's getter writes to Mission Planner's field
                climbRateMps: UnitNormaliser.ToSi(OptionalNumber(csType, cs, "climbrate"), speedMul),
                usedMah: OptionalNumber(csType, cs, "battery_usedmah"),
                armed: armed,
                gpsFix: OptionalNumber(csType, cs, "gpsstatus"),
                batteryTempC: OptionalNumber(csType, cs, "battery_temp"),
                vehicleParams: Params(mav),
                gps: gps,
                escCurrentA: EscTotal(csType, cs));
        }

        private static readonly string[] EscCurrentNames =
        {
            "esc1_curr", "esc2_curr", "esc3_curr", "esc4_curr", "esc5_curr", "esc6_curr", "esc7_curr", "esc8_curr", "esc9_curr", "esc10_curr", "esc11_curr", "esc12_curr", "esc13_curr", "esc14_curr", "esc15_curr", "esc16_curr",
        };

        private Type? _escType;
        private Accessor?[] _escAccessors = Array.Empty<Accessor?>();

        // Sum of the ESC currents Mission Planner holds; NaN when none is present or none is above 0.
        // Looked up once per type: members missing in older Mission Planner builds are simply skipped.
        private double EscTotal(Type csType, object cs)
        {
            if (!ReferenceEquals(_escType, csType))
            {
                var found = new Accessor?[EscCurrentNames.Length];
                for (int i = 0; i < found.Length; i++)
                {
                    found[i] = Resolve(csType, EscCurrentNames[i], isStatic: false);
                }

                _escAccessors = found;
                _escType = csType;
            }

            double total = 0;
            bool any = false;
            foreach (Accessor? accessor in _escAccessors)
            {
                if (accessor is null)
                {
                    continue;
                }

                double a;
                try
                {
                    a = ToNumber(accessor.Get(cs));
                }
#pragma warning disable CA1031 // one failing ESC value must not take the others down
                catch (Exception)
#pragma warning restore CA1031
                {
                    continue;
                }

                if (a > 0 && a < 1000)
                {
                    total += a;
                    any = true;
                }
            }

            return any ? total : double.NaN;
        }
    }
}
