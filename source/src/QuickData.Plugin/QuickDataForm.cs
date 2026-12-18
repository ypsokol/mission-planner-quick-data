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
            _renderer.BatteryMarks = (_options.RemainWarningPct / 100.0, _options.RemainCriticalPct / 100.0);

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
        private const double PackResetSeconds = 5;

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
        internal bool NewPackAvailable => _state.Link == LinkState.Ok && _tracking.CanResetPack(_clock());

        /// <summary>Brings the menu up to date just before it opens.</summary>
        internal void UpdateMenu() => Guarded("menu", UpdateMenuCore);

        private void UpdateMenuCore()
        {
            _menuUsed = true;
            Plugin.WindowMenu.Shared.Prepare(this, TopMost, NewPackAvailable, _options.ExtraLoadW, _options.CapacityAh,
                _tracking.ParamCapacityMah / 1000.0, _options.CapacityPresetsAh);
        }

        /// <summary>The pilot confirmed a new pack: the used count restarts from the flight controller's current count.</summary>
        internal void ConfirmNewPack() => Guarded("new pack", () =>
        {
            if (!NewPackAvailable || !_tracking.ManualNewPack(_clock()))
            {
                Log.Info("new pack not set: no live used count");
                return;
            }

            Log.Info(string.Format(CultureInfo.InvariantCulture,
                "new battery pack set by hand: used count restarts at {0:0} mAh of the flight controller's count", _tracking.Pack.BaselineMah));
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

        private void StoreOpenState(bool open, bool persist = false) => SettingsWrite("could not store the open state", () =>
        {
            QuickDataOptions.SaveOpenAtStart(_store, open);
            if (persist)
            {
                _persistSoon?.Invoke();
            }
        });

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

        /// <summary>Menu choice: the extra load, watts (written to the plugin's own settings only).</summary>
        internal void ChooseExtraLoad(double watts) => Guarded("extra load", () =>
        {
            _options.ExtraLoadW = Math.Max(0, Math.Min(2000, watts));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyExtraLoad, _options.ExtraLoadW);
            SavePackState(); // the extra mAh counted so far is stored now (minute saves stop when Off)
            _tracking.ExtraSaved(_clock());
            Log.Info(string.Format(CultureInfo.InvariantCulture, "extra load set to {0:0.#} W", _options.ExtraLoadW));
        });

        /// <summary>Menu choice: the capacity, Ah (0 = BATT_CAPACITY). Only the plugin's maths; the copter's parameter is untouched.</summary>
        internal void ChooseCapacity(double ah) => Guarded("capacity", () =>
        {
            _options.CapacityAh = Math.Max(0, Math.Min(2000, ah));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyCapacity, _options.CapacityAh);
            _persistSoon?.Invoke();
            _tracking.RestartTimeLeft(); // show the new time left at once
            Log.Info(_options.CapacityAh > 0
                ? string.Format(CultureInfo.InvariantCulture, "capacity set to {0:0.0} Ah (BATT_CAPACITY not used)", _options.CapacityAh)
                : "capacity from BATT_CAPACITY");
        });

        // The counts were already restarted by the tracking; here it is logged and saved.
        private void OnPackEvent(PackEvent pack)
        {
            if (pack == PackEvent.NewPack)
            {
                Log.Info(string.Format(CultureInfo.InvariantCulture,
                    "new battery pack detected (resting voltage {0:0.00} V): used count restarts at {1:0} mAh of the flight controller's count",
                    _tracking.Pack.ReferenceV, _tracking.Pack.BaselineMah));
            }
            else if (pack == PackEvent.CounterReset)
            {
                Log.Info("flight controller's used-mAh count went back (reboot): used count follows it from 0");
            }

            SavePackState();
        }

        private void SavePackState() => SettingsWrite("could not store battery pack state", () =>
        {
            WritePackState();
            _persistSoon?.Invoke(); // the disk write happens off Mission Planner's UI thread
        });

        // Into the store in memory only; the callers decide when it reaches the disk.
        private void WritePackState()
        {
            _options.PackBaselineMah = _tracking.Pack.BaselineMah;
            _options.PackReferenceV = _tracking.Pack.ReferenceV;
            _options.PackExtraMah = _tracking.Extra.Mah;
            _options.SavePackState(_store);
        }

        private void SaveOptions(bool closing) => SettingsWrite("could not store window settings", () =>
        {
            if (WindowState == FormWindowState.Normal && Width > 0 && Height > 0)
            {
                _options.Bounds = ToPixel(Bounds);
            }

            _options.SaveWindowState(_store);
            WritePackState();
            (closing && ShuttingDown ? _persist : _persistSoon)?.Invoke(); // only shutdown writes on this thread
        });

        /// <summary>
        /// A settings write: a broken settings file must never affect the window or block closing it.
        /// Every failure is logged (unlike <see cref="Guarded"/>, which logs once per entry point and counts faults).
        /// </summary>
        private static void SettingsWrite(string failure, Action write)
        {
            try
            {
                write();
            }
#pragma warning disable CA1031 // see the summary
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn(failure, ex);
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
        private static string ShortReason(Exception ex) =>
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
