using System;

namespace QuickData.Core
{
    /// <summary>
    /// Immutable, unit-normalised copy of the vehicle values the window shows.
    /// All values are SI (metres, metres per second, volts, amps) regardless of
    /// the display units configured in Mission Planner.
    /// </summary>
    public sealed class TelemetrySnapshot
    {
        /// <summary>Creates a snapshot.</summary>
        public TelemetrySnapshot(
            bool portOpen,
            TimeSpan? timeSinceLastPacket,
            double altitudeM,
            double groundSpeedMps,
            double? distanceToHomeM,
            double batteryVoltageV,
            double currentA,
            string? mode,
            string? portName,
            int baudRate,
            double climbRateMps = double.NaN,
            double usedMah = double.NaN,
            double capacityMah = double.NaN,
            bool? armed = null,
            double gpsFix = double.NaN,
            VehicleParams? vehicleParams = null,
            double flightCurrentA = double.NaN,
            double closingSpeedMps = double.NaN,
            GpsQuality? gps = null,
            GpsAlert gpsAlert = default,
            double? timeLeftS = null,
            double? manualEtaS = null,
            double escCurrentA = double.NaN,
            bool currentAtLimit = false,
            double? rangeKm = null,
            double batteryTempC = double.NaN,
            bool tempColdHeld = false)
        {
            BatteryTempC = batteryTempC;
            TempColdHeld = tempColdHeld;
            RangeKm = rangeKm;
            EscCurrentA = escCurrentA;
            CurrentAtLimit = currentAtLimit;
            TimeLeftS = timeLeftS;
            ManualEtaS = manualEtaS;
            Gps = gps ?? GpsQuality.Unknown;
            GpsAlert = gpsAlert;
            ClosingSpeedMps = closingSpeedMps;
            UsedMah = usedMah;
            Params = vehicleParams ?? VehicleParams.Unknown;
            CapacityMah = !double.IsNaN(capacityMah) ? capacityMah : Params.CapacityMah;
            Armed = armed;
            GpsFix = gpsFix;
            FlightCurrentA = flightCurrentA;
            PortOpen = portOpen;
            TimeSinceLastPacket = timeSinceLastPacket;
            AltitudeM = altitudeM;
            GroundSpeedMps = groundSpeedMps;
            DistanceToHomeM = distanceToHomeM;
            BatteryVoltageV = batteryVoltageV;
            CurrentA = currentA;
            Mode = mode;
            PortName = portName;
            BaudRate = baudRate;
            ClimbRateMps = climbRateMps;
        }

        /// <summary>True when a vehicle is selected and has sent a packet recently (false in <see cref="Disconnected"/>); the link object itself is never queried.</summary>
        public bool PortOpen { get; }

        /// <summary>Age of the last valid MAVLink packet; null when none has been received.</summary>
        public TimeSpan? TimeSinceLastPacket { get; }

        /// <summary>Altitude relative to home, metres.</summary>
        public double AltitudeM { get; }

        /// <summary>Ground speed, metres per second.</summary>
        public double GroundSpeedMps { get; }

        /// <summary>Vertical speed (climb rate), metres per second, positive up; NaN when unknown.</summary>
        public double ClimbRateMps { get; }

        /// <summary>Distance to home, metres; null when position or home is unknown.</summary>
        public double? DistanceToHomeM { get; }

        /// <summary>Battery temperature, °C, as Mission Planner holds it; NaN when unknown. After the window's tracking: NaN also for a 0 that may only mean "no sensor".</summary>
        public double BatteryTempC { get; }

        /// <summary>True when the temperature has read exactly 0 long enough to mean "0 °C or colder" (see <see cref="BatteryTempTracker"/>).</summary>
        public bool TempColdHeld { get; }

        /// <summary>Battery voltage, volts (0 when no battery monitor is configured).</summary>
        public double BatteryVoltageV { get; }

        /// <summary>
        /// Current to show, amps: the battery monitor's current as read, or (once the window has
        /// combined them) the higher of it and the ESCs' total, see <see cref="TelemetryPresenter.CombinedCurrent"/>.
        /// </summary>
        public double CurrentA { get; }

        /// <summary>Sum of the ESCs' telemetry currents as read, amps; NaN when no ESC reports a current.</summary>
        public double EscCurrentA { get; }

        /// <summary>Range left to show (see <see cref="RangeEstimator"/>), km; NaN when not known; null when not worked out.</summary>
        public double? RangeKm { get; }

        /// <summary>The battery sensor is at its 327 A ceiling now (see <see cref="CurrentLimitWatch"/>): the "OVER 327 A" tag.</summary>
        public bool CurrentAtLimit { get; }

        /// <summary>
        /// Charge used, mAh. As read: the flight controller's count since boot. After
        /// <see cref="With"/>: the count for the pack now fitted. NaN when unknown.
        /// </summary>
        public double UsedMah { get; }

        /// <summary>Battery capacity from the vehicle's parameter list (BATT_CAPACITY), mAh; NaN when unknown.</summary>
        public double CapacityMah { get; }

        /// <summary>Armed state; null when unknown.</summary>
        public bool? Armed { get; }

        /// <summary>GPS fix type as Mission Planner reports it (0 no GPS, 1 no fix, 2 2D, 3 3D, 4 DGPS, 5 RTK float, 6 RTK fixed); NaN when unknown.</summary>
        public double GpsFix { get; }

        /// <summary>The vehicle parameters the window uses (only BATT_CAPACITY, see <see cref="VehicleParams.Names"/>).</summary>
        public VehicleParams Params { get; }

        /// <summary>Average current while flying (see <see cref="FlightCurrent"/>), amps; NaN when not available.</summary>
        public double FlightCurrentA { get; }

        /// <summary>Speed of closing on home (see <see cref="ClosingSpeed"/>), m/s; NaN when not known.</summary>
        public double ClosingSpeedMps { get; }

        /// <summary>
        /// Time left to show (smoothed, see <see cref="CountdownSmoother"/>), seconds; NaN when not known;
        /// null to work it out from the used charge and the flying average current.
        /// </summary>
        public double? TimeLeftS { get; }

        /// <summary>
        /// Manual ETA to show (smoothed, see <see cref="ManualEtaTracker"/>), seconds; NaN when not
        /// heading home; null to work it out from the distance and the closing speed.
        /// </summary>
        public double? ManualEtaS { get; }

        /// <summary>GPS quality values (accuracy, health flag, glitch message, coordinates).</summary>
        public GpsQuality Gps { get; }

        /// <summary>The GPS alert worked out over time (see <see cref="GpsHealthMonitor"/>).</summary>
        public GpsAlert GpsAlert { get; }

        /// <summary>True when the GPS is known to have less than a 3D fix (position frozen in Mission Planner).</summary>
        public bool GpsBelow3D => Numbers.IsFinite(GpsFix) && GpsFix < 2.5;

        /// <summary>
        /// True when the position should not be trusted: less than a 3D fix, or coordinates outside
        /// ±90° / ±180°. Distance and Manual ETA are then still shown, but grey.
        /// </summary>
        public bool PositionUntrusted => GpsBelow3D || Gps.PositionOutOfRange;

        /// <summary>
        /// The window's one copy per update: the current to show (battery and ESCs combined), the pack's used
        /// charge, the capacity in use (a menu choice may replace BATT_CAPACITY), the flying average current,
        /// the closing speed, the GPS alert, the smoothed time left and Manual ETA, the "OVER 327 A" tag flag
        /// (see <see cref="CurrentLimitWatch"/>) and the range to show.
        /// </summary>
        public TelemetrySnapshot With(double currentA, double usedMah, double capacityMah, double flightCurrentA, double closingSpeedMps, GpsAlert gpsAlert,
            double? timeLeftS, double? manualEtaS, bool currentAtLimit, double? rangeKm, double batteryTempC = double.NaN, bool tempColdHeld = false) =>
            new TelemetrySnapshot(PortOpen, TimeSinceLastPacket, AltitudeM, GroundSpeedMps, DistanceToHomeM,
                BatteryVoltageV, currentA, Mode, PortName, BaudRate, ClimbRateMps, usedMah, capacityMah, Armed,
                GpsFix, Params, flightCurrentA, closingSpeedMps, Gps, gpsAlert, timeLeftS, manualEtaS, EscCurrentA, currentAtLimit, rangeKm, batteryTempC, tempColdHeld);

        /// <summary>A copy with other GPS quality values (everything else unchanged).</summary>
        public TelemetrySnapshot WithGps(GpsQuality gps) =>
            new TelemetrySnapshot(PortOpen, TimeSinceLastPacket, AltitudeM, GroundSpeedMps, DistanceToHomeM,
                BatteryVoltageV, CurrentA, Mode, PortName, BaudRate, ClimbRateMps, UsedMah, CapacityMah, Armed,
                GpsFix, Params, FlightCurrentA, ClosingSpeedMps, gps, GpsAlert, TimeLeftS, ManualEtaS, EscCurrentA, CurrentAtLimit, RangeKm, BatteryTempC, TempColdHeld);

        /// <summary>Flight mode name as reported by Mission Planner.</summary>
        public string? Mode { get; }

        /// <summary>Footer text naming the vehicle, for example "SYSID 1" (the link object is never queried).</summary>
        public string? PortName { get; }

        /// <summary>Baud rate; 0 or less when not applicable (the reader never sets it: the link object is never queried).</summary>
        public int BaudRate { get; }

        /// <summary>A snapshot representing "no vehicle connected".</summary>
        public static TelemetrySnapshot Disconnected { get; } =
            new TelemetrySnapshot(false, null, double.NaN, double.NaN, null, double.NaN, double.NaN, null, null, 0);
    }

    /// <summary>Supplies telemetry snapshots. Implemented over Mission Planner in the plugin, faked in tests.</summary>
    public interface ITelemetrySource
    {
        /// <summary>Reads the current values. May throw; callers must guard.</summary>
        TelemetrySnapshot Read();
    }

    /// <summary>
    /// Decides whether a vehicle counts as connected purely from the age of its last valid
    /// packet, so the plugin never has to query the telemetry link object (on a TCP link,
    /// Mission Planner's IsOpen getter can start a reconnect attempt).
    /// </summary>
    public static class PacketAgeLink
    {
        /// <summary>After this long without any packet the vehicle is shown as not connected.</summary>
        public const double DisconnectedAfterSeconds = 30.0;

        /// <summary>
        /// Age of the last packet, or null if the timestamp is unset (year before 2000).
        /// A timestamp in the future (clock change) counts as age zero.
        /// </summary>
        public static TimeSpan? Age(DateTime lastPacketUtc, DateTime nowUtc)
        {
            if (lastPacketUtc.Year < 2000)
            {
                return null;
            }

            TimeSpan age = nowUtc - lastPacketUtc;
            return age < TimeSpan.Zero ? TimeSpan.Zero : age;
        }

        /// <summary>True while packets have arrived within <see cref="DisconnectedAfterSeconds"/>.</summary>
        public static bool IsConnected(TimeSpan? age) =>
            age.HasValue && age.Value.TotalSeconds <= DisconnectedAfterSeconds;
    }

    /// <summary>Converts Mission Planner display-unit values back to SI.</summary>
    public static class UnitNormaliser
    {
        /// <summary>
        /// Mission Planner multiplies some values by a user-selected unit multiplier
        /// (for example 3.28 for feet). Divides that back out; a missing or invalid
        /// multiplier is treated as 1.
        /// </summary>
        public static double ToSi(double displayValue, double multiplier)
        {
            if (!Numbers.IsFinite(multiplier) || Math.Abs(multiplier) < 1e-9)
            {
                return displayValue;
            }

            return displayValue / multiplier;
        }
    }
}
