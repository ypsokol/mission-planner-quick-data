using System;

namespace QuickData.Core
{
    /// <summary>
    /// Remembers the last snapshot that carried data, so the window can keep showing those values
    /// (greyed) after the link is lost instead of clearing them.
    /// </summary>
    public sealed class LastDataHold
    {
        private DateTime _packetUtc;

        /// <summary>Last snapshot with data; null until the first one arrives.</summary>
        public TelemetrySnapshot? Last { get; private set; }

        /// <summary>Records <paramref name="s"/> if it carries data (link Ok or Stale).</summary>
        public void Observe(TelemetrySnapshot s, LinkState link, DateTime nowUtc)
        {
            if (s is null)
            {
                throw new ArgumentNullException(nameof(s));
            }

            if ((link == LinkState.Ok || link == LinkState.Stale) && s.TimeSinceLastPacket is TimeSpan age &&
                age >= TimeSpan.Zero && age <= nowUtc - DateTime.MinValue)
            {
                Last = s;
                _packetUtc = nowUtc - age;
            }
        }

        /// <summary>Time since the held data arrived; never negative (clock changes are tolerated).</summary>
        public TimeSpan Since(DateTime nowUtc)
        {
            TimeSpan t = nowUtc - _packetUtc;
            return t < TimeSpan.Zero ? TimeSpan.Zero : t;
        }
    }
}
