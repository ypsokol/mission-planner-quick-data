using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using NUnit.Framework;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class SideBySideSettingsTests
    {
        private string _dir = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qd-seed-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => System.IO.Directory.Delete(_dir, true);

        [Test]
        public void Seed_CopiesTheNormalSettingsOnce_AndNeverChangesThem()
        {
            string main = System.IO.Path.Combine(_dir, "settings.ini"), preview = System.IO.Path.Combine(_dir, "settings-new.ini");
            System.IO.File.WriteAllText(main, "QuickData_BattWarnV=48.5\n");
            DateTime stamp = System.IO.File.GetLastWriteTimeUtc(main);
            Assert.IsTrue(FileSettingsStore.SeedOnce(main, preview), "first start: copied");
            Assert.AreEqual("QuickData_BattWarnV=48.5\n", System.IO.File.ReadAllText(preview));
            System.IO.File.WriteAllText(preview, "own=1\n");
            Assert.IsFalse(FileSettingsStore.SeedOnce(main, preview), "later starts: the preview keeps its own file");
            Assert.AreEqual("own=1\n", System.IO.File.ReadAllText(preview));
            Assert.AreEqual("QuickData_BattWarnV=48.5\n", System.IO.File.ReadAllText(main), "the normal file is never changed");
            Assert.AreEqual(stamp, System.IO.File.GetLastWriteTimeUtc(main));
        }

        [Test]
        public void Seed_NoSourceOrBadPath_DoesNothingAndNeverThrows()
        {
            Assert.IsFalse(FileSettingsStore.SeedOnce(System.IO.Path.Combine(_dir, "missing.ini"), System.IO.Path.Combine(_dir, "new.ini")));
            Assert.IsFalse(System.IO.File.Exists(System.IO.Path.Combine(_dir, "new.ini")));
            string main = System.IO.Path.Combine(_dir, "settings.ini");
            System.IO.File.WriteAllText(main, "x=1\n");
            Assert.IsFalse(FileSettingsStore.SeedOnce(main, System.IO.Path.Combine(_dir, "no-such-dir", "new.ini")));
        }

        [Test]
        public void NormalBuild_UsesTheNormalNames()
        {
            Assert.AreEqual("Quick Data", Edition.PluginName);
            Assert.AreEqual("Quick Data window", Edition.MenuText);
            Assert.AreEqual("settings.ini", Edition.SettingsFile);
            Assert.AreEqual(Edition.WindowTitle, QuickDataForm.WindowTitle);
        }
    }
}
