using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    internal sealed class MemoryStore : ISettingsStore
    {
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>();
        public string? Read(string key) => Values.TryGetValue(key, out string? v) ? v : null;
        public void Write(string key, string value) => Values[key] = value;
    }
}
