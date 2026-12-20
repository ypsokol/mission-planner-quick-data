namespace QuickData.Core
{
    /// <summary>Number checks shared by the trackers (.NET Framework has no double.IsFinite).</summary>
    internal static class Numbers
    {
        /// <summary>True for any number except NaN and ±infinity.</summary>
        public static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
