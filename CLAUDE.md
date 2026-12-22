# QuickData — project knowledge

Mission Planner plugin (ArduPilot, Windows, .NET Framework 4.7.2, WinForms): a borderless floating
window with live telemetry. Pilot-facing; the pilot reviews every design. Version in
`Directory.Build.props`. Current: 2.8.0 (built and tested on Windows;
e2e / side-by-side / Linux perf benchmark not yet run). Last released: 2.6.2.

## Hard rules (from the owner, always in force)

- **Strictly read-only.** Never modify copter parameters, Mission Planner settings, listeners,
  controllers or any external logic. No event subscriptions on Mission Planner objects, no hooks,
  no sends to the vehicle, no P/Invoke, no window ownership. Parameters are only read.
  One exception, owner's choice 2026-12-20: the six `user32`/`gdi32` calls of the see-through background
  (`LayeredSurface.cs`), drawing this plugin's own window only. The audit allows exactly those libraries.
- Never recommend changing copter parameters on my own initiative.
- **Stability and performance first; error handling always goes with optimisation.** Every entry
  point runs through `Guarded(where, action)`; faults are counted, never thrown into Mission Planner.
- No per-frame allocations in hot paths; fixed-size buffers; measure CPU before and after.
- `tools/audit-mp-api.sh` must pass. New identifier-like strings in the DLL (incl. `nameof(...)`)
  fail it: add them to `IDENT_ALLOW` only if they are needed, otherwise use plain-text messages.
- Show design first when asked; build only after "Build".

## Layout

- `src/QuickData.Core`: pure logic (presenter, options, layout, smoothing, GPS health, battery pack).
- `src/QuickData.Plugin`: WinForms window, renderer, menu, settings store, `Edition.cs`.
- `tests/QuickData.Tests` (core), `tests/QuickData.Plugin.Tests` (UI, under Xvfb). NUnit **shim**:
  no `Assert.Greater/Less/IsNaN`, no `TestContext` — use `Assert.IsTrue(...)`, `Console.WriteLine`.
- `tools/e2e/run.sh`, `tools/e2e/side_by_side.sh` (expects the version string: bump on release),
  `tools/perf/run.sh <absolute dll> <seconds>` (CPU of the window, gen0 GC count).
- Large classes are `partial`, one file per job, nested under the main file in the project:
  `QuickDataForm` (.Window: Win32, shape, paint, mouse; .Placement: DPI, interface size, size limits, place on the screen; .Menu: ⋯ menu and commands; .Profiles: battery profiles; .Settings: load/save),
  `QuickDataRenderer` (.Text, .Cards, .Bars, .Gps, .Chrome), `ReflectionTelemetrySource` (.Access, .Gps,
  .Params), `TelemetryPresenter` (.Battery, .Gps, .Flight). `FlightTracking` holds all per-read tracking.

## Code quality rules

- **Checks** (all must pass; Windows commands from the repo root, the Linux gate is `./build-offline.sh`):
  `dotnet build QuickData.sln -c Release` (analyzers latest-all in src; style rules with severity
  warning, such as braces, fail the build); `dotnet format QuickData.sln --verify-no-changes` (LF,
  whitespace, style); `dotnet test tests/QuickData.Tests -c Release`;
  `dotnet test tests/QuickData.Plugin.Tests -c Release --blame-hang-timeout 60s`;
  `MONODIS=<monodis.exe> tools/audit-mp-api.sh` (monodis.exe from Mono for Windows; an
  administrative extract of its MSI is enough, no install).
- **Refactoring** keeps behaviour identical and proves it: tests green, audit passes, the DLL's
  identifier strings unchanged, preview PNGs (`QUICKDATA_PREVIEW_DIR`) byte-identical for drawing
  code, and for moves a per-method IL comparison (monodis) showing only the intended changes. CPU
  benchmark before/after when a hot path changes.
- **One job per class.** A file past ~400 lines usually holds several jobs: split by job (partial
  files are fine), never into helpers that only make a method shorter. In partial classes, keep a
  static field and any static it is built from in the same file (initializer order across files is
  not defined).
- **Reuse** before writing: `Numbers.IsFinite`, `Since.Seconds` (held-for-N-seconds), `Ring<T>`
  (fixed buffer), `QuickDataOptions.ReadOrdered` (warning/critical pairs), `SettingsWrite`,
  `Guarded` (every window entry point).
- **Names in the pilot's words** (Used, Time left, New pack, Extra load); comments say why, in one
  line; XML docs on public Core members (the build enforces them).
- **Test-only members** in product classes are `internal` and only for what a test cannot reach
  through normal use; prefer testing Core classes directly (e.g. `FlightTracking`).
- Python edits on Windows: write bytes or `newline='\n'` (text mode writes CRLF); `.gitattributes`
  keeps LF.

## Build and release

- Full: `./build-offline.sh` (tests, both audits, e2e, side-by-side). Quick: `--quick` skips
  `[Category("Long")]`.
- Manual: `P="-c Release --nologo -v q --source /tmp/emptyfeed -p:FrameworkPathOverride=/usr/lib/mono/4.7.2-api -p:AutomaticallyUseReferenceAssemblyPackages=false"`;
  plugin `dotnet build src/QuickData.Plugin/QuickData.Plugin.csproj $P -p:UseRefStubs=true`;
  tests add `-p:UseNUnitShim=true`; run with `mono ...exe` (plugin tests under `xvfb-run -a`).
- Previews: `QUICKDATA_PREVIEW_DIR=/dir` while running plugin tests writes state PNGs (`m-<Mode>.png`, etc.).
- Side-by-side edition: `-p:QuickDataEdition=Preview` → `QuickDataPlugin.Preview.dll`, menu
  "Quick Data window (new)", settings `settings-new.ini` (seeded once from `settings.ini`).
- Release checklist: bump `Directory.Build.props` + `tools/e2e/side_by_side.sh`; full pipeline;
  README (version in the intro, "Quick Data x.y.z", log line; describe the current state
  in place — do not append "(x.y.z)" paragraphs — and add one changelog row); TESTING.md counts;
  benchmark vs previous DLL (run twice or 40 s: noise is ±0.3 %); RU guide: edit
  `docs/guide-ru/index.html` (version is the QD_VERSION placeholder), then
  `docs/guide-ru/build.sh <out>`.

## Design (approved "Pro classic", variant G)

- Cards: teal flight card (gradient #198B99 → #137483), slate power card, navy battery/time bar
  cards, mode card, GPS strip, GPS health line, footer. Uppercase labels; value + unit in the
  value's colour (softer white beside white values).
- Status colours only for values: green #8BD45B, yellow #F5C542, red #FF6B6B.
- Mode colours never reuse status colours: Auto bronze #8A5A2B, Loiter cyan #0B86A6 (white text),
  RTL blue #2F7CE8, AltHold violet gradient #8C6CFF → #6345E0, Guided/Stabilize dark red #9E1F2A,
  others grey.
- No title text; top bar = link dot, "⋯" menu button (left-click; right-click does not open on the
  owner's Windows PC), pin, close. Solid background by default; ⋯ → Background opacity (2.7.0) fades only the background.
- Ground speed: yellow from 25 m/s, red from 36 m/s (inclusive, on the shown rounded value;
  settings `QuickData_GroundSpeedWarningMps` / `...CriticalMps`).
- Rejected: adaptive tiles design (2.4.0).

## Rendering lessons

- ClearType text drawn into a cached memory bitmap on Windows is blended against black → dark rim
  on light backgrounds. Flight-card labels are therefore drawn per frame (clipped to the repaint
  area to avoid double-drawn edges). Dark cards keep cached labels (rim invisible). Linux/Mono test
  rendering has no ClearType, so such bugs only show on the owner's photos — ask for a zoomed photo.
- On Mono, use `DrawImage` with explicit source/destination rects (`DrawImageUnscaled` scales);
  `TextRenderer.DrawText` with a backColor misbehaves.

## Countdown smoothing (2.5.5–2.5.6)

- `CountdownSmoother`: shown value runs down 1 s per s and is pulled to each estimate
  (no lag in steady flight). Asymmetric time constants; a >30 % step for the worse snaps.
  Restarts on unknown, gap > 5 s, clock jump; reset on new pack / link loss.
- TIME LEFT: worse 8 s, better 60 s (owner: "great").
- MANUAL ETA: closing speed = least-squares slope over 4 s; ETA worse 1 s, better 2 s; appears at
  ≥ 1 m/s, hidden after < 0.5 m/s for 3 s. Slow "good news" was wrong for ETA (54 s catch-up).
  Measure catch-up and wobble with tests when tuning.
- Smoothed values travel in `TelemetrySnapshot.TimeLeftS` / `ManualEtaS` (null = compute raw),
  set in the single `With(...)` copy per update (an extra copy added a GC).

## Current above 327 A (2.5.7)

- MAVLink sends battery current as int16 centi-amps → stops at 327.67 A (ArduPilot clamps). Used
  mAh (int32) is not capped. Mission Planner exposes `esc1_curr`…`esc16_curr` (float A, from
  ESC_TELEMETRY, up to 655 A each).
- Shown current = max(battery, live ESC total) via `TelemetryPresenter.CombinedCurrent` and
  `EscCurrentTotal` (frozen non-zero total for 3 s = stale). Used for value, colour, Time left and
  pack detection. Mission Planner's own display cannot be changed by a read-only plugin.

## Sensor limit and extra load (2.5.8)

- `CurrentLimitWatch`: battery sensor's own current ≥ 327 A for 1 s → yellow "OVER 327 A" tag
  under Current (clears 5 s after), logged each time it appears. The owner removed the ≈ marks,
  amber battery values and red footer (2.5.9); the per-pack latch and its saved setting were
  removed in 2.5.13. Pack events that restart the extra count: NewPack / CounterReset / manual,
  NOT ReferenceChanged (a test guards this).
- `ExtraLoadCounter`: `QuickData_ExtraLoadW` (default 50 W since 2.5.13; 100 W in 2.5.8–2.5.11,
  60 W in 2.5.12; since 2.5.14 the ⋯ → Extra load menu writes this key only when the pilot picks a value)
  ÷ battery voltage, integrated while
  data is live (armed or not), added to Used and to the flying average; saved as
  `QuickData_PackExtraMah` every minute and on close.

## Used row (2.5.10)

- Used = "capacity / used" in Ah ("128.0 / 21.375": capacity 1 decimal since 2.5.13), no unit (does not fit with it at the default
  width). Fit test uses the real default size: `WindowLayout(BaseWidth * 2, BaseHeight * 2, 2f)` —
  a layout's width is in pixels, so `BaseWidth` at dpi 2 is a half-size window.
- tools/e2e/run.sh retries a shape once only if the harness never printed "Loaded=" (rare Mono
  Windows Forms start-up failure on the shared test display, ~1 in 50).

## Range and menu choices (2.5.14)

- `RangeEstimator` (Core/Range.cs): ring of cumulative (km, Wh), counted only at ≥ 3 m/s; Wh/km over
  the last 0.5 km (or the flight so far from 0.2 km; 1 km before 2.5.17). Current flight only — learning between flights was
  removed in 2.5.15 at the owner's request (a bad flight could poison the next). km = max(0, Ah to
  reserve) × mean(V, red V) ÷ Wh/km, shown through `CountdownSmoother.Update(now, estimate, progress)`
  with progress = km flown (odometer), worse 6 s / better 30 s (10 / 60 before 2.5.17; time constants, not settle times). An invalid raw value holds the shown
  value up to 3 s, then `--`. Reserve = `RangeEstimator.ReservePct` 5 % (owner's choice in 2.5.17; was RemainCriticalPct 20 %). Window-open only (like all tracking).
- ⋯ menu: fixed item pools (no items created per open), tagged by index. Extra load 0/20/30/50/60/100
  plus one "(settings file)" line for a typed value. The Capacity
  submenu was replaced in 2.8.0 by the battery settings window. Extra load choice also saves the pack state. A click writes only its key
  (`QuickDataOptions.SaveChoice`). Capacity choice is plugin maths only; never write `BATT_CAPACITY`.
- Layout: time card + 18 px Range row (`BaseRangeRow`), BaseHeight 680. The enlarged preview height
  is derived from `BaseHeight` (it was a fixed 1180 and clipped the bottom cards).

## Battery settings, profiles, interface size (2.8.0)

- `BatterySettingsForm` (⋯ → Battery settings…): the only window that takes the keyboard. Always `Show()` with no owner, never
  `ShowDialog()` (modal blocks Mission Planner). Edits a copy; Save calls `QuickDataForm.UseProfile`. Closed in `OnFormClosing`.
- Limits stay **pack volts** in `QuickDataOptions` and the settings file; only the window shows cell volts (pack ÷ `Cells`,
  `PackVolts` rounds to 0.01 V). Default 47.9 V shows as 3.421 per cell. A field left as it is keeps the exact
  pack voltage (the field is rounded: multiplying it back gave 47.89, also for profiles only looked at).
- `BatteryProfile`: everything in that window, ground speed limits included (owner chose battery values + extra load; Battery % and
  Time left limits are file-only). `Problem()` is the one validation, same ranges as `Load`. All profiles are one line
  (`QuickData_Profiles`) because the store cannot delete keys. The profile in use = the live keys (`Profiles()` refreshes it), so
  hand edits win and ⋯ → Extra load follows.
- Interface size is multiplied into `DpiScale` (one cached place); `Rescale()` keeps the docked side and the top row on screen.
  WinForms / Windows cap a window at about the screen's height, and a capped window draws its footer over the GPS rows: so
  `SizeFits` greys sizes that do not fit, and `OnLoad` falls back to 100 % for the session.
- Largest and smallest allowed values are constants in `QuickDataOptions` (`MaxCapacityAh`, `MaxCurrentA`…), shared by `Load`, `Problem()`,
  its messages and the menu: change them only there.
- `FileSettingsStore.SaveFailed` (last write failed, or the file could not be read so it is left alone) → yellow "Not saved" in the
  footer on a live link; "Pack reset" and "No data" go first. Cleared by the next good save (owner's choice, 2.8.0).
- While the settings window is open, ⋯ → Extra load and Profile are grey (its Save writes a copy taken at opening).
- CPU on Windows (`QUICKDATA_BENCH=1`, `UiThreadBenchmark`): 2.7.1 1.76 / 1.82 %, 2.8.0 1.82 / 1.83 % (noise), same allocations.
- `BatteryPackTracker.SwapRiseV` is a fixed 3 V, tuned on the 14S pack; about 6S a swap may go unnoticed (New pack by hand).
- The audit can run on Windows without Mono: any program that prints monodis's `--memberref`, `--userstrings`, `--moduleref` text
  works as `MONODIS`. Done so for 2.8.0 with a small System.Reflection.Metadata tool (not kept in the repo).

## Open at start (2.5.18)

- `QuickData_OpenAtStart`: set true in memory on `OnShown` (persisted by the next normal save), false on
  `OnFormClosing` only when `CloseReason.UserClosing && !ShuttingDown` (the ✕). Mission Planner's exit
  runs `Exit()` on its plugin thread first (MainV2.OnClosing waits with DoEvents), which sets
  `ShuttingDown`, so an exit keeps true. Windows shutdown / ApplicationExitCall keep true.
- `Loaded()` runs inside `MainV2.OnLoad` on the UI thread: since 2.5.20 the window is shown right
  there when `OpenAtStart` (the owner's MissionMap plugin does the same and works on his PC). 2.5.18–19
  waited with a timer for a visible `MainV2` in `Application.OpenForms`; on the real Mission Planner it
  never opened (WinForms can drop a form from OpenForms; the fake MainV2 in e2e never does). Lesson:
  prefer the simplest proven pattern; don't depend on Application.OpenForms.
- 2.5.19 fix (bug in 2.5.18: never reopened): MainV2.OnClosing does `while (!PluginThreadrunner.WaitOne(100))
  Application.DoEvents()`; the plugin thread calls Exit() then Set() at once, so a close only *posted*
  by Exit() usually never ran and the in-memory open state was never written. Now: OnShown persists
  the state when it changes (one write), and Exit() off the UI thread BeginInvokes the close and waits
  ≤ 2 s on a never-disposed ManualResetEventSlim (on the UI thread: closes directly). Lesson: never rely
  on a posted message running during Mission Planner's exit; the e2e replays that exit exactly.

## Themes (2.6.0), rounded corners (2.6.1)

- Family design rules for all the owner's plugins (tokens, theme code, layout, icons, behaviour): `docs/DESIGN.md`.
  It is copied from the real files; after changing a theme, a size or a rule here, update it too.

- Colours live in `Palette` classes (`src/QuickData.Plugin/Themes/`, listed in `Themes/Palettes.cs`; the first
  is the default). `Theme.cs` keeps the old static names and reads `Theme.Current` (UI thread only), so
  drawing code is unchanged. A new theme = a class that sets what differs from the base defaults + one line
  in `Palettes.All`; `ThemeTests` checks every theme (all colours set, label contrast ≥ 4.5:1, white text on
  mode cards ≥ 3:1, mode colours not near a status colour) and the menu has 8 slots (`ThemeSlots`).
- ⋯ → Theme ▸ writes only `QuickData_Theme`; `StaticKey` holds the palette so the cached layer rebuilds,
  `QuickDataRenderer.ThemeChanged()` drops brushes and the pen.
- The 2.5.22 colours are gone (owner chose to replace them): Improved has the power card in the navy of
  the battery cards, teal #167C8A → #10686F, labels 88 % white, GPS 3D #23753A. Ocean's RTL is violet
  (AltHold magenta) so it differs from its blue flight card.
- ⋯ → Rounded corners (`QuickData_RoundedCorners`, default off): `Form.Region` from `RoundedShape` (8 px × DPI),
  rebuilt only on a size/DPI/setting change in `ApplyShape()`; the renderer draws the border rounded
  (`Rounded` is in `StaticKey`). Managed only (the Windows 11 corner API needs P/Invoke). Region edges are not
  anti-aliased. Not tried under Mono/Xvfb.
- Battery temperature (2.6.0–2.6.1) was removed in 2.7.0 at the owner's request: display, menu switch, `QuickData_BattTemp`
  (an old key left in a settings file is ignored), `cs.battery_temp` read, `Tone.Cold`, log line. Do not bring back piecemeal.
- Not run on this PC (no Mono): `tools/audit-mp-api.sh` (identifier strings were added to `IDENT_ALLOW` by hand:
  `QuickData_Theme Theme theme Improved Graphite Ocean QuickData_RoundedCorners shape QuickData_BackgroundOpacityPct`;
  its P/Invoke check was rewritten for 2.7.0 and has never run: check it first), e2e, side-by-side, perf benchmark.
  Run `./build-offline.sh` before releasing.

## Header, footer and background opacity (2.7.0)

- Header and footer are drawn on the window background: no bar, no divider lines (`Chrome`, `ChromeLine`, `ButtonBack`
  colours and `DrawFooter` are gone). Bare icons, a tile only on hover (✕ red). Content 11 px from the edge
  (`WindowLayout.ChromePadX`); the ✕ hit box ends 6 px from the right edge. Design: artifact "header, footer and button
  styles", seamless bar + plain-text footer + bare icons.
- ⋯ → Background opacity ▸ 100 / 80 / 60 / 40 / 20 / 0 % (`QuickData_BackgroundOpacityPct`, default 100). 100 % is the old
  WM_PAINT path unchanged. Below it the window gets `WS_EX_LAYERED` (a new handle: `ApplyLayered()` calls `RecreateHandle`,
  then sets the rounded region again) and no `CS_DROPSHADOW`. A layered window gets no WM_PAINT: `OnInvalidated` collects the
  changed rectangle, a 15 ms WinForms timer turns it into one picture (`PresentLayered`): the renderer paints into an opaque
  `Format32bppRgb` bitmap, `LayeredSurface.KeyRow` gives each pixel equal to `Theme.Background` the chosen alpha
  (premultiplied) and every other pixel alpha 255, the rectangle is copied into a DIB section, `UpdateLayeredWindow`.
- 0 % is alpha 1 (alpha 0 lets the mouse fall through: the window could not be dragged or reach the menu). Text edges and the
  link dot are blended with the background colour, so they keep a 1 px rim at low opacity (not verified on a real screen: ask
  for a zoomed photo). Any failure sets `LayeredSurface.Failed`, logs once and gives the solid window back. Not Windows
  (Mono): always solid. Tests: `BackgroundOpacityTests` (the real layered window is shown only on Windows).

## Current colours (2.5.22)

- Owner's choice: yellow from 250 A, red from 280 A (defaults; `QuickData_CurrentWarnA/CriticalA` in the
  file override). Separate from the OVER 327 A tag (MAVLink int16 cap), which is unchanged.

## Not maximizable (2.5.21)

- The top bar returns HTCAPTION for dragging, so Windows applied its title-bar rules: double-click
  and snap-to-top maximized the borderless window. Now `MaximizeBox = MinimizeBox = false` and
  WM_NCLBUTTONDBLCLK on HTCAPTION is swallowed. Any custom-chrome plugin window needs the same.

## New pack at a zero count (2.5.16)

- `BatteryPackTracker.IsKnownCount`: a count of exactly 0 with a saved starting point is "not known
  yet" (Mission Planner shows 0 before its first battery message). A rebooted copter on the ground
  stays at exactly 0, so Battery showed `--` and New pack said `(no data)` until current flowed.
  Owner chose the manual fix only (no automatic reset): `FlightTracking` tracks `_zeroCountSince` (live link,
  count == 0); after `ZeroCountSeconds` (3 s) `CanReset/ManualReset(fc, zeroConfirmed: true)` accept 0.

## Cleanup (2.5.13)

- Removed: full options `Save()` (the window only ever writes window and pack state — this once
  misled a migration idea), `WithCountdowns`, unused theme colours, the 327 A latch and
  `QuickData_PackOverLimit`, old mock-ups in docs/. README rewritten as current state + changelog.

## Review lessons (2.5.11)

- Background workers with a "running" flag must re-check the queue after clearing the flag
  (Log.cs does; FileSettingsStore now does too). Tested with a hook at the exact moment.
- Each window opens a new settings store: use `FileSettingsStore.Open`, which waits for the
  previous store's background save to the same file (bounded, 3 s) before reading.
- All tracking (extra load, pack detection, averages) runs only while the window is open.
- Reading Mission Planner's doubles (lat/lng) from the UI thread while its receive thread writes
  them can tear in a 32-bit process; theoretical, left as is.

## Russian user guide

- One PNG, not a doc. Sources in `docs/guide-ru/` (index.html, render.py, build.sh); build.sh
  renders the window via the plugin tests' preview mode and Playwright/Chrome at 1600 px wide. Simple language; no "НОВОЕ" badges. Includes the BATT_CAPACITY note
  (128000, or 120000 in winter) — the owner's own request.

## Working with the owner

- Pilot in Ukraine (Europe/Kiev), mobile app; English chat, Russian only for the guide.
- Short answers; plans before risky changes when asked ("analyze first", "show design first").
- When a fix is a guess, say so and ask for evidence (e.g. a zoomed screen photo); own mistakes
  plainly when evidence disagrees.
