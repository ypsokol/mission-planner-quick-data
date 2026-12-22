// Window: scale (monitor DPI and interface size), size limits and the place on the screen.
using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
    {
        /// <summary>Scale of everything drawn: monitor DPI / 96 × the interface size. Works on .NET Framework 4.7+ and on Mono (which lacks DeviceDpi).</summary>
        internal float DpiScale
        {
            get
            {
                if (_dpiCache <= 0)
                {
                    _dpiCache = QueryDpiScale() * _options.InterfaceSizePct / 100f; // cached; cleared on WM_DPICHANGED and a size choice
                }

                return _dpiCache;
            }
        }

        /// <summary>The monitor's part of <see cref="DpiScale"/>, without the interface size.</summary>
        private float MonitorScale => DpiScale * 100f / _options.InterfaceSizePct;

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
                Rectangle place = FitToScreen(InitialBounds(DpiScale));
                ApplySizeLimits(DpiScale);
                Bounds = place;
            });
            RefreshNow();
            _timer.Start();
        }

        /// <summary>
        /// A saved interface size too big for this screen (for example started on the laptop's own screen):
        /// 100 % for this session; the saved choice stays.
        /// </summary>
        private Rectangle FitToScreen(Rectangle place)
        {
            if (SizeFits(_options.InterfaceSizePct, MonitorScale, Screen.FromRectangle(place).WorkingArea.Height))
            {
                return place;
            }

            Log.Info(string.Format(CultureInfo.InvariantCulture, "interface size {0} % does not fit on this screen: using 100 %", _options.InterfaceSizePct));
            _options.InterfaceSizePct = 100;
            _dpiCache = -1f;
            return new Rectangle(place.X, place.Y, (int)(WindowLayout.BaseWidth * DpiScale), (int)(WindowLayout.BaseHeight * DpiScale));
        }

        /// <summary>Work area of every screen, the primary first.</summary>
        private static PixelRect[] WorkAreas() => Screen.AllScreens
            .OrderByDescending(s => s.Primary)
            .Select(s => ToPixel(s.WorkingArea))
            .ToArray();

        /// <summary>
        /// True when the whole window fits on its screen at this interface size. Windows limits a window to about the
        /// screen's height, and the footer would then cover the GPS rows. 100 % and less are always allowed, as before.
        /// </summary>
        internal bool SizeFits(int percent) =>
            SizeFits(percent, MonitorScale, Screen.FromRectangle(Bounds).WorkingArea.Height);

        /// <summary>As above, for a monitor scale and a work-area height in pixels.</summary>
        internal static bool SizeFits(int percent, float monitorScale, int workHeight) =>
            percent <= 100 || WindowLayout.BaseHeight * monitorScale * percent / 100f <= workHeight;

        /// <summary>Interface size changed: the window keeps its shape and its docked side, and its top row stays on the screen.</summary>
        private void Rescale()
        {
            float before = DpiScale;
            _dpiCache = -1f;
            _layoutCache = null;
            float ratio = DpiScale / before;
            PixelRect area = ToPixel(Screen.FromRectangle(Bounds).WorkingArea);
            PixelRect target = WindowPlacement.Resize(ToPixel(Bounds), (int)Math.Round(Width * ratio), (int)Math.Round(Height * ratio), WorkAreas());
            ApplySizeLimits(DpiScale);
            // Only the position comes from Clamp: on a screen too low even for 100 % the window must not lose rows.
            PixelRect at = WindowPlacement.Clamp(target, area);
            Bounds = new Rectangle(at.X, at.Y, target.Width, target.Height);
            ApplyShape();
            Invalidate();
        }

        private Rectangle InitialBounds(float dpi)
        {
            PixelRect[] areas = WorkAreas();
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

        private void OnMonitorDpiChanged()
        {
            _dpiCache = -1f;
            _layoutCache = null;
            ApplySizeLimits(DpiScale);
            ApplyShape();
            Invalidate();
        }

        private static PixelRect ToPixel(Rectangle r) => new PixelRect(r.X, r.Y, r.Width, r.Height);

        private static Rectangle ToRect(PixelRect r) => new Rectangle(r.X, r.Y, r.Width, r.Height);
    }
}
