namespace QuickData.Plugin.Tests
{
    /// <summary>Small text helpers for assertions.</summary>
    internal static class TestText
    {
        /// <summary>The used part of the Used field ("64.00 / 21.375" → "21.375"; "--" stays "--").</summary>
        public static string UsedPart(this string value)
        {
            int slash = value.LastIndexOf('/');
            return slash < 0 ? value : value.Substring(slash + 1).Trim();
        }
    }
}
