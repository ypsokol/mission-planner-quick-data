using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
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
    internal sealed class QuickDataForm : Form
    {
        private const int WmNcHitTest = 0x0084;
        private const int WmDpiChanged = 0x02E0;
        private const int CsDropShadow = 0x00020000;
        private const int WsExToolWindow = 0x00000080;
        private const int WsExNoActivate = 0x08000000;
        private const int WmMouseActivate = 0x0021;
        private const int WmContextMenu = 0x007B;
        private const int WmNcLButtonDblClk = 0x00A3;
        private const int HtCaption = 2;
        private const int MaNoActivate = 3;

        private readonly ITelemetrySource _source;
        private readonly ISettingsStore _store;
        private readonly Action? _persist;
        private readonly QuickDataOptions _options;
        private readonly TelemetryPresenter _presenter;
        private readonly FaultTracker _faults = new FaultTracker();
        private readonly QuickDataRenderer _renderer = new QuickDataRenderer();
        private readonly Timer _timer;
        private readonly MovingAverage _currentAverage;
        private readonly LastDataHold _hold = new LastDataHold();
        private readonly Action? _persistSoon;
        private readonly BatteryPackTracker _pack;
        private readonly FlightCurrent _flightCurrent = new FlightCurrent();
        private readonly ClosingSpeed _closing = new ClosingSpeed();
        private readonly EscCurrentTotal _escCurrent = new EscCurrentTotal();
        private double _lastLiveCurrentA = double.NaN; // combined current of the last live sample
        private readonly CurrentLimitWatch _limit;
        private readonly RangeEstimator _range = new RangeEstimator();
        private double _paramCapacityMah = double.NaN; // BATT_CAPACITY as read (a menu choice may replace it)
        private readonly ExtraLoadCounter _extra;
        private DateTime _extraSavedAt;

        // Shown time left: bad news within about 8 s, good news over about a minute.
        private readonly CountdownSmoother _timeLeft = new CountdownSmoother(8.0, 60.0, lowerIsWorse: true);
        private readonly ManualEtaTracker _eta = new ManualEtaTracker();
        private readonly GpsHealthMonitor _gpsHealth = new GpsHealthMonitor();
        private readonly AccuracyHold _accuracyHold = new AccuracyHold();
        private readonly Func<double, double, double, double, bool> _sameAccuracyColour;
        private bool _menuUsed;
        private double _lastFcUsedMah = double.NaN; // flight controller's count from the last live reading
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
            _currentAverage = new MovingAverage(TimeSpan.FromSeconds(_options.CurrentAverageSeconds));
            _pack = new BatteryPackTracker(_options.PackBaselineMah, _options.PackReferenceV);
            _limit = new CurrentLimitWatch();
            _extra = new ExtraLoadCounter(_options.PackExtraMah);
            _renderer.BatteryMarks = (_options.RemainWarningPct / 100.0, _options.RemainCriticalPct / 100.0);
            _sameAccuracyColour = (h0, v0, h1, v1) => _presenter.AccuracyTone(h0, v0) == _presenter.AccuracyTone(h1, v1);

            Text = WindowTitle;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false; // the top bar acts as a title bar: no maximize on double-click or snap to the top edge
            MinimizeBox = false;
            WindowState = FormWindowState.Normal;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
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

        /// <summary>Menu text of the manual new-pack command.</summary>
        internal const string NewPackText = Plugin.WindowMenu.NewPackText;

        /// <summary>Footer confirmation after a manual new pack.</summary>
        internal const string PackResetText = "Pack reset";

        /// <summary>How long the footer confirms a manual new pack, seconds.</summary>
        internal const double PackResetSeconds = 5;

        /// <summary>The window's right-click menu (shared for the session, see <see cref="Plugin.WindowMenu"/>), prepared for this window.</summary>
        internal ContextMenuStrip WindowMenu
        {
            get
            {
                UpdateMenuCore();
                return Plugin.WindowMenu.Shared.Strip;
            }
        }

        /// <summary>True once this window has used the menu (for tests).</summary>
        internal bool MenuBuilt => _menuUsed;

        /// <summary>Shows the menu at a screen point (right-click anywhere on the window, title bar included).</summary>
        internal void ShowMenu(Point screen) => Guarded("menu", () =>
        {
            UpdateMenuCore();
            Plugin.WindowMenu.Shared.Show(screen);
        });

        /// <summary>True when "New pack" can be used now: live data with a known used count (armed or not).</summary>
        internal bool NewPackAvailable => _state.Link == LinkState.Ok && _pack.CanReset(_lastFcUsedMah, ZeroCountConfirmed);

        /// <summary>
        /// Seconds the flight controller's used count must stay exactly 0 on a live link before New pack
        /// accepts it: longer than Mission Planner's 0 before its first battery message after connecting.
        /// </summary>
        internal const double ZeroCountSeconds = 3.0;

        private DateTime? _zeroCountSince; // live link, count exactly 0, since

        private bool ZeroCountConfirmed =>
            _zeroCountSince is DateTime since && (_clock() - since).TotalSeconds >= ZeroCountSeconds;

        /// <summary>Brings the menu up to date just before it opens.</summary>
        internal void UpdateMenu() => Guarded("menu", UpdateMenuCore);

        private void UpdateMenuCore()
        {
            _menuUsed = true;
            Plugin.WindowMenu.Shared.Prepare(this, TopMost, NewPackAvailable, _options.ExtraLoadW, _options.CapacityAh,
                _paramCapacityMah / 1000.0, _options.CapacityPresetsAh);
        }

        /// <summary>The pilot confirmed a new pack: the used count restarts from the flight controller's current count.</summary>
        internal void ConfirmNewPack() => Guarded("new pack", () =>
        {
            if (!NewPackAvailable || !_pack.ManualReset(_lastFcUsedMah, ZeroCountConfirmed))
            {
                Log.Info("new pack not set: no live used count");
                return;
            }

            _timeLeft.Reset(); // a fresh pack: show its time left at once, not slowly
            _extra.NewPack();  // its own extra-load count
            Log.Info(string.Format(CultureInfo.InvariantCulture,
                "new battery pack set by hand: used count restarts at {0:0} mAh of the flight controller's count", _pack.BaselineMah));
            SavePackState();
            _packResetUntil = _clock().AddSeconds(PackResetSeconds);
            RefreshNow(); // show 100 % at once
        });

        /// <summary>Current frame (for tests).</summary>
        internal ViewState State => _state;

        /// <summary>Options in effect (for tests).</summary>
        internal QuickDataOptions Options => _options;

        /// <summary>Monitor DPI / 96. Works on .NET Framework 4.7+ and on Mono (which lacks DeviceDpi).</summary>
        internal float DpiScale
        {
            get
            {
                if (_dpiCache <= 0)
                {
                    _dpiCache = QueryDpiScale(); // cached; refreshed on WM_DPICHANGED
                }

                return _dpiCache;
            }
        }

        private float QueryDpiScale()
        {
            try
            {
                int dpi = ReadDeviceDpi();
                if (dpi > 0)
                {
                    return dpi / 96f;
                }
            }
#pragma warning disable CA1031 // MissingMethodException on runtimes without DeviceDpi
            catch
#pragma warning restore CA1031
            {
                // fall back below
            }

            try
            {
                using Graphics g = CreateGraphics();
                return g.DpiX > 0 ? g.DpiX / 96f : 1f;
            }
#pragma warning disable CA1031
            catch
#pragma warning restore CA1031
            {
                return 1f;
            }
        }

        // Separate, non-inlined method so a missing DeviceDpi member fails inside the caller's try block.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private int ReadDeviceDpi() => DeviceDpi;

        /// <summary>Extended window style (for tests).</summary>
        internal int ExtendedStyle => CreateParams.ExStyle;

        /// <summary>Routes a raw message through WndProc (for tests).</summary>
        internal IntPtr SendTestMessage(int msg) => SendTestMessage(msg, IntPtr.Zero, IntPtr.Zero);

        /// <summary>Routes a raw message with parameters through WndProc (for tests).</summary>
        internal IntPtr SendTestMessage(int msg, IntPtr wParam, IntPtr lParam)
        {
            Message m = Message.Create(IsHandleCreated ? Handle : IntPtr.Zero, msg, wParam, lParam);
            WndProc(ref m);
            return m.Result;
        }

        /// <summary>Layout for the current size and DPI; rebuilt only when either changes.</summary>
        internal WindowLayout CurrentLayout
        {
            get
            {
                Size size = ClientSize;
                float dpi = DpiScale;
                WindowLayout? l = _layoutCache;
                if (l == null || l.Width != Math.Max(1f, size.Width) || l.Height != Math.Max(1f, size.Height) || l.Dpi != dpi)
                {
                    l = new WindowLayout(size.Width, size.Height, dpi);
                    _layoutCache = l;
                }

                return l;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= CsDropShadow;
                cp.ExStyle |= WsExToolWindow; // not in Alt+Tab or taskbar
                cp.ExStyle |= WsExNoActivate; // never takes keyboard focus from Mission Planner
                return cp;
            }
        }

        protected override bool ShowWithoutActivation => true; // do not steal focus from Mission Planner

        /// <summary>
        /// Smallest and largest window. The largest (4× the design width, 2.5× its height) keeps
        /// the cached background bitmap small; text never grows with the window anyway.
        /// </summary>
        private void ApplySizeLimits(float dpi)
        {
            MinimumSize = new Size((int)(WindowLayout.MinWidth * dpi), (int)(WindowLayout.MinHeight * dpi));
            MaximumSize = new Size((int)(WindowLayout.MaxWidth * dpi), (int)(WindowLayout.MaxHeight * dpi));
        }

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
                }

                if (link == LinkState.Ok)
                {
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
                    _currentAverage.Add(now, currentA);

                    // A load the battery sensor does not see (watts): added to Used and to the flying average.
                    _extra.Update(now, _options.ExtraLoadW, snapshot.BatteryVoltageV);
                    _flightCurrent.Update(now, currentA + _extra.Amps, snapshot.Armed);
                    _closing.Update(now, snapshot.DistanceToHomeM ?? double.NaN);
                    PackEvent pack = _pack.Update(now, snapshot.UsedMah, snapshot.BatteryVoltageV, currentA, snapshot.Armed);
                    if (pack != PackEvent.None)
                    {
                        OnPackEvent(pack);
                    }

                    // The battery sensor as read (not the ESC total): held at 327 A means the real current was higher.
                    if (_limit.Update(now, snapshot.CurrentA))
                    {
                        Log.Info("battery sensor at its 327 A MAVLink limit: the real current is higher (battery %, Time left may read high)");
                    }

                    if (_extraSavedAt == default || now < _extraSavedAt)
                    {
                        _extraSavedAt = now; // first live update (or clock went back): the next save is a minute away
                    }
                    else if (_options.ExtraLoadW > 0 && (now - _extraSavedAt).TotalSeconds >= 60)
                    {
                        _extraSavedAt = now;
                        SavePackState(); // keep the extra-load count across a window or Mission Planner restart
                    }
                }
                else
                {
                    _extra.Pause();
                    _limit.Pause();
                }

                if (link == LinkState.Ok || link == LinkState.Stale)
                {
                    // This pack's share of the used charge, and the flying average for time left.
                    if (link == LinkState.Stale)
                    {
                        gpsAlert = _gpsHealth.Alert(now);
                    }

                    double packShare = _pack.PackShare(snapshot.UsedMah);
                    double packUsed = double.IsNaN(packShare) ? packShare : packShare + _extra.Mah;
                    double closing = link == LinkState.Ok ? _closing.Mps : double.NaN;

                    // Capacity: the menu's choice, or BATT_CAPACITY. Changes only the plugin's maths.
                    _paramCapacityMah = snapshot.CapacityMah;
                    double capacityMah = _options.CapacityAh > 0 ? _options.CapacityAh * 1000.0 : snapshot.CapacityMah;

                    // Range to the reserve (the red battery limit): live data only, held while stale.
                    double rangeKm = _range.Km;
                    if (link == LinkState.Ok)
                    {
                        double ahToReserve = ((capacityMah * (1 - (RangeEstimator.ReservePct / 100.0))) - packUsed) / 1000.0;
                        rangeKm = _range.Update(now, snapshot.Armed, snapshot.GroundSpeedMps, snapshot.BatteryVoltageV,
                            currentA + _extra.Amps, ahToReserve, _options.BatteryCriticalV);
                    }

                    // Smoothed countdowns: updated only from live data; held (not counted down) while stale.
                    double timeLeft = link == LinkState.Ok
                        ? _timeLeft.Update(now, TelemetryPresenter.TimeLeftSeconds(packUsed, capacityMah, _flightCurrent.AverageA))
                        : _timeLeft.Value;
                    double eta = link == LinkState.Ok ? _eta.Update(now, snapshot.DistanceToHomeM ?? double.NaN, closing) : double.NaN;
                    snapshot = snapshot.With(currentA, packUsed, capacityMah, _flightCurrent.AverageA, closing, gpsAlert, timeLeft, eta,
                        link == LinkState.Ok && _limit.Active, rangeKm); // one copy per update, as before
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

                // After a link loss keep showing the last values received (greyed), never dashes.
                _hold.Observe(snapshot, link, now);
                ViewState next = link == LinkState.Disconnected && _hold.Last is TelemetrySnapshot last
                    ? _presenter.BuildHeld(last, _hold.Since(now), link)
                    : _presenter.Build(snapshot, _currentAverage.Value);
                if (link == LinkState.Ok && now < _packResetUntil && now >= _packResetUntil.AddSeconds(-PackResetSeconds - 1))
                {
                    next = next.WithFooterRight(PackResetText, Tone.Good);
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

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Guarded("placement", () =>
            {
                float dpi = DpiScale;
                ApplySizeLimits(dpi);
                Bounds = InitialBounds(dpi);
            });
            RefreshNow();
            _timer.Start();
        }

        private Rectangle InitialBounds(float dpi)
        {
            PixelRect[] areas = Screen.AllScreens
                .OrderByDescending(s => s.Primary)
                .Select(s => ToPixel(s.WorkingArea))
                .ToArray();
            int titleHeight = (int)(WindowLayout.BaseTitle * dpi);

            if (_options.Bounds is PixelRect saved)
            {
                if (_options.BoundsFromOlderLayout)
                {
                    saved = WindowPlacement.Resize(saved, (int)(WindowLayout.BaseWidth * dpi), (int)(WindowLayout.BaseHeight * dpi), areas);
                    _options.Bounds = saved; // a later save stores the new size with the new version
                    _options.BoundsFromOlderLayout = false;
                }

                saved = WindowPlacement.AtLeast(saved, (int)(WindowLayout.MinWidth * dpi), (int)(WindowLayout.MinHeight * dpi));
                saved = WindowPlacement.AtMost(saved, (int)(WindowLayout.MaxWidth * dpi), (int)(WindowLayout.MaxHeight * dpi));
                return ToRect(WindowPlacement.EnsureVisible(saved, areas, titleHeight));
            }

            // First run: the monitor under the mouse, i.e. where the menu item was just clicked.
            Screen screen = Screen.FromPoint(Cursor.Position);
            Rectangle area = screen.WorkingArea;

            return ToRect(WindowPlacement.Default(ToPixel(area),
                (int)(WindowLayout.BaseWidth * dpi), (int)(WindowLayout.BaseHeight * dpi), (int)(16 * dpi)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Fault("paint");
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                _renderer.Paint(e.Graphics, CurrentLayout, _state, WindowTitle, TopMost, _hover, e.ClipRectangle);
                long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                _perf.AddPaint(dt);
                PaintCount++;
                PaintTicks += dt;
                PaintedPixels += (long)e.ClipRectangle.Width * e.ClipRectangle.Height;
            }
#pragma warning disable CA1031 // painting must never throw into WinForms
            catch (Exception ex)
#pragma warning restore CA1031
            {
                if (!_paintFaultLogged)
                {
                    _paintFaultLogged = true;
                    Log.Error("paint failed", ex);
                }

                CaughtFaults++;
                try
                {
                    e.Graphics.Clear(Theme.Background);
                }
#pragma warning disable CA1031 // even the fallback must not throw into WinForms
                catch (Exception)
#pragma warning restore CA1031
                {
                    // nothing more to do: the next paint tries again
                }
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmNcLButtonDblClk && m.WParam.ToInt64() == HtCaption)
            {
                // Windows maximizes on a title-bar double-click; this window keeps its size.
                m.Result = IntPtr.Zero;
                return;
            }

            if (m.Msg == WmMouseActivate)
            {
                // Clicking, dragging, resizing or pinning never activates this window,
                // so Mission Planner keeps keyboard focus at all times.
                m.Result = (IntPtr)MaNoActivate;
                return;
            }

            if (m.Msg == WmContextMenu)
            {
                // Right-click anywhere on the window (Windows sends this for the title bar too).
                long lp = m.LParam.ToInt64();
                Point at = lp == -1 || lp == 0xFFFFFFFF ? Cursor.Position : new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                ShowMenu(at);
                m.Result = IntPtr.Zero;
                return;
            }

            if (m.Msg == WmNcHitTest)
            {
                base.WndProc(ref m);
                IntPtr lParam = m.LParam;
                IntPtr result = m.Result;
                Guarded("hit test", () =>
                {
                    long lp = lParam.ToInt64();
                    var screenPoint = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                    Point p = PointToClient(screenPoint);
                    HitZone zone = CurrentLayout.HitTest(p.X, p.Y);
                    if (WindowState == FormWindowState.Normal)
                    {
                        result = (IntPtr)ToNativeHitCode(zone);
                    }
                });
                m.Result = result; // on failure: Windows' own answer
                return;
            }

            base.WndProc(ref m);

            // WM_DPICHANGED handled as a raw message (not OnDpiChanged) so the window also
            // loads on Mono, whose WinForms does not have that override.
            if (m.Msg == WmDpiChanged)
            {
                Guarded("dpi change", OnMonitorDpiChanged);
            }
        }

        /// <summary>Maps a zone to the Win32 WM_NCHITTEST result.</summary>
        internal static int ToNativeHitCode(HitZone zone) => zone switch
        {
            HitZone.Caption => 2,      // HTCAPTION
            HitZone.Left => 10,        // HTLEFT
            HitZone.Right => 11,       // HTRIGHT
            HitZone.Top => 12,         // HTTOP
            HitZone.TopLeft => 13,     // HTTOPLEFT
            HitZone.TopRight => 14,    // HTTOPRIGHT
            HitZone.Bottom => 15,      // HTBOTTOM
            HitZone.BottomLeft => 16,  // HTBOTTOMLEFT
            HitZone.BottomRight => 17, // HTBOTTOMRIGHT
            _ => 1,                    // HTCLIENT (buttons and content)
        };

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Guarded("mouse move", () => MouseMoved(e));
        }

        private void MouseMoved(MouseEventArgs e)
        {
            HitZone zone = CurrentLayout.HitTest(e.X, e.Y);
            HitZone hover = zone == HitZone.PinButton || zone == HitZone.CloseButton || zone == HitZone.MenuButton ? zone : HitZone.Client;
            if (hover != _hover)
            {
                _hover = hover;
                Invalidate(Rectangle.Ceiling(new RectangleF(0, 0, ClientSize.Width, CurrentLayout.Title.Height)));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Guarded("mouse leave", () =>
            {
                if (_hover != HitZone.Client)
                {
                    _hover = HitZone.Client;
                    Invalidate();
                }
            });
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Guarded("mouse down", () => _pressed = e.Button == MouseButtons.Left ? CurrentLayout.HitTest(e.X, e.Y) : HitZone.Client);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Guarded("mouse up", () => MouseReleased(e));
        }

        private void MouseReleased(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            HitZone zone = CurrentLayout.HitTest(e.X, e.Y);
            HitZone pressed = _pressed;
            _pressed = HitZone.Client;
            if (zone != pressed)
            {
                return; // press and release must be on the same button
            }

            if (zone == HitZone.CloseButton)
            {
                Close();
            }
            else if (zone == HitZone.PinButton)
            {
                TogglePin();
            }
            else if (zone == HitZone.MenuButton)
            {
                OpenMenuFromButton();
            }
        }

        /// <summary>The "⋯" button: the same menu as a right-click, just under the button (a plain left click, no right-click needed).</summary>
        internal void OpenMenuFromButton() => Guarded("menu button", () =>
        {
            Box b = CurrentLayout.MenuButton;
            ShowMenu(PointToScreen(new Point((int)Math.Round(b.X), (int)Math.Ceiling(b.Bottom))));
        });

        /// <summary>Toggles always-on-top and remembers the choice.</summary>
        internal void TogglePin() => Guarded("pin", TogglePinCore);

        private void TogglePinCore()
        {
            TopMost = !TopMost; // the window has no owner, so this affects only this window
            _options.TopMost = TopMost;
            SaveOptions(closing: false);
            Invalidate();

        }

        private void OnMonitorDpiChanged()
        {
            _dpiCache = QueryDpiScale();
            _layoutCache = null;
            float dpi = DpiScale;
            ApplySizeLimits(dpi);
            Invalidate();
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e); // after a move or resize: store in the plugin's own file
            Guarded("resize end", () => SaveOptions(closing: false));
        }

        /// <summary>Runs the closing handler with a given reason (for tests).</summary>
        internal void CloseForTest(CloseReason reason) => OnFormClosing(new FormClosingEventArgs(reason, false));

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_options.OpenAtStart)
            {
                // Open now: open again at the next start. Written to the file now (only when it changes):
                // Mission Planner's exit may end the process before this window's close runs.
                _options.OpenAtStart = true;
                StoreOpenState(true, persist: true);
            }
        }

        private void StoreOpenState(bool open, bool persist = false)
        {
            try
            {
                QuickDataOptions.SaveOpenAtStart(_store, open);
                if (persist)
                {
                    _persistSoon?.Invoke();
                }
            }
#pragma warning disable CA1031 // a broken settings file must never affect the window (like the other settings writes)
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not store the open state", ex);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _timer.Stop();
            if (e != null && e.CloseReason == CloseReason.UserClosing && !ShuttingDown)
            {
                // Closed by the pilot (✕), not by Mission Planner closing: stay closed at the next start.
                _options.OpenAtStart = false;
                StoreOpenState(false);
            }

            Guarded("closing", () => SaveOptions(closing: true));
            base.OnFormClosing(e);
        }

        // A flight of at least 1 km just ended: blend its energy per km into the saved value.
        /// <summary>Menu choice: the extra load, watts (written to the plugin's own settings only).</summary>
        internal void ChooseExtraLoad(double watts) => Guarded("extra load", () =>
        {
            _options.ExtraLoadW = Math.Max(0, Math.Min(2000, watts));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyExtraLoad, _options.ExtraLoadW);
            SavePackState(); // the extra mAh counted so far is stored now (minute saves stop when Off)
            _extraSavedAt = _clock();
            Log.Info(string.Format(CultureInfo.InvariantCulture, "extra load set to {0:0.#} W", _options.ExtraLoadW));
        });

        /// <summary>Menu choice: the capacity, Ah (0 = BATT_CAPACITY). Only the plugin's maths; the copter's parameter is untouched.</summary>
        internal void ChooseCapacity(double ah) => Guarded("capacity", () =>
        {
            _options.CapacityAh = Math.Max(0, Math.Min(2000, ah));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyCapacity, _options.CapacityAh);
            _persistSoon?.Invoke();
            _timeLeft.Reset(); // show the new time left at once
            Log.Info(_options.CapacityAh > 0
                ? string.Format(CultureInfo.InvariantCulture, "capacity set to {0:0.0} Ah (BATT_CAPACITY not used)", _options.CapacityAh)
                : "capacity from BATT_CAPACITY");
        });

        private void OnPackEvent(PackEvent pack)
        {
            if (pack == PackEvent.NewPack || pack == PackEvent.CounterReset)
            {
                _extra.NewPack();  // a new pack (or a rebooted count): its own extra-load count; a resting-voltage update keeps it
            }

            if (pack == PackEvent.NewPack)
            {
                Log.Info(string.Format(CultureInfo.InvariantCulture,
                    "new battery pack detected (resting voltage {0:0.00} V): used count restarts at {1:0} mAh of the flight controller's count",
                    _pack.ReferenceV, _pack.BaselineMah));
            }
            else if (pack == PackEvent.CounterReset)
            {
                Log.Info("flight controller's used-mAh count went back (reboot): used count follows it from 0");
            }

            _timeLeft.Reset(); // the used count restarted: show the new time left at once

            SavePackState();
        }

        private void SavePackState()
        {
            try
            {
                _options.PackBaselineMah = _pack.BaselineMah;
                _options.PackReferenceV = _pack.ReferenceV;
                _options.PackExtraMah = _extra.Mah;
                _options.SavePackState(_store);
                _persistSoon?.Invoke(); // the disk write happens off Mission Planner's UI thread
            }
#pragma warning disable CA1031 // settings must never break the display
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not store battery pack state", ex);
            }
        }

        private void SaveOptions(bool closing)
        {
            try
            {
                if (WindowState == FormWindowState.Normal && Width > 0 && Height > 0)
                {
                    _options.Bounds = ToPixel(Bounds);
                }

                _options.SaveWindowState(_store);
                _options.PackBaselineMah = _pack.BaselineMah;
                _options.PackReferenceV = _pack.ReferenceV;
                _options.PackExtraMah = _extra.Mah;
                _options.SavePackState(_store);
                (closing && ShuttingDown ? _persist : _persistSoon)?.Invoke(); // only shutdown writes on this thread
            }
#pragma warning disable CA1031 // settings must never block closing the window
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not store window settings", ex);
            }
        }

        private static QuickDataOptions LoadOptions(ISettingsStore store)
        {
            try
            {
                return QuickDataOptions.Load(store);
            }
#pragma warning disable CA1031 // defaults are always safe
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not read settings, using defaults", ex);
                return new QuickDataOptions();
            }
        }

        /// <summary>One-line cause for the footer; full details go to the log.</summary>
        internal static string ShortReason(Exception ex) =>
            ex is MissingMemberException ? ex.Message : ex.GetType().Name;

        private static PixelRect ToPixel(Rectangle r) => new PixelRect(r.X, r.Y, r.Width, r.Height);

        private static Rectangle ToRect(PixelRect r) => new Rectangle(r.X, r.Y, r.Width, r.Height);

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _timer.Dispose();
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
