using System;

namespace QuickData.Core
{
    /// <summary>What the caller should do after recording an outcome.</summary>
    public enum FaultAction
    {
        /// <summary>Nothing to log.</summary>
        None,
        /// <summary>Log this failure.</summary>
        LogFailure,
        /// <summary>Log that reading has recovered.</summary>
        LogRecovery,
    }

    /// <summary>
    /// Counts consecutive read failures so one glitch does not flash an error,
    /// a persistent fault is shown, and the log is not flooded at 4 Hz.
    /// </summary>
    public sealed class FaultTracker
    {
        private readonly int _faultThreshold;
        private readonly int _logEvery;

        /// <summary>Creates a tracker.</summary>
        /// <param name="faultThreshold">Consecutive failures before <see cref="IsFaulted"/> becomes true.</param>
        /// <param name="logEvery">After the first failure, log only every Nth consecutive failure.</param>
        public FaultTracker(int faultThreshold = 3, int logEvery = 100)
        {
            if (faultThreshold < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(faultThreshold));
            }

            if (logEvery < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(logEvery));
            }

            _faultThreshold = faultThreshold;
            _logEvery = logEvery;
        }

        /// <summary>Current run of consecutive failures.</summary>
        public int ConsecutiveFailures { get; private set; }

        /// <summary>True once failures reach the threshold.</summary>
        public bool IsFaulted => ConsecutiveFailures >= _faultThreshold;

        /// <summary>Records a failed read.</summary>
        public FaultAction RecordFailure()
        {
            ConsecutiveFailures++;
            return ConsecutiveFailures == 1 || ConsecutiveFailures % _logEvery == 0
                ? FaultAction.LogFailure
                : FaultAction.None;
        }

        /// <summary>Records a successful read.</summary>
        public FaultAction RecordSuccess()
        {
            bool wasFailing = ConsecutiveFailures > 0;
            ConsecutiveFailures = 0;
            return wasFailing ? FaultAction.LogRecovery : FaultAction.None;
        }
    }
}
