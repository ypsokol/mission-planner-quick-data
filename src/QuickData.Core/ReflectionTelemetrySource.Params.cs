// Mission Planner reader: BATT_CAPACITY, looked up off the UI thread and only read (never written).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace QuickData.Core
{
    public partial class ReflectionTelemetrySource
    {
        /// <summary>The first of the parameters read (see <see cref="VehicleParams.Names"/>), through the parameter list's own string-indexer getter.</summary>
        public const string CapacityParam = "BATT_CAPACITY";

        /// <summary>The parameter list is consulted at most this often (it takes Mission Planner's read lock).</summary>
        public static readonly TimeSpan CapacityInterval = TimeSpan.FromSeconds(10);

        /// <summary>After a failed lookup (for example the list's lock timing out) the next one waits this long.</summary>
        public static readonly TimeSpan CapacityBackoff = TimeSpan.FromSeconds(60);

        private VehicleParams _params = VehicleParams.Unknown;

        private DateTime _capacityReadUtc = DateTime.MinValue;

        private DateTime _capacityNextUtc = DateTime.MinValue;

        private object? _capacityVehicle;

        private CapacityResult? _capacityDone;

        private int _capacityInFlight;

        /// <summary>
        /// The parameters in <see cref="VehicleParams.Names"/> (only BATT_CAPACITY) from
        /// the parameter list Mission Planner already holds for this vehicle
        /// (nothing is requested from the vehicle). The list's indexer takes Mission Planner's
        /// read lock, which can wait up to 1 s during a parameter download, so the lookup runs on
        /// a background thread: the caller (Mission Planner's UI thread) never waits. The last
        /// known value is returned meanwhile. Looked up at most every <see cref="CapacityInterval"/>,
        /// at once for a new vehicle, and <see cref="CapacityBackoff"/> after a failure.
        /// </summary>
        private VehicleParams Params(object mav)
        {
            DateTime now = _utcNow();
            TakeFinishedLookup(mav, now);

            if (!ReferenceEquals(mav, _capacityVehicle))
            {
                _capacityVehicle = mav;
                _params = VehicleParams.Unknown;
                _capacityNextUtc = DateTime.MinValue; // new vehicle: look up at once
            }

            bool due = now >= _capacityNextUtc || now < _capacityReadUtc; // a clock that jumped back also allows one
            if (due && Volatile.Read(ref _capacityInFlight) == 0)
            {
                _capacityReadUtc = now;
                _capacityNextUtc = now + CapacityInterval;
                object? list = Optional(mav.GetType(), mav, "param"); // plain property getter, no lock
                if (list != null)
                {
                    StartLookup(mav, list);
                    TakeFinishedLookup(mav, now); // a lookup that already finished is used at once
                }
            }

            return _params;
        }

        private void TakeFinishedLookup(object mav, DateTime now)
        {
            CapacityResult? done = Interlocked.Exchange(ref _capacityDone, null);
            if (done is null || !ReferenceEquals(done.Vehicle, mav))
            {
                return;
            }

            if (done.Problem != null)
            {
                ReportMissing(done.Problem);
            }

            if (done.Failed)
            {
                _capacityNextUtc = now + CapacityBackoff; // keep the last good value meanwhile
            }
            else
            {
                _params = done.Value;
            }
        }

        private void StartLookup(object mav, object list)
        {
            Volatile.Write(ref _capacityInFlight, 1);
            try
            {
                _runInBackground(() =>
                {
                    // Everything on this thread is caught: an exception escaping a thread-pool
                    // thread would end Mission Planner's process.
                    CapacityResult result;
                    try
                    {
                        result = LookUpCapacity(mav, list);
                    }
#pragma warning disable CA1031 // must never escape a background thread
                    catch (Exception ex)
#pragma warning restore CA1031
                    {
                        // e.g. ApplicationException when the list's read lock times out
                        result = new CapacityResult(mav, VehicleParams.Unknown, "parameter lookup failed: " + ex.GetType().Name, failed: true);
                    }

                    Volatile.Write(ref _capacityDone, result);
                    Volatile.Write(ref _capacityInFlight, 0);
                });
            }
#pragma warning disable CA1031 // could not start a background lookup: just try again later
            catch (Exception)
#pragma warning restore CA1031
            {
                Volatile.Write(ref _capacityInFlight, 0);
            }
        }

        /// <summary>Runs on a background thread; uses no shared state of this reader.</summary>
        private static CapacityResult LookUpCapacity(object mav, object list)
        {
            // The list's public string indexer getter: a read under the list's own read lock
            // that returns null for an unknown name. Its setter is never used.
            PropertyInfo? indexer = list.GetType().GetProperty("Item", new[] { typeof(string) });
            if (indexer is null || indexer.GetGetMethod() is null)
            {
                return new CapacityResult(mav, VehicleParams.Unknown, list.GetType().Name + "[string]", failed: false);
            }

            if (!Allowed.Contains("Value"))
            {
                throw new InvalidOperationException("member not on the read-only allowlist: Value");
            }

            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            string? problem = null;
            foreach (string name in VehicleParams.Names)
            {
                object? p;
                try
                {
                    p = indexer.GetValue(list, new object[] { name }); // getter only
                }
                catch (TargetInvocationException ex) when (ex.InnerException != null)
                {
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                    throw; // unreachable
                }

                if (p is null)
                {
                    continue; // not in the list (or not downloaded yet)
                }

                Accessor? value = Accessor.Find(p.GetType(), "Value", isStatic: false);
                if (value is null)
                {
                    problem = p.GetType().Name + ".Value";
                    continue;
                }

                values[name] = ToNumber(value.Get(p));
            }

            return new CapacityResult(mav, new VehicleParams(values), problem, failed: false);
        }

        private sealed class CapacityResult
        {
            public CapacityResult(object vehicle, VehicleParams value, string? problem, bool failed)
            {
                Vehicle = vehicle;
                Value = value;
                Problem = problem;
                Failed = failed;
            }

            public object Vehicle { get; }
            public VehicleParams Value { get; }
            public string? Problem { get; }
            public bool Failed { get; }
        }
    }
}
