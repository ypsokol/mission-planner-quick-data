using System;

namespace QuickData.Core
{
    /// <summary>"Condition true since" marks used by the trackers.</summary>
    internal static class Since
    {
        /// <summary>
        /// Starts <paramref name="since"/> at <paramref name="nowUtc"/> if it is not running, or again if the
        /// clock went back, and returns how long it has run, seconds. Clear the mark (null) when the condition ends.
        /// </summary>
        public static double Seconds(ref DateTime? since, DateTime nowUtc)
        {
            if (since is null || nowUtc < since.Value)
            {
                since = nowUtc;
            }

            return (nowUtc - since.Value).TotalSeconds;
        }
    }
}
