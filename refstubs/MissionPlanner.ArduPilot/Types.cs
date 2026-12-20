// Sources @ MissionPlanner1.3.83 (subset):
//   ExtLibs/ArduPilot/CurrentState.cs, ExtLibs/ArduPilot/Mavlink/MAVState.cs,
//   ExtLibs/ArduPilot/Mavlink/MAVList.cs, ExtLibs/ArduPilot/Mavlink/MAVLinkInterface.cs
using System;
using System.Collections;
using System.Collections.Generic;
using MissionPlanner.Comms;
namespace MissionPlanner
{
    public class CurrentState
    {
        public static float multiplierdist = 1;
        public static float multiplierspeed = 1;
        public static float multiplieralt = 1;
        public double lat { get; set; }
        public double lng { get; set; }
        public float alt { get { throw null; } set { } }
        public float groundspeed { get { throw null; } set { } }
        public string mode { get; set; }
        public double battery_voltage { get { throw null; } set { } }
        public double current { get { throw null; } set { } }
        public float DistToHome { get { throw null; } }
        public bool connected { get { throw null; } }
    }

    public class MAVState
    {
        public CurrentState cs = new CurrentState();
        public DateTime lastvalidpacket { get; set; }
        public byte sysid { get { throw null; } set { } }
        public byte compid { get; set; }
    }

    public class MAVList : IEnumerable<MAVState>, IDisposable
    {
        public IEnumerator<MAVState> GetEnumerator() { throw null; }
        IEnumerator IEnumerable.GetEnumerator() { throw null; }
        public void Dispose() { }
    }

    public class MAVLinkInterface
    {
        public ICommsSerial BaseStream { get { throw null; } set { } }
        public MAVState MAV { get { throw null; } set { } }
        public MAVList MAVlist;
        public int sysidcurrent { get { throw null; } set { } }
        public int compidcurrent { get { throw null; } set { } }
        public bool logreadmode { get { throw null; } set { } }
    }
}
