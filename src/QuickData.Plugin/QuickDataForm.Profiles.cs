// Window: battery profiles and the battery settings window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
    {
        private BatterySettingsForm? _batterySettings;

        /// <summary>The battery settings window while it is open (for tests).</summary>
        internal BatterySettingsForm? BatterySettings => _batterySettings;

        /// <summary>
        /// The saved profiles; the one in use with the live values (a hand edit of the settings file wins, unless
        /// a profile cannot hold it: then the saved values stay, so the profile is never lost).
        /// </summary>
        private BatteryProfile[] Profiles() =>
            BatteryProfile.ParseAll(_store.Read(QuickDataOptions.KeyProfiles)).Select(p =>
            {
                BatteryProfile live = BatteryProfile.From(_options, p.Name);
                return BatteryProfile.SameName(p.Name, _options.ProfileName) && live.Problem() is null ? live : p;
            }).ToArray();

        /// <summary>Menu choice: use a saved profile.</summary>
        internal void ChooseProfile(int index) => Guarded("profile", () =>
        {
            BatteryProfile[] profiles = Profiles();
            if (index < profiles.Length)
            {
                UseProfile(profiles, profiles[index]);
            }
        });

        private void SaveProfileList(IReadOnlyList<BatteryProfile> profiles)
        {
            if (profiles.Count > 0)
            {
                QuickDataOptions.SaveChoice(_store, QuickDataOptions.KeyProfiles, BatteryProfile.FormatAll(profiles));
            }
        }

        // Keeps the list and uses the selected profile at once. The callers run guarded.
        private void UseProfile(IReadOnlyList<BatteryProfile> profiles, BatteryProfile selected)
        {
            SaveProfileList(profiles);
            selected.Apply(_options, _store);
            SavePackState(); // the extra mAh counted so far, with the old extra load
            _tracking.ExtraSaved(_clock());
            _tracking.RestartTimeLeft(); // show the new time left at once
            Log.Info(string.Format(CultureInfo.InvariantCulture,
                "battery profile \"{0}\": {1}S, capacity {2}, yellow / red below {3:0.00} / {4:0.00} V, from {5:0.#} / {6:0.#} A, from {7:0.#} / {8:0.#} m/s, extra load {9:0.#} W",
                selected.Name, selected.Cells, selected.CapacityAh > 0 ? selected.CapacityAh.ToString("0.0##", CultureInfo.InvariantCulture) + " Ah" : "from the copter's parameter",
                selected.WarningV, selected.CriticalV, selected.CurrentWarningA, selected.CurrentCriticalA,
                selected.GroundSpeedWarningMps, selected.GroundSpeedCriticalMps, selected.ExtraLoadW));
            RefreshNow();
        }

        /// <summary>
        /// Opens the battery settings window beside this one, or brings the open one forward. Shown with Show()
        /// and no owner: a modal window would block Mission Planner in flight.
        /// </summary>
        internal void OpenBatterySettings() => Guarded("battery settings", () =>
        {
            if (_batterySettings != null)
            {
                _batterySettings.Activate();
                return;
            }

            var form = new BatterySettingsForm(Profiles(), BatteryProfile.From(_options, _options.ProfileName ?? "Default"),
                _tracking.ParamCapacityMah / 1000.0, Guarded, UseProfile, BesideThisWindow);
            try
            {
                form.FormClosed += (s, e) => _batterySettings = null;
                form.Show();
                _batterySettings = form;
            }
            catch
            {
                form.Dispose(); // Guarded logs it; the next click tries again
                throw;
            }
        });

        private Point BesideThisWindow(Size size)
        {
            PixelRect area = ToPixel(System.Windows.Forms.Screen.FromRectangle(Bounds).WorkingArea);
            int gap = (int)Math.Round(WindowLayout.BasePad * DpiScale);
            int x = Left - gap - size.Width >= area.X ? Left - gap - size.Width : Right + gap;
            PixelRect at = WindowPlacement.Clamp(new PixelRect(x, Top, size.Width, size.Height), area);
            return new Point(at.X, at.Y);
        }

        private void CloseBatterySettings() => _batterySettings?.Close();
    }
}
