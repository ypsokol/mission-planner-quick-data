using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using QuickData.Core;

#pragma warning disable CA1051, CA1707, CA2211, CA1819, CA1716, CA1720, CA1034, CA1052, CA1822, CA1805, CA1010, CA1710
// Fakes mirror Mission Planner's public shapes, including its lower-case member names,
// public fields and mutable statics. They record any forbidden access.
namespace QuickData.Tests.Fakes
{
    public static class Touches
    {
        public static int Setters;
        public static int ForbiddenGets;
        public static int ParamLookups;
        public static void Reset() { Setters = 0; ForbiddenGets = 0; ParamLookups = 0; }
    }

    public class MAVLinkParam
    {
        private double _value;
        public MAVLinkParam(string name, double value) { Name = name; _value = value; }
        public string Name { get; }
        public double Value { get => _value; set { Touches.Setters++; _value = value; } }
    }

    // Mission Planner's MAVLinkParamList: a List with a locked string indexer that returns null for unknown names.
    public class MAVLinkParamList : List<MAVLinkParam>
    {
        public MAVLinkParam this[string name]
        {
            get { if (name == "BATT_CAPACITY") { Touches.ParamLookups++; } return this.Find(p => p.Name == name)!; }
            set { Touches.Setters++; }
        }
    }

    public class CurrentState
    {
        public static float multiplierdist = 1;
        public static float multiplierspeed = 1;
        public static float multiplieralt = 1;
        private float _alt = 42.66f;
        public float alt { get => _alt; set { Touches.Setters++; _alt = value; } }
        public float groundspeed { get; set; } = 8.44f;
        public float climbrate { get; set; } = 1.5f;
        public float verticalspeed { get { Touches.ForbiddenGets++; return 0; } }
        public float DistToHome => 326.4f;
        public double battery_voltage { get; set; } = 50.2;
        public double current { get; set; } = 201.5;
        public string mode { get; set; } = "Auto";
        public double lat { get; set; } = 50.45;
        public double lng { get; set; } = 30.52;
        public double battery_usedmah { get; set; } = 12345;
        public bool armed { get; set; }
        public float gpsstatus { get; set; } = 3;
        public float battery_temp { get; set; } = -3.5f;
        // ESC telemetry: four ESCs, one idle; esc5..esc16 absent (older builds have fewer)
        public float esc1_curr { get; set; } = 100.5f;
        public float esc2_curr { get; set; } = 99.5f;
        public float esc3_curr { get; set; } = 120f;
        public float esc4_curr { get; set; }
        public float gpsh_acc { get; set; } = 1.2f;
        public float gpsvel_acc { get; set; } = 0.2f;
        public Mavlink_Sensors sensors_health = new Mavlink_Sensors(0xFFFFFFFF);
        public Mavlink_Sensors sensors_enabled = new Mavlink_Sensors(0xFFFFFFFF);
        public Mavlink_Sensors sensors_present = new Mavlink_Sensors(0xFFFFFFFF);
        private List<(DateTime time, string message)> _messages = new List<(DateTime, string)>();
        public List<(DateTime time, string message)> messages { get => _messages; set { Touches.Setters++; _messages = value; } }
    }

    // Mission Planner's CurrentState.Mavlink_Sensors: Value copies the bits; the per-sensor getters are not used.
    public class Mavlink_Sensors
    {
        private uint _value;
        public bool seen;
        public Mavlink_Sensors() { }
        public Mavlink_Sensors(uint p) { seen = true; _value = p; }
        public uint Value { get => _value; set { Touches.Setters++; seen = true; _value = value; } }
        public bool gps { get { Touches.ForbiddenGets++; return (_value & 32) != 0; } }
    }

    // A message list that changes underneath every read (entries removed at the front meanwhile).
    public class HostileMessages : ArrayList
    {
        public override int Count => 5;
        public override object? this[int index] { get => throw new ArgumentOutOfRangeException(nameof(index)); set { Touches.Setters++; } }
    }

    // A message list whose reads can be scripted: an entry not filled in yet, or changes in the
    // middle of a read (as Mission Planner's link thread can do while the window reads).
    public class ScriptedMessages : ArrayList
    {
        public readonly List<(DateTime, string)> Items = new List<(DateTime, string)>();
        public Action<int>? BeforeIndex;
        public int UnfilledLastReads;
        public int IndexReads;
        public override int Count => Items.Count;
        public override object? this[int index]
        {
            get
            {
                IndexReads++;
                BeforeIndex?.Invoke(index);
                if (index == Items.Count - 1 && UnfilledLastReads > 0)
                {
                    UnfilledLastReads--;
                    return default((DateTime, string)); // Count already raised, entry not stored yet
                }

                return Items[index];
            }
            set { Touches.Setters++; }
        }
    }

    // 1.3.83 shape
    public class MAVStateTag
    {
        public CurrentState cs = new CurrentState();
        public MAVLinkParamList param { get; } = new MAVLinkParamList
        {
            new MAVLinkParam("BATT_MONITOR", 9), new MAVLinkParam("BATT_CAPACITY", 64000),
            new MAVLinkParam("RTL_ALT", 12000), new MAVLinkParam("RTL_SPEED", 0), new MAVLinkParam("WPNAV_SPEED", 1400),
            new MAVLinkParam("WPNAV_SPEED_DN", 190), new MAVLinkParam("LAND_SPEED", 70), new MAVLinkParam("LAND_ALT_LOW", 1000),
            new MAVLinkParam("RTL_LOIT_TIME", 5000),
        };
        public DateTime lastvalidpacket { get; set; }
        public byte sysid { get; set; }
        public byte compid { get; set; }
    }

    // current master shape: sysid is uint
    public class MAVStateMaster
    {
        public CurrentState cs = new CurrentState();
        public MAVLinkParamList param { get; } = new MAVLinkParamList { new MAVLinkParam("BATT_CAPACITY", 64000f) };
        public DateTime lastvalidpacket { get; set; }
        private uint _sysid;
        public uint sysid { get => _sysid; set { _sysid = value; } }
        public byte compid { get; set; }
    }

    public class MAVList : IEnumerable
    {
        public readonly List<object> Items = new List<object>();
        public IEnumerator GetEnumerator() => Items.ToArray().GetEnumerator();
        public object this[int sysid, int compid] { get { Touches.ForbiddenGets++; return null!; } }
    }

    public class MAVLinkInterfaceTag
    {
        public MAVList MAVlist = new MAVList();
        public int sysidcurrent { get; set; }
        public int compidcurrent { get; set; }
        public object MAV { get { Touches.ForbiddenGets++; return null!; } }
        public object BaseStream { get { Touches.ForbiddenGets++; return null!; } }
    }

    public class MAVLinkInterfaceMaster
    {
        public MAVList MAVlist = new MAVList();
        public uint sysidcurrent { get; set; }
        public int compidcurrent { get; set; }
        public object MAV { get { Touches.ForbiddenGets++; return null!; } }
        public object BaseStream { get { Touches.ForbiddenGets++; return null!; } }
    }

    // Hostile shapes: throwing getters, wrong types, a param list with Mission Planner's real
    // ReaderWriterLock behaviour (1 s reader timeout) that another thread keeps changing.
    public class HostileParam
    {
        private double _v = 64000;
        public HostileParam(string name) { Name = name; }
        public string Name { get; }
        public bool Throw;
        public double Value { get { if (Throw) { throw new InvalidCastException("bad type"); } return _v; } set { Touches.Setters++; _v = value; } }
    }

    public class HostileParamList : List<HostileParam>
    {
        private readonly System.Threading.ReaderWriterLock _lock = new System.Threading.ReaderWriterLock();
        public Func<Exception>? ThrowOnLookup;
        public int LookupDelayMs;
        public int Lookups;

        public HostileParam this[string name]
        {
            get
            {
                bool first = name == "BATT_CAPACITY"; // one batch per lookup starts with it
                if (first)
                {
                    System.Threading.Interlocked.Increment(ref Lookups);
                }

                Func<Exception>? t = ThrowOnLookup;
                if (t != null)
                {
                    throw t();
                }

                if (first && LookupDelayMs > 0)
                {
                    System.Threading.Thread.Sleep(LookupDelayMs);
                }

                try
                {
                    _lock.AcquireReaderLock(1000);
                    foreach (HostileParam p in this)
                    {
                        if (p.Name == name)
                        {
                            return p;
                        }
                    }
                }
                finally
                {
                    if (_lock.IsReaderLockHeld)
                    {
                        _lock.ReleaseReaderLock();
                    }
                }

                return null!;
            }
            set { Touches.Setters++; }
        }

        public void Mutate(Random rnd)
        {
            _lock.AcquireWriterLock(1000);
            try
            {
                switch (rnd.Next(3))
                {
                    case 0: Add(new HostileParam("P" + rnd.Next(1000))); break;
                    case 1: if (Count > 500) { Clear(); } break;
                    default: Insert(0, new HostileParam("BATT_CAPACITY")); break;
                }
            }
            finally
            {
                _lock.ReleaseWriterLock();
            }
        }
    }

    public class IntIndexedList : List<object> { }

    public class HostileState
    {
        public bool WrongTypes;
        private double _volts = 48.6;
        private double _used = 12345;
        public double battery_voltage => _volts;
        public double current { get; set; } = 3;
        public object battery_usedmah => WrongTypes ? (object)"lots" : _used;
        public object armed => WrongTypes ? (object)1 : false;
        public string mode { get; set; } = "Loiter";

        public void Mutate(Random rnd)
        {
            _volts = 40 + rnd.NextDouble() * 20;
            _used = rnd.NextDouble() * 1e5;
            current = rnd.NextDouble() * 400;
            mode = rnd.Next(2) == 0 ? "Loiter" : null!;
        }
    }

    public class HostileVehicle
    {
        public HostileState cs = new HostileState();
        public DateTime lastvalidpacket { get; set; }
        public uint sysid { get; set; } = 1;
        public uint compid { get; set; } = 1;
        public bool ParamThrows, ParamNull, UseIntIndexedList;
        private readonly HostileParamList _param = new HostileParamList { new HostileParam("BATT_CAPACITY") };
        public object param
        {
            get
            {
                if (ParamThrows)
                {
                    throw new InvalidOperationException("param list gone");
                }

                if (ParamNull)
                {
                    return null!;
                }

                return UseIntIndexedList ? (object)new IntIndexedList() : _param;
            }
        }

        public HostileParamList paramList => _param;
    }

    public class HostilePort
    {
        public MAVList MAVlist = new MAVList();
        public Func<uint>? Throw;
        public uint sysidcurrent => Throw?.Invoke() ?? 1u;
        public uint compidcurrent => 1;
    }

    public class MainHostile { public static HostilePort? comPort { get; set; } }

    public class MainTag { public static MAVLinkInterfaceTag? comPort { get; set; } }
    public class MainMaster { public static MAVLinkInterfaceMaster? comPort { get; set; } }
    public class MainField { public static MAVLinkInterfaceTag? comPort; }

    // a build where some display values changed kind/type or disappeared
    public class CurrentStateVariant
    {
        public double alt = 12.5;              // field, double
        public double groundspeed { get; set; } = 3;
        public decimal DistToHome => 10m;      // decimal
        public float battery_voltage => 49.5f; // float
        // "current" missing
        public string mode { get; set; } = "Loiter";
        public double lat => 1;
        public double lng => 1;
        public ArrayList messages = new HostileMessages();
    }

    public class MAVStateVariant
    {
        public CurrentStateVariant cs = new CurrentStateVariant();
        public DateTime lastvalidpacket { get; set; }
        public uint sysid { get; set; }
        public uint compid { get; set; }
    }

    public class MainVariant { public static MAVLinkInterfaceMaster? comPort { get; set; } }

    public class MAVLinkInterfaceNoSysid { public MAVList MAVlist = new MAVList(); public int compidcurrent { get; set; } }
    public class MainNoSysid { public static MAVLinkInterfaceNoSysid? comPort { get; set; } = new MAVLinkInterfaceNoSysid(); }

    public class CurrentStateThrows
    {
        public float alt => throw new InvalidOperationException("getter failed");
    }

    public class MAVStateThrows
    {
        public CurrentStateThrows cs = new CurrentStateThrows();
        public DateTime lastvalidpacket { get; set; }
        public uint sysid { get; set; } = 1;
        public byte compid { get; set; }
    }

    public class MainThrows { public static MAVLinkInterfaceMaster? comPort { get; set; } }
}
#pragma warning restore CA1051, CA1707, CA2211, CA1819, CA1716, CA1720, CA1034, CA1052, CA1822, CA1805, CA1010, CA1710

namespace QuickData.Tests
{
    using QuickData.Tests.Fakes;

    [TestFixture]
    public class ReflectionTelemetrySourceTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        [SetUp]
        public void SetUp()
        {
            Touches.Reset();
            Fakes.CurrentState.multiplieralt = 1;
            Fakes.CurrentState.multiplierdist = 1;
            Fakes.CurrentState.multiplierspeed = 1;
            MainTag.comPort = null;
            MainMaster.comPort = null;
            MainField.comPort = null;
            MainVariant.comPort = null;
            MainThrows.comPort = null;
            MainHostile.comPort = null;
        }

        /// <summary>Runs the background parameter lookup inline, so results are deterministic.</summary>
        private static readonly Action<Action> Inline = work => work();

        private static ReflectionTelemetrySource Reader(Type main, List<string>? missing = null) =>
            new ReflectionTelemetrySource(main, () => Now, m => missing?.Add(m), Inline);

        private static MAVStateTag TagVehicle(byte sysid, double ageSeconds = 0.2) =>
            new MAVStateTag { sysid = sysid, compid = 1, lastvalidpacket = Now.AddSeconds(-ageSeconds) };

        private static MAVStateMaster MasterVehicle(uint sysid, double ageSeconds = 0.2) =>
            new MAVStateMaster { sysid = sysid, compid = 1, lastvalidpacket = Now.AddSeconds(-ageSeconds) };

        private static void AssertSampleValues(TelemetrySnapshot s)
        {
            Assert.IsTrue(s.PortOpen);
            Assert.AreEqual(42.66, s.AltitudeM, 1e-4);
            Assert.AreEqual(8.44, s.GroundSpeedMps, 1e-4);
            Assert.AreEqual(1.5, s.ClimbRateMps, 1e-6);
            Assert.AreEqual(326.4, s.DistanceToHomeM!.Value, 1e-3);
            Assert.AreEqual(50.2, s.BatteryVoltageV, 1e-9);
            Assert.AreEqual(201.5, s.CurrentA, 1e-9);
            Assert.AreEqual(320.0, s.EscCurrentA, 1e-4, "ESC currents summed; idle and absent ESCs skipped");
            Assert.AreEqual("Auto", s.Mode);
            Assert.AreEqual(12345, s.UsedMah, 1e-9);
            Assert.AreEqual(64000, s.CapacityMah, 1e-9);
            Assert.AreEqual(false, s.Armed);
            Assert.AreEqual(3, s.GpsFix, 1e-9);
            Assert.AreEqual(-3.5, s.BatteryTempC, 1e-6, "battery temperature, minus sign kept");
        }

        [Test]
        public void MissionPlanner_1_3_83_Shape_IntAndByteIds()
        {
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            port.MAVlist.Items.Add(TagVehicle(1));
            MainTag.comPort = port;
            TelemetrySnapshot s = Reader(typeof(MainTag)).Read();
            AssertSampleValues(s);
            Assert.AreEqual("SYSID 1", s.PortName);
        }

        /// <summary>Every public property and field value of an object graph, as text (one level deep into lists).</summary>
        private static string Dump(object o)
        {
            var sb = new System.Text.StringBuilder();
            Type t = o.GetType();
            foreach (System.Reflection.PropertyInfo p in t.GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public).OrderBy(m => m.Name, StringComparer.Ordinal)) // reflection order is not stable on .NET Framework
            {
                if (p.GetIndexParameters().Length > 0 || !p.CanRead)
                {
                    continue;
                }

                sb.Append(p.Name).Append('=').Append(Convert.ToString(p.GetValue(o), System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }

            foreach (System.Reflection.FieldInfo f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                sb.Append(f.Name).Append('=').Append(Convert.ToString(f.GetValue(o), System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }

            if (o is System.Collections.IEnumerable list && !(o is string))
            {
                foreach (object? item in list)
                {
                    sb.Append('[').Append(item is null ? "null" : Dump(item)).Append(']');
                }
            }

            return sb.ToString();
        }

        private static string Statics(Type t)
        {
            var sb = new System.Text.StringBuilder();
            foreach (System.Reflection.FieldInfo f in t.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                sb.Append(f.Name).Append('=').Append(Convert.ToString(f.GetValue(null), System.Globalization.CultureInfo.InvariantCulture)).Append(';');
            }

            return sb.ToString();
        }

        [Test]
        public void TenThousandReads_LeaveEveryMissionPlannerValueExactlyAsItWas()
        {
            DateTime now = Now;
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            MAVStateTag v = TagVehicle(1);
            v.cs.armed = true;
            port.MAVlist.Items.Add(v);
            MainTag.comPort = port;
            v.lastvalidpacket = Now;
            string before = Dump(port) + Dump(port.MAVlist) + Dump(v) + Dump(v.cs) + Dump(v.param) + Statics(typeof(CurrentState)) + Statics(typeof(MainTag));
            int listCount = port.MAVlist.Items.Count, paramCount = v.param.Count;

            Touches.Reset(); // the dump above reads everything, forbidden members included
            var reader = new ReflectionTelemetrySource(typeof(MainTag), () => now, null, Inline);
            for (int i = 0; i < 10000; i++)
            {
                if (i % 50 == 0)
                {
                    now = now.AddSeconds(11); // parameter lookups too
                }

                v.lastvalidpacket = now;                    // (the test's own write, as Mission Planner would)
                reader.Read();
            }

            int setters = Touches.Setters, forbidden = Touches.ForbiddenGets, lookups = Touches.ParamLookups;

            v.lastvalidpacket = Now;
            string after = Dump(port) + Dump(port.MAVlist) + Dump(v) + Dump(v.cs) + Dump(v.param) + Statics(typeof(CurrentState)) + Statics(typeof(MainTag));
            Assert.AreEqual(before, after, "no value in Mission Planner's objects changed");
            Assert.AreEqual(listCount, port.MAVlist.Items.Count, "vehicle list unchanged");
            Assert.AreEqual(paramCount, v.param.Count, "parameter list unchanged");
            Assert.AreEqual(0, setters, "no setter called");
            Assert.AreEqual(0, forbidden, "no forbidden member read (MAV indexer, BaseStream, verticalspeed)");
            Assert.IsTrue(lookups >= 190, "parameter lookups really happened: " + lookups);
        }

        [Test]
        public void Capacity_IsLookedUpAtMostEvery10s_AndNeverWritten()
        {
            DateTime now = Now;
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            MAVStateTag v = TagVehicle(1);
            port.MAVlist.Items.Add(v);
            MainTag.comPort = port;
            var reader = new ReflectionTelemetrySource(typeof(MainTag), () => now, null, Inline);

            for (int i = 0; i < 95; i++)
            {
                v.lastvalidpacket = now;
                Assert.AreEqual(64000, reader.Read().CapacityMah, 1e-9);
                now = now.AddMilliseconds(100); // 10 Hz for 9.5 s
            }

            Assert.AreEqual(1, Touches.ParamLookups, "one lookup in 9.5 s at 10 Hz");
            now = now.AddSeconds(1);
            v.lastvalidpacket = now;
            reader.Read();
            Assert.AreEqual(2, Touches.ParamLookups, "looked up again after 10 s");
            Assert.AreEqual(0, Touches.Setters, "the param list and its values are never written");
        }

        [Test]
        public void Capacity_NewVehicle_IsLookedUpAtOnce()
        {
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            port.MAVlist.Items.Add(TagVehicle(1));
            MainTag.comPort = port;
            var reader = Reader(typeof(MainTag));
            reader.Read();
            port.MAVlist.Items.Clear();
            MAVStateTag other = TagVehicle(1);
            other.param[1].Value = 30000;
            Touches.Reset();
            port.MAVlist.Items.Add(other);
            Assert.AreEqual(30000, reader.Read().CapacityMah, 1e-9);
        }

        [TestCase(true, 0.0)]
        [TestCase(true, -5.0)]
        [TestCase(false, 0.0)]
        public void Capacity_MissingOrNotPositive_IsUnknown(bool present, double value)
        {
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            MAVStateTag v = TagVehicle(1);
            v.param.Clear();
            if (present)
            {
                v.param.Add(new MAVLinkParam("BATT_CAPACITY", value));
            }

            port.MAVlist.Items.Add(v);
            MainTag.comPort = port;
            Assert.IsTrue(double.IsNaN(Reader(typeof(MainTag)).Read().CapacityMah));
        }

        [Test]
        public void ArmedAndUsed_AreRead()
        {
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            MAVStateTag v = TagVehicle(1);
            v.cs.armed = true;
            v.cs.battery_usedmah = 777.5;
            Touches.Reset();
            port.MAVlist.Items.Add(v);
            MainTag.comPort = port;
            TelemetrySnapshot s = Reader(typeof(MainTag)).Read();
            Assert.AreEqual(true, s.Armed);
            Assert.AreEqual(777.5, s.UsedMah, 1e-9);
        }

        [Test]
        public void CurrentMasterShape_UintIds_TheBugThatCausedReadError()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(MasterVehicle(1u));
            MainMaster.comPort = port;
            AssertSampleValues(Reader(typeof(MainMaster)).Read());
        }

        [Test]
        public void ComPortAsStaticField_AlsoWorks()
        {
            var port = new MAVLinkInterfaceTag { sysidcurrent = 1, compidcurrent = 1 };
            port.MAVlist.Items.Add(TagVehicle(1));
            MainField.comPort = port;
            AssertSampleValues(Reader(typeof(MainField)).Read());
        }

        [Test]
        public void PicksTheSelectedVehicleAmongSeveral()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 2u, compidcurrent = 1 };
            MAVStateMaster a = MasterVehicle(1u);
            MAVStateMaster b = MasterVehicle(2u);
            b.cs.battery_voltage = 47.1;
            port.MAVlist.Items.Add(a);
            port.MAVlist.Items.Add(b);
            MainMaster.comPort = port;
            TelemetrySnapshot s = Reader(typeof(MainMaster)).Read();
            Assert.AreEqual(47.1, s.BatteryVoltageV, 1e-9);
            Assert.AreEqual("SYSID 2", s.PortName);
        }

        [Test]
        public void SelectedVehicleNotInList_IsDisconnected_AndListUntouched()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 9u, compidcurrent = 1 };
            port.MAVlist.Items.Add(MasterVehicle(1u));
            MainMaster.comPort = port;
            Assert.IsFalse(Reader(typeof(MainMaster)).Read().PortOpen);
            Assert.AreEqual(1, port.MAVlist.Items.Count, "nothing added to Mission Planner's list");
        }

        [Test]
        public void NoComPort_IsDisconnected() => Assert.IsFalse(Reader(typeof(MainMaster)).Read().PortOpen);

        [Test]
        public void NullListEntries_AreSkipped()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(null!);
            port.MAVlist.Items.Add(MasterVehicle(1u));
            MainMaster.comPort = port;
            Assert.IsTrue(Reader(typeof(MainMaster)).Read().PortOpen);
        }

        [TestCase(2.0, true, true)]
        [TestCase(5.0, true, true)]
        [TestCase(31.0, false, false)]
        public void PacketAgeDecidesLink(double age, bool portOpen, bool hasAge)
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(MasterVehicle(1u, age));
            MainMaster.comPort = port;
            TelemetrySnapshot s = Reader(typeof(MainMaster)).Read();
            Assert.AreEqual(portOpen, s.PortOpen);
            Assert.AreEqual(hasAge, s.TimeSinceLastPacket.HasValue);
        }

        [Test]
        public void NeverReceivedPacket_IsDisconnected()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(new MAVStateMaster { sysid = 1u, compid = 1 });
            MainMaster.comPort = port;
            Assert.IsFalse(Reader(typeof(MainMaster)).Read().PortOpen);
        }

        [Test]
        public void DisplayUnits_AreConvertedBackToSi()
        {
            Fakes.CurrentState.multiplieralt = 3.28084f;
            Fakes.CurrentState.multiplierspeed = 3.6f;
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            MAVStateMaster v = MasterVehicle(1u);
            v.cs.alt = 328.084f;
            v.cs.groundspeed = 36f;
            v.cs.climbrate = 7.2f;
            port.MAVlist.Items.Add(v);
            MainMaster.comPort = port;
            Touches.Reset(); // the setter above was the test's own
            TelemetrySnapshot s = Reader(typeof(MainMaster)).Read();
            Assert.AreEqual(100.0, s.AltitudeM, 1e-3);
            Assert.AreEqual(10.0, s.GroundSpeedMps, 1e-4);
            Assert.AreEqual(2.0, s.ClimbRateMps, 1e-4);
        }

        [Test]
        public void NoPosition_DistanceUnknown()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            MAVStateMaster v = MasterVehicle(1u);
            v.cs.lat = 0;
            v.cs.lng = 0;
            port.MAVlist.Items.Add(v);
            MainMaster.comPort = port;
            Assert.IsNull(Reader(typeof(MainMaster)).Read().DistanceToHomeM);
        }

        [Test]
        public void ChangedKindsAndTypes_StillRead_MissingValueReportedOnce()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(new MAVStateVariant { sysid = 1u, compid = 1u, lastvalidpacket = Now });
            MainVariant.comPort = port;
            var missing = new List<string>();
            ReflectionTelemetrySource r = Reader(typeof(MainVariant), missing);
            TelemetrySnapshot s = r.Read();
            r.Read();
            Assert.AreEqual(12.5, s.AltitudeM, 1e-9, "field of type double");
            Assert.AreEqual(10.0, s.DistanceToHomeM!.Value, 1e-9, "decimal");
            Assert.AreEqual(49.5, s.BatteryVoltageV, 1e-6, "float");
            Assert.IsTrue(double.IsNaN(s.CurrentA), "missing member shows as --");
            Assert.IsTrue(double.IsNaN(s.EscCurrentA), "no ESC telemetry members: unknown");
            Assert.IsFalse(missing.Any(m => m.Contains("esc")), "missing ESC members are not reported (most builds lack some)");
            Assert.AreEqual("Loiter", s.Mode);
            Assert.IsTrue(missing.Contains("CurrentStateVariant.current"));
            Assert.AreEqual(1, missing.Count(m => m == "CurrentStateVariant.current"), "reported once");
        }

        [Test]
        public void MissingRequiredMember_ThrowsWithItsName()
        {
            var ex = Assert.Throws<MissingMemberException>(() => Reader(typeof(MainNoSysid)).Read());
            StringAssertContains("sysidcurrent", ex!.Message); // NUnit 3.14 annotates Throws as nullable; the shim does not
        }

        [Test]
        public void OptionalGetterException_BlanksOnlyThatValue_AndIsReportedOnce()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 0 };
            port.MAVlist.Items.Add(new MAVStateThrows { lastvalidpacket = Now });
            MainThrows.comPort = port;
            var missing = new List<string>();
            var reader = Reader(typeof(MainThrows), missing);
            TelemetrySnapshot s = reader.Read();
            reader.Read();
            Assert.IsTrue(double.IsNaN(s.AltitudeM), "the failing value shows --");
            Assert.IsTrue(s.PortOpen, "the rest of the frame is still read");
            Assert.AreEqual(1, missing.FindAll(m => m.Contains("alt failed: InvalidOperationException")).Count);
        }

        [Test]
        public void RequiredGetterException_StillSurfaces()
        {
            var port = new HostilePort { Throw = () => throw new InvalidOperationException("sysid getter") };
            port.MAVlist.Items.Add(new HostileVehicle());
            MainHostile.comPort = port;
            Assert.Throws<InvalidOperationException>(() => Reader(typeof(MainHostile)).Read());
        }

        private static (HostileVehicle Vehicle, ReflectionTelemetrySource Reader, List<string> Missing) Hostile(Func<DateTime>? clock = null)
        {
            var port = new HostilePort();
            var v = new HostileVehicle { lastvalidpacket = Now };
            port.MAVlist.Items.Add(v);
            MainHostile.comPort = port;
            var missing = new List<string>();
            return (v, new ReflectionTelemetrySource(typeof(MainHostile), clock ?? (() => Now), m => missing.Add(m), Inline), missing);
        }

        [Test]
        public void ParamListLockTimeout_OnlyRemainingIsUnknown_ThenBacksOff60s()
        {
            DateTime now = Now;
            var (v, reader, missing) = Hostile(() => now);
#pragma warning disable CA2201 // exactly what ReaderWriterLock.AcquireReaderLock throws on timeout
            v.paramList.ThrowOnLookup = () => new ApplicationException("reader lock timed out");
#pragma warning restore CA2201
            TelemetrySnapshot s = reader.Read();
            Assert.IsTrue(double.IsNaN(s.CapacityMah));
            Assert.AreEqual(48.6, s.BatteryVoltageV, 1e-9, "everything else still shown");
            Assert.AreEqual(1, v.paramList.Lookups);
            for (int i = 0; i < 590; i++) { now = now.AddMilliseconds(100); v.lastvalidpacket = now; reader.Read(); }
            Assert.AreEqual(1, v.paramList.Lookups, "no retry for 59 s after a failure");
            v.paramList.ThrowOnLookup = null;
            for (int i = 0; i < 20; i++) { now = now.AddMilliseconds(100); v.lastvalidpacket = now; s = reader.Read(); }
            Assert.AreEqual(2, v.paramList.Lookups);
            Assert.AreEqual(64000, s.CapacityMah, 1e-9, "recovers");
            Assert.AreEqual(1, missing.FindAll(m => m.Contains("parameter lookup failed: ApplicationException")).Count);
        }

        [Test]
        public void ParamPropertyThrows_OrIsNull_OrHasNoStringIndexer()
        {
            var (v, reader, _) = Hostile();
            v.ParamThrows = true;
            Assert.IsTrue(double.IsNaN(reader.Read().CapacityMah));

            var (v2, reader2, missing2) = Hostile();
            v2.ParamNull = true;
            Assert.IsTrue(double.IsNaN(reader2.Read().CapacityMah));

            var (v3, reader3, missing3) = Hostile();
            v3.UseIntIndexedList = true;
            Assert.IsTrue(double.IsNaN(reader3.Read().CapacityMah));
            Assert.IsTrue(missing3.Exists(m => m.Contains("[string]")));
        }

        [Test]
        public void ParamValueGetterThrows_OnlyRemainingIsUnknown()
        {
            var (v, reader, _) = Hostile();
            v.paramList.Clear();
            v.paramList.Add(new HostileParam("BATT_CAPACITY") { Throw = true });
            TelemetrySnapshot s = reader.Read();
            Assert.IsTrue(double.IsNaN(s.CapacityMah));
            Assert.AreEqual(12345, s.UsedMah, 1e-9);
        }

        [Test]
        public void WrongTypes_AreUnknown_NotErrors()
        {
            var (v, reader, _) = Hostile();
            v.cs.WrongTypes = true; // armed as int, battery_usedmah as string
            TelemetrySnapshot s = reader.Read();
            Assert.IsNull(s.Armed);
            Assert.IsTrue(double.IsNaN(s.UsedMah));
            Assert.AreEqual(48.6, s.BatteryVoltageV, 1e-9);
        }

        [Test]
        public void ParamLockHeldForSeconds_CallerNeverWaits()
        {
            var (v, _, _) = Hostile();
            v.paramList.LookupDelayMs = 1500; // Mission Planner holding the list's lock (parameter download)
            DateTime now = Now;
            var reader = new ReflectionTelemetrySource(typeof(MainHostile), () => now); // real background thread
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            TelemetrySnapshot s = reader.Read();
            for (int i = 0; i < 25; i++)
            {
                now = now.AddSeconds(11); // a lookup would be due on every read
                v.lastvalidpacket = now;
                var one = System.Diagnostics.Stopwatch.StartNew();
                s = reader.Read();
                worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
                System.Threading.Thread.Sleep(100);
            }

            Assert.IsTrue(worst < 50, $"slowest read {worst:0.0} ms while the lock was held");
            Assert.AreEqual(48.6, s.BatteryVoltageV, 1e-9, "everything else live meanwhile");
            Assert.IsTrue(v.paramList.Lookups <= 3, "only one lookup at a time: " + v.paramList.Lookups);
            for (int i = 0; i < 40 && double.IsNaN(s.CapacityMah); i++)
            {
                System.Threading.Thread.Sleep(100);
                s = reader.Read();
            }

            Assert.AreEqual(64000, s.CapacityMah, 1e-9, "value arrives once the lock is free");
        }

        [Test]
        public void BackgroundLookupFailure_NeverEscapesItsThread()
        {
            int unhandled = 0;
            UnhandledExceptionEventHandler h = (o, e) => unhandled++;
            AppDomain.CurrentDomain.UnhandledException += h;
            try
            {
                var (v, _, _) = Hostile();
                v.paramList.ThrowOnLookup = () => new InvalidCastException("boom on the background thread");
                var missing = new List<string>();
                DateTime now = Now;
                var reader = new ReflectionTelemetrySource(typeof(MainHostile), () => now, m => missing.Add(m));
                for (int i = 0; i < 30; i++)
                {
                    now = now.AddSeconds(61);
                    v.lastvalidpacket = now;
                    Assert.IsTrue(double.IsNaN(reader.Read().CapacityMah));
                    System.Threading.Thread.Sleep(20);
                }

                Assert.AreEqual(0, unhandled);
                Assert.AreEqual(1, missing.FindAll(m => m.Contains("parameter lookup failed: InvalidCastException")).Count, "reported once");
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= h;
            }
        }

        [Test]
        public void MissionPlannerChangingThingsOnItsOwnThreads_NeverBreaksTheReader()
        {
            var (v, reader, missing) = Hostile();
            int errors = 0;
            bool stop = false;
            var writer = new System.Threading.Thread(() =>
            {
                var rnd = new Random(1);
                while (!System.Threading.Volatile.Read(ref stop))
                {
                    v.paramList.Mutate(rnd);                  // parameter download: adds, replaces, clears under the write lock
                    v.cs.Mutate(rnd);                     // telemetry updates
                }
            })
            { IsBackground = true };
            writer.Start();
            DateTime now = Now;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r2 = new ReflectionTelemetrySource(typeof(MainHostile), () => now);
            int reads = 0;
            while (sw.ElapsedMilliseconds < 2000)
            {
                now = now.AddSeconds(11); // force a parameter lookup on every read
                v.lastvalidpacket = now;
                try { r2.Read(); reads++; } catch (Exception) { errors++; }
            }

            System.Threading.Volatile.Write(ref stop, true);
            writer.Join(2000);
            Assert.AreEqual(0, errors, "no exception from concurrent changes");
            Assert.IsTrue(reads > 1000, "reads: " + reads);
        }

        [Test]
        public void NeverCallsSetters_NeverTouchesMavIndexerOrBaseStream()
        {
            var port = new MAVLinkInterfaceMaster { sysidcurrent = 1u, compidcurrent = 1 };
            port.MAVlist.Items.Add(MasterVehicle(1u));
            port.MAVlist.Items.Add(MasterVehicle(3u));
            MainMaster.comPort = port;
            Touches.Reset();
            ReflectionTelemetrySource r = Reader(typeof(MainMaster));
            for (int i = 0; i < 100; i++)
            {
                r.Read();
            }

            Assert.AreEqual(0, Touches.Setters, "setters called");
            Assert.AreEqual(0, Touches.ForbiddenGets, "MAV / MAVlist indexer / BaseStream / verticalspeed accessed");
        }

        [Test]
        public void MemberAllowlist_IsExactlyTheReviewedSet()
        {
            string[] expected =
            {
                "comPort", "MAVlist", "sysidcurrent", "compidcurrent", "sysid", "compid", "cs", "lastvalidpacket",
                "alt", "groundspeed", "climbrate", "DistToHome", "battery_voltage", "current", "mode", "lat", "lng",
                "battery_usedmah", "armed", "gpsstatus", "battery_temp",
                "gpsh_acc", "gpsvel_acc", "sensors_health", "sensors_enabled", "sensors_present", "seen", "messages",
                "esc1_curr", "esc2_curr", "esc3_curr", "esc4_curr", "esc5_curr", "esc6_curr", "esc7_curr", "esc8_curr", "esc9_curr", "esc10_curr", "esc11_curr", "esc12_curr", "esc13_curr", "esc14_curr", "esc15_curr", "esc16_curr",
                "multiplieralt", "multiplierdist", "multiplierspeed",
                "param", "Value",
            };
            Assert.AreEqual(string.Join(",", expected), string.Join(",", ReflectionTelemetrySource.MemberNames));
            Assert.AreEqual("BATT_CAPACITY", ReflectionTelemetrySource.CapacityParam);
        }

        [TestCase((byte)7, 7L)]
        [TestCase(7, 7L)]
        [TestCase(7u, 7L)]
        [TestCase(7L, 7L)]
        [TestCase((ushort)7, 7L)]
        public void ToInteger_AcceptsAllIntegralTypes(object value, long expected) =>
            Assert.AreEqual(expected, ReflectionTelemetrySource.ToInteger(value)!.Value);

        [Test]
        public void ToInteger_RejectsNonIntegral()
        {
            Assert.IsNull(ReflectionTelemetrySource.ToInteger(1.5));
            Assert.IsNull(ReflectionTelemetrySource.ToInteger("1"));
            Assert.IsNull(ReflectionTelemetrySource.ToInteger(null));
        }

        [Test]
        public void ToNumber_Conversions()
        {
            Assert.AreEqual(1.5, ReflectionTelemetrySource.ToNumber(1.5f), 1e-9);
            Assert.AreEqual(2.0, ReflectionTelemetrySource.ToNumber(2), 1e-9);
            Assert.AreEqual(3.25, ReflectionTelemetrySource.ToNumber(3.25m), 1e-9);
            Assert.IsTrue(double.IsNaN(ReflectionTelemetrySource.ToNumber("5")));
            Assert.IsTrue(double.IsNaN(ReflectionTelemetrySource.ToNumber(true)));
            Assert.IsTrue(double.IsNaN(ReflectionTelemetrySource.ToNumber(null)));
        }

        [Test]
        public void VerticalSpeedMember_IsNotAllowed() =>
            Assert.IsFalse(ReflectionTelemetrySource.MemberNames.Contains("verticalspeed"), "its getter writes to Mission Planner's field");

        [Test]
        public void NullMainType_Throws() =>
            Assert.Throws<ArgumentNullException>(() => new ReflectionTelemetrySource(null!));

        [Test]
        public void ErrorFrame_ShowsReason()
        {
            ViewState v = TelemetryPresenter.BuildError("MAVState.sysid not found");
            Assert.AreEqual("Read error: MAVState.sysid not found", v.FooterLeft);
            Assert.AreEqual("see log", v.FooterRight);
            Assert.AreEqual("Read error", TelemetryPresenter.BuildError().FooterLeft);
        }

        private static void StringAssertContains(string expected, string actual) =>
            Assert.IsTrue(actual.Contains(expected), $"'{actual}' should contain '{expected}'");
    }
}
