// Source: ExtLibs/Interfaces/ICommsSerial.cs @ MissionPlanner1.3.83 (subset)
using System;
namespace MissionPlanner.Comms
{
    public interface ICommsSerial : IDisposable
    {
        int BaudRate { get; set; }
        bool IsOpen { get; }
        string PortName { get; set; }
    }
}
