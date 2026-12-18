using System;
using System.Collections.Generic;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Tests
{
    using System.Linq;
    using System.Reflection;

    [TestFixture]
    public class SettingsKeyIsolationTests
    {
        [Test]
        public void EveryKeyIsPrefixed_SoNoMissionPlannerSettingCanBeTouched()
        {
            string[] keys = typeof(QuickDataOptions)
                .GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.IsLiteral && f.Name.StartsWith("Key", StringComparison.Ordinal))
                .Select(f => (string)f.GetRawConstantValue()!)
                .ToArray();
            Assert.IsTrue(keys.Length >= 9);
            foreach (string k in keys)
            {
                Assert.IsTrue(k.StartsWith("QuickData_", StringComparison.Ordinal), k);
            }
        }

        [Test]
        public void SaveWindowState_OnlyWritesPrefixedKeys()
        {
            var store = new MemoryStore();
            new QuickDataOptions { Bounds = new PixelRect(0, 0, 300, 400) }.SaveWindowState(store);
            Assert.IsTrue(store.Values.Keys.All(k => k.StartsWith("QuickData_", StringComparison.Ordinal)));
        }
    }
}
