using System; using System.Linq; using System.Reflection; using System.Windows.Forms; using MissionPlanner;
class H { [STAThread] static int Main(string[] a) {
  string menu = Environment.GetEnvironmentVariable("QD_MENU") ?? "Quick Data window";
  string title = Environment.GetEnvironmentVariable("QD_TITLE") ?? "Quick Data";
  var port = new MAVLinkInterface(); port.sysidcurrent = 1; port.compidcurrent = 1;
  var v = new MAVState(); v.sysid = 1; v.compid = 1; v.lastvalidpacket = DateTime.UtcNow;
  v.cs.groundspeed = 8.44f; v.cs.climbrate = 1.5f; v.cs.battery_voltage = 48.6; v.cs.current = 296.4; v.cs.mode = "Loiter"; v.cs.lat = 50.45; v.cs.lng = 30.52; v.cs.battery_usedmah = 12345; v.cs.gpsstatus = 3; v.cs.esc1_curr = 95.5f; v.cs.esc2_curr = 94.5f; v.cs.esc3_curr = 95f; v.cs.esc4_curr = 95f; // ESCs total 380 A > battery 296.4 A
  v.cs.messages.Add((DateTime.Now.AddMinutes(-5), "GPS Glitch or Compass error")); // history from before the window opened: ignored
  var other = new MAVState(); other.sysid = 7; other.compid = 1; other.lastvalidpacket = DateTime.UtcNow;
  port.MAVlist.Items.Add(other); port.MAVlist.Items.Add(v); MainV2.comPort = port;
  int listBefore = port.MAVlist.Items.Count;

  var asm = Assembly.LoadFile(System.IO.Path.GetFullPath("QuickDataPlugin.dll"));
  var p = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(asm.GetTypes().Single(t => typeof(MissionPlanner.Plugin.Plugin).IsAssignableFrom(t)));
  p.Host = new MissionPlanner.Plugin.PluginHost();
  Console.WriteLine("Init=" + p.Init() + " Loaded=" + p.Loaded() + " Version=" + p.Version);
  var item = MissionPlanner.Plugin.PluginHost.Menu.Items.Cast<ToolStripItem>().Single(i => i.Text == menu);
  item.PerformClick(); item.PerformClick(); item.PerformClick(); // repeated clicks: still one window
  var end = DateTime.UtcNow.AddMilliseconds(1200); while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
  var form = Application.OpenForms.Cast<Form>().Single(f => f.Text == title);
  var state = form.GetType().GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form, null);
  var fields = (System.Collections.IEnumerable)state.GetType().GetProperty("Fields").GetValue(state, null);
  Console.WriteLine("Link=" + state.GetType().GetProperty("Link").GetValue(state, null) + " | footer: " + state.GetType().GetProperty("FooterLeft").GetValue(state, null) + " / " + state.GetType().GetProperty("FooterRight").GetValue(state, null));
  foreach (var f in fields) Console.WriteLine("  " + f);
  v.cs.messages.Add((DateTime.Now, "GPS Glitch or Compass error"));    // a glitch now
  var endG = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < endG) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
  state = form.GetType().GetProperty("State", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form, null);
  fields = (System.Collections.IEnumerable)state.GetType().GetProperty("Fields").GetValue(state, null);
  foreach (var f in fields) if (f.ToString().StartsWith("GPS health")) Console.WriteLine("after glitch: " + f);
  Console.WriteLine("sensor gps getter reads=" + CurrentState.Mavlink_Sensors.GpsGetterReads);
  Console.WriteLine("Owner=" + (form.Owner == null ? "none" : "SET") + "  setters=" + CurrentState.Sets + "  MAV/BaseStream reads=" + MAVLinkInterface.ForbiddenGets + "  MAVlist indexer=" + MAVList.IndexerGets + "  list size " + listBefore + "->" + port.MAVlist.Items.Count + "  verticalspeed reads=" + CurrentState.VerticalSpeedReads + "  param writes=" + (MAVLinkParamList.IndexerSets + MAVLinkParam.ValueSets) + "  param lookups<=2:" + (MAVLinkParamList.Lookups <= 2));
  Console.WriteLine("log: " + string.Join(" || ", log4net.LogImpl.Lines));
  Console.WriteLine("Exit=" + p.Exit());
  var end2 = DateTime.UtcNow.AddMilliseconds(300); while (DateTime.UtcNow < end2) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
  Console.WriteLine("window closed after Exit: " + form.IsDisposed);
  // Lifecycle abuse: Exit again, reopen after Exit, vehicle vanishes, Mission Planner's port object replaced.
  bool lifecycleOk = true; int unhandled = 0;
  Application.ThreadException += (s, e) => unhandled++;
  try {
    lifecycleOk &= p.Exit();
    item.PerformClick();
    var t = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < t) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    port.MAVlist.Items.Clear();                                   // vehicle gone
    t = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < t) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    MainV2.comPort = null;                                        // port object gone
    t = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < t) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    MainV2.comPort = port; port.MAVlist.Items.Add(v); v.lastvalidpacket = DateTime.UtcNow; // back again
    t = DateTime.UtcNow.AddMilliseconds(400); while (DateTime.UtcNow < t) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    lifecycleOk &= p.Exit();
    t = DateTime.UtcNow.AddMilliseconds(300); while (DateTime.UtcNow < t) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    lifecycleOk &= Application.OpenForms.Cast<Form>().All(f => f.Text != title);
  } catch (Exception ex) { Console.WriteLine("LIFECYCLE EXCEPTION " + ex); lifecycleOk = false; }
  Console.WriteLine("lifecycle ok=" + lifecycleOk + " unhandled=" + unhandled + " windows=" + Application.OpenForms.Count);
  // Restart: the window was open when "Mission Planner" closed (Exit above), so a new plugin opens it
  // during Loaded() (Mission Planner calls it while its main window loads); closed with ✕, the next
  // start leaves it closed.
  bool startOk = true;
  try {
    Func<int, bool> pumpUntilOpen = ms => { var u = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < u) { Application.DoEvents(); System.Threading.Thread.Sleep(10); if (Application.OpenForms.Cast<Form>().Any(f => f.Text == title)) return true; } return false; };
    var p2 = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(p.GetType()); p2.Host = new MissionPlanner.Plugin.PluginHost();
    p2.Loaded();
    bool openedInLoaded = Application.OpenForms.Cast<Form>().Any(f => f.Text == title && f.Visible); // no pumping: shown inside Loaded()
    Console.WriteLine("restart: opened in Loaded=" + openedInLoaded);
    startOk &= openedInLoaded;
    var main = new MainV2(); main.Show();
    startOk &= pumpUntilOpen(500);                                // still open once the main window shows
    var auto = Application.OpenForms.Cast<Form>().Single(f => f.Text == title);
    auto.Close();                                                 // the pilot closes it (✕)
    p2.Exit(); pumpUntilOpen(300);
    var p3 = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(p.GetType()); p3.Host = new MissionPlanner.Plugin.PluginHost();
    p3.Loaded();
    startOk &= !pumpUntilOpen(3000);                              // stays closed
    p3.Exit(); main.Close();
  } catch (Exception ex) { Console.WriteLine("START EXCEPTION " + ex); startOk = false; }
  Console.WriteLine("open at start ok=" + startOk);
  // Mission Planner's real exit (MainV2.OnClosing + plugin thread): the plugin thread calls Exit() and
  // signals at once; the UI thread pumps only between 100 ms waits, so a close posted by Exit() may never
  // run before the process ends. The open state must already be in the file by then.
  bool mpExitOk = true;
  try {
    Func<int, bool> pumpUntilOpen2 = ms => { var u = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < u) { Application.DoEvents(); System.Threading.Thread.Sleep(10); if (Application.OpenForms.Cast<Form>().Any(f => f.Text == title && f.Visible)) return true; } return false; };
    string file = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickData",
      Environment.GetEnvironmentVariable("QD_SETTINGS") ?? "settings.ini");
    var p4 = (MissionPlanner.Plugin.Plugin)Activator.CreateInstance(p.GetType()); p4.Host = new MissionPlanner.Plugin.PluginHost();
    p4.Loaded();
    var main2 = new MainV2(); main2.Show();
    mpExitOk &= !pumpUntilOpen2(2000);                            // closed with ✕ before: stays closed
    MissionPlanner.Plugin.PluginHost.Menu.Items.Cast<ToolStripItem>().Last(i => i.Text == menu).PerformClick();
    mpExitOk &= pumpUntilOpen2(1000);
    var t4 = DateTime.UtcNow.AddMilliseconds(800); while (DateTime.UtcNow < t4) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
    var runner = new System.Threading.ManualResetEvent(false);
    var th = new System.Threading.Thread(() => { p4.Exit(); runner.Set(); }); th.Start();
    while (!runner.WaitOne(100)) Application.DoEvents();
    th.Join();
    bool closedInExit = !Application.OpenForms.Cast<Form>().Any(f => f.Text == title && f.Visible && !f.IsDisposed);
    Console.WriteLine("mp-style exit: window closed during exit=" + closedInExit);
    mpExitOk &= closedInExit;
    System.Threading.Thread.Sleep(1500);                         // the process ends: no more messages, background writes may finish
    string text = System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : "(no file)";
    bool saved = text.Contains("QuickData_OpenAtStart=true");
    Console.WriteLine("mp-style exit: open state in file=" + saved);
    if (!saved) Console.WriteLine("mp-style file " + file + ": " + text.Replace("\n", " | ") + " dir: " + string.Join(",", System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(file)) ? System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(file)) : new string[0]));
    mpExitOk &= saved;
  } catch (Exception ex) { Console.WriteLine("MPEXIT EXCEPTION " + ex); mpExitOk = false; }
  Console.WriteLine("mission planner exit ok=" + mpExitOk);
  return 0; } }
