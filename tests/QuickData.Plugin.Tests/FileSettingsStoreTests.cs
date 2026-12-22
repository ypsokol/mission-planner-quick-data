using System;
using System.IO;
using QuickData.Core;

namespace QuickData.Plugin.Tests
{
    [NUnit.Framework.TestFixture]
    public class FileSettingsStoreTests
    {
        private string _dir = null!;

        [NUnit.Framework.SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "qd-test-" + Guid.NewGuid().ToString("N"));
        }

        [NUnit.Framework.TearDown]
        public void TearDown()
        {
            try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        private string FilePath => Path.Combine(_dir, "QuickData", "settings.ini");

        [NUnit.Framework.Test]
        public void BackgroundFlush_NeverWaitsForASlowDisk()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(800) };
            s.Write(QuickDataOptions.KeyTopMost, "false");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                s.Write(QuickDataOptions.KeyBounds, "1,2,3," + i);
                s.FlushInBackground();
            }

            NUnit.Framework.Assert.IsTrue(sw.ElapsedMilliseconds < 100, $"caller waited {sw.ElapsedMilliseconds} ms");
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(10000));
            string text = File.ReadAllText(FilePath);
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_Bounds=1,2,3,19"), "newest state on disk:\n" + text);
        }

        [NUnit.Framework.Test]
        public void WhileADiskWriteIsInProgress_TheCallerStillNeverWaits()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(1000) };
            s.FlushInBackground();
            System.Threading.Thread.Sleep(100); // the slow write is now holding the disk
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50; i++)
            {
                s.Write(QuickDataOptions.KeyBounds, "x" + i);
                s.FlushInBackground();
            }

            NUnit.Framework.Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"caller waited {sw.ElapsedMilliseconds} ms during a slow write");
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(10000));
            NUnit.Framework.Assert.IsTrue(File.ReadAllText(FilePath).Contains("QuickData_Bounds=x49"));
        }

        [NUnit.Framework.Test]
        public void SyncFlushOnClose_IsNeverOverwrittenByAnOlderBackgroundWrite()
        {
            var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => System.Threading.Thread.Sleep(300) };
            s.Write(QuickDataOptions.KeyBounds, "old");
            s.FlushInBackground();
            System.Threading.Thread.Sleep(50);               // background write of "old" is under way
            s.Write(QuickDataOptions.KeyBounds, "final");
            s.Flush();                                       // closing: written on this thread
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(5000));
            NUnit.Framework.Assert.IsTrue(File.ReadAllText(FilePath).Contains("QuickData_Bounds=final"));
        }

        [NUnit.Framework.Test]
        public void BackgroundWriteFailure_NeverEscapesItsThread()
        {
            int unhandled = 0;
            UnhandledExceptionEventHandler h = (o, e) => unhandled++;
            AppDomain.CurrentDomain.UnhandledException += h;
            try
            {
                var s = new FileSettingsStore(FilePath) { TestWriteDelay = () => throw new IOException("disk gone") };
                for (int i = 0; i < 10; i++)
                {
                    s.FlushInBackground();
                }

                NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(5000));
                System.Threading.Thread.Sleep(100);
                NUnit.Framework.Assert.AreEqual(0, unhandled);
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= h;
            }
        }

        [NUnit.Framework.Test]
        public void MissingFile_ReadsNothing_AndCreatesNothing()
        {
            var s = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.IsNull(s.Read(QuickDataOptions.KeyCurrentWarning));
            NUnit.Framework.Assert.IsFalse(Directory.Exists(_dir), "opening must not create files");
        }

        [NUnit.Framework.Test]
        public void RoundTrip_AndNoTempFileLeft()
        {
            var s = new FileSettingsStore(FilePath);
            s.Write(QuickDataOptions.KeyTopMost, "false");
            s.Write(QuickDataOptions.KeyBounds, "1,2,300,400");
            s.Flush();
            var r = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.AreEqual("false", r.Read(QuickDataOptions.KeyTopMost));
            NUnit.Framework.Assert.AreEqual("1,2,300,400", r.Read(QuickDataOptions.KeyBounds));
            NUnit.Framework.Assert.IsFalse(File.Exists(FilePath + ".tmp"));
            s.Flush(); // replace existing file
            NUnit.Framework.Assert.IsTrue(File.Exists(FilePath));
            NUnit.Framework.Assert.IsFalse(File.Exists(FilePath + ".tmp"));
        }

        [NUnit.Framework.Test]
        public void UserEditedValues_AndCommentsSurviveWindowSave()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, "# my note\nQuickData_CurrentWarnA = 260\nQuickData_CurrentCriticalA=300\ngarbage line\n\n");
            var s = new FileSettingsStore(FilePath);
            QuickDataOptions o = QuickDataOptions.Load(s);
            NUnit.Framework.Assert.AreEqual(260.0, o.CurrentWarningA, 1e-9);
            o.TopMost = false;
            o.SaveWindowState(s);
            s.Flush();
            string text = File.ReadAllText(FilePath);
            NUnit.Framework.Assert.IsTrue(text.Contains("# my note"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_CurrentWarnA=260"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_CurrentCriticalA=300"));
            NUnit.Framework.Assert.IsTrue(text.Contains("QuickData_TopMost=false"));
        }

        [NUnit.Framework.Test]
        public void UnwritableLocation_DoesNotThrow()
        {
            Directory.CreateDirectory(_dir);
            string blocker = Path.Combine(_dir, "QuickData");
            File.WriteAllText(blocker, "a file where the folder should be");
            var s = new FileSettingsStore(FilePath);
            s.Write("QuickData_TopMost", "true");
            s.Flush(); // must log and continue
            NUnit.Framework.Assert.IsTrue(File.Exists(blocker));
        }

        [NUnit.Framework.Test]
        public void PathIsAFolder_UsesDefaults() // File.Exists is false for a folder: nothing is read
        {
            Directory.CreateDirectory(FilePath); // a directory where the file should be
            var s = new FileSettingsStore(FilePath);
            NUnit.Framework.Assert.IsNull(s.Read("QuickData_TopMost"));
            NUnit.Framework.Assert.AreEqual(47.9, QuickDataOptions.Load(s).BatteryCriticalV, 1e-9);
        }

        [NUnit.Framework.Test]
        public void FileThatCannotBeRead_UsesDefaults_AndIsNeverOverwritten()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            const string pilotFile = "# my notes\nQuickData_CurrentWarnA=260\nQuickData_PackBaselineMah=12345\n";
            File.WriteAllText(FilePath, pilotFile);
            FileSettingsStore s;
            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // another program holds the file
            {
                s = new FileSettingsStore(FilePath);
            }

            NUnit.Framework.Assert.IsNull(s.Read("QuickData_CurrentWarnA"), "defaults in use");
            QuickDataOptions.SaveOpenAtStart(s, true); // what the window writes as soon as it is shown
            s.Flush();
            s.FlushInBackground();
            NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(3000));
            NUnit.Framework.Assert.AreEqual(pilotFile, File.ReadAllText(FilePath), "the pilot's settings are kept");
            NUnit.Framework.Assert.IsTrue(s.SaveFailed, "nothing is saved in this session: the window says so");
        }

        [NUnit.Framework.TestCase(false)]
        [NUnit.Framework.TestCase(true)]
        public void SaveFailed_WhileTheFileIsLocked_UntilTheNextGoodSave(bool background)
        {
            var s = new FileSettingsStore(FilePath);
            void Save(string value)
            {
                s.Write("QuickData_CurrentWarnA", value);
                if (background)
                {
                    s.FlushInBackground();
                }
                else
                {
                    s.Flush();
                }

                NUnit.Framework.Assert.IsTrue(s.WaitForBackgroundWrites(5000));
            }

            Save("250");
            NUnit.Framework.Assert.IsFalse(s.SaveFailed);
            using (new FileStream(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) // another program holds the file
            {
                Save("260");
                NUnit.Framework.Assert.IsTrue(s.SaveFailed);
            }

            Save("260");
            NUnit.Framework.Assert.IsFalse(s.SaveFailed);
            NUnit.Framework.Assert.AreEqual("260", new FileSettingsStore(FilePath).Read("QuickData_CurrentWarnA"));
        }

        [NUnit.Framework.Test]
        public void DefaultPath_IsInLocalAppDataQuickData()
        {
            string p = FileSettingsStore.DefaultPath;
            NUnit.Framework.Assert.IsTrue(p.EndsWith(Path.Combine("QuickData", "settings.ini"), StringComparison.Ordinal), p);
        }
    }
}
