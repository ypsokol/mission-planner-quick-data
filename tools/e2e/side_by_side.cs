// Both builds installed at once, the way Mission Planner loads its plugins folder (Assembly.LoadFile
// of every DLL): each adds its own menu entry and window, both read the same vehicle, neither
// disturbs the other or Mission Planner, and each keeps its own settings file.
using System; using System.IO; using System.Linq; using System.Reflection; using System.Windows.Forms; using MissionPlanner;
class S { [STAThread] static int Main(string[] a) {
  var port = new MAVLinkInterface(); port.sysidcurrent = 1; port.compidcurrent = 1;
  var v = new MAVState(); v.sysid = 1; v.compid = 1; v.lastvalidpacket = DateTime.UtcNow;
  v.cs.groundspeed = 8.44f; v.cs.battery_voltage = 48.6; v.cs.current = 296.4; v.cs.mode = "Loiter"; v.cs.lat = 50.45; v.cs.lng = 30.52; v.cs.gpsstatus = 3;
  port.MAVlist.Items.Add(v); MainV2.comPort = port;
  var plugins = new[] { "QuickDataPlugin.dll", "QuickDataPlugin.Preview.dll" }.Select(f => {
    var asm = Assembly.LoadFile(Path.GetFullPath(f));
    var p = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(asm.GetTypes().Single(t => typeof(MissionPlanner.Plugin.Plugin).IsAssignableFrom(t)));
    p.Host = new MissionPlanner.Plugin.PluginHost(); p.Init(); p.Loaded();
    Console.WriteLine("plugin: " + p.Name + " " + p.Version + " from " + f);
    return p; }).ToList();
  var items = MissionPlanner.Plugin.PluginHost.Menu.Items.Cast<ToolStripItem>().ToList();
  Console.WriteLine("menu: " + string.Join(" | ", items.Select(i => i.Text)));
  foreach (var i in items) i.PerformClick();
  var end = DateTime.UtcNow.AddMilliseconds(1200); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
  var forms = Application.OpenForms.Cast<Form>().ToList();
  Console.WriteLine("windows: " + string.Join(" | ", forms.Select(f => f.Text)));
  foreach (var form in forms) {
    var state = form.GetType().GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form, null);
    var fields = (System.Collections.IEnumerable)state.GetType().GetProperty("Fields").GetValue(state, null);
    Console.WriteLine(form.Text + " link=" + state.GetType().GetProperty("Link").GetValue(state, null) + " " + fields.Cast<object>().First());
  }
  foreach (var p in plugins) p.Exit();
  end = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
  string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickData");
  Console.WriteLine("settings files: " + string.Join(" ", Directory.GetFiles(dir, "*.ini").Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal)));
  Console.WriteLine("setters=" + CurrentState.Sets + " list size=" + port.MAVlist.Items.Count + " windows left=" + Application.OpenForms.Count);
  return 0; } }
