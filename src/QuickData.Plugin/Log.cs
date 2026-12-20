using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;

namespace QuickData.Plugin
{
    /// <summary>
    /// Writes to Mission Planner's log (MissionPlanner.log) through log4net, which
    /// Mission Planner ships. log4net is bound late, by reflection, so the plugin has
    /// no compile-time or version dependency on it; if it cannot be found, messages
    /// go to System.Diagnostics.Trace instead. Logging never throws.
    /// </summary>
    internal static class Log
    {
        private const string Prefix = Edition.LogPrefix;
        private static readonly Action<object>? InfoAction;
        private static readonly Action<object, Exception?>? WarnAction;
        private static readonly Action<object, Exception?>? ErrorAction;

#pragma warning disable CA1810 // explicit static constructor: initialisation must be guarded
        static Log()
#pragma warning restore CA1810
        {
            try
            {
                // Bound to Mission Planner's own log4net with plain delegates (no reflective
                // method invocation), so the API audit can forbid MethodBase.Invoke entirely.
                Type? manager = Type.GetType("log4net.LogManager, log4net", throwOnError: false);
                if (manager is null)
                {
                    return;
                }

                var getLogger = (Func<string, object>)Delegate.CreateDelegate(typeof(Func<string, object>), manager, "GetLogger");
                object logger = getLogger("QuickData");
                InfoAction = (Action<object>)Delegate.CreateDelegate(typeof(Action<object>), logger, "Info");
                WarnAction = (Action<object, Exception?>)Delegate.CreateDelegate(typeof(Action<object, Exception?>), logger, "Warn");
                ErrorAction = (Action<object, Exception?>)Delegate.CreateDelegate(typeof(Action<object, Exception?>), logger, "Error");
            }
#pragma warning disable CA1031 // logging set-up must never break the plugin
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Trace.WriteLine(Prefix + "log4net unavailable: " + ex.Message);
            }
        }

        // Messages are handed to Mission Planner's log4net on a background thread, in order:
        // log4net appenders take a lock (and write to disk), which must never hold up the UI thread.
        private static readonly ConcurrentQueue<Action> Queue = new ConcurrentQueue<Action>();
        private static int _draining;
        private static int _queued;
        private static int _dropped;

        /// <summary>
        /// Most messages waiting at once. If Mission Planner's logger ever stops taking messages,
        /// newer ones are counted and dropped instead of growing memory; the count is logged once
        /// the logger takes messages again.
        /// </summary>
        internal const int MaxQueued = 4096;

        /// <summary>Messages dropped since the last report (for tests).</summary>
        internal static int Dropped => Volatile.Read(ref _dropped);

        /// <summary>For tests: run messages synchronously instead of on a background thread.</summary>
        internal static bool Synchronous { get; set; }

        public static void Info(string message) => Enqueue(() => Write(() => InfoAction?.Invoke(Prefix + message), InfoAction != null, message, null));

        public static void Warn(string message, Exception? ex = null) => Enqueue(() => Write(() => WarnAction?.Invoke(Prefix + message, ex), WarnAction != null, message, ex));

        public static void Error(string message, Exception? ex = null) => Enqueue(() => Write(() => ErrorAction?.Invoke(Prefix + message, ex), ErrorAction != null, message, ex));

        /// <summary>Waits until queued messages are written (for tests).</summary>
        internal static bool WaitForIdle(int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (!Queue.IsEmpty || Volatile.Read(ref _draining) != 0)
            {
                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    return false;
                }

                Thread.Sleep(5);
            }

            return true;
        }

        private static void Enqueue(Action write)
        {
            if (Synchronous)
            {
                write();
                return;
            }

            if (Interlocked.Increment(ref _queued) > MaxQueued)
            {
                Interlocked.Decrement(ref _queued);
                Interlocked.Increment(ref _dropped);
                return;
            }

            Queue.Enqueue(write);
            if (Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
            {
                return; // the running drainer writes it
            }

            try
            {
                ThreadPool.QueueUserWorkItem(_ => Drain());
            }
#pragma warning disable CA1031 // logging must never break the plugin
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _draining, 0);
            }
        }

        private static void Drain()
        {
            // Runs on a thread-pool thread: nothing may escape (it would end Mission Planner's process).
            try
            {
                while (true)
                {
                    while (Queue.TryDequeue(out Action? write))
                    {
                        Interlocked.Decrement(ref _queued);
                        write(); // Write() catches everything itself
                        int dropped = Interlocked.Exchange(ref _dropped, 0);
                        if (dropped > 0)
                        {
                            Write(() => WarnAction?.Invoke(Prefix + dropped + " log messages dropped (logger was not taking messages)", null),
                                WarnAction != null, dropped + " log messages dropped", null);
                        }
                    }

                    Volatile.Write(ref _draining, 0);
                    if (Queue.IsEmpty || Interlocked.CompareExchange(ref _draining, 1, 0) != 0)
                    {
                        return; // done, or another drainer took over a message queued just now
                    }
                }
            }
#pragma warning disable CA1031
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _draining, 0);
            }
        }

        private static void Write(Action log, bool available, string message, Exception? ex)
        {
            try
            {
                if (available)
                {
                    log();
                    return;
                }
            }
#pragma warning disable CA1031
            catch
#pragma warning restore CA1031
            {
                // fall through to Trace
            }

            Trace.WriteLine(Prefix + message + (ex != null ? " | " + ex : string.Empty));
        }
    }
}
