namespace QuickData.Plugin
{
    /// <summary>
    /// Names that must differ between the normal build and the side-by-side preview build
    /// (built with -p:QuickDataEdition=Preview as QuickDataPlugin.Preview.dll), so both can be
    /// installed in Mission Planner at once: their own menu entry, window title, settings file and
    /// log tag. The preview reads the normal settings file only once, to copy it for a first start.
    /// </summary>
    internal static class Edition
    {
#if QUICKDATA_PREVIEW
        /// <summary>True in the side-by-side preview build.</summary>
        public const bool IsPreview = true;
        /// <summary>Plugin name shown in Mission Planner's plugin list.</summary>
        public const string PluginName = "Quick Data (new)";
        /// <summary>Menu entry on the Flight Data map.</summary>
        public const string MenuText = "Quick Data window (new)";
        /// <summary>Window title.</summary>
        public const string WindowTitle = "Quick Data · new";
        /// <summary>Settings file name in %LOCALAPPDATA%\QuickData.</summary>
        public const string SettingsFile = "settings-new.ini";
        /// <summary>Prefix of log lines.</summary>
        public const string LogPrefix = "QuickData(new): ";
#else
        /// <summary>True in the side-by-side preview build.</summary>
        public const bool IsPreview = false;
        /// <summary>Plugin name shown in Mission Planner's plugin list.</summary>
        public const string PluginName = "Quick Data";
        /// <summary>Menu entry on the Flight Data map.</summary>
        public const string MenuText = "Quick Data window";
        /// <summary>Window title.</summary>
        public const string WindowTitle = "Quick Data";
        /// <summary>Settings file name in %LOCALAPPDATA%\QuickData.</summary>
        public const string SettingsFile = "settings.ini";
        /// <summary>Prefix of log lines.</summary>
        public const string LogPrefix = "QuickData: ";
#endif
        /// <summary>The normal build's settings file name (the preview copies it on its first start).</summary>
        public const string MainSettingsFile = "settings.ini";
    }
}
