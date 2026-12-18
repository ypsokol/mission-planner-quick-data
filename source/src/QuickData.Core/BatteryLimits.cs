using System;

namespace QuickData.Core
{
    /// <summary>
    /// Watches the battery sensor's current for MAVLink's ceiling. The battery current reaches
    /// Mission Planner as a 16-bit count of 10 mA, so it stops at 327.67 A: a reading held at
    /// <see cref="LimitA"/> or more means the real current was higher. <see cref="Active"/>
    /// drives the "OVER 327 A" tag. Never allocates.
    /// </summary>
    public sealed class CurrentLimitWatch
    {
        /// <summary>Readings at or above this are at the sensor's ceiling, amps.</summary>
        public const double LimitA = 327.0;

        /// <summary>How long the reading must stay at the ceiling before it counts, seconds.</summary>
        public const double TriggerSeconds = 1.0;

        /// <summary>How long the tag stays after the reading drops below the ceiling, seconds.</summary>
        public const double ClearSeconds = 5.0;

        private DateTime? _atLimitSince;
        private DateTime? _belowSince;

        /// <summary>The sensor is at its ceiling now (or was until moments ago): show the tag.</summary>
        public bool Active { get; private set; }

        /// <summary>Takes the battery sensor's current as read (not combined with the ESCs); returns true when the tag just appeared.</summary>
        public bool Update(DateTime nowUtc, double batteryA)
        {
            bool atLimit = !double.IsNaN(batteryA) && !double.IsInfinity(batteryA) && batteryA >= LimitA;
            if (atLimit)
            {
                _belowSince = null;
                if (_atLimitSince is null || nowUtc < _atLimitSince.Value)
                {
                    _atLimitSince = nowUtc;
                }

                if (!Active && (nowUtc - _atLimitSince.Value).TotalSeconds >= TriggerSeconds)
                {
                    Active = true;
                    return true;
                }

                return false;
            }

            _atLimitSince = null;
            if (Active)
            {
                if (_belowSince is null || nowUtc < _belowSince.Value)
                {
                    _belowSince = nowUtc;
                }

                if ((nowUtc - _belowSince.Value).TotalSeconds >= ClearSeconds)
                {
                    Active = false;
                    _belowSince = null;
                }
            }

            return false;
        }

        /// <summary>The tag goes (link not live, or a new pack).</summary>
        public void Pause()
        {
            Active = false;
            _atLimitSince = null;
            _belowSince = null;
        }
    }

    /// <summary>
    /// Charge drawn by a load the battery sensor does not measure (watts, e.g. a payload on its own
    /// supply line), added to Used: watts ÷ battery voltage, integrated over time while data is live.
    /// Never allocates.
    /// </summary>
    public sealed class ExtraLoadCounter
    {
        /// <summary>Longest step integrated at once; a longer gap counts only this long, seconds.</summary>
        public const double MaxStepSeconds = 1.0;

        /// <summary>Below this battery voltage the reading is not believed and nothing is added, volts.</summary>
        public const double MinVolts = 3.0;

        private DateTime? _last;

        /// <summary>Creates a counter; <paramref name="savedMah"/> restores the current pack's saved charge.</summary>
        public ExtraLoadCounter(double savedMah = 0) =>
            Mah = double.IsNaN(savedMah) || double.IsInfinity(savedMah) || savedMah < 0 ? 0 : savedMah;

        /// <summary>Charge added for the current pack, mAh.</summary>
        public double Mah { get; private set; }

        /// <summary>The extra load's current at the last update, amps (0 when off or unknown).</summary>
        public double Amps { get; private set; }

        /// <summary>Adds the charge since the last update. Call only while data is live.</summary>
        public void Update(DateTime nowUtc, double watts, double volts)
        {
            bool known = watts > 0 && !double.IsInfinity(watts) && volts >= MinVolts && !double.IsInfinity(volts);
            Amps = known ? watts / volts : 0;
            if (_last is DateTime last && nowUtc > last && known)
            {
                double dt = Math.Min(MaxStepSeconds, (nowUtc - last).TotalSeconds);
                Mah += Amps * dt * 1000.0 / 3600.0;
            }

            _last = nowUtc;
        }

        /// <summary>Data stopped: the next update starts a new step instead of counting the gap.</summary>
        public void Pause()
        {
            _last = null;
            Amps = 0;
        }

        /// <summary>A new pack: the count starts from 0.</summary>
        public void NewPack()
        {
            Mah = 0;
            _last = null;
        }
    }
}
