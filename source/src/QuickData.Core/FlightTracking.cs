using System;

namespace QuickData.Core
{
    /// <summary>
    /// Everything the window tracks between telemetry reads (current, pack, extra load, countdowns, range,
    /// GPS health), updated once per read. Logging and saving stay with the window: after each
    /// <see cref="Update"/> it reads <see cref="PackEvent"/>, <see cref="LimitReached"/> and <see cref="SaveDue"/>.
    /// </summary>
    public sealed class FlightTracking
    {
        /// <summary>
        /// Seconds the flight controller's used count must stay exactly 0 on a live link before New pack
        /// accepts it: longer than Mission Planner's 0 before its first battery message after connecting.
        /// </summary>
        public const double ZeroCountSeconds = 3.0;

        private const double ExtraSaveSeconds = 60;

        private readonly QuickDataOptions _options;
        private readonly Func<double, double, double, double, bool> _sameAccuracyColour;
        private readonly MovingAverage _currentAverage;
        private readonly FlightCurrent _flightCurrent = new FlightCurrent();
        private readonly ClosingSpeed _closing = new ClosingSpeed();
        private readonly EscCurrentTotal _escCurrent = new EscCurrentTotal();
        private readonly CurrentLimitWatch _limit = new CurrentLimitWatch();
        private readonly RangeEstimator _range = new RangeEstimator();

        // Shown time left: bad news within about 8 s, good news over about a minute.
        private readonly CountdownSmoother _timeLeft = new CountdownSmoother(8.0, 60.0, lowerIsWorse: true);
        private readonly ManualEtaTracker _eta = new ManualEtaTracker();
        private readonly GpsHealthMonitor _gpsHealth = new GpsHealthMonitor();
        private readonly AccuracyHold _accuracyHold = new AccuracyHold();
        private readonly BatteryTempTracker _temp = new BatteryTempTracker();
        private double _lastLiveCurrentA = double.NaN; // combined current of the last live sample
        private double _lastFcUsedMah = double.NaN;    // flight controller's count from the last live reading
        private DateTime? _zeroCountSince;             // live link, count exactly 0, since
        private DateTime _extraSavedAt;

        /// <param name="options">Options in effect (read on every update: menu choices apply at once).</param>
        /// <param name="sameAccuracyColour">True when two (horizontal, speed) accuracy pairs show in the same colour.</param>
        public FlightTracking(QuickDataOptions options, Func<double, double, double, double, bool> sameAccuracyColour)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _sameAccuracyColour = sameAccuracyColour;
            _currentAverage = new MovingAverage(TimeSpan.FromSeconds(options.CurrentAverageSeconds));
            Pack = new BatteryPackTracker(options.PackBaselineMah, options.PackReferenceV);
            Extra = new ExtraLoadCounter(options.PackExtraMah);
        }

        /// <summary>The battery pack's starting point and new-pack detection.</summary>
        public BatteryPackTracker Pack { get; }

        /// <summary>The extra load's own mAh count for this pack.</summary>
        public ExtraLoadCounter Extra { get; }

        /// <summary>BATT_CAPACITY as last read, mAh (a menu choice may replace it in the maths).</summary>
        public double ParamCapacityMah { get; private set; } = double.NaN;

        /// <summary>Average current for the colours (null after a link loss until new data).</summary>
        public double? AverageCurrentA => _currentAverage.Value;

        /// <summary>What the last update detected about the pack (already applied to the counts).</summary>
        public PackEvent PackEvent { get; private set; }

        /// <summary>The last update saw the battery sensor reach its 327 A MAVLink limit.</summary>
        public bool LimitReached { get; private set; }

        /// <summary>A log line when the battery temperature reading just became exactly 0 or changed sign; otherwise null.</summary>
        public string? TempNote { get; private set; }

        /// <summary>The extra-load count is due for its once-a-minute save.</summary>
        public bool SaveDue { get; private set; }

        /// <summary>True when New pack can use the flight controller's count now.</summary>
        public bool CanResetPack(DateTime nowUtc) => Pack.CanReset(_lastFcUsedMah, ZeroCountConfirmed(nowUtc));

        /// <summary>The pilot's New pack: false when there is no live used count.</summary>
        public bool ManualNewPack(DateTime nowUtc)
        {
            if (!Pack.ManualReset(_lastFcUsedMah, ZeroCountConfirmed(nowUtc)))
            {
                return false;
            }

            _timeLeft.Reset(); // a fresh pack: show its time left at once, not slowly
            Extra.NewPack();   // its own extra-load count
            return true;
        }

        /// <summary>The extra-load count was just saved: the next minute save counts from now.</summary>
        public void ExtraSaved(DateTime nowUtc) => _extraSavedAt = nowUtc;

        /// <summary>The capacity changed: show the new time left at once.</summary>
        public void RestartTimeLeft() => _timeLeft.Reset();

        private bool ZeroCountConfirmed(DateTime nowUtc) =>
            _zeroCountSince is DateTime since && (nowUtc - since).TotalSeconds >= ZeroCountSeconds;

        /// <summary>One telemetry read: updates the trackers and returns the snapshot to show.</summary>
        public TelemetrySnapshot Update(DateTime now, TelemetrySnapshot snapshot, LinkState link)
        {
            if (snapshot is null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            PackEvent = PackEvent.None;
            LimitReached = false;
            SaveDue = false;
            TempNote = null;
            GpsAlert gpsAlert = GpsAlert.None;

            // The higher of the battery current (stops at 327.67 A over MAVLink) and the ESCs' live total.
            // While stale (Mission Planner's values frozen) keep the last combined value, so a current
            // above 327 A does not fall back to the capped battery reading on the greyed screen.
            double currentA = link == LinkState.Ok
                ? TelemetryPresenter.CombinedCurrent(snapshot.CurrentA, _escCurrent.Update(now, snapshot.EscCurrentA))
                : link == LinkState.Stale && !double.IsNaN(_lastLiveCurrentA) ? _lastLiveCurrentA : snapshot.CurrentA;
            if (link == LinkState.Ok)
            {
                _lastLiveCurrentA = currentA;
                _lastFcUsedMah = snapshot.UsedMah;
                if (snapshot.UsedMah != 0)
                {
                    _zeroCountSince = null;
                }
                else if (_zeroCountSince is null || now < _zeroCountSince.Value)
                {
                    _zeroCountSince = now;
                }
                gpsAlert = _gpsHealth.Update(now, snapshot);
                if (_options.ShowBatteryTemp)
                {
                    _temp.Update(now, snapshot.BatteryTempC);
                    TempNote = _temp.Note;
                }
                else
                {
                    _temp.Pause(); // switched off in the menu: nothing shown, nothing logged
                }
                _currentAverage.Add(now, currentA);

                // A load the battery sensor does not see (watts): added to Used and to the flying average.
                Extra.Update(now, _options.ExtraLoadW, snapshot.BatteryVoltageV);
                _flightCurrent.Update(now, currentA + Extra.Amps, snapshot.Armed);
                _closing.Update(now, snapshot.DistanceToHomeM ?? double.NaN);
                PackEvent = Pack.Update(now, snapshot.UsedMah, snapshot.BatteryVoltageV, currentA, snapshot.Armed);
                if (PackEvent == PackEvent.NewPack || PackEvent == PackEvent.CounterReset)
                {
                    Extra.NewPack();  // a new pack (or a rebooted count): its own extra-load count; a resting-voltage update keeps it
                }

                if (PackEvent != PackEvent.None)
                {
                    _timeLeft.Reset(); // the used count restarted: show the new time left at once
                }

                // The battery sensor as read (not the ESC total): held at 327 A means the real current was higher.
                LimitReached = _limit.Update(now, snapshot.CurrentA);

                if (_extraSavedAt == default || now < _extraSavedAt)
                {
                    _extraSavedAt = now; // first live update (or clock went back): the next save is a minute away
                }
                else if (_options.ExtraLoadW > 0 && (now - _extraSavedAt).TotalSeconds >= ExtraSaveSeconds)
                {
                    _extraSavedAt = now;
                    SaveDue = true; // keep the extra-load count across a window or Mission Planner restart
                }
            }
            else
            {
                Extra.Pause();
                _limit.Pause();
            }

            if (link == LinkState.Ok || link == LinkState.Stale)
            {
                // This pack's share of the used charge, and the flying average for time left.
                if (link == LinkState.Stale)
                {
                    gpsAlert = _gpsHealth.Alert(now);
                }

                double packShare = Pack.PackShare(snapshot.UsedMah);
                double packUsed = double.IsNaN(packShare) ? packShare : packShare + Extra.Mah;
                double closing = link == LinkState.Ok ? _closing.Mps : double.NaN;

                // Capacity: the menu's choice, or BATT_CAPACITY. Changes only the plugin's maths.
                ParamCapacityMah = snapshot.CapacityMah;
                double capacityMah = _options.CapacityAh > 0 ? _options.CapacityAh * 1000.0 : snapshot.CapacityMah;

                // Range to the reserve (the red battery limit): live data only, held while stale.
                double rangeKm = _range.Km;
                if (link == LinkState.Ok)
                {
                    double ahToReserve = ((capacityMah * (1 - (RangeEstimator.ReservePct / 100.0))) - packUsed) / 1000.0;
                    rangeKm = _range.Update(now, snapshot.Armed, snapshot.GroundSpeedMps, snapshot.BatteryVoltageV,
                        currentA + Extra.Amps, ahToReserve, _options.BatteryCriticalV);
                }

                // Smoothed countdowns: updated only from live data; held (not counted down) while stale.
                double timeLeft = link == LinkState.Ok
                    ? _timeLeft.Update(now, TelemetryPresenter.TimeLeftSeconds(packUsed, capacityMah, _flightCurrent.AverageA))
                    : _timeLeft.Value;
                double eta = link == LinkState.Ok ? _eta.Update(now, snapshot.DistanceToHomeM ?? double.NaN, closing) : double.NaN;
                snapshot = snapshot.With(currentA, packUsed, capacityMah, _flightCurrent.AverageA, closing, gpsAlert, timeLeft, eta,
                    link == LinkState.Ok && _limit.Active, rangeKm, _temp.ValueC, _temp.ColdHeld); // one copy per update, as before
                (double h, double v) = _accuracyHold.Next(now, snapshot.Gps.HorizontalAccuracyM, snapshot.Gps.SpeedAccuracyMps, _sameAccuracyColour);
                if (!h.Equals(snapshot.Gps.HorizontalAccuracyM) || !v.Equals(snapshot.Gps.SpeedAccuracyMps))
                {
                    snapshot = snapshot.WithGps(snapshot.Gps.WithAccuracy(h, v)); // shown numbers change at most once a second
                }
            }
            else
            {
                _lastFcUsedMah = double.NaN;
                _zeroCountSince = null;
                _temp.Pause();
                _gpsHealth.ResetPosition(); // no jump is measured across a link loss
                _accuracyHold.Reset();
                _closing.Reset();
                _eta.Reset();
                _escCurrent.Reset();
                _range.Pause();
                _lastLiveCurrentA = double.NaN;
                _timeLeft.Reset();
                _currentAverage.Reset(); // never colour by data from before a link loss
            }

            return snapshot;
        }
    }
}
