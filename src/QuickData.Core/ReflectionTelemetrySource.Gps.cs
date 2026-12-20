// Mission Planner reader: GPS health from the sensor bits and Mission Planner's message list.
using System;
using System.Collections;

namespace QuickData.Core
{
    public partial class ReflectionTelemetrySource
    {
        /// <summary>MAV_SYS_STATUS_SENSOR_GPS.</summary>
        private const uint GpsSensorBit = 32;

        /// <summary>Messages checked per read at most (the list holds up to 1000).</summary>
        internal const int MaxMessagesPerRead = 50;

        private object? _messageList;

        private DateTime _messageSeen = DateTime.MinValue; // newest message time already handled
        private int _messageSeenAtNewest;                  // how many messages with exactly that time were handled
        private int _messageCount = -1;                    // list count at the last consistent read
        private (DateTime, string) _messageLast;           // last entry at the last consistent read
        private readonly GpsMessage[] _messageKinds = new GpsMessage[MaxMessagesPerRead]; // reused: no allocation per read

        /// <summary>
        /// ArduPilot's GPS health flag from the sensor status Mission Planner keeps (as Mission
        /// Planner's own HUD reads it): false only when the GPS is present, enabled and not healthy;
        /// null when the status has not been received or the GPS is not present / enabled.
        /// </summary>
        private bool? GpsHealthy(Type csType, object cs)
        {
            object? health = Optional(csType, cs, "sensors_health");
            if (health is null || (Optional(health.GetType(), health, "seen") is bool seen && !seen))
            {
                return null;
            }

            uint? h = SensorBits(health);
            uint? present = SensorBits(Optional(csType, cs, "sensors_present"));
            uint? enabled = SensorBits(Optional(csType, cs, "sensors_enabled"));
            if (h is null || (present is uint p && (p & GpsSensorBit) == 0) || (enabled is uint e && (e & GpsSensorBit) == 0))
            {
                return null;
            }

            return (h.Value & GpsSensorBit) != 0;
        }

        private uint? SensorBits(object? sensors)
        {
            if (sensors is null)
            {
                return null;
            }

            object? v = Optional(sensors.GetType(), sensors, "Value");
            return v switch
            {
                uint u => u,
                int i => unchecked((uint)i),
                _ => null,
            };
        }

        /// <summary>
        /// The newest GPS glitch message added since the previous read. Mission Planner's message
        /// list is written by its link thread while this reads it, so the read is defensive: only
        /// Count and the indexer, newest first, at most <see cref="MaxMessagesPerRead"/> entries.
        /// A read during which the list changed (count or last entry different afterwards, an
        /// entry not filled in yet) is discarded and repeated on the next refresh; the state is
        /// only updated from a consistent read. Messages share a timestamp when they arrive in
        /// one burst, so besides the newest time handled, the number of messages handled at that
        /// exact time is kept: a later message with the same time is still new. Messages that were
        /// already there when the list was first seen (or a new vehicle's) are not acted on.
        /// </summary>
        private GpsMessage NewGpsMessage(Type csType, object cs)
        {
            if (!(Optional(csType, cs, "messages") is IList list))
            {
                _messageList = null;
                return GpsMessage.None;
            }

            try
            {
                int count = list.Count;
                if (count <= 0)
                {
                    return GpsMessage.None;
                }

                if (!(list[count - 1] is ValueTuple<DateTime, string> last) || last.Item2 is null)
                {
                    return GpsMessage.None; // being written right now: next time
                }

                bool firstSeen = !ReferenceEquals(list, _messageList);
                if (!firstSeen && count == _messageCount && last == _messageLast)
                {
                    return GpsMessage.None; // nothing added since the last read (the usual case)
                }

                // Walk back over the entries newer than, then equal to, the time already handled.
                int newer = 0;
                int same = 0;
                int sameAtLast = 0; // entries sharing the newest entry's time
                int visited = 0;    // entries classified into _messageKinds, newest first
                for (int i = count - 1, n = 0; i >= 0 && n < MaxMessagesPerRead; i--, n++)
                {
                    if (!(list[i] is ValueTuple<DateTime, string> entry) || entry.Item2 is null)
                    {
                        return GpsMessage.None; // inconsistent: next time
                    }

                    if (entry.Item1 == last.Item1)
                    {
                        sameAtLast++;
                    }

                    if (firstSeen || entry.Item1 < _messageSeen)
                    {
                        if (entry.Item1 != last.Item1)
                        {
                            break;
                        }

                        continue; // only counting the newest time's group
                    }

                    if (entry.Item1 > _messageSeen)
                    {
                        newer++;
                    }
                    else
                    {
                        same++;
                    }

                    _messageKinds[visited++] = GpsMessages.Classify(entry.Item2);
                }

                // Consistent read? (Nothing removed or added meanwhile.)
                if (list.Count != count || !(list[count - 1] is ValueTuple<DateTime, string> check) || check != last)
                {
                    return GpsMessage.None;
                }

                _messageCount = count;
                _messageLast = last;
                if (firstSeen || last.Item1 < _messageSeen)
                {
                    // New list (new vehicle), or Mission Planner's clock went back (time change):
                    // what is there now counts as handled.
                    _messageList = list;
                    _messageSeen = last.Item1;
                    _messageSeenAtNewest = sameAtLast;
                    return GpsMessage.None;
                }

                // The fresh entries are the newest ones: all newer than the handled time, plus those
                // at that time beyond the number already handled.
                int fresh = Math.Min(visited, newer + Math.Max(0, same - _messageSeenAtNewest));
                GpsMessage found = GpsMessage.None;
                for (int n = 0; n < fresh; n++)
                {
                    if (_messageKinds[n] != GpsMessage.None)
                    {
                        found = _messageKinds[n]; // newest first: the first relevant one is the current state
                        break;
                    }
                }

                _messageSeen = last.Item1;
                _messageSeenAtNewest = sameAtLast;
                return found;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IndexOutOfRangeException || ex is NullReferenceException)
            {
                // changed while being read (an entry removed at the front): try again next time
                return GpsMessage.None;
            }
        }
    }
}
