# QuickData — floating telemetry window for Mission Planner

A small, dark, always-on-top window with the numbers a pilot needs, read-only: the plugin shows
data and changes nothing in Mission Planner or on the vehicle. Version 2.8.0.

![states](docs/states.png)

## What it shows

From top to bottom (134 px wide at 100 % Windows scaling; values 18 px, labels 9.5 px):

| Row | Source in Mission Planner | Shown as |
|---|---|---|
| Altitude | `cs.alt` (relative to home) | `122.84 m` |
| Ground speed | `cs.groundspeed` | `17.12 m/s`: yellow from 25 m/s, red from 36 m/s |
| Vertical speed | `cs.climbrate` | `↑ 3.10 m/s` climbing, `↓ 2.35 m/s` descending |
| Distance | `cs.DistToHome` | `5364.13 m`; grey without a 3D fix or with an impossible position |
| Batt | `cs.battery_voltage` | `49.30 V`: yellow below 49.0, red below 47.9 |
| Current | higher of `cs.current` and the ESC total (`esc1_curr`…`esc16_curr`) | `181.04 A`: yellow from 250, red from 280 (3 s average); yellow **OVER 327 A** tag while the battery sensor is at its limit |
| Battery | 100 − Used ÷ capacity (`BATT_CAPACITY` or the capacity in the battery settings) | `66.60 %` and a bar: yellow below 30 %, red below 20 % |
| Used | capacity / used, Ah | `128.0 / 21.375` (capacity 1 decimal, used 3) |
| Time left | (capacity − Used) ÷ flying current, smoothed | `12:45`: yellow below 10 min, red below 5 min |
| Manual ETA | distance ÷ closing speed, smoothed | `3:37`, coloured by Time left − ETA (10 / 5 min); `--` when not heading home |
| Range | charge to the reserve × voltage ÷ energy per km, smoothed | `21.7 km`, white; `--` disarmed or not known yet |
| Mode | `cs.mode` | Auto bronze, Loiter cyan, RTL blue, AltHold violet, Guided / Stabilize dark red, others grey |
| GPS | `cs.gpsstatus` | whole strip green (3D and better), yellow (2D), red (no fix) |
| GPS health | `cs.gpsh_acc`, `cs.gpsvel_acc`, sensor health bits, message list | `±1.20 m  ±0.20 m/s`, or `GLITCH` / `GPS BAD` / `JUMP 46 m` |
| Footer | | vehicle `SYSID 1`, update rate, `No data 12 s`, `Pack reset`, `Not saved` in yellow while the settings file cannot be written (the log has the reason; the window works on, but its changes may be lost at the next start) |

Every number has 2 decimals (Used 3, capacity 1) with a dot, whatever the Windows regional
settings; always metres and m/s, whatever units Mission Planner is set to. Green / yellow / red
always mean a value's status; mode colours never reuse them. A value Mission Planner cannot
supply shows `--` without affecting the others.

### Battery

* **Current over 327 A.** MAVLink carries the battery current as a 16-bit count of 10 mA, so it
  stops at 327.67 A (Mission Planner's own display too). Each ESC reports up to 655 A, so the
  window shows the higher of the battery current and the ESCs' total. A non-zero ESC total that
  has not changed for 3 s (ESC telemetry stopped) is ignored. While the battery sensor itself
  stays at 327 A or more for 1 s, a yellow **OVER 327 A** tag shows under Current (gone 5 s after
  it drops; logged each time): the real current is higher, so Battery % and Time left may read
  high.
* **Used and the extra load.** Used is the flight controller's used count for the pack now fitted,
  plus a load the battery sensor does not measure: `QuickData_ExtraLoadW` (default **50 W**,
  0 = off), converted at the battery voltage and added while data is live, armed or not. Battery %
  and Time left include it; Mission Planner's own figure does not.
* **Hot-swapped packs.** The flight controller counts from boot, so the plugin keeps its own
  starting point. A new pack is detected while disarmed and resting (under 10 A, 5 s): a resting
  voltage at least 3 V above the pack's lowest, held for 3 s. Voltage recovering after landing
  does not trigger it; nothing is compared in flight. A flight-controller reboot (count back for
  5 s) restarts from 0. **New pack by hand:** ⋯ → **New pack…** → **Confirm: battery replaced**
  (armed or not; disabled without live data); the footer shows `Pack reset` for 5 s.
* **Rebooted copter before the first flight.** Its count restarts at exactly 0 and stays 0 on the
  ground, which the plugin cannot tell from Mission Planner's brief 0 after connecting, so Battery
  and Used show `--` until current flows. **New pack…** works here once the count has been 0 for
  3 s on a live link: Confirm starts the pack from 0 (Battery 100 %) and it counts from then on.
* **Capacity** is `BATT_CAPACITY` from the parameter list Mission Planner already holds (nothing is
  requested from the vehicle; looked up on a background thread at link-up, then at most every
  10 s). It is the only parameter read. **⋯ → Battery settings…** can use a typed capacity instead. That changes only
  the plugin's Battery %, Used, Time left and Range; the copter parameter is never written.

### Time left and Manual ETA

* **Time left** = remaining charge ÷ the average current while flying (last 60 s, shown after
  30 s armed, `--` disarmed). The shown value runs down one second per second like a clock and is
  pulled towards each new estimate: an even countdown in steady flight, no lag. Less time left is
  followed within about 8 s, more over about a minute; a drop of over 30 % shows at once.
* **Manual ETA** = distance ÷ the speed you are actually closing on home, from a straight line
  fitted through the last 4 s of distance, any flight mode. A longer ETA is followed within about
  1 s, a shorter one within about 2 s. It appears from 1 m/s closing speed, is held through a short
  turn, and becomes `--` after 3 s below 0.5 m/s.

### Range

* **Range** = km left until 5 % of the battery is left (Range only; Battery % keeps its 30 / 20 %
  colours), at the way you have
  been flying: (charge to the reserve, Ah) × (mean of the battery voltage and the red voltage) ÷
  (Wh per km over the last 0.5 km). Energy and distance are counted only while moving at 3 m/s or
  more, so hovering does not change Wh per km; it only uses up charge.
* The shown value runs down by the distance actually flown, like an odometer, and is pulled
  towards each new estimate: shorter with a 6 s time constant, longer with 30 s; a drop of over
  30 % shows at once. Headwind, payload and speed changes are in the last 0.5 km.
* 5 % is close to empty: below the red voltage a pack gives a little less per Ah, so the last km
  read slightly long. Keep your own margin against DISTANCE.
* From this flight only: nothing is learned or saved between flights, so one bad flight (GPS
  spoofing, a capped current sensor) cannot mislead the next. It appears after 200 m of moving
  flight; up to 0.5 km it uses the flight so far. `--` when disarmed. The extra load is included.
* An invalid reading (no voltage, unknown capacity) holds the shown value for up to 3 s, then `--`.
* Still air figure for the way flown so far: it does not know the wind on the way back.

### GPS health

The receiver's own position and speed error: calm grey while fine, yellow above 2.5 m or
0.5 m/s, red above 5 m or 1.0 m/s (ArduPilot's pre-arm limits); the numbers change at most once a
second. Alerts replace them, most serious first: `GLITCH` (ArduPilot's "GPS Glitch", held until
"Glitch cleared" + 10 s, at most 2 min), `GPS BAD` (ArduPilot's GPS health flag off), `JUMP 46 m`
(10 s: the position moved further between two updates than 1.5 × speed × time + 3 × accuracy +
10 m; updates over 2 s apart are not judged). Accuracy needs MAVLink 2; otherwise `±--`.

### States

| Dot (top left) | Meaning | Values |
|---|---|---|
| green | data arriving | live, coloured |
| yellow | no packet for more than 3 s | last values, greyed; footer `No data N s` |
| red | link lost | **last values kept**, greyed; footer says how long ago (`No data 4 min`) |
| red | nothing received since the window opened | `--`, footer `No vehicle` |
| red | reading failed 3× in a row | `--`; the footer names the cause |

Connection state comes only from how recently Mission Planner received a packet; the plugin never
queries the link.

## Install

1. Close Mission Planner.
2. Copy `QuickDataPlugin.dll` **directly** into
   `C:\Program Files (x86)\Mission Planner\plugins\` (not a subfolder, not the main folder).
3. **Unblock the DLL.** Windows marks downloaded files as blocked, and Mission Planner then skips
   the DLL *silently*. Right-click it → **Properties** → tick **Unblock** → **OK**, or in PowerShell
   as administrator:
   `Unblock-File "C:\Program Files (x86)\Mission Planner\plugins\QuickDataPlugin.dll"`.
4. Start Mission Planner. **Ctrl+P** lists *Quick Data 2.8.0*.

**Updating:** replace the DLL the same way. The window opens where you left it.

### Trying a new version next to the old one

`QuickDataPlugin.Preview.dll` is the same version built under other names, so
it can sit **next to** your `QuickDataPlugin.dll`: Ctrl+P lists *Quick Data* and *Quick Data (new)*,
and the Flight Data map menu has *Quick Data window* and *Quick Data window (new)*. The two share
nothing: own window, own settings file (`settings-new.ini`, copied once from `settings.ini` on its
first start), own log tag (`QuickData(new):`). When you have decided, delete the one you do not
want (Mission Planner closed). Do not copy a second `QuickDataPlugin.dll` under another file name:
both would share one settings file.

### If it does not appear

Open `C:\ProgramData\Mission Planner\MissionPlanner.log` and search for `QuickData`:

| What you find | Meaning |
|---|---|
| Nothing | DLL still blocked, or not directly in `plugins` |
| `Plugin Load ...QuickDataPlugin.dll` but no `QuickData: loaded` | Failed to start: the lines below give the reason |
| `QuickData: loaded v2.8.0 (menu: True)` | Working: right-click the Flight Data map → Quick Data window |

## Use

* Right-click the **Flight Data map → Quick Data window**. (No keyboard shortcut: the plugin
  installs no keyboard hooks.)
* Drag the top bar to move, any edge or corner to resize. Text size never changes with the window
  (only Windows display scaling affects it), and the window cannot get smaller than its text.
* **Opens at start** if it was open when Mission Planner closed: shown straight away while Mission
  Planner loads (in the plugin's `Loaded()`, on Mission Planner's UI thread), like the MissionMap
  plugin; no waiting and no lookup of Mission Planner's windows. Closing it with ✕ keeps it closed at the next
  start; Mission Planner closing (or Windows shutting down) does not count as closing it.
* The window cannot be maximized: a double-click on the top bar does nothing, dragging to the top
  screen edge does not snap it full screen.
* Top row: link dot, **⋯** (menu: Always on top, New pack…, Extra load, Profile, Battery settings…, Theme, Interface size, Background opacity, Rounded corners), **pin** (always on top), **✕** (close).
  There is no bar or divider line: the dot, the three icons and the footer texts sit on the window background, 11 px from the edge; an icon gets a tile only while the mouse is on it.
  The menu also opens with a right-click where Windows allows it.
* **⋯ → Background opacity ▸** 100 % (solid, default), 80, 60, 40, 20, 0 % (`QuickData_BackgroundOpacityPct`). Only the
  window background fades: the cards, their text and the icons stay solid. Below 100 % the window is a Windows
  "layered window" (six calls in `user32`/`gdi32`, drawing this window only; the audit allows exactly these). The footer
  texts and the link dot sit directly on the background, so at a low opacity their edges keep a thin rim of the
  background colour. At 0 % the background is not quite clear (1/255), so the window can still be dragged and the menu
  opened. The drop shadow is off while it is see-through. If Windows refuses the picture, the window turns solid again
  and a line goes to the log; the choice stays saved.
* **⋯ → Rounded corners** (`QuickData_RoundedCorners`, default off): 8 px corners made with a window
  shape, so the corner edge is pixel-stepped, not smooth.
* **⋯ → Theme ▸** Improved (default), Graphite, Night ops, High contrast, Ocean, Warm sand. The window
  repaints at once and the choice is remembered (`QuickData_Theme`). Green / yellow / red keep their
  meaning in every theme and mode colours never repeat them. A theme is one small class in
  `src/QuickData.Plugin/Themes/` plus one line in `Palettes.cs`; a test checks every theme for
  readable labels and distinct mode colours.
* **⋯ → Interface size ▸** 75, 100 (default), 120 % (`QuickData_InterfaceSizePct`): the whole window, texts included, on
  top of the Windows scaling. A docked side and the top row stay on the screen. A size that does not fit
  on the screen (120 % needs 816 px at 100 % Windows scaling) is grey; a saved size that does not fit at start is shown at
  100 % for that session and kept for a bigger screen. At 75 % the labels are about 7 px and the `OVER 327 A` tag is very small.
* **⋯ → Extra load ▸** Off, 20, 30, 50, 60, 100 W. The tick shows the current choice; another value shows
  as an extra ticked line. A choice is saved at once, also into the profile in use, and changes only the plugin's maths.
* **⋯ → Battery settings…** opens a small window to type the battery values: series (1S–30S), capacity (empty =
  `BATT_CAPACITY`), extra load, and the yellow and red limits of voltage, current and ground speed. **Voltage is for one
  cell**; the whole pack is shown under it (3.50 V × 14S = 49.00 V). `3.5` and `3,5` both work. Nothing changes until
  **Save**; a wrong value is named and not saved.
* **Profiles:** each profile keeps all the values of that window, up to 10. **New** copies the profile shown, **Name**
  renames it, **Delete** removes it (all of it on Save). **⋯ → Profile ▸** switches in one click; the tick shows the one in use.
  The red voltage is also used by Range. While the battery settings window is open, Extra load and Profile in the menu are
  grey: its Save would undo a choice made there.
* The Quick Data window never takes keyboard focus; the battery settings window does while you type in it, and Mission
  Planner stays usable behind it. Neither is owned by Mission Planner's window.
* Position, size and pin are remembered in the plugin's own settings file.
* **Sharpness:** Mission Planner declares itself not DPI-aware, so above 100 % display scale
  Windows stretches all its windows, this one included; text is pixel-sharp at 100 %.
* **Tracking runs only while the window is open** (extra load, pack detection, averages, range). The pack
  state is saved, so reopening carries on, but time with the window closed is not counted.

## Settings (optional)

The plugin keeps its own file and never reads or writes Mission Planner's settings:
`%LOCALAPPDATA%\QuickData\settings.ini`. One `key=value` per line, `#` for comments. Edit it with
the Quick Data window closed. Invalid values are ignored (defaults used); a warning / critical pair
in the wrong order falls back to both defaults. The window writes only its position, pin, the
pack state, the ⋯ menu choices (each only its own key) and, on Save or a profile switch, the values of
the battery settings, so values you enter are kept.

| Key | Default | Range / meaning |
|---|---|---|
| `QuickData_BattWarnV`, `QuickData_BattCriticalV` | 49.0, 47.9 | whole pack, volts, 0.1–1000; also ⋯ → Battery settings, there for one cell |
| `QuickData_CurrentWarnA`, `QuickData_CurrentCriticalA` | 250, 280 | amps, 1–5000; also ⋯ → Battery settings |
| `QuickData_CurrentAvgSeconds` | 3 | colour averaging, 0–30 (0 = instant) |
| `QuickData_RemainWarnPct`, `QuickData_RemainCriticalPct` | 30, 20 | battery %, 0–100 |
| `QuickData_MarginWarnMin`, `QuickData_MarginCriticalMin` | 10, 5 | Time left / Manual ETA minutes |
| `QuickData_GroundSpeedWarningMps`, `QuickData_GroundSpeedCriticalMps` | 25, 36 | m/s, 1–200; also ⋯ → Battery settings |
| `QuickData_GpsAccWarnM`, `QuickData_GpsAccCriticalM` | 2.5, 5 | GPS position error, metres |
| `QuickData_GpsSpeedAccWarnMps`, `QuickData_GpsSpeedAccCriticalMps` | 0.5, 1.0 | GPS speed error, m/s |
| `QuickData_ExtraLoadW` | 50 | load the battery sensor does not see, watts (0 = off, up to 2000); also ⋯ → Extra load |
| `QuickData_CapacityAh` | 0 | 0 = `BATT_CAPACITY`, else Ah used by the plugin's maths (up to 2000); also ⋯ → Battery settings |
| `QuickData_Cells` | 14 | cells in series, 1–30: turns cell volts into pack volts in the battery settings |
| `QuickData_Profile`, `QuickData_Profiles` | – | profile in use and all profiles; written by the battery settings, not meant for editing by hand |
| `QuickData_InterfaceSizePct` | 100 | interface size, 50–200 (⋯ → Interface size offers 75, 100, 120) |
| `QuickData_BackgroundOpacityPct` | 100 | opacity of the window background, 0–100 (⋯ → Background opacity) |
| `QuickData_RoundedCorners` | false | rounded window corners (⋯ → Rounded corners) |
| `QuickData_Theme` | Improved | theme name from the ⋯ → Theme menu (an unknown name uses the default) |
| `QuickData_StaleSeconds` | 3 | 0.5–60 |
| `QuickData_RefreshHz` | 10 | 1–20 |
| `QuickData_TopMost` | true | true / false |
| `QuickData_OpenAtStart` | false | written by the window: true while open, false when closed with ✕ |
| `QuickData_Bounds` | top-right of the screen under the mouse | `x,y,width,height` (written by the window) |
| `QuickData_PackBaselineMah`, `QuickData_PackRestV`, `QuickData_PackExtraMah` | written by the plugin | pack state; delete all three to count from the flight controller's boot again |

## Build

### Windows (recommended for releases)

Visual Studio 2022 or the .NET SDK 6+, and Mission Planner 1.3.83 or later installed:

```
dotnet build src\QuickData.Plugin -c Release -p:MissionPlannerDir="C:\Program Files (x86)\Mission Planner"
dotnet test QuickData.sln -p:MissionPlannerDir="C:\Program Files (x86)\Mission Planner"
```

`-p:DeployToMissionPlanner=true` copies the DLL into the plugins folder (elevated prompt).
`-p:QuickDataEdition=Preview` builds the side-by-side DLL. On Windows the quick test set is
`dotnet test --filter TestCategory!=Long`.

### Offline / Linux

`./build-offline.sh` builds against Mono's .NET 4.7.2 reference assemblies, with `refstubs/`
standing in for Mission Planner (never shipped) and a small NUnit-compatible shim, then runs every
gate: both test suites (UI under Xvfb), the read-only audit, the end-to-end check against two
Mission Planner shapes, and the side-by-side check. Needs `dotnet-sdk-8.0`, `mono-complete`,
`libgdiplus`, `xvfb`.

```
./build-offline.sh           # full release gate, about 2 min
./build-offline.sh --quick   # development loop, about 1 min: skips [Category("Long")] tests
```

`QUICKDATA_SLOWEST=15` lists the 15 slowest tests; `QUICKDATA_PREVIEW_DIR=dir` makes the UI tests
save renders of the window's states.

### Russian user guide

`docs/guide-ru/` holds the guide page (`index.html`) and its renderer. After a build,
`docs/guide-ru/build.sh [folder]` renders the current window, fills in the version and writes
`QuickData-<version>-RU.png` (needs Python with Playwright and Chrome).

## Code map

```
src/QuickData.Core       pure logic, no Mission Planner or WinForms, unit-tested
  ReflectionTelemetrySource  version-tolerant read-only reader: the only code that reads Mission Planner
  TelemetryPresenter       snapshot → texts and colours, link state, thresholds
  BatteryPackTracker       pack share of the used count, swap and reboot detection
  BatteryLimits            327 A sensor-limit watch, extra-load counter
  EscCurrent               live ESC total (frozen totals ignored)
  Countdown                Time left / Manual ETA / Range smoothing (clock or odometer)
  Range                    energy per km (this flight), km to the reserve
  Endurance                flying average current, closing speed
  GpsHealth                GPS alerts, accuracy hold
  QuickDataOptions         validated settings with safe defaults
  BatteryProfile           one named set of battery values: validation, text form, use
  WindowLayout             DPI/size-aware geometry and hit-testing
  PerfMonitor, Invalidation  self-measurement, which parts to repaint
src/QuickData.Plugin     (Core compiled in → one DLL)
  QuickDataPlugin          menu item, lifecycle; Exit() marshalled to the UI thread
  QuickDataForm            borderless window, timer, guarded tick / paint / mouse (.Layered: see-through background)
  LayeredSurface           the picture of a see-through window and its six Win32 calls
  QuickDataRenderer        drawing, cached static layer, font cache
  Palette, Themes/         colour themes: one class each, listed in Palettes.cs; Theme reads the current one
docs/DESIGN.md           design rules for all the owner's plugin windows: colours, themes (copy-ready), layout, icons
  WindowMenu               ⋯ / right-click menu
  BatterySettingsForm      the battery settings window (edits a copy of the profiles, hands it back on Save)
  FileSettingsStore        the plugin's own settings.ini (atomic background writes)
  Log                      late-bound log4net → MissionPlanner.log, background writer
```

## Performance

**With the window closed the plugin does no work at all**: no timer, no reading, no drawing.
With it open, everything runs on Mission Planner's UI thread at 10 Hz with a vehicle (2 Hz
without): reading about 50 values by name (~5 µs), building the display state (~6 µs), and
repainting only the parts whose digits or colours changed (~0.2 ms). Measured whole-window cost:
about 1.3–1.6 % of one CPU core in the worst case (every value changing every update), with no
garbage-collection churn.

How: the static parts (background, cards, dark-card labels, separators) are drawn once into an
opaque cached image and redrawn only when their look changes; per frame only values are drawn.
Flight-card labels are drawn per frame too: Windows blends ClearType text drawn into a cached
image against black, which would leave a dark rim on the light teal card. No text is measured per
frame; no GDI objects are created per frame.

**Self-measurement:** while open, the plugin logs its own UI-thread time to `MissionPlanner.log`
after 30 s and then every 5 minutes (`QuickData: perf over 30 s: … UI-thread time 0.61 %`).

## Crash safety and no UI stalls

* Every entry point (timer, paint, window messages, mouse, menu, resize, DPI change, closing,
  Exit) is guarded: an error is logged once (`QuickData: … failed; the window carries on`) and never
  reaches Mission Planner's message loop.
* Nothing on the UI thread waits: telemetry is read without locks; `BATT_CAPACITY` (behind the
  parameter list's lock) is looked up on a background thread; settings and log lines are written
  on background threads (only Mission Planner's own shutdown writes settings directly).
* Background writers never drop a save, and reopening the window waits (up to 3 s) for the previous
  window's save, so a battery state is never read stale.
* The window is limited to 4× its design width and 2.5× its height.

## Read-only guarantee

The plugin changes nothing outside its own window and its own settings file.

* **Vehicle:** sends nothing: no parameters, commands, modes, overrides or stream-rate requests.
* **Vehicle data:** read by name from a fixed list of public members (48 names: the vehicle list
  and selection, `cs` values including the ESC currents, three unit multipliers, the parameter
  list). Only public fields and property getters are read; setters and methods are never called.
  `verticalspeed` is deliberately not used (its getter writes to Mission Planner's field), nor the
  `comPort.MAV` shortcut (it can create a hidden list entry).
* **Telemetry link:** never touched (no `IsOpen`, which can start a reconnect on TCP).
* **Mission Planner settings:** never read or written.
* **Input:** no keyboard hooks, message filters or P/Invoke; the window never takes focus.
* **Threads:** no `Loop()` on Mission Planner's plugin thread.
* **Events:** only on the plugin's own objects (its timer, window, menu items). Nothing on any
  Mission Planner object.
* **Only change to Mission Planner:** one item, "Quick Data window", in the Flight Data map menu,
  the same mechanism Mission Planner's bundled plugins use.

Enforced in every build: `tools/audit-mp-api.sh` inspects the compiled DLL (compile-time references,
reflection use, every identifier string, event subscriptions, window ownership, menus, hooks,
native imports, settings and link access), and `tools/e2e/run.sh` loads the real DLL into fake
Mission Planner builds shaped like 1.3.83 and like current builds and checks that nothing was
touched. See [TESTING.md](TESTING.md).

## Changelog (2.5.x)

| Version | Change |
|---|---|
| 2.8.0 | **⋯ → Battery settings…**: series count, voltage limits for one cell, current and ground speed limits, capacity and extra load typed in a window; **profiles** (up to 10) switched with ⋯ → Profile; **⋯ → Interface size** 75, 100, 120 %. A yellow `Not saved` in the footer when the settings file cannot be written. The Capacity presets menu and `QuickData_CapacityPresetsAh` are gone |
| 2.7.1 | No code change. Repository flattened (`source/` contents at the root, no `plugin/` folder, no zip packaging); install text and docs updated; `.gitignore` extended |
| 2.7.0 | Battery temperature removed (display, menu, setting, log line). ⋯ → Background opacity (100, 80, 60, 40, 20, 0 %; only the background fades). Capacity presets 122 and 125 Ah added (default list of 8). Header and footer redesigned: no bar, no divider lines, bare icons, content 11 px from the edge |
| 2.6.2 | A window that fails to open no longer blocks opening it again until Mission Planner restarts |
| 2.6.1 | ⋯ → Battery temperature switch (default on); a 0 from the start now shows `0°`, then `≤0°` after 3 s. ⋯ → Rounded corners (off by default) |
| 2.6.0 | Colour themes: ⋯ → Theme (Improved, Graphite, Night ops, High contrast, Ocean, Warm sand), one class per theme. The default Improved theme has one navy card family, deeper teal, brighter labels and a deeper GPS green. Battery temperature in the Batt row (icon and value, snowflake when cold, `≤0°` for a held 0) |
| 2.5.23 | Fix: a settings file that cannot be read when the window opens (locked by another program) is no longer overwritten with defaults; it is kept as it is. Internally the code is split by job, with style checks in the build; nothing changes on screen |
| 2.5.22 | Current colours: yellow from 250 A, red from 280 A (were 280 / 327); the OVER 327 A tag is unchanged |
| 2.5.21 | Fix: a double-click on the top bar (or dragging to the top screen edge) maximized the window; it is now not maximizable and a top-bar double-click is ignored |
| 2.5.20 | Open at start like MissionMap: the window opens in `Loaded()` instead of waiting for Mission Planner's main window to appear in the list of open windows (that wait never ended on a real Mission Planner) |
| 2.5.19 | Fix: the window did not reopen at start. Mission Planner's exit can end before a close posted by the plugin runs, so the open state was never written; it is now written when the window opens, and Exit waits (up to 2 s, while Mission Planner keeps pumping) for the window to close, so its place and pack state are saved at exit too |
| 2.5.18 | The window opens when Mission Planner starts if it was open when Mission Planner closed; closing it with ✕ keeps it closed |
| 2.5.17 | Range runs to 5 % left (was the 20 % reserve); energy per km over the last 0.5 km (was 1 km); shown range follows a shorter estimate with 6 s and a longer one with 30 s (was 10 s / 60 s) |
| 2.5.16 | ⋯ → New pack… also works when the copter's used count is exactly 0 for 3 s (rebooted copter before the first flight; before, Battery showed `--` and the item said `(no data)`) |
| 2.5.15 | Range from the current flight only (nothing learned or saved); Capacity presets 100, 110, 120, 128, 130, 135 Ah; a capacity typed in the file always gets its own ticked line "(settings file)"; Range held through an invalid reading for up to 3 s; Extra load choice saves the pack state at once |
| 2.5.14 | **Range** row under Manual ETA (km to the 20 % reserve from energy per km, counts down like an odometer, learned from earlier flights); ⋯ menu: **Extra load** (Off / 20 / 30 / 50 / 60 / 100 W) and **Capacity** (`BATT_CAPACITY` or presets, plugin maths only) |
| 2.5.13 | Cleanup: guide sources in `docs/guide-ru`, this README rewritten, old mock-ups removed, unused code removed; the OVER 327 A event is logged each time instead of once per pack (no saved flag); extra load 50 W; capacity shown with 1 decimal |
| 2.5.12 | Extra load 60 W |
| 2.5.11 | Review fixes: a background save is never left behind; reopening waits for the previous window's save; Current keeps the combined value while the link is stale |
| 2.5.10 | Used shows capacity / used |
| 2.5.9 | 327 A warning reduced to the tag only |
| 2.5.8 | OVER 327 A tag; extra unmeasured load added to Used |
| 2.5.7 | Current = higher of battery and ESC total |
| 2.5.5–2.5.6 | Time left and Manual ETA smoothed; Manual ETA tuned to react within seconds |
| 2.5.4 | Flight-card labels without the dark ClearType rim |
| 2.5.3 | New mode colours, no title text |
| 2.5.2 | ⋯ menu button; ground speed yellow from 25, red from 36 m/s |
| 2.5.0 | "Pro classic" look; AltHold violet |
