using System;
using System.Globalization;
using NUnit.Framework;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class SettingsWriteRaceTests
    {
        private string _dir = null!;

        [SetUp]
        public void SetUp()
        {
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qd-race-" + Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown() => System.IO.Directory.Delete(_dir, true);

        [Test]
        public void ManyBackgroundSaves_TheNewestAlwaysReachesTheDisk()
        {
            // A save queued just as the writer finishes must not be left behind.
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var store = new FileSettingsStore(path);
            var rnd = new Random(3);
            int stuck = 0;
            for (int round = 0; round < 300; round++)
            {
                for (int i = 0; i < 1 + rnd.Next(3); i++)
                {
                    store.Write("k", round.ToString(CultureInfo.InvariantCulture) + "." + i.ToString(CultureInfo.InvariantCulture));
                    store.FlushInBackground();
                    if (rnd.Next(2) == 0)
                    {
                        System.Threading.Thread.SpinWait(rnd.Next(20000));
                    }
                }

                if (!store.WaitForBackgroundWrites(2000))
                {
                    stuck++;
                    store.FlushInBackground(); // let the next round carry on
                    store.WaitForBackgroundWrites(2000);
                }
            }

            Assert.AreEqual(0, stuck, "saves left unwritten");
            Assert.IsTrue(System.IO.File.ReadAllText(path).Contains("k=299."), "newest text on disk");
        }

        [Test]
        public void ASaveArrivingAsTheWriterStops_IsStillWritten()
        {
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var store = new FileSettingsStore(path);
            bool once = true;
            store.TestWriterIdle = () =>
            {
                if (!once)
                {
                    return;
                }

                once = false;
                store.Write("k", "late");
                store.FlushInBackground(); // the writer still counts as running here
            };
            store.Write("k", "first");
            store.FlushInBackground();
            Assert.IsTrue(store.WaitForBackgroundWrites(3000), "nothing left waiting");
            Assert.IsTrue(System.IO.File.ReadAllText(path).Contains("k=late"), "the late save reached the disk");
        }

        [Test]
        public void ReopeningRightAfterClosing_ReadsWhatTheClosedWindowSaved()
        {
            // The window opens a new store each time; the old one may still be writing (slow disk).
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var first = FileSettingsStore.Open(path); // as the window does
            first.Write(QuickDataOptions.KeyPackBaseline, "1000");
            first.Flush();
            first.TestWriteDelay = () => System.Threading.Thread.Sleep(300);
            first.Write(QuickDataOptions.KeyPackBaseline, "61030"); // "New pack" just before closing
            first.FlushInBackground();

            var second = FileSettingsStore.Open(path); // reopened at once
            Assert.AreEqual("61030", second.Read(QuickDataOptions.KeyPackBaseline), "the new window sees the newest pack state");
        }

        [Test]
        public void DiskStuckLongerThanTheWait_NewWindowStartsFromTheLastValues()
        {
            string path = System.IO.Path.Combine(_dir, "settings.ini");
            var first = FileSettingsStore.Open(path);
            first.Write(QuickDataOptions.KeyPackBaseline, "1000");
            first.Flush();
            var release = new System.Threading.ManualResetEventSlim(false);
            first.TestWriteDelay = () => release.Wait(10000);
            first.Write(QuickDataOptions.KeyPackBaseline, "61030");
            first.FlushInBackground();
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var second = FileSettingsStore.Open(path);
                Assert.IsTrue(sw.ElapsedMilliseconds < FileSettingsStore.OpenWaitMs + 1500, "the wait is bounded");
                Assert.AreEqual("61030", second.Read(QuickDataOptions.KeyPackBaseline), "newest values, not the old file");
            }
            finally
            {
                release.Set();
                first.WaitForBackgroundWrites(5000);
            }
        }
    }
}
