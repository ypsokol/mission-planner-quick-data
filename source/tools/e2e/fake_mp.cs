using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using System.Windows.Forms;
namespace MissionPlanner {
  public class CurrentState {
    public static float multiplierdist = 1; public static float multiplierspeed = 1; public static float multiplieralt = 1;
    public static int Sets;
    float _alt = 42.66f; public float alt { get { return _alt; } set { Sets++; _alt = value; } }
    public float groundspeed { get; set; } public float DistToHome { get { return 326.4f; } }
    public float climbrate { get; set; }
    public static int VerticalSpeedReads; public float verticalspeed { get { VerticalSpeedReads++; return 0; } }
    public double battery_voltage { get; set; } public double current { get; set; } public string mode { get; set; }
    public double lat { get; set; } public double lng { get; set; }
    public double battery_usedmah { get; set; } public bool armed { get; set; }
    public float gpsstatus { get; set; }
    public float esc1_curr { get; set; } public float esc2_curr { get; set; } public float esc3_curr { get; set; } public float esc4_curr { get; set; } // esc5..16 absent: skipped
    float _hacc = 1.2f; public float gpsh_acc { get { return _hacc; } private set { Sets++; _hacc = value; } }
    float _vacc = 0.2f; public float gpsvel_acc { get { return _vacc; } private set { Sets++; _vacc = value; } }
    public Mavlink_Sensors sensors_enabled = new Mavlink_Sensors(0xFFFFFFFF);
    public Mavlink_Sensors sensors_health = new Mavlink_Sensors(0xFFFFFFFF);
    public Mavlink_Sensors sensors_present = new Mavlink_Sensors(0xFFFFFFFF);
    List<(DateTime time, string message)> _messages = new List<(DateTime, string)>();
    public List<(DateTime time, string message)> messages { get { return _messages; } set { Sets++; _messages = value; } }
    // Mission Planner's nested sensor-flags class: Value copies the bits out; the per-sensor getters are not used.
    public class Mavlink_Sensors {
      public static int GpsGetterReads; System.Collections.BitArray bits = new System.Collections.BitArray(32); public bool seen;
      public Mavlink_Sensors() { } public Mavlink_Sensors(uint p) { seen = true; bits = new System.Collections.BitArray(new[] { (int)p }); }
      public uint Value { get { var a = new int[1]; bits.CopyTo(a, 0); return (uint)a[0]; } set { Sets++; seen = true; bits = new System.Collections.BitArray(new[] { (int)value }); } }
      public bool gps { get { GpsGetterReads++; return bits[5]; } }
    }
  }
  // Mission Planner's MAVLink.MAVLinkParam / MAVLinkParamList shapes (List + locked string indexer).
  public class MAVLinkParam {
    public static int ValueSets; double _v; public string Name;
    public MAVLinkParam(string n, double v) { Name = n; _v = v; }
    public double Value { get { return _v; } set { ValueSets++; _v = value; } }
  }
  public class MAVLinkParamList : List<MAVLinkParam> {
    public static int Lookups, IndexerSets;
    public MAVLinkParam this[string name] { get { if (name == "BATT_CAPACITY") Lookups++; return Find(p => p.Name == name); } set { IndexerSets++; } }
  }
  public class MAVState {
    public CurrentState cs = new CurrentState(); public DateTime lastvalidpacket { get; set; }
    public MAVLinkParamList param { get; private set; }
    public MAVState() { param = new MAVLinkParamList(); param.Add(new MAVLinkParam("BATT_CAPACITY", 64000));
      param.Add(new MAVLinkParam("RTL_ALT", 12000)); param.Add(new MAVLinkParam("WPNAV_SPEED", 1400)); param.Add(new MAVLinkParam("WPNAV_SPEED_DN", 190));
      param.Add(new MAVLinkParam("LAND_SPEED", 70)); param.Add(new MAVLinkParam("LAND_ALT_LOW", 1000)); param.Add(new MAVLinkParam("RTL_LOIT_TIME", 5000)); }
#if MASTER
    public uint sysid { get; set; }
#else
    public byte sysid { get; set; }
#endif
    public byte compid { get; set; }
  }
  public class MAVList : IEnumerable<MAVState> {
    public readonly List<MAVState> Items = new List<MAVState>(); public static int IndexerGets;
    public MAVState this[int s, int c] { get { IndexerGets++; return null; } }
    public IEnumerator<MAVState> GetEnumerator() { foreach (var m in Items.ToArray()) yield return m; }
    IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
  }
  public class MAVLinkInterface {
    public static int ForbiddenGets;
    public MAVList MAVlist = new MAVList();
#if MASTER
    public uint sysidcurrent { get; set; }
#else
    public int sysidcurrent { get; set; }
#endif
    public int compidcurrent { get; set; }
    public MAVState MAV { get { ForbiddenGets++; return null; } }
    public object BaseStream { get { ForbiddenGets++; return null; } }
  }
  public partial class MainV2 : Form { public static MainV2 instance = null; public static MAVLinkInterface comPort { get; set; } }
}
namespace MissionPlanner.Plugin {
  public abstract class Plugin {
    public Assembly Assembly = null; public PluginHost Host { get; set; } public string FileName { get; set; }
    public abstract string Name { get; } public abstract string Version { get; } public abstract string Author { get; }
    public virtual DateTime NextRun { get; set; } public abstract bool Init(); public abstract bool Loaded();
    public virtual bool SetupUI(int gui = 0, object data = null) { return true; } public virtual bool Loop() { return true; }
    public virtual float loopratehz { get; set; } public abstract bool Exit();
  }
  public class PluginHost { public static ContextMenuStrip Menu = new ContextMenuStrip(); public ContextMenuStrip FDMenuMap { get { return Menu; } } }
}
