using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    /// <summary>
    /// The Quick Data window's right-click menu: "Always on top" and the two-step "New pack…".
    /// One menu for the whole Mission Planner session, built on the first right-click and reused
    /// by whichever Quick Data window is open (there is only ever one). WinForms keeps part of
    /// every menu's state after it is disposed, so building one per window would leave a little
    /// memory behind each time the window is reopened; a single shared menu does not. The menu
    /// refers to its window only through a weak reference, cleared when the window closes, so it
    /// never keeps a closed window alive. It belongs to the plugin; nothing is added to Mission
    /// Planner's own menus. UI thread only.
    /// </summary>
    internal sealed class WindowMenu : IDisposable
    {
        /// <summary>Menu text of the manual new-pack command.</summary>
        internal const string NewPackText = "New pack…";

        /// <summary>Text of the confirming second step.</summary>
        internal const string ConfirmText = "Confirm: battery replaced";

        /// <summary>Menu text of the extra-load choice.</summary>
        internal const string ExtraLoadText = "Extra load";

        /// <summary>Menu text of the battery profile choice.</summary>
        internal const string ProfileText = "Profile";

        /// <summary>Menu text that opens the battery settings window.</summary>
        internal const string BatterySettingsText = "Battery settings…";

        /// <summary>Menu text of the interface size choice.</summary>
        internal const string SizeText = "Interface size";

        /// <summary>Interface sizes offered, percent.</summary>
        internal static readonly int[] SizeSteps = { 75, 100, 120 };

        /// <summary>Menu text of the colour theme choice.</summary>
        internal const string ThemeText = "Theme";

        /// <summary>Menu text of the background opacity choice.</summary>
        internal const string OpacityText = "Background opacity";

        /// <summary>Background opacities offered, percent (100 = solid, 0 = clear).</summary>
        internal static readonly int[] OpacitySteps = { 100, 80, 60, 40, 20, 0 };

        /// <summary>Extra loads offered, watts (0 = off).</summary>
        internal static readonly double[] ExtraLoads = { 0, 20, 30, 50, 60, 100 };

        // Fixed item pools: texts and ticks change on each opening, the items themselves never do
        // (WinForms keeps part of a disposed item's state, so items are not rebuilt).
        private const int ThemeSlots = 8; // at least Palettes.All.Length (a test checks)

        private static WindowMenu? _shared;

        private readonly ContextMenuStrip _strip = new ContextMenuStrip();
        private readonly ToolStripMenuItem _topMost = new ToolStripMenuItem("Always on top");
        private readonly ToolStripMenuItem _newPack = new ToolStripMenuItem(NewPackText);
        private readonly ToolStripMenuItem _confirm = new ToolStripMenuItem(ConfirmText);
        private readonly ToolStripMenuItem _extraLoad = new ToolStripMenuItem(ExtraLoadText);
        private readonly ToolStripMenuItem _profile = new ToolStripMenuItem(ProfileText);
        private readonly ToolStripMenuItem[] _profileItems = new ToolStripMenuItem[BatteryProfile.MaxProfiles];
        private readonly ToolStripMenuItem _batterySettings = new ToolStripMenuItem(BatterySettingsText);
        private readonly ToolStripMenuItem _size = new ToolStripMenuItem(SizeText);
        private readonly ToolStripMenuItem[] _sizeItems = new ToolStripMenuItem[SizeSteps.Length];
        private readonly ToolStripMenuItem _rounded = new ToolStripMenuItem("Rounded corners");
        private readonly ToolStripMenuItem _opacity = new ToolStripMenuItem(OpacityText);
        private readonly ToolStripMenuItem[] _opacityItems = new ToolStripMenuItem[OpacitySteps.Length];
        private readonly ToolStripMenuItem _theme = new ToolStripMenuItem(ThemeText);
        private readonly ToolStripMenuItem[] _themeItems = new ToolStripMenuItem[ThemeSlots];
        private readonly ToolStripMenuItem[] _extraItems = new ToolStripMenuItem[ExtraLoads.Length + 1]; // + a value typed in the file
        private readonly double[] _extraValues = new double[ExtraLoads.Length + 1];
        private WeakReference<QuickDataForm>? _target;

        private WindowMenu()
        {
            _topMost.Click += OnTopMost;
            _rounded.Click += OnRounded;
            _confirm.Click += OnConfirm;
            _batterySettings.Click += OnBatterySettings;
            _newPack.DropDownItems.Add(_confirm);
            FillPool(_extraItems, _extraLoad, OnExtraLoad);
            FillPool(_profileItems, _profile, OnProfile);
            FillPool(_sizeItems, _size, OnSize);
            FillPool(_themeItems, _theme, OnTheme);
            FillPool(_opacityItems, _opacity, OnOpacity);
            for (int i = 0; i < _opacityItems.Length; i++)
            {
                _opacityItems[i].Text = OpacitySteps[i].ToString(CultureInfo.InvariantCulture) + " %" + (OpacitySteps[i] == 100 ? " (solid)" : string.Empty);
            }

            _strip.Items.Add(_topMost);
            _strip.Items.Add(new ToolStripSeparator());
            _strip.Items.Add(_newPack);
            _strip.Items.Add(new ToolStripSeparator());
            _strip.Items.Add(_extraLoad);
            _strip.Items.Add(_profile);
            _strip.Items.Add(_batterySettings);
            _strip.Items.Add(new ToolStripSeparator());
            _strip.Items.Add(_theme);
            _strip.Items.Add(_size);
            _strip.Items.Add(_opacity);
            _strip.Items.Add(_rounded);
        }

        /// <summary>Creates a submenu's items once; each knows its position from its Tag.</summary>
        private static void FillPool(ToolStripMenuItem[] items, ToolStripMenuItem parent, EventHandler onClick)
        {
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = new ToolStripMenuItem { Tag = i };
                items[i].Click += onClick;
                parent.DropDownItems.Add(items[i]);
            }
        }

        private static void DisposePool(ToolStripMenuItem[] items, EventHandler onClick)
        {
            foreach (ToolStripMenuItem item in items)
            {
                item.Click -= onClick;
                item.Dispose();
            }
        }

        /// <summary>Number of theme slots in the menu (for tests).</summary>
        internal static int ThemeSlotCount => ThemeSlots;

        /// <summary>The session's menu, built on first use.</summary>
        internal static WindowMenu Shared => _shared ??= new WindowMenu();

        /// <summary>True once the menu exists in this session (for tests).</summary>
        internal static bool Built => _shared != null;

        /// <summary>The menu itself.</summary>
        internal ContextMenuStrip Strip => _strip;

        /// <summary>The window the menu currently acts on; null when none (for tests).</summary>
        internal QuickDataForm? Target => _target != null && _target.TryGetTarget(out QuickDataForm? f) ? f : null;

        /// <summary>Points the menu at a window and brings its items up to date.</summary>
        /// <param name="form">The window.</param>
        /// <param name="topMost">Always on top.</param>
        /// <param name="newPackAvailable">New pack can be used now.</param>
        /// <param name="extraLoadW">Extra load in use, watts.</param>
        /// <param name="profiles">Saved battery profiles, in menu order.</param>
        internal void Prepare(QuickDataForm form, bool topMost, bool newPackAvailable, double extraLoadW, IReadOnlyList<BatteryProfile> profiles)
        {
            if (form is null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            PrepareExtraLoads(extraLoadW);
            PrepareThemes();

            if (Target != form)
            {
                _target = new WeakReference<QuickDataForm>(form);
            }

            _topMost.Checked = topMost;
            _rounded.Checked = form.Options.RoundedCorners;
            for (int i = 0; i < _opacityItems.Length; i++)
            {
                _opacityItems[i].Checked = OpacitySteps[i] == form.Options.BackgroundOpacityPct;
            }

            for (int i = 0; i < _sizeItems.Length; i++)
            {
                bool fits = form.SizeFits(SizeSteps[i]);
                _sizeItems[i].Enabled = fits;
                _sizeItems[i].Text = SizeSteps[i].ToString(CultureInfo.InvariantCulture) + (fits ? " %" : " % (screen too small)");
                _sizeItems[i].Checked = SizeSteps[i] == form.Options.InterfaceSizePct;
            }

            PrepareProfiles(profiles, form.Options.ProfileName);
            // The battery settings window edits a copy of these values: its Save would undo a choice made here meanwhile.
            bool editing = form.BatterySettings != null;
            _profile.Enabled = profiles.Count > 0 && !editing;
            _extraLoad.Enabled = !editing;
            _newPack.Enabled = newPackAvailable;
            _newPack.Text = newPackAvailable ? NewPackText : NewPackText + " (no data)";
        }

        private void PrepareExtraLoads(double extraLoadW)
        {
            bool typed = Array.IndexOf(ExtraLoads, extraLoadW) < 0;
            for (int i = 0; i < _extraItems.Length; i++)
            {
                bool custom = i == ExtraLoads.Length;
                double w = custom ? extraLoadW : ExtraLoads[i];
                _extraValues[i] = w;
                _extraItems[i].Visible = !custom || typed;
                _extraItems[i].Text = w == 0 ? "Off" : w.ToString("0.#", CultureInfo.InvariantCulture) + " W" + (custom ? " (settings file)" : string.Empty);
                _extraItems[i].Checked = w.Equals(extraLoadW);
            }
        }

        private void PrepareProfiles(IReadOnlyList<BatteryProfile> profiles, string? inUse)
        {
            for (int i = 0; i < _profileItems.Length; i++)
            {
                bool used = i < profiles.Count;
                _profileItems[i].Visible = used;
                _profileItems[i].Text = used ? profiles[i].Name.Replace("&", "&&") : string.Empty; // & would underline the next letter
                _profileItems[i].Checked = used && BatteryProfile.SameName(profiles[i].Name, inUse);
            }
        }

        private void PrepareThemes()
        {
            for (int i = 0; i < _themeItems.Length; i++)
            {
                bool used = i < Palettes.All.Length;
                _themeItems[i].Visible = used;
                _themeItems[i].Text = used ? Palettes.All[i].Name : string.Empty;
                _themeItems[i].Checked = used && ReferenceEquals(Palettes.All[i], Theme.Current);
            }
        }

        /// <summary>The visible theme item texts, the ticked one marked with "✓" (for tests).</summary>
        internal string ThemeItems => Describe(_themeItems);

        /// <summary>Picks a theme item by its position among the visible ones (for tests).</summary>
        internal void ClickTheme(int visibleIndex) => ClickVisible(_themeItems, visibleIndex);

        /// <summary>The visible extra-load item texts, ticked ones marked with "✓" (for tests).</summary>
        internal string ExtraLoadItems => Describe(_extraItems);

        /// <summary>The visible profile item texts, the one in use marked with "✓" (for tests).</summary>
        internal string ProfileItems => Describe(_profileItems);

        /// <summary>The interface size item texts, the one in use marked with "✓" (for tests).</summary>
        internal string SizeItems => Describe(_sizeItems);

        /// <summary>Picks an extra-load item by its position among the visible ones (for tests).</summary>
        internal void ClickExtraLoad(int visibleIndex) => ClickVisible(_extraItems, visibleIndex);

        /// <summary>Picks a profile by its position (for tests).</summary>
        internal void ClickProfile(int visibleIndex) => ClickVisible(_profileItems, visibleIndex);

        /// <summary>Picks an interface size by its position (for tests).</summary>
        internal void ClickSize(int visibleIndex) => ClickVisible(_sizeItems, visibleIndex);

        private static string Describe(ToolStripMenuItem[] items)
        {
            var sb = new System.Text.StringBuilder();
            foreach (ToolStripMenuItem item in items)
            {
                if (item.Available)
                {
                    sb.Append(sb.Length > 0 ? " | " : string.Empty).Append(item.Checked ? "✓" : string.Empty).Append(item.Text);
                }
            }

            return sb.ToString();
        }

        private static void ClickVisible(ToolStripMenuItem[] items, int visibleIndex)
        {
            int n = 0;
            foreach (ToolStripMenuItem item in items)
            {
                if (item.Available && n++ == visibleIndex)
                {
                    item.PerformClick();
                    return;
                }
            }
        }

        /// <summary>Shows the menu at a screen point.</summary>
        internal void Show(Point screen) => _strip.Show(screen);

        /// <summary>A window is closing: the menu lets go of it and closes if it is open.</summary>
        internal void Release(QuickDataForm form)
        {
            if (Target == form || Target is null)
            {
                _target = null;
                if (_strip.Visible)
                {
                    _strip.Close();
                }
            }
        }

        /// <summary>
        /// Disposes the session's menu (Mission Planner is closing). Must run on the UI thread.
        /// A later right-click would simply build a new one.
        /// </summary>
        internal static void DisposeShared()
        {
            WindowMenu? menu = _shared;
            _shared = null;
            menu?.Dispose();
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _target = null;
            _topMost.Click -= OnTopMost;
            _rounded.Click -= OnRounded;
            _confirm.Click -= OnConfirm;
            _batterySettings.Click -= OnBatterySettings;
            DisposePool(_extraItems, OnExtraLoad);
            DisposePool(_profileItems, OnProfile);
            DisposePool(_sizeItems, OnSize);
            DisposePool(_themeItems, OnTheme);
            DisposePool(_opacityItems, OnOpacity);
            _opacity.Dispose();
            _theme.Dispose();
            _extraLoad.Dispose();
            _profile.Dispose();
            _batterySettings.Dispose();
            _size.Dispose();
            _confirm.Dispose();
            _newPack.Dispose();
            _rounded.Dispose();
            _topMost.Dispose();
            _strip.Dispose();
        }

        private void OnTopMost(object? sender, EventArgs e) => Target?.TogglePin();

        private void OnRounded(object? sender, EventArgs e) => Target?.ToggleRoundedCorners();

        private void OnConfirm(object? sender, EventArgs e) => Target?.ConfirmNewPack();

        private void OnExtraLoad(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Tag: int i })
            {
                Target?.ChooseExtraLoad(_extraValues[i]);
            }
        }

        private void OnOpacity(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Tag: int i } && i < OpacitySteps.Length)
            {
                Target?.ChooseBackgroundOpacity(OpacitySteps[i]);
            }
        }

        private void OnTheme(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Tag: int i } && i < Palettes.All.Length)
            {
                Target?.ChooseTheme(Palettes.All[i].Name);
            }
        }

        private void OnBatterySettings(object? sender, EventArgs e) => Target?.OpenBatterySettings();

        private void OnProfile(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Tag: int i })
            {
                Target?.ChooseProfile(i);
            }
        }

        private void OnSize(object? sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem { Tag: int i } && i < SizeSteps.Length)
            {
                Target?.ChooseInterfaceSize(SizeSteps[i]);
            }
        }
    }
}
