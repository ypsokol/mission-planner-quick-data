using System;
using System.Globalization;

namespace QuickData.Core
{
    /// <summary>Key/value persistence: the plugin's own settings file (never Mission Planner's settings).</summary>
    public interface ISettingsStore
    {
        /// <summary>Returns the stored value or null.</summary>
        string? Read(string key);
        /// <summary>Stores a value in memory.</summary>
        void Write(string key, string value);
    }

    /// <summary>Saved window position and size, in screen pixels.</summary>
    public readonly struct PixelRect : IEquatable<PixelRect>
    {
        /// <summary>Creates a rectangle.</summary>
        public PixelRect(int x, int y, int width, int height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        /// <summary>Left.</summary>
        public int X { get; }
        /// <summary>Top.</summary>
        public int Y { get; }
        /// <summary>Width.</summary>
        public int Width { get; }
        /// <summary>Height.</summary>
        public int Height { get; }
        /// <summary>Right edge (exclusive).</summary>
        public int Right => X + Width;
        /// <summary>Bottom edge (exclusive).</summary>
        public int Bottom => Y + Height;

        /// <summary>Area of overlap with another rectangle, 0 if none.</summary>
        public long IntersectionArea(PixelRect other)
        {
            long w = Math.Min(Right, other.Right) - Math.Max(X, other.X);
            long h = Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y);
            return w > 0 && h > 0 ? w * h : 0;
        }

        /// <inheritdoc />
        public bool Equals(PixelRect other) => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;
        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is PixelRect r && Equals(r);
        /// <inheritdoc />
        public override int GetHashCode() => unchecked((((X * 397) ^ Y) * 397 ^ Width) * 397 ^ Height);
        /// <summary>Equality operator.</summary>
        public static bool operator ==(PixelRect a, PixelRect b) => a.Equals(b);
        /// <summary>Inequality operator.</summary>
        public static bool operator !=(PixelRect a, PixelRect b) => !a.Equals(b);
        /// <inheritdoc />
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", X, Y, Width, Height);
    }

    /// <summary>
    /// User-tunable settings. Every value is validated on load; anything missing
    /// or invalid falls back to the default, so a damaged settings file can never
    /// stop the plugin.
    /// </summary>
    public sealed class QuickDataOptions
    {
        internal const string Prefix = "QuickData_";
        /// <summary>Config key: red below this voltage.</summary>
        public const string KeyCritical = Prefix + "BattCriticalV";
        /// <summary>Config key: yellow below this voltage.</summary>
        public const string KeyWarning = Prefix + "BattWarnV";
        /// <summary>Config key: current turns yellow at or above this (amps).</summary>
        public const string KeyCurrentWarning = Prefix + "CurrentWarnA";
        /// <summary>Config key: current turns red at or above this (amps).</summary>
        public const string KeyCurrentCritical = Prefix + "CurrentCriticalA";
        /// <summary>Config key: averaging window for the current colour, seconds (0 = instant).</summary>
        public const string KeyCurrentAverage = Prefix + "CurrentAvgSeconds";
        /// <summary>Config key: seconds without packets before values grey out.</summary>
        public const string KeyStale = Prefix + "StaleSeconds";
        /// <summary>Config key: refresh rate in Hz.</summary>
        public const string KeyRefresh = Prefix + "RefreshHz";
        /// <summary>Config key: always-on-top pin.</summary>
        public const string KeyTopMost = Prefix + "TopMost";

        /// <summary>Config key: the window was open when Mission Planner last closed, so it opens again at start.</summary>
        public const string KeyOpenAtStart = Prefix + "OpenAtStart";
        /// <summary>Config key: settings format version, written by 1.1.2 and later.</summary>
        public const string KeyVersion = Prefix + "SettingsVersion";
        /// <summary>
        /// 2: 1.1.2 to 1.6.x. 3: 1.7.0 to 2.3.x, compact layout. 4: the 2.4.0 tile preview (another
        /// shape). 5: 2.4.0, the compact layout again. Bounds saved with another layout keep their
        /// position but take the default size.
        /// </summary>
        internal const string CurrentVersion = "5";
        /// <summary>Config key: saved window bounds.</summary>
        public const string KeyBounds = Prefix + "Bounds";
        /// <summary>Config key: remaining battery turns yellow below this percentage.</summary>
        public const string KeyRemainWarning = Prefix + "RemainWarnPct";
        /// <summary>Config key: remaining battery turns red below this percentage.</summary>
        public const string KeyRemainCritical = Prefix + "RemainCriticalPct";
        /// <summary>Config key (written by the plugin): flight-controller mAh count when the current pack was fitted.</summary>
        public const string KeyPackBaseline = Prefix + "PackBaselineMah";
        /// <summary>Config key (written by the plugin): lowest resting voltage of the current pack.</summary>
        public const string KeyPackReference = Prefix + "PackRestV";
        /// <summary>Config key (written by the plugin): the extra load's charge added to the current pack, mAh.</summary>
        public const string KeyPackExtra = Prefix + "PackExtraMah";

        /// <summary>Config key: capacity used instead of BATT_CAPACITY, Ah (0 or missing: BATT_CAPACITY).</summary>
        public const string KeyCapacity = Prefix + "CapacityAh";

        /// <summary>Config key: battery cells in series; only turns the cell voltages of the settings window into pack volts.</summary>
        public const string KeyCells = Prefix + "Cells";
        /// <summary>Default cells in series.</summary>
        public const int DefaultCells = 14;
        /// <summary>Most cells in series offered.</summary>
        public const int MaxCells = 30;
        /// <summary>Config key: name of the battery profile in use.</summary>
        public const string KeyProfile = Prefix + "Profile";
        /// <summary>Config key: every saved battery profile (see <see cref="BatteryProfile.FormatAll"/>).</summary>
        public const string KeyProfiles = Prefix + "Profiles";

        /// <summary>Config key: interface size, percent of the design size (default 100).</summary>
        public const string KeyInterfaceSize = Prefix + "InterfaceSizePct";

        /// <summary>Config key: how opaque the window background is, percent (0–100; default 100 = solid). Cards and text stay solid.</summary>
        public const string KeyBackgroundOpacity = Prefix + "BackgroundOpacityPct";

        /// <summary>Config key: rounded window corners (true / false; default false).</summary>
        public const string KeyRoundedCorners = Prefix + "RoundedCorners";

        /// <summary>Config key: name of the colour theme chosen in the ⋯ menu (missing or unknown: the default theme).</summary>
        public const string KeyTheme = Prefix + "Theme";

        /// <summary>Config key: a load the battery sensor does not measure, watts; added to Used while data is live (0 = off).</summary>
        public const string KeyExtraLoad = Prefix + "ExtraLoadW";
        /// <summary>Default unmeasured load, watts.</summary>
        public const double DefaultExtraLoadW = 50.0; // 100 W in 2.5.8–2.5.11, 60 W in 2.5.12; written only when chosen in the ⋯ menu

        /// <summary>Config key: Time left (and the Manual ETA margin) turns yellow below this many minutes. The key keeps its old name so saved settings still apply.</summary>
        public const string KeyMarginWarning = Prefix + "MarginWarnMin";
        /// <summary>Config key: Time left (and the Manual ETA margin) turns red below this many minutes.</summary>
        public const string KeyMarginCritical = Prefix + "MarginCriticalMin";
        /// <summary>Default yellow threshold for Time left, minutes.</summary>
        public const double DefaultMarginWarningMin = 10.0;
        /// <summary>Default red threshold for Time left, minutes.</summary>
        public const double DefaultMarginCriticalMin = 5.0;

        /// <summary>Config key: GPS health turns yellow above this horizontal accuracy, metres.</summary>
        public const string KeyGpsAccWarning = Prefix + "GpsAccWarnM";
        /// <summary>Config key: GPS health turns red above this horizontal accuracy, metres.</summary>
        public const string KeyGpsAccCritical = Prefix + "GpsAccCriticalM";
        /// <summary>Config key: GPS health turns yellow above this speed accuracy, m/s.</summary>
        public const string KeyGpsSpeedAccWarning = Prefix + "GpsSpeedAccWarnMps";
        /// <summary>Config key: GPS health turns red above this speed accuracy, m/s.</summary>
        public const string KeyGpsSpeedAccCritical = Prefix + "GpsSpeedAccCriticalMps";
        /// <summary>Default yellow horizontal accuracy, metres.</summary>
        public const double DefaultGpsAccWarningM = 2.5;
        /// <summary>Default red horizontal accuracy, metres (ArduPilot's own pre-arm limit).</summary>
        public const double DefaultGpsAccCriticalM = 5.0;
        /// <summary>Default yellow speed accuracy, m/s.</summary>
        public const double DefaultGpsSpeedAccWarningMps = 0.5;
        /// <summary>Default red speed accuracy, m/s (ArduPilot's own pre-arm limit).</summary>
        public const double DefaultGpsSpeedAccCriticalMps = 1.0;

        /// <summary>Config key: Ground speed turns yellow from this speed, m/s.</summary>
        public const string KeyGroundSpeedWarning = Prefix + "GroundSpeedWarningMps";
        /// <summary>Config key: Ground speed turns red from this speed, m/s.</summary>
        public const string KeyGroundSpeedCritical = Prefix + "GroundSpeedCriticalMps";
        /// <summary>Default yellow ground speed, m/s (from 25 m/s, 90 km/h).</summary>
        public const double DefaultGroundSpeedWarningMps = 25.0;
        /// <summary>Default red ground speed, m/s (from 36 m/s, about 130 km/h).</summary>
        public const double DefaultGroundSpeedCriticalMps = 36.0;

        /// <summary>Default yellow threshold for remaining battery, percent.</summary>
        public const double DefaultRemainWarningPct = 30.0;
        /// <summary>Default red threshold for remaining battery, percent.</summary>
        public const double DefaultRemainCriticalPct = 20.0;

        /// <summary>Default red threshold, volts.</summary>
        public const double DefaultCriticalV = 47.9;
        /// <summary>Default yellow threshold, volts.</summary>
        public const double DefaultWarningV = 49.0;
        /// <summary>Default yellow current threshold, amps.</summary>
        public const double DefaultCurrentWarningA = 250.0; // 280 before 2.5.22
        /// <summary>Default red current threshold, amps.</summary>
        public const double DefaultCurrentCriticalA = 280.0; // 327 before 2.5.22
        /// <summary>Default current averaging window, seconds.</summary>
        public const double DefaultCurrentAverageSeconds = 3.0;
        /// <summary>Default stale timeout, seconds.</summary>
        public const double DefaultStaleSeconds = 3.0;
        /// <summary>Default refresh rate.</summary>
        public const int DefaultRefreshHz = 10;

        // Largest values accepted, wherever a value comes from: the settings file, the menu or the battery settings window.
        /// <summary>Largest capacity, Ah.</summary>
        public const double MaxCapacityAh = 2000;
        /// <summary>Largest extra load, watts.</summary>
        public const double MaxExtraLoadW = 2000;
        /// <summary>Largest current limit, amps (the smallest is 1).</summary>
        public const double MaxCurrentA = 5000;
        /// <summary>Largest ground speed limit, m/s (the smallest is 1).</summary>
        public const double MaxGroundSpeedMps = 200;
        /// <summary>Smallest interface size, percent.</summary>
        public const int MinInterfaceSizePct = 50;
        /// <summary>Largest interface size, percent.</summary>
        public const int MaxInterfaceSizePct = 200;

        /// <summary>Red when voltage is strictly below this.</summary>
        public double BatteryCriticalV { get; set; } = DefaultCriticalV;
        /// <summary>Yellow when voltage is strictly below this (and not red).</summary>
        public double BatteryWarningV { get; set; } = DefaultWarningV;
        /// <summary>Yellow when averaged current is at or above this (and not red).</summary>
        public double CurrentWarningA { get; set; } = DefaultCurrentWarningA;
        /// <summary>Red when averaged current is at or above this.</summary>
        public double CurrentCriticalA { get; set; } = DefaultCurrentCriticalA;
        /// <summary>Averaging window for the current colour; 0 colours by the instant value.</summary>
        public double CurrentAverageSeconds { get; set; } = DefaultCurrentAverageSeconds;
        /// <summary>Values grey out after this many seconds without a packet.</summary>
        public double StaleSeconds { get; set; } = DefaultStaleSeconds;
        /// <summary>Display refresh rate, 1–20 Hz.</summary>
        public int RefreshHz { get; set; } = DefaultRefreshHz;
        /// <summary>Keep the window above other applications.</summary>
        public bool TopMost { get; set; } = true;

        /// <summary>Open the window when Mission Planner starts (it was open when Mission Planner last closed).</summary>
        public bool OpenAtStart { get; set; }
        /// <summary>Last window bounds; null on first run.</summary>
        public PixelRect? Bounds { get; set; }
        /// <summary>Yellow when remaining battery is strictly below this percentage (and not red).</summary>
        public double RemainWarningPct { get; set; } = DefaultRemainWarningPct;
        /// <summary>Red when remaining battery is strictly below this percentage.</summary>
        public double RemainCriticalPct { get; set; } = DefaultRemainCriticalPct;
        /// <summary>Time left yellow below this many minutes (and not red).</summary>
        public double MarginWarningMin { get; set; } = DefaultMarginWarningMin;
        /// <summary>Time left red below this many minutes.</summary>
        public double MarginCriticalMin { get; set; } = DefaultMarginCriticalMin;
        /// <summary>GPS health yellow above this horizontal accuracy, metres (and not red).</summary>
        public double GpsAccWarningM { get; set; } = DefaultGpsAccWarningM;
        /// <summary>GPS health red above this horizontal accuracy, metres.</summary>
        public double GpsAccCriticalM { get; set; } = DefaultGpsAccCriticalM;
        /// <summary>GPS health yellow above this speed accuracy, m/s (and not red).</summary>
        public double GpsSpeedAccWarningMps { get; set; } = DefaultGpsSpeedAccWarningMps;
        /// <summary>GPS health red above this speed accuracy, m/s.</summary>
        public double GpsSpeedAccCriticalMps { get; set; } = DefaultGpsSpeedAccCriticalMps;
        /// <summary>Ground speed yellow from this speed, m/s (as shown, rounded to 2 decimals).</summary>
        public double GroundSpeedWarningMps { get; set; } = DefaultGroundSpeedWarningMps;
        /// <summary>Ground speed red from this speed, m/s (as shown, rounded to 2 decimals).</summary>
        public double GroundSpeedCriticalMps { get; set; } = DefaultGroundSpeedCriticalMps;
        /// <summary>Saved pack starting point, mAh (0 = count since flight-controller boot).</summary>
        public double PackBaselineMah { get; set; }
        /// <summary>Saved extra-load charge of the current pack, mAh.</summary>
        public double PackExtraMah { get; set; }
        /// <summary>Capacity used instead of BATT_CAPACITY, Ah; 0 = BATT_CAPACITY.</summary>
        public double CapacityAh { get; set; }
        /// <summary>Battery cells in series, 1–30.</summary>
        public int Cells { get; set; } = DefaultCells;
        /// <summary>Name of the battery profile in use; null when none was saved yet.</summary>
        public string? ProfileName { get; set; }
        /// <summary>Unmeasured load added to Used while data is live, watts (0–2000; 0 = off).</summary>
        public double ExtraLoadW { get; set; } = DefaultExtraLoadW;

        /// <summary>Opacity of the window background, percent: 100 solid, 0 clear (⋯ menu; the cards and text stay solid).</summary>
        public int BackgroundOpacityPct { get; set; } = 100;

        /// <summary>Interface size, percent: scales the whole window, texts included (⋯ menu).</summary>
        public int InterfaceSizePct { get; set; } = 100;

        /// <summary>Round the window's corners (⋯ menu).</summary>
        public bool RoundedCorners { get; set; }

        /// <summary>Name of the colour theme saved in the settings file; null when none (the plugin picks its default).</summary>
        public string? ThemeName { get; set; }
        /// <summary>Saved lowest resting voltage of the current pack; NaN when unknown.</summary>
        public double PackReferenceV { get; set; } = double.NaN;

        /// <summary>
        /// True when <see cref="Bounds"/> was saved with a layout of another shape (before 1.7.0, or the
        /// 2.4.0 tile preview, format 4): only the position should be reused, not the size.
        /// </summary>
        public bool BoundsFromOlderLayout { get; set; }

        /// <summary>Loads and validates options from the store.</summary>
        public static QuickDataOptions Load(ISettingsStore store)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            var o = new QuickDataOptions();

            if (ReadOrdered(store, KeyCritical, DefaultCriticalV, KeyWarning, DefaultWarningV, 0.1, 1000, out double crit, out double warn))
            {
                o.BatteryCriticalV = crit;
                o.BatteryWarningV = warn;
            }

            if (ReadOrdered(store, KeyCurrentWarning, DefaultCurrentWarningA, KeyCurrentCritical, DefaultCurrentCriticalA, 1, MaxCurrentA, out double cWarn, out double cCrit))
            {
                o.CurrentWarningA = cWarn;
                o.CurrentCriticalA = cCrit;
            }

            o.CurrentAverageSeconds = ReadDouble(store, KeyCurrentAverage, DefaultCurrentAverageSeconds, 0, 30);
            o.StaleSeconds = ReadDouble(store, KeyStale, DefaultStaleSeconds, 0.5, 60);
            // Versions before 1.1.2 auto-saved every option, so a "4" without a version marker is the
            // old default written by the plugin, not a user choice: use the current default instead.
            string? version = store.Read(KeyVersion);
            bool legacy = version is null;
            string? refreshText = store.Read(KeyRefresh);
            o.RefreshHz = legacy && refreshText?.Trim() == "4"
                ? DefaultRefreshHz
                : (int)ReadDouble(store, KeyRefresh, DefaultRefreshHz, 1, 20);
            o.TopMost = ReadBool(store, KeyTopMost, true);
            o.OpenAtStart = ReadBool(store, KeyOpenAtStart, false);
            o.RoundedCorners = ReadBool(store, KeyRoundedCorners, false);
            o.BackgroundOpacityPct = (int)Math.Round(ReadDouble(store, KeyBackgroundOpacity, 100, 0, 100));
            o.InterfaceSizePct = (int)Math.Round(ReadDouble(store, KeyInterfaceSize, 100, MinInterfaceSizePct, MaxInterfaceSizePct));
            o.Bounds = ParseBounds(store.Read(KeyBounds));
            if (ReadOrdered(store, KeyRemainCritical, DefaultRemainCriticalPct, KeyRemainWarning, DefaultRemainWarningPct, 0, 100, out double rCrit, out double rWarn))
            {
                o.RemainWarningPct = rWarn;
                o.RemainCriticalPct = rCrit;
            }

            if (ReadOrdered(store, KeyMarginCritical, DefaultMarginCriticalMin, KeyMarginWarning, DefaultMarginWarningMin, -600, 600, out double mCrit, out double mWarn))
            {
                o.MarginWarningMin = mWarn;
                o.MarginCriticalMin = mCrit;
            }

            if (ReadOrdered(store, KeyGpsAccWarning, DefaultGpsAccWarningM, KeyGpsAccCritical, DefaultGpsAccCriticalM, 0.01, 1000, out double gWarn, out double gCrit))
            {
                o.GpsAccWarningM = gWarn;
                o.GpsAccCriticalM = gCrit;
            }

            if (ReadOrdered(store, KeyGpsSpeedAccWarning, DefaultGpsSpeedAccWarningMps, KeyGpsSpeedAccCritical, DefaultGpsSpeedAccCriticalMps, 0.01, 100, out double vWarn, out double vCrit))
            {
                o.GpsSpeedAccWarningMps = vWarn;
                o.GpsSpeedAccCriticalMps = vCrit;
            }

            if (ReadOrdered(store, KeyGroundSpeedWarning, DefaultGroundSpeedWarningMps, KeyGroundSpeedCritical, DefaultGroundSpeedCriticalMps, 1, MaxGroundSpeedMps, out double sWarn, out double sCrit))
            {
                o.GroundSpeedWarningMps = sWarn;
                o.GroundSpeedCriticalMps = sCrit;
            }
            o.PackBaselineMah = ReadDouble(store, KeyPackBaseline, 0, 0, 1e9);
            o.PackReferenceV = ReadDouble(store, KeyPackReference, double.NaN, 1, 1000);
            o.PackExtraMah = ReadDouble(store, KeyPackExtra, 0, 0, 1e7);
            o.ExtraLoadW = ReadDouble(store, KeyExtraLoad, DefaultExtraLoadW, 0, MaxExtraLoadW);
            o.CapacityAh = ReadDouble(store, KeyCapacity, 0, 0, MaxCapacityAh);
            o.Cells = (int)Math.Round(ReadDouble(store, KeyCells, DefaultCells, 1, MaxCells));
            string? profile = store.Read(KeyProfile)?.Trim();
            o.ProfileName = string.IsNullOrEmpty(profile) ? null : profile;
            string? theme = store.Read(KeyTheme)?.Trim();
            o.ThemeName = string.IsNullOrEmpty(theme) ? null : theme;

            o.BoundsFromOlderLayout = o.Bounds != null && !(int.TryParse(version?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) && (v == 3 || v >= 5));
            return o;
        }

        /// <summary>Writes whether the window opens at start: only this key.</summary>
        public static void SaveOpenAtStart(ISettingsStore store, bool open)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(KeyOpenAtStart, open ? "true" : "false");
        }

        /// <summary>Writes one on/off menu choice and nothing else.</summary>
        public static void SaveChoice(ISettingsStore store, string key, bool value)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(key, value ? "true" : "false");
        }

        /// <summary>Writes one menu choice given as text (the theme) and nothing else.</summary>
        public static void SaveChoice(ISettingsStore store, string key, string value)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(key, value ?? string.Empty);
        }

        /// <summary>Writes one menu choice (extra load, capacity) and nothing else.</summary>
        public static void SaveChoice(ISettingsStore store, string key, double value)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Writes only what the window itself changes (pin state and bounds) plus the format version.
        /// Thresholds and timing are left exactly as the user configured them, so a later change of a
        /// built-in default is never masked by an automatically saved old value.
        /// </summary>
        public void SaveWindowState(ISettingsStore store)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(KeyTopMost, TopMost ? "true" : "false");
            store.Write(KeyBounds, Bounds?.ToString() ?? string.Empty);
            store.Write(KeyVersion, CurrentVersion);
        }

        /// <summary>Writes only the battery-pack tracking state (written when a new pack is detected).</summary>
        public void SavePackState(ISettingsStore store)
        {
            if (store is null)
            {
                throw new ArgumentNullException(nameof(store));
            }

            store.Write(KeyPackBaseline, PackBaselineMah.ToString("R", CultureInfo.InvariantCulture));
            store.Write(KeyPackReference, double.IsNaN(PackReferenceV) ? string.Empty : PackReferenceV.ToString("R", CultureInfo.InvariantCulture));
            store.Write(KeyPackExtra, PackExtraMah.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>Parses "x,y,w,h"; returns null for anything invalid.</summary>
        public static PixelRect? ParseBounds(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string[] parts = text!.Split(',');
            if (parts.Length != 4)
            {
                return null;
            }

            var v = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]))
                {
                    return null;
                }
            }

            if (v[2] < 50 || v[3] < 50 || v[2] > 10000 || v[3] > 10000)
            {
                return null;
            }

            return new PixelRect(v[0], v[1], v[2], v[3]);
        }

        // A warning/critical pair is used only in the right order; otherwise both keep their defaults.
        private static bool ReadOrdered(ISettingsStore store, string lowKey, double lowFallback, string highKey, double highFallback, double min, double max, out double low, out double high)
        {
            low = ReadDouble(store, lowKey, lowFallback, min, max);
            high = ReadDouble(store, highKey, highFallback, min, max);
            return low < high;
        }

        private static double ReadDouble(ISettingsStore store, string key, double fallback, double min, double max)
        {
            string? s = store.Read(key);
            if (s is null || !double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            {
                return fallback;
            }

            return double.IsNaN(d) || d < min || d > max ? fallback : d;
        }

        private static bool ReadBool(ISettingsStore store, string key, bool fallback)
        {
            string? s = store.Read(key);
            return s is not null && bool.TryParse(s.Trim(), out bool b) ? b : fallback;
        }
    }
}
