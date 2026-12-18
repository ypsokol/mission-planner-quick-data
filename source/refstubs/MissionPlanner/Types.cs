// Sources @ MissionPlanner1.3.83 (subset): MainV2.cs, Plugin/Plugin.cs
using System;
using System.Reflection;
using System.Windows.Forms;
namespace MissionPlanner
{
    public partial class MainV2 : Form
    {
        public static MainV2 instance = null;
        public static MAVLinkInterface comPort { get { throw null; } set { } }
    }
}
namespace MissionPlanner.Plugin
{
    public abstract class Plugin
    {
        public Assembly Assembly = null;
        public PluginHost Host { get; internal set; }
        public string FileName { get; set; }
        public abstract string Name { get; }
        public abstract string Version { get; }
        public abstract string Author { get; }
        public virtual DateTime NextRun { get; set; }
        public abstract bool Init();
        public abstract bool Loaded();
        public virtual bool SetupUI(int gui = 0, object data = null) { return true; }
        public virtual bool Loop() { return true; }
        public virtual float loopratehz { get; set; }
        public abstract bool Exit();
    }

    public class PluginHost
    {
        public MainV2 MainForm { get { throw null; } }
        public ContextMenuStrip FDMenuMap { get { throw null; } }
    }
}
