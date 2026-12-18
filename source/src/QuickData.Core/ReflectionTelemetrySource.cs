using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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
    public sealed class ReflectionTelemetrySource : ITelemetrySource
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

        /// <summary>The first of the parameters read (see <see cref="VehicleParams.Names"/>), through the parameter list's own string-indexer getter.</summary>
        public const string CapacityParam = "BATT_CAPACITY";

        /// <summary>The parameter list is consulted at most this often (it takes Mission Planner's read lock).</summary>
        public static readonly TimeSpan CapacityInterval = TimeSpan.FromSeconds(10);

        /// <summary>After a failed lookup (for example the list's lock timing out) the next one waits this long.</summary>
        public static readonly TimeSpan CapacityBackoff = TimeSpan.FromSeconds(60);

        private static readonly HashSet<string> Allowed = new HashSet<string>(MemberNames, StringComparer.Ordinal);

        private readonly Type _mainType;
        private readonly Func<DateTime> _utcNow;
        private readonly Action<string>? _onMissingOptional;
        private readonly Dictionary<(Type Type, string Name, bool Static), Accessor?> _cache =
            new Dictionary<(Type, string, bool), Accessor?>();
        private readonly HashSet<string> _reportedMissing = new HashSet<string>(StringComparer.Ordinal);
        private VehicleParams _params = VehicleParams.Unknown;
        private DateTime _capacityReadUtc = DateTime.MinValue;
        private DateTime _capacityNextUtc = DateTime.MinValue;
        private object? _capacityVehicle;
        private readonly Action<Action> _runInBackground;
        private CapacityResult? _capacityDone;
        private int _capacityInFlight;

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
            bool noPosition = (lat == 0 && lng == 0) || double.IsNaN(lat) || double.IsNaN(lng) || double.IsInfinity(lat) || double.IsInfinity(lng);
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

        /// <summary>MAV_SYS_STATUS_SENSOR_GPS.</summary>
        private const uint GpsSensorBit = 32;

        /// <summary>Messages checked per read at most (the list holds up to 1000).</summary>
        internal const int MaxMessagesPerRead = 50;

        private object? _messageList;
        private DateTime _messageSeen = DateTime.MinValue; // newest message time already handled
        private int _messageSeenAtNewest;                  // how many messages with exactly that time were handled
        private int _messageCount = -1;                    // list count at the last consistent read
        private (DateTime, string) _messageLast;           // last entry at the last consistent read
        private readonly GpsMessage[] _messageKinds = new GpsMessage[MaxMessagesPerRead]; // reused: no allocation per read

        /// <summary>
        /// ArduPilot's GPS health flag from the sensor status Mission Planner keeps (as Mission
        /// Planner's own HUD reads it): false only when the GPS is present, enabled and not healthy;
        /// null when the status has not been received or the GPS is not present / enabled.
        /// </summary>
        private bool? GpsHealthy(Type csType, object cs)
        {
            object? health = Optional(csType, cs, "sensors_health");
            if (health is null || (Optional(health.GetType(), health, "seen") is bool seen && !seen))
            {
                return null;
            }

            uint? h = SensorBits(health);
            uint? present = SensorBits(Optional(csType, cs, "sensors_present"));
            uint? enabled = SensorBits(Optional(csType, cs, "sensors_enabled"));
            if (h is null || (present is uint p && (p & GpsSensorBit) == 0) || (enabled is uint e && (e & GpsSensorBit) == 0))
            {
                return null;
            }

            return (h.Value & GpsSensorBit) != 0;
        }

        private uint? SensorBits(object? sensors)
        {
            if (sensors is null)
            {
                return null;
            }

            object? v = Optional(sensors.GetType(), sensors, "Value");
            return v switch
            {
                uint u => u,
                int i => unchecked((uint)i),
                _ => null,
            };
        }

        /// <summary>
        /// The newest GPS glitch message added since the previous read. Mission Planner's message
        /// list is written by its link thread while this reads it, so the read is defensive: only
        /// Count and the indexer, newest first, at most <see cref="MaxMessagesPerRead"/> entries.
        /// A read during which the list changed (count or last entry different afterwards, an
        /// entry not filled in yet) is discarded and repeated on the next refresh; the state is
        /// only updated from a consistent read. Messages share a timestamp when they arrive in
        /// one burst, so besides the newest time handled, the number of messages handled at that
        /// exact time is kept: a later message with the same time is still new. Messages that were
        /// already there when the list was first seen (or a new vehicle's) are not acted on.
        /// </summary>
        private GpsMessage NewGpsMessage(Type csType, object cs)
        {
            if (!(Optional(csType, cs, "messages") is IList list))
            {
                _messageList = null;
                return GpsMessage.None;
            }

            try
            {
                int count = list.Count;
                if (count <= 0)
                {
                    return GpsMessage.None;
                }

                if (!(list[count - 1] is ValueTuple<DateTime, string> last) || last.Item2 is null)
                {
                    return GpsMessage.None; // being written right now: next time
                }

                bool firstSeen = !ReferenceEquals(list, _messageList);
                if (!firstSeen && count == _messageCount && last == _messageLast)
                {
                    return GpsMessage.None; // nothing added since the last read (the usual case)
                }

                // Walk back over the entries newer than, then equal to, the time already handled.
                int newer = 0;
                int same = 0;
                int sameAtLast = 0; // entries sharing the newest entry's time
                int visited = 0;    // entries classified into _messageKinds, newest first
                for (int i = count - 1, n = 0; i >= 0 && n < MaxMessagesPerRead; i--, n++)
                {
                    if (!(list[i] is ValueTuple<DateTime, string> entry) || entry.Item2 is null)
                    {
                        return GpsMessage.None; // inconsistent: next time
                    }

                    if (entry.Item1 == last.Item1)
                    {
                        sameAtLast++;
                    }

                    if (firstSeen || entry.Item1 < _messageSeen)
                    {
                        if (entry.Item1 != last.Item1)
                        {
                            break;
                        }

                        continue; // only counting the newest time's group
                    }

                    if (entry.Item1 > _messageSeen)
                    {
                        newer++;
                    }
                    else
                    {
                        same++;
                    }

                    _messageKinds[visited++] = GpsMessages.Classify(entry.Item2);
                }

                // Consistent read? (Nothing removed or added meanwhile.)
                if (list.Count != count || !(list[count - 1] is ValueTuple<DateTime, string> check) || check != last)
                {
                    return GpsMessage.None;
                }

                _messageCount = count;
                _messageLast = last;
                if (firstSeen || last.Item1 < _messageSeen)
                {
                    // New list (new vehicle), or Mission Planner's clock went back (time change):
                    // what is there now counts as handled.
                    _messageList = list;
                    _messageSeen = last.Item1;
                    _messageSeenAtNewest = sameAtLast;
                    return GpsMessage.None;
                }

                // The fresh entries are the newest ones: all newer than the handled time, plus those
                // at that time beyond the number already handled.
                int fresh = Math.Min(visited, newer + Math.Max(0, same - _messageSeenAtNewest));
                GpsMessage found = GpsMessage.None;
                for (int n = 0; n < fresh; n++)
                {
                    if (_messageKinds[n] != GpsMessage.None)
                    {
                        found = _messageKinds[n]; // newest first: the first relevant one is the current state
                        break;
                    }
                }

                _messageSeen = last.Item1;
                _messageSeenAtNewest = sameAtLast;
                return found;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IndexOutOfRangeException || ex is NullReferenceException)
            {
                // changed while being read (an entry removed at the front): try again next time
                return GpsMessage.None;
            }
        }

        /// <summary>
        /// The parameters in <see cref="VehicleParams.Names"/> (only BATT_CAPACITY) from
        /// the parameter list Mission Planner already holds for this vehicle
        /// (nothing is requested from the vehicle). The list's indexer takes Mission Planner's
        /// read lock, which can wait up to 1 s during a parameter download, so the lookup runs on
        /// a background thread: the caller (Mission Planner's UI thread) never waits. The last
        /// known value is returned meanwhile. Looked up at most every <see cref="CapacityInterval"/>,
        /// at once for a new vehicle, and <see cref="CapacityBackoff"/> after a failure.
        /// </summary>
        private VehicleParams Params(object mav)
        {
            DateTime now = _utcNow();
            TakeFinishedLookup(mav, now);

            if (!ReferenceEquals(mav, _capacityVehicle))
            {
                _capacityVehicle = mav;
                _params = VehicleParams.Unknown;
                _capacityNextUtc = DateTime.MinValue; // new vehicle: look up at once
            }

            bool due = now >= _capacityNextUtc || now < _capacityReadUtc; // a clock that jumped back also allows one
            if (due && Volatile.Read(ref _capacityInFlight) == 0)
            {
                _capacityReadUtc = now;
                _capacityNextUtc = now + CapacityInterval;
                object? list = Optional(mav.GetType(), mav, "param"); // plain property getter, no lock
                if (list != null)
                {
                    StartLookup(mav, list);
                    TakeFinishedLookup(mav, now); // a lookup that already finished is used at once
                }
            }

            return _params;
        }

        private void TakeFinishedLookup(object mav, DateTime now)
        {
            CapacityResult? done = Interlocked.Exchange(ref _capacityDone, null);
            if (done is null || !ReferenceEquals(done.Vehicle, mav))
            {
                return;
            }

            if (done.Problem != null)
            {
                ReportMissing(done.Problem);
            }

            if (done.Failed)
            {
                _capacityNextUtc = now + CapacityBackoff; // keep the last good value meanwhile
            }
            else
            {
                _params = done.Value;
            }
        }

        private void StartLookup(object mav, object list)
        {
            Volatile.Write(ref _capacityInFlight, 1);
            try
            {
                _runInBackground(() =>
                {
                    // Everything on this thread is caught: an exception escaping a thread-pool
                    // thread would end Mission Planner's process.
                    CapacityResult result;
                    try
                    {
                        result = LookUpCapacity(mav, list);
                    }
#pragma warning disable CA1031 // must never escape a background thread
                    catch (Exception ex)
#pragma warning restore CA1031
                    {
                        // e.g. ApplicationException when the list's read lock times out
                        result = new CapacityResult(mav, VehicleParams.Unknown, "parameter lookup failed: " + ex.GetType().Name, failed: true);
                    }

                    Volatile.Write(ref _capacityDone, result);
                    Volatile.Write(ref _capacityInFlight, 0);
                });
            }
#pragma warning disable CA1031 // could not start a background lookup: just try again later
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _capacityInFlight, 0);
            }
        }

        /// <summary>Runs on a background thread; uses no shared state of this reader.</summary>
        private static CapacityResult LookUpCapacity(object mav, object list)
        {
            // The list's public string indexer getter: a read under the list's own read lock
            // that returns null for an unknown name. Its setter is never used.
            PropertyInfo? indexer = list.GetType().GetProperty("Item", new[] { typeof(string) });
            if (indexer is null || indexer.GetGetMethod() is null)
            {
                return new CapacityResult(mav, VehicleParams.Unknown, list.GetType().Name + "[string]", failed: false);
            }

            if (!Allowed.Contains("Value"))
            {
                throw new InvalidOperationException("member not on the read-only allowlist: Value");
            }

            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            string? problem = null;
            foreach (string name in VehicleParams.Names)
            {
                object? p;
                try
                {
                    p = indexer.GetValue(list, new object[] { name }); // getter only
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw; // unreachable
                }

                if (p is null)
                {
                    continue; // not in the list (or not downloaded yet)
                }

                Accessor? value = Accessor.Find(p.GetType(), "Value", isStatic: false);
                if (value is null)
                {
                    problem = p.GetType().Name + ".Value";
                    continue;
                }

                values[name] = ToNumber(value.Get(p));
            }

            return new CapacityResult(mav, new VehicleParams(values), problem, failed: false);
        }

        private sealed class CapacityResult
        {
            public CapacityResult(object vehicle, VehicleParams value, string? problem, bool failed)
            {
                Vehicle = vehicle;
                Value = value;
                Problem = problem;
                Failed = failed;
            }

            public object Vehicle { get; }
            public VehicleParams Value { get; }
            public string? Problem { get; }
            public bool Failed { get; }
        }

        private void ReportMissing(string full)
        {
            if (_reportedMissing.Add(full))
            {
                _onMissingOptional?.Invoke(full);
            }
        }

        /// <summary>Converts any integral value (byte, int, uint, long…) to long; null if not integral.</summary>
        public static long? ToInteger(object? value)
        {
            switch (value)
            {
                case byte b: return b;
                case sbyte sb: return sb;
                case short s: return s;
                case ushort us: return us;
                case int i: return i;
                case uint ui: return ui;
                case long l: return l;
                case ulong ul when ul <= long.MaxValue: return (long)ul;
                default: return null;
            }
        }

        /// <summary>Converts any numeric value (float, double, int, decimal…) to double; NaN otherwise.</summary>
        public static double ToNumber(object? value)
        {
            switch (value)
            {
                case null: return double.NaN;
                case bool _: return double.NaN;
                case string _: return double.NaN;
                case char _: return double.NaN;
                case IConvertible c:
                    try
                    {
                        return c.ToDouble(CultureInfo.InvariantCulture);
                    }
                    catch (FormatException)
                    {
                        return double.NaN;
                    }
                    catch (InvalidCastException)
                    {
                        return double.NaN;
                    }
                    catch (OverflowException)
                    {
                        return double.NaN;
                    }

                default: return double.NaN;
            }
        }

        private long RequiredInteger(object target, string name)
        {
            object? v = Required(target.GetType(), target, name);
            long? n = ToInteger(v);
            if (n is null)
            {
                throw new MissingMemberException(target.GetType().Name + "." + name + " is not an integer");
            }

            return n.Value;
        }

        private object? Required(Type type, object? target, string name, bool isStatic = false)
        {
            Accessor? a = Resolve(type, name, isStatic);
            if (a is null)
            {
                throw new MissingMemberException(type.Name + "." + name + " not found");
            }

            return a.Get(target);
        }

        private object? Optional(Type type, object? target, string name, bool isStatic = false)
        {
            Accessor? a = Resolve(type, name, isStatic);
            if (a is null)
            {
                ReportMissing(type.Name + "." + name);
                return null;
            }

            try
            {
                return a.Get(target);
            }
#pragma warning disable CA1031 // one failing display value must not take the others down
            catch (Exception ex)
#pragma warning restore CA1031
            {
                ReportMissing(type.Name + "." + name + " failed: " + ex.GetType().Name);
                return null; // shown as "--"
            }
        }

        private double OptionalNumber(Type type, object? target, string name, bool isStatic = false, double fallback = double.NaN)
        {
            object? v = Optional(type, target, name, isStatic);
            return v is null ? fallback : ToNumber(v);
        }

        private Accessor? Resolve(Type type, string name, bool isStatic)
        {
            if (!Allowed.Contains(name))
            {
                throw new InvalidOperationException("member not on the read-only allowlist: " + name);
            }

            var key = (type, name, isStatic);
            if (_cache.TryGetValue(key, out Accessor? cached))
            {
                return cached;
            }

            Accessor? found = Accessor.Find(type, name, isStatic);
            _cache[key] = found;
            return found;
        }

        /// <summary>A public field or a public property getter. Nothing else can be reached.</summary>
        private sealed class Accessor
        {
            private readonly FieldInfo? _field;
            private readonly PropertyInfo? _property;

            private Accessor(FieldInfo? field, PropertyInfo? property)
            {
                _field = field;
                _property = property;
            }

            public object? Get(object? target)
            {
                if (_field != null)
                {
                    return _field.GetValue(target);
                }

                try
                {
                    return _property!.GetValue(target, null); // getter only
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw; // unreachable
                }
            }

            /// <summary>Most-derived public property with a getter and no index; otherwise a public field.</summary>
            public static Accessor? Find(Type type, string name, bool isStatic)
            {
                BindingFlags flags = BindingFlags.Public | BindingFlags.DeclaredOnly |
                                     (isStatic ? BindingFlags.Static : BindingFlags.Instance);
                for (Type? t = type; t != null; t = t.BaseType)
                {
                    PropertyInfo? p = t.GetProperty(name, flags);
                    if (p != null && p.GetIndexParameters().Length == 0 && p.GetGetMethod() != null)
                    {
                        return new Accessor(null, p);
                    }

                    FieldInfo? f = t.GetField(name, flags);
                    if (f != null)
                    {
                        return new Accessor(f, null);
                    }
                }

                return null;
            }
        }
    }
}
