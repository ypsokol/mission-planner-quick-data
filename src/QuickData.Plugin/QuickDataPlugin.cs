using System;
using System.Windows.Forms;
using QuickData.Core;

namespace QuickData.Plugin
{
    /// <summary>
    /// Mission Planner plugin entry point. Adds "Quick Data window" to the Flight Data map
    /// right-click menu, which opens the floating window.
    ///
    /// Strictly read-only towards Mission Planner and the vehicle: no event subscriptions on
    /// Mission Planner objects, no keyboard hooks or message filters, no Loop(), nothing sent
    /// to the vehicle, no parameters touched, Mission Planner's settings never read or written
    /// (the plugin has its own file), the telemetry link object never queried, the window is
    /// not owned by Mission Planner's window and never takes keyboard focus (only its battery
    /// settings window does, while the pilot types in it). The only change
    /// to Mission Planner is one appended item in the Flight Data map menu.
    /// The build audits the compiled DLL to keep it that way (tools/audit-mp-api.sh).
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001",
        Justification = "Mission Planner never disposes plugins; owned UI objects are released in Exit().")]
    public sealed class QuickDataPlugin : MissionPlanner.Plugin.Plugin
    {
        private ToolStripMenuItem? _menuItem;
        // Written on Mission Planner's UI thread, read by Exit() on its plugin thread.
        private volatile QuickDataForm? _form;

        public override string Name => Edition.PluginName;

        public override string Version =>
            typeof(QuickDataPlugin).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

        public override string Author => "QuickData";

        public override bool Init() => true;

        /// <summary>Runs once on Mission Planner's UI thread after loading.</summary>
        public override bool Loaded()
        {
            // loopratehz is left at its default of 0, so Mission Planner's plugin thread never calls Loop().
            bool menuOk = TryAddMenuItem();
            Log.Info($"loaded v{Version} (menu: {menuOk})");
            if (menuOk)
            {
                Guard(OpenAtStart, "open at start");
            }

            return menuOk;
        }

        public override bool Loop() => true;

        /// <summary>
        /// Mission Planner 1.3.83 calls this only once, from its plugin thread during application
        /// shutdown (MainV2.cs line 2545). The plugin closes its own window through the window's
        /// own handle. It does not touch Mission Planner's main window or menu.
        /// </summary>
        public override bool Exit()
        {
            try
            {
                QuickDataForm? form = _form;
                if (form != null && !form.IsDisposed && form.IsHandleCreated)
                {
                    form.ShuttingDown = true; // Mission Planner is closing: write settings before the process ends
                    if (!form.InvokeRequired)
                    {
                        CloseForExit(form, null);
                    }
                    else
                    {
                        // Mission Planner calls Exit() on its plugin thread and, once Exit() returns, stops
                        // pumping messages and ends: a close only posted might never run. Its UI thread pumps
                        // while waiting for us, so wait (bounded) for the close and its settings write.
#pragma warning disable CA2000 // never disposed: a late close after the timeout may still Set it
                        var closed = new System.Threading.ManualResetEventSlim(false);
#pragma warning restore CA2000
                        form.BeginInvoke(new Action(() => CloseForExit(form, closed)));
                        if (!closed.Wait(ExitWaitMs))
                        {
                            Log.Warn("window did not close within 2 s at exit (settings saved earlier are kept)");
                        }
                    }
                }
            }
#pragma warning disable CA1031 // never fail Mission Planner's shutdown
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("exit clean-up failed", ex);
            }

            return true;
        }

        private const int ExitWaitMs = 2000;

        private static void CloseForExit(QuickDataForm form, System.Threading.ManualResetEventSlim? closed)
        {
            try
            {
                if (!form.IsDisposed)
                {
                    form.Close();
                }
            }
#pragma warning disable CA1031 // never fail Mission Planner's shutdown
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Warn("closing at exit failed", ex);
            }
            finally
            {
                WindowMenu.DisposeShared(); // on the UI thread, where the menu was built
                closed?.Set();
            }
        }

        /// <summary>Opens the window. If it is already open nothing happens (no focus change).</summary>
        internal void ShowWindow()
        {
            if (_form != null && !_form.IsDisposed)
            {
                return;
            }

            var store = FileSettingsStore.OpenDefault();
            var form = new QuickDataForm(
                CreateTelemetrySource(),
                store,
                store.Flush,
                null,
                store.FlushInBackground);
            form.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_form, s))
                {
                    _form = null;
                }
            };
            _form = form;

            // Deliberately NOT owned by Mission Planner's main window: an owned window that is
            // un-pinned (made non-topmost) also makes its owner non-topmost (documented Win32
            // behaviour), and ownership adds it to MainV2.OwnedForms. Unowned, it affects nothing.
            try
            {
                form.Show();
            }
            catch
            {
                // A window that failed to show must not block opening another one (the caller logs it).
                _form = null;
                form.Dispose();
                throw;
            }
        }

        /// <summary>
        /// The window was open when Mission Planner last closed: open it again now. Mission Planner calls
        /// Loaded() on its UI thread while its main window loads (MainV2.OnLoad), so the window is shown
        /// right here, as the MissionMap plugin does on the same machines. No waiting, no timer, no lookup
        /// of Mission Planner's windows; reads only the plugin's own settings file.
        /// </summary>
        private void OpenAtStart()
        {
            if (!QuickDataOptions.Load(FileSettingsStore.OpenDefault()).OpenAtStart)
            {
                return;
            }

            Log.Info("was open when Mission Planner closed: opening");
            ShowWindow();
        }

        private static Type? MainType() =>
            typeof(MissionPlanner.Plugin.Plugin).Assembly.GetType("MissionPlanner.MainV2", throwOnError: false);

        /// <summary>
        /// Version-tolerant, read-only reader over Mission Planner's MainV2.comPort (looked up
        /// by name in Mission Planner's own assembly, so no Mission Planner build's exact member
        /// types are compiled into this DLL).
        /// </summary>
        private static ITelemetrySource CreateTelemetrySource()
        {
            Type? mainType = MainType();
            if (mainType is null)
            {
                Log.Error("MissionPlanner.MainV2 not found");
                return new UnavailableSource("MainV2 not found");
            }

            return new ReflectionTelemetrySource(mainType, onMissingOptional: m => Log.Warn("member not found, shown as --: " + m));
        }

        private sealed class UnavailableSource : ITelemetrySource
        {
            private readonly string _reason;

            public UnavailableSource(string reason) => _reason = reason;

            public TelemetrySnapshot Read() => throw new MissingMemberException(_reason);
        }

        private bool TryAddMenuItem()
        {
            try
            {
                ContextMenuStrip? menu = Host?.FDMenuMap;
                if (menu == null)
                {
                    Log.Warn("Flight Data map menu not available");
                    return false;
                }

                _menuItem = new ToolStripMenuItem(Edition.MenuText);
                _menuItem.Click += (s, e) => Guard(ShowWindow, "open from menu");
                menu.Items.Add(_menuItem);
                return true;
            }
#pragma warning disable CA1031
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Error("could not add menu item", ex);
                return false;
            }
        }

        private static void Guard(Action action, string what)
        {
            try
            {
                action();
            }
#pragma warning disable CA1031 // UI callbacks must never throw into Mission Planner
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Log.Error(what + " failed", ex);
            }
        }
    }
}
