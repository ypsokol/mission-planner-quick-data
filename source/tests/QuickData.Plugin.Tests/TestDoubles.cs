using System.Reflection;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    internal sealed class MemoryStore : ISettingsStore
    {
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
        public string? Read(string key) => Values.TryGetValue(key, out string? v) ? v : null;
        public void Write(string key, string value) => Values[key] = value;
    }

    internal sealed class FakeSource : ITelemetrySource
    {
        public TelemetrySnapshot Next { get; set; } = TelemetrySnapshot.Disconnected;
        public Exception? Throw { get; set; }
        public int Reads { get; private set; }

        public TelemetrySnapshot Read()
        {
            Reads++;
            if (Throw != null) throw Throw;
            return Next;
        }
    }

    internal static class Samples
    {
        public static TelemetrySnapshot Live(double volts = 50.2, string mode = "Auto", double ageSeconds = 0.2) =>
            new TelemetrySnapshot(true, TimeSpan.FromSeconds(ageSeconds), 42.66, 8.44, 326.4, volts, 18.55, mode, "COM5", 57600, 1.5, 12345, 64000, false);
    }
}
