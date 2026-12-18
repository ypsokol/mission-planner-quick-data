using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace QuickData.Plugin.Tests
{
    [TestFixture]
    public class LogTests
    {
        private sealed class SlowListener : System.Diagnostics.TraceListener
        {
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
            public int DelayMs;
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (message is null || !message.StartsWith("QuickData: test-", StringComparison.Ordinal))
                {
                    return;
                }

                if (DelayMs > 0)
                {
                    Thread.Sleep(DelayMs);
                }

                Lines.Enqueue(message);
            }
        }

        [Test]
        public void SlowLogger_NeverHoldsUpTheCaller_AndOrderIsKept()
        {
            var listener = new SlowListener { DelayMs = 100 }; // a log file stuck behind antivirus
            System.Diagnostics.Trace.Listeners.Add(listener);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++)
                {
                    Log.Info("test-" + i);
                }

                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"caller waited {sw.ElapsedMilliseconds} ms for 20 messages");
                Assert.IsTrue(Log.WaitForIdle(10000));
                string[] got = listener.Lines.ToArray();
                Assert.AreEqual(20, got.Length);
                for (int i = 0; i < 20; i++)
                {
                    Assert.AreEqual("QuickData: test-" + i, got[i]);
                }
            }
            finally
            {
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }

        private sealed class StuckListener : System.Diagnostics.TraceListener
        {
            public readonly ManualResetEventSlim Release = new ManualResetEventSlim(false);
            public readonly System.Collections.Concurrent.ConcurrentQueue<string> Lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
            public override void Write(string? message) { }
            public override void WriteLine(string? message)
            {
                if (message is null || !message.StartsWith("QuickData: ", StringComparison.Ordinal))
                {
                    return;
                }

                Release.Wait(10000); // Mission Planner's logger hung
                Lines.Enqueue(message);
            }
        }

        [Test]
        public void HungLogger_QueueStaysBounded_DropsAreReported_CallerNeverWaits()
        {
            var listener = new StuckListener();
            System.Diagnostics.Trace.Listeners.Add(listener);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 10000; i++)
                {
                    Log.Info("cap-" + i);
                }

                Assert.IsTrue(sw.ElapsedMilliseconds < 500, $"caller waited {sw.ElapsedMilliseconds} ms");
                Assert.IsTrue(Log.Dropped >= 10000 - Log.MaxQueued - 1, "dropped: " + Log.Dropped);
                listener.Release.Set();
                Assert.IsTrue(Log.WaitForIdle(20000));
                string[] got = listener.Lines.ToArray();
                Assert.IsTrue(got.Length <= Log.MaxQueued + 2, "written: " + got.Length);
                Assert.IsTrue(got.Any(l => l.Contains("log messages dropped")), "the loss is reported");
                Assert.AreEqual(0, Log.Dropped);
            }
            finally
            {
                listener.Release.Set();
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }

        [Test]
        public void LoggingFromManyThreads_LosesNothing_ThrowsNothing()
        {
            var listener = new SlowListener();
            System.Diagnostics.Trace.Listeners.Add(listener);
            int unhandled = 0;
            UnhandledExceptionEventHandler h = (o, e) => unhandled++;
            AppDomain.CurrentDomain.UnhandledException += h;
            try
            {
                var threads = Enumerable.Range(0, 8).Select(t => new Thread(() => { for (int i = 0; i < 250; i++) { Log.Warn("test-" + t + "-" + i, new InvalidOperationException()); } })).ToList();
                threads.ForEach(t => t.Start());
                threads.ForEach(t => t.Join());
                Assert.IsTrue(Log.WaitForIdle(10000));
                Assert.AreEqual(2000, listener.Lines.Count);
                Assert.AreEqual(0, unhandled);
            }
            finally
            {
                AppDomain.CurrentDomain.UnhandledException -= h;
                System.Diagnostics.Trace.Listeners.Remove(listener);
            }
        }
    }
}
