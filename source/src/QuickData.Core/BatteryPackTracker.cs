using System;

namespace QuickData.Core
{
    /// <summary>What <see cref="BatteryPackTracker.Update"/> did on this sample.</summary>
    public enum PackEvent
    {
        /// <summary>Nothing worth saving.</summary>
        None,
        /// <summary>The resting-voltage reference changed enough to be worth saving.</summary>
        ReferenceChanged,
        /// <summary>A new pack was detected: the used count restarts here.</summary>
        NewPack,
        /// <summary>The flight controller's count went back (reboot): the used count follows it from 0.</summary>
        CounterReset,
        /// <summary>The pilot marked a new pack by hand: the used count restarts here.</summary>
        ManualReset,
    }

    /// <summary>
    /// Works out the charge used from the pack now fitted, although the flight controller counts
    /// from boot and its battery is hot-swapped without a reboot. Nothing is sent to the vehicle:
    /// the tracker keeps its own starting point.
    ///
    /// A new pack is recognised from the resting voltage: while disarmed and drawing little
    /// current, the voltage stays at least <see cref="SwapRiseV"/> above the lowest resting
    /// voltage seen for <see cref="ConfirmSeconds"/>. Swapping parallel packs one at a time
    /// raises the voltage in steps; each step restarts the count, which is harmless at rest.
    /// Voltage recovering after landing (about 1–2 V) stays below the threshold, and under load
    /// nothing is compared.
    /// </summary>
    public sealed class BatteryPackTracker
    {
        /// <summary>Rise above the resting reference that means a fresher pack is connected, volts.</summary>
        public const double SwapRiseV = 3.0;
        /// <summary>Current below this counts as resting, amps.</summary>
        public const double RestCurrentA = 10.0;
        /// <summary>Rest needed before the voltage is trusted, seconds.</summary>
        public const double RestSeconds = 5.0;
        /// <summary>How long the rise must hold before it counts, seconds.</summary>
        public const double ConfirmSeconds = 3.0;
        /// <summary>A lower reference is worth saving when it dropped by at least this much, volts.</summary>
        public const double SaveStepV = 0.5;
        /// <summary>How long the count must stay below the starting point before it counts as a reboot, seconds.</summary>
        public const double ResetConfirmSeconds = 5.0;

        private DateTime? _restSince;
        private DateTime? _riseSince;
        private double _savedReference;
        private DateTime? _dropSince;

        /// <summary>Creates a tracker, restoring a saved state.</summary>
        /// <param name="baselineMah">Flight-controller count when the current pack was fitted.</param>
        /// <param name="referenceV">Lowest resting voltage of the current pack; NaN when unknown.</param>
        public BatteryPackTracker(double baselineMah = 0, double referenceV = double.NaN)
        {
            BaselineMah = IsFinite(baselineMah) && baselineMah > 0 ? baselineMah : 0;
            ReferenceV = IsFinite(referenceV) && referenceV > 0 ? referenceV : double.NaN;
            _savedReference = ReferenceV;
        }

        /// <summary>Flight-controller count when the current pack was fitted, mAh.</summary>
        public double BaselineMah { get; private set; }

        /// <summary>Lowest resting voltage of the current pack, volts; NaN until measured.</summary>
        public double ReferenceV { get; private set; }

        /// <summary>Charge used from the current pack after the last update, mAh; NaN when unknown.</summary>
        public double PackUsedMah { get; private set; } = double.NaN;

        /// <summary>The current pack's share of a flight-controller count, mAh; NaN when unknown.</summary>
        public double PackShare(double fcUsedMah) =>
            !IsKnownCount(fcUsedMah) ? double.NaN : Math.Max(0, fcUsedMah - BaselineMah);

        /// <summary>
        /// Mission Planner shows exactly 0 until the first battery message after it starts or
        /// reconnects; with a saved starting point that is "not known yet", not a reboot.
        /// </summary>
        private bool IsKnownCount(double fcUsedMah) => IsFinite(fcUsedMah) && !(fcUsedMah == 0 && BaselineMah > 0);

        /// <summary>Processes one sample from a live link.</summary>
        /// <param name="nowUtc">Sample time.</param>
        /// <param name="fcUsedMah">Flight controller's used count since boot, mAh.</param>
        /// <param name="volts">Battery voltage.</param>
        /// <param name="amps">Battery current.</param>
        /// <param name="armed">Armed state; null when unknown (then current alone decides rest).</param>
        public PackEvent Update(DateTime nowUtc, double fcUsedMah, double volts, double amps, bool? armed)
        {
            if (!IsKnownCount(fcUsedMah))
            {
                PackUsedMah = double.NaN;
                _dropSince = null;
                return PackEvent.None;
            }

            PackEvent result = PackEvent.None;
            if (fcUsedMah < BaselineMah - 1)
            {
                // The flight controller's count went back and stays back: it rebooted, so its
                // count is this pack's.
                if (_dropSince is null || nowUtc < _dropSince.Value)
                {
                    _dropSince = nowUtc;
                }

                if ((nowUtc - _dropSince.Value).TotalSeconds >= ResetConfirmSeconds)
                {
                    BaselineMah = 0;
                    ReferenceV = double.NaN;
                    _savedReference = double.NaN;
                    _riseSince = null;
                    _dropSince = null;
                    result = PackEvent.CounterReset;
                }
            }
            else
            {
                _dropSince = null;
            }

            bool resting = armed != true && IsFinite(amps) && Math.Abs(amps) < RestCurrentA && IsFinite(volts) && volts > 1;
            if (!resting)
            {
                _restSince = null;
                _riseSince = null;
            }
            else
            {
                if (_restSince is null || nowUtc < _restSince.Value)
                {
                    _restSince = nowUtc;
                }

                if ((nowUtc - _restSince.Value).TotalSeconds >= RestSeconds)
                {
                    result = Rested(nowUtc, fcUsedMah, volts, result);
                }
            }

            PackUsedMah = Math.Max(0, fcUsedMah - BaselineMah);
            return result;
        }

        /// <summary>
        /// Marks a new pack by hand (the pilot's "New pack" command): the used count restarts at
        /// the flight controller's current count. Allowed armed or disarmed. The resting-voltage
        /// reference is cleared, so the next resting voltage becomes the new pack's reference:
        /// a reset in flight (voltage sagging under load) cannot make the voltage recovery after
        /// landing look like another swap. Nothing is sent to the vehicle.
        /// </summary>
        /// <param name="fcUsedMah">Flight controller's used count, mAh.</param>
        /// <param name="zeroConfirmed">
        /// The count has been exactly 0 on a live link long enough to be real (a rebooted flight
        /// controller on the ground), not Mission Planner's brief 0 before its first battery message.
        /// Without it a 0 with a saved starting point is "not known yet".
        /// </param>
        /// <returns>False (nothing changed) when the flight controller's count is not known.</returns>
        public bool ManualReset(double fcUsedMah, bool zeroConfirmed = false)
        {
            if (!CanReset(fcUsedMah, zeroConfirmed))
            {
                return false;
            }

            BaselineMah = fcUsedMah;
            ReferenceV = double.NaN;
            _savedReference = double.NaN;
            _restSince = null;
            _riseSince = null;
            _dropSince = null;
            PackUsedMah = 0;
            return true;
        }

        /// <summary>True when <see cref="ManualReset"/> can work with this flight-controller count.</summary>
        public bool CanReset(double fcUsedMah, bool zeroConfirmed = false) =>
            (IsKnownCount(fcUsedMah) || (zeroConfirmed && fcUsedMah == 0)) && fcUsedMah >= 0;

        private PackEvent Rested(DateTime nowUtc, double fcUsedMah, double volts, PackEvent result)
        {
            if (double.IsNaN(ReferenceV))
            {
                ReferenceV = volts;
                _savedReference = volts;
                return result == PackEvent.None ? PackEvent.ReferenceChanged : result;
            }

            if (volts >= ReferenceV + SwapRiseV)
            {
                if (_riseSince is null || nowUtc < _riseSince.Value)
                {
                    _riseSince = nowUtc;
                }

                if ((nowUtc - _riseSince.Value).TotalSeconds >= ConfirmSeconds)
                {
                    BaselineMah = fcUsedMah;
                    ReferenceV = volts;
                    _savedReference = volts;
                    _riseSince = null;
                    return PackEvent.NewPack;
                }

                return result;
            }

            _riseSince = null;
            if (volts < ReferenceV)
            {
                ReferenceV = volts;
                if (_savedReference - volts >= SaveStepV || double.IsNaN(_savedReference))
                {
                    _savedReference = volts;
                    return result == PackEvent.None ? PackEvent.ReferenceChanged : result;
                }
            }

            return result;
        }

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
