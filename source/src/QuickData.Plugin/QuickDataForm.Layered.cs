// Window: the see-through background. At 100 % the window paints as always; below that it is a layered
// window whose picture is handed to Windows after each change (see LayeredSurface).
using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
    {
        private const int WsExLayered = 0x00080000;

        private bool _layered;          // the window handle was made with the layered style
        private bool _presentAll;       // the next picture is the whole window
        private Rectangle _dirty;       // what changed since the last picture
        private LayeredSurface? _surface;
        private Timer? _presentTimer;   // one short timer collects the changes of a tick into one picture

        /// <summary>The window is layered (the background can be see-through); for tests.</summary>
        internal bool IsLayered => _layered;

        /// <summary>Pictures handed to Windows so far (for tests and diagnostics).</summary>
        internal long LayeredPresents { get; private set; }

        private bool WantLayered => _options.BackgroundOpacityPct < 100 && LayeredSurface.Supported;

        /// <summary>Makes the window layered or plain as the opacity setting says; a new window handle is needed to change the style.</summary>
        private void ApplyLayered()
        {
            bool want = WantLayered;
            if (want == _layered)
            {
                return; // for example 80 % to 60 %: only the next picture changes
            }

            _layered = want;
            if (!want)
            {
                _presentTimer?.Stop();
                _dirty = Rectangle.Empty;
                _surface?.Dispose();
                _surface = null;
            }

            if (IsHandleCreated && !IsDisposed)
            {
                RecreateHandle();
                _shapeW = -1; // a new handle: the rounded shape is set again
                ApplyShape();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_layered)
            {
                RequestPicture(true, Rectangle.Empty);
            }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (_layered && Visible)
            {
                RequestPicture(true, Rectangle.Empty);
            }
        }

        // A layered window gets no WM_PAINT: every invalidation is turned into a picture instead.
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            base.OnInvalidated(e);
            if (_layered)
            {
                RequestPicture(false, e.InvalidRect);
            }
        }

        private void RequestPicture(bool all, Rectangle area)
        {
            try
            {
                _presentAll |= all;
                _dirty = _dirty.IsEmpty ? area : Rectangle.Union(_dirty, area);
                if (_presentTimer == null)
                {
                    _presentTimer = new Timer { Interval = 15 };
                    _presentTimer.Tick += (s, e) => PresentLayered();
                }

                if (!_presentTimer.Enabled)
                {
                    _presentTimer.Start();
                }
            }
#pragma warning disable CA1031 // an invalidation must never throw into WinForms
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LayeredFailed(ex);
            }
        }

        private void PresentLayered()
        {
            _presentTimer?.Stop();
            try
            {
                Fault("present");
                Size size = ClientSize;
                if (!_layered || !IsHandleCreated || IsDisposed || size.Width < 1 || size.Height < 1)
                {
                    return;
                }

                _surface ??= new LayeredSurface();
                var full = new Rectangle(Point.Empty, size);
                bool rebuilt = _surface.Resize(size.Width, size.Height);
                Rectangle area = rebuilt || _presentAll ? full : Rectangle.Intersect(_dirty, full);
                _presentAll = false;
                _dirty = Rectangle.Empty;
                if (area.Width <= 0 || area.Height <= 0)
                {
                    return;
                }

                using (Graphics g = Graphics.FromImage(_surface.Work))
                {
                    g.SetClip(area);
                    _renderer.Paint(g, CurrentLayout, _state, WindowTitle, TopMost, _hover, area);
                }

                _surface.Present(Handle, area, Theme.Background, _options.BackgroundOpacityPct);
                LayeredPresents++;
            }
#pragma warning disable CA1031 // painting must never throw into WinForms
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LayeredFailed(ex);
            }
        }

        // Any failure: log it and give the window its solid background back (the choice stays saved).
        private void LayeredFailed(Exception ex)
        {
            CaughtFaults++;
            LayeredSurface.Failed = true;
            Log.Warn("see-through background failed; the window is solid now", ex);
            Guarded("solid fallback", () =>
            {
                ApplyLayered();
                Invalidate();
            });
        }

        private void DisposeLayered()
        {
            _presentTimer?.Dispose();
            _surface?.Dispose();
        }
    }
}
