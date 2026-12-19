// The see-through background: a layered window shows a picture the plugin hands to Windows, so the
// background can have its own opacity while the cards and the text stay solid.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace QuickData.Plugin
{
    /// <summary>
    /// The six Win32 calls of the see-through background (owner-approved exception to "no P/Invoke", 2026-12-20).
    /// They only draw this plugin's own window: nothing here touches Mission Planner or the vehicle.
    /// </summary>
    internal static class NativeMethods
    {
        private const string User32 = "user32.dll";
        private const string Gdi32 = "gdi32.dll";

        /// <summary>BITMAPINFOHEADER: a 32-bit top-down picture (negative height).</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ClrUsed;
            public int ClrImportant;
        }

        /// <summary>BLENDFUNCTION.</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct BlendFunction
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

#pragma warning disable CA5392 // user32 and gdi32 are known system libraries, always loaded from System32
        [DllImport(User32, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref Size psize, IntPtr hdcSrc, ref Point pptSrc, int crKey, ref BlendFunction pblend, int dwFlags);

        [DllImport(Gdi32, ExactSpelling = true)]
        internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport(Gdi32, ExactSpelling = true)]
        internal static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport(Gdi32, ExactSpelling = true)]
        internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport(Gdi32, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteObject(IntPtr obj);

        [DllImport(Gdi32, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeleteDC(IntPtr hdc);
#pragma warning restore CA5392
    }

    /// <summary>
    /// The picture of a layered window. The renderer paints into an ordinary opaque bitmap (so the text keeps
    /// its ClearType smoothing); each pixel equal to the background colour then gets the chosen opacity and every
    /// other pixel (cards, text, icons) is solid, and the result is copied into a Windows bitmap and shown.
    /// Only the changed rectangle is converted. The text edges and the link dot are blended with the background
    /// colour, so a 1 px rim of it stays visible at low opacity.
    /// </summary>
    internal sealed class LayeredSurface : IDisposable
    {
        private const int UlwAlpha = 2;
        private const int HeaderSize = 40;
        private const int SolidAlpha = 255;
        private const int ClearAlpha = 1; // not 0: Windows lets the mouse through a pixel with alpha 0, and the window must stay draggable

        private IntPtr _dc;
        private IntPtr _dib;
        private IntPtr _old;
        private IntPtr _bits;
        private int _w;
        private int _h;
        private Bitmap? _work;
        private int[] _row = Array.Empty<int>();

        /// <summary>True once a call failed in this session: windows then stay solid.</summary>
        internal static bool Failed { get; set; }

        /// <summary>The see-through background can be used (Windows, and no call has failed).</summary>
        internal static bool Supported => !Failed && Environment.OSVersion.Platform == PlatformID.Win32NT;

        /// <summary>The opaque bitmap the renderer paints into; valid after <see cref="Resize"/>.</summary>
        internal Bitmap Work => _work ?? throw new InvalidOperationException("layered surface not sized");

        /// <summary>Makes the surface this size. True when it was rebuilt (nothing on it is valid then).</summary>
        internal bool Resize(int width, int height)
        {
            if (_work != null && width == _w && height == _h)
            {
                return false;
            }

            Release();
            var header = new NativeMethods.BitmapInfoHeader { Size = HeaderSize, Width = width, Height = -height, Planes = 1, BitCount = 32 };
            _dc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
            if (_dc != IntPtr.Zero)
            {
                _dib = NativeMethods.CreateDIBSection(_dc, ref header, 0, out _bits, IntPtr.Zero, 0);
            }

            if (_dib == IntPtr.Zero)
            {
                Release();
                throw new InvalidOperationException("could not create the picture of the window");
            }

            _old = NativeMethods.SelectObject(_dc, _dib);
            _work = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            _row = new int[width];
            _w = width;
            _h = height;
            return true;
        }

        /// <summary>Converts the changed rectangle of <see cref="Work"/> and shows the picture in the window.</summary>
        /// <param name="hwnd">The layered window.</param>
        /// <param name="dirty">What changed since the last call.</param>
        /// <param name="background">The window background colour: the pixels of exactly this colour get the opacity.</param>
        /// <param name="opacityPct">0 (clear) to 100 (solid).</param>
        internal void Present(IntPtr hwnd, Rectangle dirty, Color background, int opacityPct)
        {
            Rectangle d = Rectangle.Intersect(dirty, new Rectangle(0, 0, _w, _h));
            if (d.Width > 0 && d.Height > 0)
            {
                int bgRgb = background.ToArgb() & 0xFFFFFF;
                int bgArgb = BackgroundArgb(background, opacityPct);
                BitmapData src = Work.LockBits(d, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < d.Height; y++)
                    {
                        Marshal.Copy(src.Scan0 + (y * src.Stride), _row, 0, d.Width);
                        KeyRow(_row, d.Width, bgRgb, bgArgb);
                        Marshal.Copy(_row, 0, _bits + ((((d.Y + y) * _w) + d.X) * 4), d.Width);
                    }
                }
                finally
                {
                    Work.UnlockBits(src);
                }
            }

            var size = new Size(_w, _h);
            var from = Point.Empty;
            var blend = new NativeMethods.BlendFunction { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = SolidAlpha, AlphaFormat = 1 };
            if (!NativeMethods.UpdateLayeredWindow(hwnd, IntPtr.Zero, IntPtr.Zero, ref size, _dc, ref from, 0, ref blend, UlwAlpha))
            {
                throw new InvalidOperationException("Windows did not accept the picture of the window");
            }
        }

        /// <summary>The background as a premultiplied ARGB pixel: alpha from the percentage (0 % is 1/255, not 0).</summary>
        internal static int BackgroundArgb(Color background, int opacityPct)
        {
            int a = opacityPct >= 100 ? SolidAlpha : opacityPct <= 0 ? ClearAlpha : (int)Math.Round(SolidAlpha * opacityPct / 100.0);
            int r = ((background.R * a) + 127) / 255;
            int g = ((background.G * a) + 127) / 255;
            int b = ((background.B * a) + 127) / 255;
            return (a << 24) | (r << 16) | (g << 8) | b;
        }

        /// <summary>Gives each pixel its alpha: the background colour becomes <paramref name="backgroundArgb"/>, anything else is solid.</summary>
        internal static void KeyRow(int[] row, int count, int backgroundRgb, int backgroundArgb)
        {
            for (int i = 0; i < count; i++)
            {
                int c = row[i] & 0xFFFFFF;
                row[i] = c == backgroundRgb ? backgroundArgb : c | unchecked((int)0xFF000000);
            }
        }

        // A finalizer only as a safety net: the window disposes the surface.
        ~LayeredSurface() => FreeHandles();

        private void Release()
        {
            FreeHandles();
            _work?.Dispose();
            _work = null;
            _w = _h = 0;
        }

        private void FreeHandles()
        {
            if (_dc != IntPtr.Zero && _old != IntPtr.Zero)
            {
                NativeMethods.SelectObject(_dc, _old);
            }

            if (_dib != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(_dib);
            }

            if (_dc != IntPtr.Zero)
            {
                NativeMethods.DeleteDC(_dc);
            }

            _dc = _dib = _old = _bits = IntPtr.Zero;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            Release();
            GC.SuppressFinalize(this);
        }
    }
}
