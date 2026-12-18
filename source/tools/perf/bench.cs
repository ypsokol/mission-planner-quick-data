// Performance harness: real plugin DLL + fake Mission Planner (tools/e2e/fake_mp.cs).
// 1) micro: read / build / full paint per frame   2) macro: process CPU with window closed vs open (10 Hz, changing values)
using System; using System.Diagnostics; using System.Drawing; using System.Linq; using System.Reflection; using System.Windows.Forms; using MissionPlanner;
class Bench {
  static MAVState v; static Random rnd = new Random(1);
  static void Mutate() { v.lastvalidpacket = DateTime.UtcNow; v.cs.alt = 100 + (float)rnd.NextDouble() * 5; v.cs.groundspeed = 15 + (float)rnd.NextDouble();
    v.cs.climbrate = (float)rnd.NextDouble() - 0.5f; v.cs.battery_voltage = 49 + rnd.NextDouble(); v.cs.current = 180 + rnd.NextDouble() * 20; }
  static double CpuMs() { return Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds; }
  static void Pump(int ms) { var ctx = new ApplicationContext(); var t = new Timer { Interval = ms }; t.Tick += (s, e) => { t.Stop(); ctx.ExitThread(); }; t.Start(); Application.Run(ctx); t.Dispose(); }
  [STAThread] static int Main(string[] args) {
    var port = new MAVLinkInterface(); port.sysidcurrent = 1; port.compidcurrent = 1;
    v = new MAVState(); v.sysid = 1; v.compid = 1; v.cs.mode = "Loiter"; v.cs.lat = 50; v.cs.lng = 30; Mutate();
    port.MAVlist.Items.Add(v); MainV2.comPort = port;
    var asm = Assembly.LoadFile(System.IO.Path.GetFullPath("QuickDataPlugin.dll"));
    BindingFlags NP = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
    Type T(string n) { return asm.GetType(n, true); }
    var core = asm;
    // --- micro: reader
    var src = Activator.CreateInstance(T("QuickData.Core.ReflectionTelemetrySource"), typeof(MainV2), null, null, null);
    var read = src.GetType().GetMethod("Read");
    for (int i = 0; i < 2000; i++) read.Invoke(src, null);
    var sw = Stopwatch.StartNew(); int N = 20000; for (int i = 0; i < N; i++) read.Invoke(src, null);
    Console.WriteLine($"read (reflection, 21 members):      {sw.Elapsed.TotalMilliseconds * 1000 / N,8:F1} us");
    // --- micro: presenter
    var opts = Activator.CreateInstance(T("QuickData.Core.QuickDataOptions"));
    var pres = Activator.CreateInstance(T("QuickData.Core.TelemetryPresenter"), opts, System.Globalization.CultureInfo.InvariantCulture);
    var snapT = T("QuickData.Core.TelemetrySnapshot"); var build = pres.GetType().GetMethod("Build", new[] { snapT, typeof(double?) });
    object snap = read.Invoke(src, null); object state = null;
    sw.Restart(); for (int i = 0; i < N; i++) state = build.Invoke(pres, new object[] { snap, 190.0 });
    Console.WriteLine($"build view state:                    {sw.Elapsed.TotalMilliseconds * 1000 / N,8:F1} us");
    // --- micro: full paint (renderer) at 1x and 1.5x
    var layoutT = T("QuickData.Core.WindowLayout"); var rend = Activator.CreateInstance(T("QuickData.Plugin.QuickDataRenderer"), true);
    var draw = rend.GetType().GetMethod("Draw"); var hz = Enum.ToObject(T("QuickData.Core.HitZone"), 0);
    foreach (float dpi in new[] { 1f, 1.5f }) {
      float bw = (float)layoutT.GetField("BaseWidth").GetValue(null), bh = (float)layoutT.GetField("BaseHeight").GetValue(null);
      int w = (int)(bw * dpi), h = (int)(bh * dpi);
      using (var bmp = new Bitmap(w, h)) using (var g = Graphics.FromImage(bmp)) {
        var lay = Activator.CreateInstance(layoutT, (float)w, (float)h, dpi);
        for (int i = 0; i < 30; i++) draw.Invoke(rend, new object[] { g, lay, state, "Quick Data", true, hz });
        int M = 300; sw.Restart(); for (int i = 0; i < M; i++) draw.Invoke(rend, new object[] { g, lay, state, "Quick Data", true, hz });
        Console.WriteLine($"full paint @ {dpi:F1}x ({w}x{h}):            {sw.Elapsed.TotalMilliseconds / M,8:F2} ms");
      }
    }
    // --- macro: process CPU, window closed vs open, values changing at 10 Hz
    var mut = new System.Threading.Timer(_ => Mutate(), null, 0, 100);
    int seconds = args.Length > 0 ? int.Parse(args[0]) : 10;
    Pump(1000);
    double c0 = CpuMs(); Pump(seconds * 1000); double closed = CpuMs() - c0;
    var p = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(asm.GetTypes().Single(t => typeof(MissionPlanner.Plugin.Plugin).IsAssignableFrom(t)));
    p.Host = new MissionPlanner.Plugin.PluginHost(); p.Loaded();
    MissionPlanner.Plugin.PluginHost.Menu.Items.Cast<ToolStripItem>().Single(i => i.Text == "Quick Data window").PerformClick();
    Pump(1000);
    int gc0 = GC.CollectionCount(0);
    double c1 = CpuMs(); Pump(seconds * 1000); double open = CpuMs() - c1;
    int gcs = GC.CollectionCount(0) - gc0;
    Console.WriteLine($"process CPU, window CLOSED:          {closed / (seconds * 10.0),8:F2} % of one core");
    Console.WriteLine($"process CPU, window OPEN (10 Hz):    {open / (seconds * 10.0),8:F2} % of one core");
    Console.WriteLine($"=> cost of the window:               {(open - closed) / (seconds * 10.0),8:F2} % of one core   (gen0 GCs in {seconds}s: {gcs})");
    var logT = Type.GetType("log4net.LogImpl, log4net");
    if (logT != null) foreach (var line in (System.Collections.IEnumerable)logT.GetField("Lines").GetValue(null)) Console.WriteLine("log: " + line);
    mut.Dispose(); p.Exit(); Pump(300);
    return 0;
  }
}
