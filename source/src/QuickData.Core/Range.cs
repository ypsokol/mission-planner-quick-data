using System;

namespace QuickData.Core
{
    /// <summary>
    /// Range to the battery reserve, from this flight only: energy per km over the last
    /// <see cref="WindowKm"/> flown (or the flight so far, from <see cref="MinLiveKm"/>), counted only
    /// while moving. Nothing is learned or saved between flights. The shown value runs down by the
    /// distance flown (odometer) and is pulled towards each new estimate: worse fast, better slowly.
    /// </summary>
    public sealed class RangeEstimator
    {
        /// <summary>Distance over which energy per km is measured, km.</summary>
        public const double WindowKm = 0.5;

        /// <summary>Charge left at the end of the range, percent of capacity (Range only; the battery colours keep their own limits).</summary>
        public const double ReservePct = 5.0;

        /// <summary>Distance flown before a first value is shown, km.</summary>
        public const double MinLiveKm = 0.2;

        /// <summary>Ground speed from which energy and distance are counted, m/s (hovering is not).</summary>
        public const double MinMovingMps = 3.0;

        /// <summary>Time constant towards a shorter range, s.</summary>
        public const double WorseSeconds = 6.0;

        /// <summary>Time constant towards a longer range, s.</summary>
        public const double BetterSeconds = 30.0;

        /// <summary>How long the shown value is held through invalid readings, s.</summary>
        public const double HoldSeconds = 3.0;

        private const double StepKm = 0.01;      // a sample every 10 m flown
        private const int Capacity = 160;        // > WindowKm / StepKm; fixed: never grows
        private const double MaxStepSeconds = 1; // a longer gap counts only this long

        private readonly double[] _km = new double[Capacity];
        private readonly double[] _wh = new double[Capacity];
        private readonly CountdownSmoother _shown = new CountdownSmoother(WorseSeconds, BetterSeconds, lowerIsWorse: true);
        private int _start;
        private int _count;
        private double _flightKm;
        private double _flightWh;
        private DateTime? _last;
        private DateTime? _lastValid;

        /// <summary>Energy per km in use, Wh/km (NaN until known).</summary>
        public double WhPerKm { get; private set; } = double.NaN;

        /// <summary>Shown range, km (NaN when unknown).</summary>
        public double Km => _shown.Value;

        /// <summary>Distance counted this flight (moving only), km.</summary>
        public double FlightKm => _flightKm;

        /// <summary>Link lost: the next update starts a new time step (no distance across the gap).</summary>
        public void Pause() => _last = null;

        /// <summary>One live update. Returns the shown range, km, or NaN.</summary>
        public double Update(DateTime nowUtc, bool? armed, double groundMps, double volts, double amps, double ahToReserve, double criticalVolts)
        {
            if (armed != true)
            {
                EndFlight();
                return double.NaN;
            }

            double dt = 0;
            if (_last is DateTime last && nowUtc > last)
            {
                dt = Math.Min(MaxStepSeconds, (nowUtc - last).TotalSeconds);
            }

            _last = nowUtc;
            bool speedKnown = Finite(groundMps) && groundMps >= 0;
            double flownKm = speedKnown ? groundMps * dt / 1000.0 : 0;
            if (speedKnown && groundMps >= MinMovingMps && Finite(volts) && Finite(amps) && volts > 0)
            {
                _flightKm += flownKm;
                _flightWh += Math.Max(0, volts * amps) * dt / 3600.0;
                if (_count == 0 || _flightKm - _km[(_start + _count - 1) % Capacity] >= StepKm)
                {
                    Push(_flightKm, _flightWh);
                }
            }

            WhPerKm = EnergyPerKm();
            double raw = double.NaN;
            if (Finite(WhPerKm) && WhPerKm > 0 && Finite(ahToReserve) && Finite(volts) && volts > 0)
            {
                double meanVolts = Finite(criticalVolts) && criticalVolts > 0 && volts > criticalVolts ? (volts + criticalVolts) / 2 : volts;
                raw = Math.Max(0, ahToReserve) * meanVolts / WhPerKm;
            }

            if (Finite(raw))
            {
                _lastValid = nowUtc;
                return _shown.Update(nowUtc, raw, flownKm);
            }

            // An invalid reading: hold the shown value briefly instead of blanking and re-snapping.
            if (_lastValid is DateTime valid && (nowUtc - valid).TotalSeconds <= HoldSeconds && nowUtc >= valid)
            {
                return _shown.Value;
            }

            _shown.Reset();
            return double.NaN;
        }

        private double EnergyPerKm()
        {
            if (_count == 0)
            {
                return double.NaN;
            }

            // the oldest sample still within the window, or the flight's start
            double fromKm = 0, fromWh = 0;
            for (int i = _count - 1; i >= 0; i--)
            {
                int k = (_start + i) % Capacity;
                if (_flightKm - _km[k] >= WindowKm)
                {
                    fromKm = _km[k];
                    fromWh = _wh[k];
                    break;
                }
            }

            double span = _flightKm - fromKm;
            double live = span >= MinLiveKm ? (_flightWh - fromWh) / span : double.NaN;
            return Finite(live) && live > 0 ? live : double.NaN;
        }

        private void EndFlight()
        {
            _flightKm = 0;
            _flightWh = 0;
            _start = 0;
            _count = 0;
            _last = null;
            _lastValid = null;
            WhPerKm = double.NaN;
            _shown.Reset();
        }

        private void Push(double km, double wh)
        {
            if (_count == Capacity)
            {
                _start = (_start + 1) % Capacity;
                _count--;
            }

            int k = (_start + _count) % Capacity;
            _km[k] = km;
            _wh[k] = wh;
            _count++;
        }

        private static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
