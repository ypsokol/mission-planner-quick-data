using System;

namespace QuickData.Core
{
    /// <summary>A GPS-related text message from the vehicle.</summary>
    public enum GpsMessage
    {
        /// <summary>No relevant message.</summary>
        None,

        /// <summary>ArduPilot reported a GPS glitch ("GPS Glitch or Compass error").</summary>
        Glitch,

        /// <summary>ArduPilot reported the glitch cleared ("Glitch cleared").</summary>
        GlitchCleared,
    }

    /// <summary>What the GPS health line warns about, besides the accuracy colour.</summary>
    public enum GpsAlertKind
    {
        /// <summary>Nothing.</summary>
        None,

        /// <summary>A glitch reported by ArduPilot is active (or cleared less than 10 s ago).</summary>
        Glitch,

        /// <summary>The position jumped further than the speed allows (shown 10 s).</summary>
        Jump,
    }

    /// <summary>The alert the GPS health line shows; immutable.</summary>
    public readonly struct GpsAlert : IEquatable<GpsAlert>
    {
        /// <summary>Creates an alert.</summary>
        public GpsAlert(GpsAlertKind kind, double jumpM = double.NaN)
        {
            Kind = kind;
            JumpM = kind == GpsAlertKind.Jump ? jumpM : double.NaN;
        }

        /// <summary>No alert.</summary>
        public static GpsAlert None => default;

        /// <summary>The kind of alert.</summary>
        public GpsAlertKind Kind { get; }

        /// <summary>Size of the jump, metres (only for <see cref="GpsAlertKind.Jump"/>).</summary>
        public double JumpM { get; }

        /// <inheritdoc />
        public bool Equals(GpsAlert other) =>
            Kind == other.Kind && (JumpM.Equals(other.JumpM) || (double.IsNaN(JumpM) && double.IsNaN(other.JumpM)));

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is GpsAlert a && Equals(a);

        /// <inheritdoc />
        public override int GetHashCode() => ((int)Kind * 397) ^ (double.IsNaN(JumpM) ? 0 : JumpM.GetHashCode());

        /// <summary>Equality.</summary>
        public static bool operator ==(GpsAlert left, GpsAlert right) => left.Equals(right);

        /// <summary>Inequality.</summary>
        public static bool operator !=(GpsAlert left, GpsAlert right) => !left.Equals(right);
    }

    /// <summary>
    /// GPS quality values as Mission Planner holds them; immutable. NaN / null where unknown.
    /// </summary>
    public sealed class GpsQuality
    {
        /// <summary>Unknown everything.</summary>
        public static GpsQuality Unknown { get; } = new GpsQuality(double.NaN, double.NaN, double.NaN, double.NaN, null, GpsMessage.None);

        /// <summary>Creates a copy of the GPS quality values.</summary>
        /// <param name="latitudeDeg">Latitude, degrees; NaN when there is no position.</param>
        /// <param name="longitudeDeg">Longitude, degrees; NaN when there is no position.</param>
        /// <param name="horizontalAccuracyM">The receiver's own horizontal error estimate, metres; values of 0 or less mean unknown.</param>
        /// <param name="speedAccuracyMps">The receiver's own speed error estimate, m/s; values of 0 or less mean unknown.</param>
        /// <param name="healthy">ArduPilot's GPS health flag; null when not reported.</param>
        /// <param name="message">The newest GPS-related text message since the previous read.</param>
        public GpsQuality(double latitudeDeg, double longitudeDeg, double horizontalAccuracyM, double speedAccuracyMps, bool? healthy, GpsMessage message)
        {
            LatitudeDeg = latitudeDeg;
            LongitudeDeg = longitudeDeg;
            HorizontalAccuracyM = Positive(horizontalAccuracyM);
            SpeedAccuracyMps = Positive(speedAccuracyMps);
            Healthy = healthy;
            Message = message;
        }

        /// <summary>Latitude, degrees; NaN when there is no position.</summary>
        public double LatitudeDeg { get; }

        /// <summary>Longitude, degrees; NaN when there is no position.</summary>
        public double LongitudeDeg { get; }

        /// <summary>Horizontal accuracy the receiver reports, metres; NaN when unknown.</summary>
        public double HorizontalAccuracyM { get; }

        /// <summary>Speed accuracy the receiver reports, m/s; NaN when unknown.</summary>
        public double SpeedAccuracyMps { get; }

        /// <summary>ArduPilot's GPS health flag; null when not reported.</summary>
        public bool? Healthy { get; }

        /// <summary>The newest GPS-related text message since the previous read.</summary>
        public GpsMessage Message { get; }

        /// <summary>True when both coordinates are finite numbers.</summary>
        public bool PositionKnown => IsFinite(LatitudeDeg) && IsFinite(LongitudeDeg);

        /// <summary>True when the coordinates are numbers but outside ±90° / ±180°: not a real position.</summary>
        public bool PositionOutOfRange => PositionKnown && (Math.Abs(LatitudeDeg) > 90 || Math.Abs(LongitudeDeg) > 180);

        /// <summary>True when the position is known and within range.</summary>
        public bool PositionValid => PositionKnown && !PositionOutOfRange;

        /// <summary>A copy with other accuracy values (everything else unchanged).</summary>
        public GpsQuality WithAccuracy(double horizontalAccuracyM, double speedAccuracyMps) =>
            new GpsQuality(LatitudeDeg, LongitudeDeg, horizontalAccuracyM, speedAccuracyMps, Healthy, Message);

        private static double Positive(double v) => IsFinite(v) && v > 0 ? v : double.NaN;

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }

    /// <summary>Recognises ArduPilot's GPS glitch messages.</summary>
    public static class GpsMessages
    {
        /// <summary>
        /// Classifies one text message. ArduCopter sends "GPS Glitch or Compass error" and
        /// "Glitch cleared"; older versions "GPS Glitch" and "GPS Glitch cleared".
        /// </summary>
        public static GpsMessage Classify(string? text)
        {
            if (string.IsNullOrEmpty(text) || text!.IndexOf("glitch", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return GpsMessage.None;
            }

            if (text.IndexOf("glitch cleared", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GpsMessage.GlitchCleared;
            }

            if (text.IndexOf("prearm", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return GpsMessage.None; // "PreArm: GPS glitching" on the ground is a pre-arm report, not a flight event
            }

            return text.IndexOf("gps glitch", StringComparison.OrdinalIgnoreCase) >= 0 ? GpsMessage.Glitch : GpsMessage.None;
        }
    }

    /// <summary>
    /// Holds the shown GPS accuracy numbers for a second: the receiver reports a slightly
    /// different value with nearly every packet, which nobody can read at 10 Hz and which would
    /// repaint the line every frame. A change of colour (crossing a threshold) or to/from
    /// "unknown" is shown at once. Fixed memory, no allocation.
    /// </summary>
    public sealed class AccuracyHold
    {
        /// <summary>The shown numbers change at most this often, seconds.</summary>
        public const double IntervalSeconds = 1;

        private double _h = double.NaN;
        private double _v = double.NaN;
        private DateTime _shownAt = DateTime.MinValue;
        private bool _hasShown;

        /// <summary>
        /// The accuracy to show now. <paramref name="sameColour"/> tells whether the new values
        /// would be shown in the same colour as the ones on screen.
        /// </summary>
        public (double H, double V) Next(DateTime nowUtc, double h, double v, Func<double, double, double, double, bool> sameColour)
        {
            if (sameColour is null)
            {
                throw new ArgumentNullException(nameof(sameColour));
            }

            bool due = !_hasShown || nowUtc < _shownAt || (nowUtc - _shownAt).TotalSeconds >= IntervalSeconds;
            bool knownChanged = double.IsNaN(h) != double.IsNaN(_h) || double.IsNaN(v) != double.IsNaN(_v);
            if (due || knownChanged || !sameColour(_h, _v, h, v))
            {
                _h = h;
                _v = v;
                _shownAt = nowUtc;
                _hasShown = true;
            }

            return (_h, _v);
        }

        /// <summary>Forgets the shown values (link lost): the next reading is shown at once.</summary>
        public void Reset() => _hasShown = false;
    }

    /// <summary>
    /// Keeps the GPS alert across updates: a glitch stays until ArduPilot says it cleared (then
    /// 10 s more, at most 2 min without a "cleared"); a position jump is shown 10 s. A jump is a
    /// move between two consecutive position updates at most 2 s apart that is longer than
    /// 1.5 × the speed × the time between them + 3 × the reported accuracy + 10 m. The time is
    /// measured between the updates themselves (when each position first appeared), not between
    /// window refreshes, so a slow position stream or a short radio pause is not a jump.
    /// Fixed memory, no allocation.
    /// </summary>
    public sealed class GpsHealthMonitor
    {
        /// <summary>How long an alert stays after it ends, seconds.</summary>
        public const double HoldSeconds = 10;

        /// <summary>A glitch without a "cleared" message ends after this many seconds.</summary>
        public const double GlitchExpireSeconds = 120;

        /// <summary>Readings further apart than this are not compared for a jump, seconds.</summary>
        public const double MaxGapSeconds = 2;

        /// <summary>Fixed allowance for a jump, metres.</summary>
        public const double JumpMarginM = 10;

        private const double EarthRadiusM = 6371000;

        private bool _glitch;
        private DateTime _glitchSince;
        private DateTime _glitchHoldUntil = DateTime.MinValue;
        private DateTime _jumpUntil = DateTime.MinValue;
        private double _jumpM = double.NaN;
        private bool _hasLast;
        private DateTime _lastTime;
        private double _lastLat;
        private double _lastLng;
        private double _lastSpeed;

        /// <summary>Processes one live reading and returns the alert to show.</summary>
        public GpsAlert Update(DateTime nowUtc, TelemetrySnapshot snapshot)
        {
            if (snapshot is null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (_hasLast && nowUtc < _lastTime)
            {
                // clock went back: nothing measured against the old clock is valid
                _hasLast = false;
                _glitchHoldUntil = DateTime.MinValue;
                _jumpUntil = DateTime.MinValue;
                _glitchSince = nowUtc;
            }

            GpsQuality gps = snapshot.Gps;
            switch (gps.Message)
            {
                case GpsMessage.Glitch:
                    _glitch = true;
                    _glitchSince = nowUtc;
                    break;
                case GpsMessage.GlitchCleared when _glitch:
                    _glitch = false;
                    _glitchHoldUntil = nowUtc.AddSeconds(HoldSeconds);
                    break;
            }

            if (_glitch && (nowUtc - _glitchSince).TotalSeconds > GlitchExpireSeconds)
            {
                _glitch = false; // the "cleared" message was missed
            }

            CheckJump(nowUtc, snapshot, gps);
            return Alert(nowUtc);
        }

        /// <summary>Forgets the last position (after a link loss no jump is measured across the gap).</summary>
        public void ResetPosition() => _hasLast = false;

        /// <summary>The alert at the given time.</summary>
        public GpsAlert Alert(DateTime nowUtc)
        {
            if (_glitch || nowUtc < _glitchHoldUntil)
            {
                return new GpsAlert(GpsAlertKind.Glitch);
            }

            return nowUtc < _jumpUntil ? new GpsAlert(GpsAlertKind.Jump, _jumpM) : GpsAlert.None;
        }

        private void CheckJump(DateTime nowUtc, TelemetrySnapshot snapshot, GpsQuality gps)
        {
            double speed = snapshot.GroundSpeedMps;
            if (!gps.PositionValid || snapshot.GpsBelow3D || double.IsNaN(speed) || double.IsInfinity(speed) || speed < 0)
            {
                _hasLast = false;
                return;
            }

            // Mission Planner updates the position only as often as the telemetry stream sends it
            // (1–10 Hz), while this runs at the window's refresh rate. So a move is measured from
            // the moment the previous position first appeared, not from the previous refresh: an
            // unchanged position keeps its time (and the highest speed seen meanwhile counts).
            if (_hasLast && gps.LatitudeDeg.Equals(_lastLat) && gps.LongitudeDeg.Equals(_lastLng))
            {
                _lastSpeed = Math.Max(_lastSpeed, speed);
                return;
            }

            if (_hasLast)
            {
                double dt = (nowUtc - _lastTime).TotalSeconds;
                if (dt > 0 && dt <= MaxGapSeconds)
                {
                    double moved = DistanceM(_lastLat, _lastLng, gps.LatitudeDeg, gps.LongitudeDeg);
                    double accuracy = double.IsNaN(gps.HorizontalAccuracyM) ? 0 : gps.HorizontalAccuracyM;
                    double allowed = (1.5 * Math.Max(speed, _lastSpeed) * dt) + (3 * accuracy) + JumpMarginM;
                    if (moved > allowed)
                    {
                        _jumpM = moved;
                        _jumpUntil = nowUtc.AddSeconds(HoldSeconds);
                    }
                }

                // dt above MaxGapSeconds: the position stream paused (radio hiccup, GPS lost);
                // where it resumes cannot be judged, so it only becomes the new reference.
            }

            _hasLast = true;
            _lastTime = nowUtc;
            _lastLat = gps.LatitudeDeg;
            _lastLng = gps.LongitudeDeg;
            _lastSpeed = speed;
        }

        /// <summary>Distance between two positions, metres (equirectangular; exact enough for metres-to-kilometres steps).</summary>
        public static double DistanceM(double lat1, double lng1, double lat2, double lng2)
        {
            double dLng = lng2 - lng1;
            if (dLng > 180) dLng -= 360;
            else if (dLng < -180) dLng += 360; // across the date line

            double meanLat = (lat1 + lat2) / 2 * Math.PI / 180;
            double x = dLng * Math.PI / 180 * Math.Cos(meanLat);
            double y = (lat2 - lat1) * Math.PI / 180;
            return Math.Sqrt((x * x) + (y * y)) * EarthRadiusM;
        }
    }
}
