using System.Drawing.Drawing2D;

namespace QuickData.Plugin
{
    /// <summary>The outline of the window with rounded corners, for its shape and its border.</summary>
    internal static class RoundedShape
    {
        /// <summary>Corner radius at 96 DPI, pixels.</summary>
        public const float RadiusPx = 8f;

        /// <summary>A rounded rectangle from (0, 0) of the given size; the caller disposes it.</summary>
        public static GraphicsPath Path(float width, float height, float radius)
        {
            float r = System.Math.Max(0.5f, System.Math.Min(radius, System.Math.Min(width, height) / 2f));
            float dia = 2 * r;
            var path = new GraphicsPath();
            path.AddArc(0, 0, dia, dia, 180, 90);
            path.AddArc(width - dia, 0, dia, dia, 270, 90);
            path.AddArc(width - dia, height - dia, dia, dia, 0, 90);
            path.AddArc(0, height - dia, dia, dia, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
