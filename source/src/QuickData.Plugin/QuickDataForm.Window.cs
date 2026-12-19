// Window: Win32 behaviour (never activated, hit testing, DPI, size and placement), painting and the mouse.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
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
                if (_layered)
                {
                    cp.ExStyle |= WsExLayered; // the picture comes from UpdateLayeredWindow; a drop shadow would show as a box
                }
                else
                {
                    cp.ClassStyle |= CsDropShadow;
                }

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
                if (_layered)
                {
                    return; // a layered window is not painted: PresentLayered shows its picture
                }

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

        private void OnMonitorDpiChanged()
        {
            _dpiCache = QueryDpiScale();
            _layoutCache = null;
            float dpi = DpiScale;
            ApplySizeLimits(dpi);
            ApplyShape();
            Invalidate();
        }

        // The window's shape: a rounded region (managed WinForms, no P/Invoke), or none. Rebuilt only
        // when the size, the DPI or the setting changed. The edge is not anti-aliased: pixel-stepped corners.
        private bool _shapeRounded;
        private int _shapeW, _shapeH;
        private float _shapeDpi;

        /// <summary>Gives the window rounded corners, or square ones, as the setting says.</summary>
        internal void ApplyShape()
        {
            bool on = _options.RoundedCorners;
            float dpi = DpiScale;
            if (on == _shapeRounded && Width == _shapeW && Height == _shapeH && dpi == _shapeDpi)
            {
                return;
            }

            _shapeRounded = on;
            _shapeW = Width;
            _shapeH = Height;
            _shapeDpi = dpi;
            Region? old = Region;
            if (on && Width > 0 && Height > 0)
            {
                using GraphicsPath path = RoundedShape.Path(Width, Height, RoundedShape.RadiusPx * dpi);
                Region = new Region(path);
            }
            else
            {
                Region = null;
            }

            old?.Dispose();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            Guarded("shape", ApplyShape);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e); // after a move or resize: store in the plugin's own file
            Guarded("resize end", () => SaveOptions(closing: false));
        }

        private static PixelRect ToPixel(Rectangle r) => new PixelRect(r.X, r.Y, r.Width, r.Height);

        private static Rectangle ToRect(PixelRect r) => new Rectangle(r.X, r.Y, r.Width, r.Height);
    }
}
