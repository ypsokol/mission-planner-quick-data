using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    /// <summary>
    /// The floating, borderless, resizable Quick Data window.
    /// All work happens on the UI thread via a WinForms timer; every tick and every
    /// paint is guarded so a fault can never propagate into Mission Planner.
    /// </summary>
    internal sealed partial class QuickDataForm : Form
    {
        private readonly ITelemetrySource _source;
        private readonly ISettingsStore _store;
        private readonly Action? _persist;
        private readonly QuickDataOptions _options;
        private readonly TelemetryPresenter _presenter;
        private readonly FaultTracker _faults = new FaultTracker();
        private readonly QuickDataRenderer _renderer = new QuickDataRenderer();
        private readonly Timer _timer;
        private readonly LastDataHold _hold = new LastDataHold();
        private readonly Action? _persistSoon;
        private readonly FlightTracking _tracking;
        private bool _menuUsed;
        private DateTime _packResetUntil = DateTime.MinValue;
        private readonly Func<DateTime> _clock;
        private ViewState _state;
        private HitZone _hover = HitZone.Client;
        private HitZone _pressed = HitZone.Client;
        private bool _paintFaultLogged;
        private readonly PerfMonitor _perf = new PerfMonitor(System.Diagnostics.Stopwatch.Frequency);
        private readonly int _activeInterval;
        private const int IdleInterval = 500; // 2 Hz while no vehicle is connected
        private float _dpiCache = -1f;
        private WindowLayout? _layoutCache;

        /// <param name="persist">Writes the settings now (used when closing).</param>
        /// <param name="persistSoon">Writes the settings without blocking (used while open); defaults to <paramref name="persist"/>.</param>
        public QuickDataForm(ITelemetrySource source, ISettingsStore store, Action? persist = null, Func<DateTime>? clock = null, Action? persistSoon = null)
        {
            _persistSoon = persistSoon ?? persist;
            _source = source ?? throw new ArgumentNullException(nameof(source));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _persist = persist;
            _options = LoadOptions(store);
            // Numbers always use a dot, whatever the Windows regional settings say.
            _presenter = new TelemetryPresenter(_options, CultureInfo.InvariantCulture);
            _state = _presenter.Build(TelemetrySnapshot.Disconnected);
            _clock = clock ?? (() => DateTime.UtcNow);
            _tracking = new FlightTracking(_options, (h0, v0, h1, v1) => _presenter.AccuracyTone(h0, v0) == _presenter.AccuracyTone(h1, v1));
            _renderer.Rounded = _options.RoundedCorners;
            _layered = WantLayered;
            _renderer.BatteryMarks = (_options.RemainWarningPct / 100.0, _options.RemainCriticalPct / 100.0);

            Text = WindowTitle;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false; // the top bar acts as a title bar: no maximize on double-click or snap to the top edge
            MinimizeBox = false;
            WindowState = FormWindowState.Normal;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Theme.Current = Palettes.Find(_options.ThemeName);
            BackColor = Theme.Background;
            TopMost = _options.TopMost;
            AutoScaleMode = AutoScaleMode.None; // layout scales itself from DeviceDpi
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

            _activeInterval = Math.Max(50, 1000 / _options.RefreshHz);
            _timer = new Timer { Interval = _activeInterval };
            _timer.Tick += (s, e) => RefreshNow();
        }

        /// <summary>
        /// The window's title, drawn in its own title bar. Passed to the renderer as this constant:
        /// reading <see cref="Control.Text"/> asks Windows for the window text on every repaint.
        /// </summary>
        internal const string WindowTitle = Edition.WindowTitle;

        /// <summary>Current frame (for tests).</summary>
        internal ViewState State => _state;

        /// <summary>Options in effect (for tests).</summary>
        internal QuickDataOptions Options => _options;

        /// <summary>Test hook: throws inside the named entry point to prove it is guarded.</summary>
        internal Func<string, bool>? InjectFault { get; set; }

        /// <summary>Exceptions caught at entry points (for tests and diagnostics).</summary>
        internal int CaughtFaults { get; private set; }

        /// <summary>
        /// Set when Mission Planner itself is closing: then closing the window writes the settings
        /// on this thread so they are not lost. A window the user closes writes in the background.
        /// </summary>
        internal volatile bool ShuttingDown;

        /// <summary>The renderer (for tests and measurements).</summary>
        internal QuickDataRenderer Renderer => _renderer;

        /// <summary>Measurement counters (for tests and the benchmark).</summary>
        internal long PaintCount { get; private set; }
        internal long PaintTicks { get; private set; }
        internal long PaintedPixels { get; private set; }
        internal long RefreshTicks { get; private set; }

        private readonly HashSet<string> _loggedFaults = new HashSet<string>(StringComparer.Ordinal);

        private void Fault(string where)
        {
            if (InjectFault?.Invoke(where) == true)
            {
                throw new InvalidOperationException("injected fault in " + where);
            }
        }

        /// <summary>
        /// Runs a window entry point so that no exception can reach Mission Planner's message loop:
        /// it is logged once per entry point and the window carries on.
        /// </summary>
        private void Guarded(string where, Action action)
        {
            try
            {
                Fault(where);
                action();
            }
#pragma warning disable CA1031 // nothing may escape into Mission Planner's message loop
            catch (Exception ex)
#pragma warning restore CA1031
            {
                CaughtFaults++;
                if (_loggedFaults.Add(where))
                {
                    Log.Warn(where + " failed; the window carries on", ex);
                }
            }
        }

        /// <summary>Reads telemetry and repaints. Never throws.</summary>
        internal void RefreshNow()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            Guarded("refresh", RefreshCore);
            RefreshTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        private void RefreshCore()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            ViewState previous = _state;
            try
            {
                Fault("read");
                TelemetrySnapshot snapshot = _source.Read();
                DateTime now = _clock();
                LinkState link = _presenter.ClassifyLink(snapshot);
                try
                {
                    snapshot = _tracking.Update(now, snapshot, link);
                }
                finally
                {
                    // Also after a failed update: a pack change it already made must still be logged and saved.
                    if (_tracking.PackEvent != PackEvent.None)
                    {
                        OnPackEvent(_tracking.PackEvent);
                    }

                    if (_tracking.LimitReached)
                    {
                        Log.Info("battery sensor at its 327 A MAVLink limit: the real current is higher (battery %, Time left may read high)");
                    }

                    if (_tracking.SaveDue)
                    {
                        SavePackState(); // keep the extra-load count across a window or Mission Planner restart
                    }
                }

                // After a link loss keep showing the last values received (greyed), never dashes.
                _hold.Observe(snapshot, link, now);
                ViewState next = link == LinkState.Disconnected && _hold.Last is TelemetrySnapshot last
                    ? _presenter.BuildHeld(last, _hold.Since(now), link)
                    : _presenter.Build(snapshot, _tracking.AverageCurrentA);
                if (link == LinkState.Ok && now < _packResetUntil && now >= _packResetUntil.AddSeconds(-PackResetSeconds - 1))
                {
                    next = next.WithFooterRight(PackResetText, Tone.Good);
                }
                else if (link == LinkState.Ok && _store is FileSettingsStore { SaveFailed: true })
                {
                    next = next.WithFooterRight(NotSavedText, Tone.Warning); // until a write works again; the log has the cause
                }

                if (_faults.RecordSuccess() == FaultAction.LogRecovery)
                {
                    Log.Info("telemetry reading recovered");
                }

                if (!next.SameAs(_state))
                {
                    _state = next;
                }
            }
#pragma warning disable CA1031 // a broken read must not reach Mission Planner's message loop
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (_faults.RecordFailure() == FaultAction.LogFailure)
                {
                    Log.Warn($"telemetry read failed ({_faults.ConsecutiveFailures} in a row)", ex);
                }

                if (_faults.IsFaulted)
                {
                    ViewState error = TelemetryPresenter.BuildError(ShortReason(ex));
                    if (!error.SameAs(_state))
                    {
                        _state = error;
                    }
                }
            }

            if (!ReferenceEquals(previous, _state))
            {
                InvalidateChanged(previous, _state);
            }

            AdjustPollingRate();

            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            _perf.AddUpdate(t1 - t0);
            string? summary = _perf.Poll(t1);
            if (summary != null)
            {
                Log.Info(summary);
            }
        }

        /// <summary>Repaints only the rows whose text or colour changed; everything else stays on screen.</summary>
        private void InvalidateChanged(ViewState previous, ViewState next)
        {
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            Box[]? dirty = Invalidation.Dirty(previous, next, CurrentLayout);
            if (dirty is null)
            {
                Invalidate();
                return;
            }

            WindowLayout layout = CurrentLayout;
            foreach (Box b in dirty)
            {
                Invalidate(_renderer.ValueBand(layout, b)); // only the value line, not the label under it
            }
        }

        /// <summary>Polls at the configured rate while a vehicle is connected, at 2 Hz otherwise.</summary>
        private void AdjustPollingRate()
        {
            // 2 Hz while there is nothing live to show: no vehicle, or Mission Planner keeps failing
            // to provide data (each failed read costs an exception; no need for ten a second).
            bool idle = _state.Link == LinkState.Disconnected || _state.Link == LinkState.Error;
            int wanted = idle ? Math.Max(IdleInterval, _activeInterval) : _activeInterval;
            if (_timer.Interval != wanted)
            {
                _timer.Interval = wanted;
            }
        }

        /// <summary>Current polling interval in ms (for tests).</summary>
        internal int PollingInterval => _timer.Interval;

        /// <summary>One-line cause for the footer; full details go to the log.</summary>
        private static string ShortReason(Exception ex) =>
            ex is MissingMemberException ? ex.Message : ex.GetType().Name;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
                _batterySettings?.Dispose();
                DisposeLayered();
                _renderer.Dispose();
                if (_menuUsed)
                {
                    Plugin.WindowMenu.Shared.Release(this); // the shared menu lets go of this window
                }
            }

            base.Dispose(disposing);
        }
    }
}
