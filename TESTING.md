# Testing

## Automated

`./build-offline.sh` (or `dotnet test` on Windows) runs 910 tests (649 core, 261 plugin; counted with `dotnet test` on Windows), the
read-only audit, the end-to-end check and the side-by-side check. `--quick` skips the few long
soak tests (`[Category("Long")]`).

| Area | What is checked |
|---|---|
| Reading Mission Planner | every member read by name, any numeric type; missing members show `--`; ESC currents summed, idle and absent ESCs skipped; the reviewed member list is pinned by a test |
| Presenting | every value's text, decimals, units, invariant culture, colours at and around each threshold; Used `capacity / used`; mode colours; GPS strip and health line |
| Battery | pack share, hot-swap detection, reboot detection, manual New pack (also at a count of exactly 0 held 3 s; never on Mission Planner's brief 0 after connecting), resting-voltage updates keep the extra count; extra load (50 W default, follows voltage, live data only, gaps capped, saved and restored) |
| Current | higher of battery and ESC total; frozen ESC totals ignored; OVER 327 A tag after 1 s, gone 5 s after, logged per episode; the stale screen keeps the last combined value |
| Range | energy per km over the last 0.5 km while moving ≥ 3 m/s; headwind in after 0.5 km; to 5 % left; hovering keeps it; this flight only, nothing carried over or saved; held 3 s through an invalid reading; counts down by distance flown; harder flying followed within seconds; 0 at the reserve, never negative; `--` disarmed; uses the chosen capacity |
| Smoothing | Time left counts down with no lag, noise reduced to a few seconds, bad news fast, good news slow; Manual ETA catches up within 7 s (faster) / 5 s (slower); held through a short turn |
| Window | drawing (pixel checks of colours, tag, labels, the Used row fitting at the default size), partial repaints equal full repaints pixel for pixel, hit-testing, ⋯ menu by a real click (Extra load, Profile and Interface size ticks, a typed value as an extra line, each choice used at once), focus never taken, DPI and resize storms |
| Battery settings | cell volts × series = pack volts and colours, also after a restart; every wrong value named and not saved; dot or comma; New, rename, switch, Delete only on Save; Cancel changes nothing; damaged saved profiles skipped, the others kept; one window, not modal, not owned, closed with the main window; a fault while saving keeps it open; Save without edits changes no value; a full list loses no profile; randomly damaged text never throws; 150 openings without a leak; never shown away from its place |
| Interface size | 75 and 120 %: size, docked side, top row on the screen, the same after a restart, the Used row fits, partial repaints equal full ones, also see-through, rounded and enlarged; a size that does not fit is not offered and not used at start |
| Robustness | fault injection at every entry point, random and hostile data for a simulated day at 10 Hz with no fault and no growth, 300 open/close cycles without leaks, clock jumps |
| Settings | validation and fallbacks, nothing written but window and pack state, background saves never left behind (test hook at the exact moment), reopening reads the newest state, a stuck disk is bounded |

The plugin is compiled with every .NET analyzer rule on (`AnalysisLevel` latest-all), warnings as
errors: 0 warnings.

**Read-only audit** (`tools/audit-mp-api.sh`, every build): inspects the compiled DLL. It was
verified by planting violations: a `Settings.Save()` call, a message filter, a `comPort.MAV` read,
a `BaseStream.IsOpen` read, a method lookup and invocation, a `SetValue` and a `setParam` string;
the audit failed on each.

**End-to-end** (`tools/e2e/run.sh`): loads the real DLL into fake Mission Planner builds shaped
like 1.3.83 and like current builds, opens the window from the menu, checks the values shown and
that nothing in Mission Planner was touched. It then restarts the plugin: the window is open as
soon as `Loaded()` returns, and after a ✕ close the next start leaves it closed. It also replays Mission Planner's real exit
(Exit on a background thread, the UI thread pumping only between 100 ms waits, then no more
messages): the window must close within it and the open state must already be in the file. It retries a shape once only if Mono's Windows Forms
failed to start before the plugin loaded (a rare test-machine hiccup, never a plugin failure).

**Performance** (`tools/perf/run.sh <absolute dll path> <seconds>`): read, build and repaint cost and
the whole-window CPU against a fake Mission Planner changing every value at 10 Hz. Noise between
runs is about ±0.3 % of one core: compare builds back to back.

**Mutation checks:** changing `<` to `<=` on the red voltage threshold, `>=` to `>` on the red current
threshold, or drawing yellow as red each makes the suite fail.

## Manual SITL checklist (Windows, Mission Planner 1.3.83 or later)

Start: **Simulation** tab → Multirotor → Stable. Wait for the vehicle to connect.

| # | Step | Expected |
|---|---|---|
| 1 | `MissionPlanner.log`: search `QuickData`; Ctrl+P | `QuickData: loaded v2.5.13`; *Quick Data 2.5.13* listed |
| 2 | Flight Data map → right-click → Quick Data window | Opens top-right, green dot, values shown, Mission Planner keeps focus |
| 3 | ⋯ button | Menu: Always on top, New pack… |
| 4 | Arm, take off to 20 m | Altitude ≈ 20.00 m; ↑ while climbing; mode card Guided dark red |
| 5 | Loiter, fly away; RTL; Auto mission; AltHold | Loiter cyan, RTL blue, Auto bronze, AltHold violet; Distance rises then falls |
| 6 | Fly at 25 m/s, then 36 m/s | Ground speed yellow, then red |
| 7 | Hover 40 s | Time left appears after 30 s armed and counts down evenly |
| 8 | Fly towards home by hand, then turn away | Manual ETA counts down; through a short turn it stays; flying away it becomes `--` after 3 s |
| 9 | Windows region format Ukrainian; Mission Planner units feet / knots | Still a dot (`48.60 V`), still m and m/s |
| 10 | `SIM_BATT_VOLTAGE` 50.4 / 48.5 / 47.5 | Batt green / yellow / red |
| 11 | Used row | `BATT_CAPACITY` in Ah with 1 decimal / used with 3; used grows slightly even on the ground (50 W extra load) |
| 12 | Real copter above 327 A (props off bench or flight) | Current shows the ESC total if ESC telemetry is on; yellow OVER 327 A tag while the sensor is at its limit; log line each time |
| 13 | Stop the simulator without Disconnect | After 3 s yellow dot, values grey, `No data N s`; later red dot, values still shown |
| 14 | Reconnect | Green again |
| 15 | Land, disarm, wait 1 min | Used keeps its value; no reset from voltage recovery |
| 16 | Hot-swap a pack, wait 10 s | Log `new battery pack detected`; Used near 0, Battery near 100 % |
| 17 | ⋯ → New pack… → Confirm | Used 0, footer `Pack reset` 5 s |
| 17a | Reboot the flight controller on the ground, wait 3 s, ⋯ → New pack… → Confirm | Before: Battery `--`; menu item enabled (not `(no data)`); after: Battery 100 %, Used 0, counts up |
| 18 | Close and reopen the window quickly; restart Mission Planner | Same pack values, place, size and pin |
| 19 | Reboot the flight controller | After about 5 s Used follows its new count from 0 |
| 20 | `SIM_GPS_DISABLE 1` | GPS strip red; Distance and Manual ETA grey; Time left stays live |
| 21 | Pin off / on; minimise Mission Planner | Can go behind other windows / stays above; stays visible when Mission Planner is minimised |
| 22 | Second monitor unplugged while closed | Window appears on the main monitor |
| 23 | Display scaling 150 % | Proportions as at 100 % |
| 24 | Type in Mission Planner with the window open; click and drag the window | Keyboard behaves as without the plugin; Mission Planner stays active |
| 25 | Close the window | `%LOCALAPPDATA%\QuickData\settings.ini` written; Mission Planner's config.xml unchanged |
| 26 | One minute with the window open | `QuickData: perf` line; UI-thread time well under 2 % |
| 27 | Close Mission Planner with the window open | Clean exit, no QuickData errors in the log |
| 28 | Replay a tlog | Window follows the playback |
| 29 | ⋯ → Extra load → 20 W, then Off | Tick moves; Used grows slower / stops growing on the ground; settings file has `QuickData_ExtraLoadW=20`, then `0` |
| 30 | ⋯ → Battery settings… → Capacity 120, Save; then empty, Save | Used shows `120.0 / …` and Battery % changes; back to the parameter value; `BATT_CAPACITY` on the copter unchanged |
| 31 | Fly over 1 km in a straight line, then RTL | Range appears after 200 m, runs to 5 % left (not 20 %), falls about 1 km per km flown in steady flight; `--` after disarm; next flight again `--` for the first 200 m |
| 32 | Window open, close Mission Planner, start it again | Window opens by itself while Mission Planner loads, at its place; log `was open when Mission Planner closed: opening` |
| 33 | Close the window with ✕, restart Mission Planner | Window stays closed; open it from the map menu |
| 34 | Double-click the top bar; drag the window to the top screen edge | Size stays the same; no full screen |
| 35 | ⋯ → Background opacity → 80, 60, 40, 20, 0 %, then 100 % (solid) | Only the background between and around the cards fades; cards, their text and the three icons stay solid; at 0 % the window can still be dragged and ⋯ still opens the menu; 100 % looks as before; the choice is in the settings file (`QuickData_BackgroundOpacityPct`) and comes back after a restart |
| 36 | At 20 % opacity, take a zoomed photo of the footer text and the link dot | Ask: is there a thin rim of the background colour round the letters and the dot (expected, see README)? Is it acceptable? |
| 37 | At 40 % opacity: move, resize, change Theme, tick Rounded corners, then turn the monitor scale to 150 % | Window follows; no flicker; no black box; rounded corners still cut; no QuickData error in the log |
| 38 | Look at the top row and the footer in every theme | No bar and no line under the icons or above the footer; icons bare, a tile only under the mouse, ✕ red under the mouse; dot and footer texts clear of the corners |
| 39 | Connected: ⋯ → Battery settings…, type values, watch Mission Planner; Cancel | Mission Planner and the window keep updating while it is open; after closing, Mission Planner has the keyboard again after a click at most |
| 40 | New profile "Test 12S", 12S, cell 3.50 / 3.42, Save; ⋯ → Profile → the other one | Voltage colour follows at once (yellow under 42.00 V, red under 41.04 V); tick moves; both profiles still there after a restart |
| 41 | Leave Battery settings open and close Mission Planner | Clean exit, no window left, no QuickData errors in the log |
| 42 | ⋯ → Interface size → 75 %, 120 %, 100 %, window docked right; also at 40 % opacity and with rounded corners | Stays docked, texts sharp and inside their cards, ⋯ reachable; the same after a restart |
