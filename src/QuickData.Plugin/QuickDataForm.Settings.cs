// Window: its settings (loaded once; open state, pack state and window state saved off the UI thread).
using System;
using System.Globalization;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    internal partial class QuickDataForm
    {
        /// <summary>Footer warning while the settings file cannot be written.</summary>
        internal const string NotSavedText = "Not saved";

        /// <summary>Runs the closing handler with a given reason (for tests).</summary>
        internal void CloseForTest(CloseReason reason) => OnFormClosing(new FormClosingEventArgs(reason, false));

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Guarded("shape", ApplyShape);
            if (!_options.OpenAtStart)
            {
                // Open now: open again at the next start. Written to the file now (only when it changes):
                // Mission Planner's exit may end the process before this window's close runs.
                _options.OpenAtStart = true;
                StoreOpenState(true, persist: true);
            }
        }

        private void StoreOpenState(bool open, bool persist = false) => SettingsWrite("could not store the open state", () =>
        {
            QuickDataOptions.SaveOpenAtStart(_store, open);
            if (persist)
            {
                _persistSoon?.Invoke();
            }
        });

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _timer.Stop();
            Guarded("closing battery settings", CloseBatterySettings);
            if (e != null && e.CloseReason == CloseReason.UserClosing && !ShuttingDown)
            {
                // Closed by the pilot (✕), not by Mission Planner closing: stay closed at the next start.
                _options.OpenAtStart = false;
                StoreOpenState(false);
            }

            Guarded("closing", () => SaveOptions(closing: true));
            base.OnFormClosing(e);
        }

        // The counts were already restarted by the tracking; here it is logged and saved.
        private void OnPackEvent(PackEvent pack)
        {
            if (pack == PackEvent.NewPack)
            {
                Log.Info(string.Format(CultureInfo.InvariantCulture,
                    "new battery pack detected (resting voltage {0:0.00} V): used count restarts at {1:0} mAh of the flight controller's count",
                    _tracking.Pack.ReferenceV, _tracking.Pack.BaselineMah));
            }
            else if (pack == PackEvent.CounterReset)
            {
                Log.Info("flight controller's used-mAh count went back (reboot): used count follows it from 0");
            }

            SavePackState();
        }

        private void SavePackState() => SettingsWrite("could not store battery pack state", () =>
        {
            WritePackState();
            _persistSoon?.Invoke(); // the disk write happens off Mission Planner's UI thread
        });

        // Into the store in memory only; the callers decide when it reaches the disk.
        private void WritePackState()
        {
            _options.PackBaselineMah = _tracking.Pack.BaselineMah;
            _options.PackReferenceV = _tracking.Pack.ReferenceV;
            _options.PackExtraMah = _tracking.Extra.Mah;
            _options.SavePackState(_store);
        }

        private void SaveOptions(bool closing) => SettingsWrite("could not store window settings", () =>
        {
            if (WindowState == FormWindowState.Normal && Width > 0 && Height > 0)
            {
                _options.Bounds = ToPixel(Bounds);
            }

            _options.SaveWindowState(_store);
            WritePackState();
            (closing && ShuttingDown ? _persist : _persistSoon)?.Invoke(); // only shutdown writes on this thread
        });

        /// <summary>
        /// A settings write: a broken settings file must never affect the window or block closing it.
        /// Every failure is logged (unlike <see cref="Guarded"/>, which logs once per entry point and counts faults).
        /// </summary>
        private static void SettingsWrite(string failure, Action write)
        {
            try
            {
                write();
            }
#pragma warning disable CA1031 // see the summary
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn(failure, ex);
            }
        }

        private static QuickDataOptions LoadOptions(ISettingsStore store)
        {
            try
            {
                return QuickDataOptions.Load(store);
            }
#pragma warning disable CA1031 // defaults are always safe
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("could not read settings, using defaults", ex);
                return new QuickDataOptions();
            }
        }
    }
}
