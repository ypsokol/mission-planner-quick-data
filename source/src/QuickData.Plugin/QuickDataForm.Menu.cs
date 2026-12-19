// Window: the ⋯ menu and its commands (New pack, pin, extra load, capacity).
using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using QuickData.Core;
using LinkState = QuickData.Core.LinkState;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
    {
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

        /// <summary>Menu choice: the extra load, watts (written to the plugin's own settings only).</summary>
        internal void ChooseExtraLoad(double watts) => Guarded("extra load", () =>
        {
            _options.ExtraLoadW = Math.Max(0, Math.Min(2000, watts));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyExtraLoad, _options.ExtraLoadW);
            SavePackState(); // the extra mAh counted so far is stored now (minute saves stop when Off)
            _tracking.ExtraSaved(_clock());
            Log.Info(string.Format(CultureInfo.InvariantCulture, "extra load set to {0:0.#} W", _options.ExtraLoadW));
        });

        /// <summary>Menu choice: round the window's corners or not.</summary>
        internal void ToggleRoundedCorners() => Guarded("rounded corners", () =>
        {
            _options.RoundedCorners = !_options.RoundedCorners;
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyRoundedCorners, _options.RoundedCorners);
            _persistSoon?.Invoke();
            _renderer.Rounded = _options.RoundedCorners;
            ApplyShape();
            Invalidate();
            Log.Info(_options.RoundedCorners ? "rounded corners on" : "rounded corners off");
        });

        /// <summary>Menu choice: how opaque the window background is, percent (cards and text stay solid). Saved in the plugin's own settings.</summary>
        internal void ChooseBackgroundOpacity(int percent) => Guarded("background opacity", () =>
        {
            _options.BackgroundOpacityPct = Math.Max(0, Math.Min(100, percent));
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyBackgroundOpacity, _options.BackgroundOpacityPct);
            _persistSoon?.Invoke();
            ApplyLayered();
            Invalidate();
            Log.Info(string.Format(CultureInfo.InvariantCulture, "background opacity set to {0} %", _options.BackgroundOpacityPct));
        });

        /// <summary>Menu choice: the colour theme (saved in the plugin's own settings; the window repaints at once).</summary>
        internal void ChooseTheme(string name) => Guarded("theme", () =>
        {
            Palette palette = Palettes.Find(name);
            Theme.Current = palette;
            _options.ThemeName = palette.Name;
            QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyTheme, palette.Name);
            _persistSoon?.Invoke();
            BackColor = Theme.Background;
            _renderer.ThemeChanged();
            Invalidate();
            Log.Info("theme set to " + palette.Name);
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
    }
}
