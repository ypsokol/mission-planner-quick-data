# Graph Report - QuickData  (2026-12-18)

## Corpus Check
- 74 files · ~85,596 words
- Verdict: corpus is large enough that graph structure adds value.
- Unclassified: 7 file(s) not represented in the graph (top: (none) 3, .dll 2, .props 2)

## Summary
- 1914 nodes · 6337 edges · 84 communities (62 shown, 22 thin omitted)
- Extraction: 80% EXTRACTED · 20% INFERRED · 0% AMBIGUOUS · INFERRED: 1284 edges (avg confidence: 0.85)
- Token cost: 188,154 input · 0 output

## Community Hubs (Navigation)
- QuickDataForm UI Tests
- Endurance & Unit Tests
- GDI Drawing Primitives
- Window Layout Metrics
- GPS Alert Model
- Battery Pack Tracker
- Test Fakes Namespace
- Telemetry Snapshot Fields
- PixelRect & Placement
- Renderer Tests
- Comms Serial Stubs
- Telemetry Presenter Formatting
- Options & Thresholds
- Reflection Source Tests
- Core Module Files
- File Settings Store
- Reflection Telemetry Source
- Plugin Namespace & Link State
- Bar Math
- MP Plugin Base Class
- Fake Mission Planner Host
- Fault & Current-Limit Tracking
- QuickDataForm Window Core
- Solution & Projects
- Options Load Validation
- Fake CurrentState
- Moving Average & Flight Current
- Test CurrentState
- ViewState Model
- NUnit Shim
- Invalidation & Link Age
- GPS Health Monitor
- GPS Health Reader Tests
- Russian Guide Screenshot
- Window Menu Choices
- Hostile Param Fakes
- Renderer Static Cache
- log4net Shim
- Manual ETA & Closing Speed
- Vehicle Capacity Lookup
- Countdown Smoother
- Hit Zones
- Async Log
- Core Feature Docs
- Settings Store Interface
- Field IDs
- Hostile CurrentState Variant
- Log Concurrency Tests
- Plugin Architecture Docs
- Panel States Diagram
- Perf Monitor
- Plugin Entry Point
- Tone Colours
- Extra Load Counter
- Range Estimator Tests
- Last Data Hold
- Range Estimator
- Side-by-side Settings
- Null Argument Tests
- Current Limit Docs
- Build & Release Docs
- Read-only Guarantee & E2E
- Accuracy Hold
- README & Guide Pages
- ESC Current Total
- Menu Preparation
- Fuzz Tests
- MP Settings Stub
- Pack Swap Detection Docs
- Throwing State Fakes
- Renderer Design Docs
- Over-limit Presenter Tests
- E2E Run Script
- Combined Current
- Side-by-side Script
- Build Script
- API Audit Script
- Cached csc Script
- Perf Run Script

## God Nodes (most connected - your core abstractions)
1. `QuickDataForm` - 130 edges
2. `WindowLayout` - 120 edges
3. `TelemetrySnapshot` - 111 edges
4. `QuickDataRenderer` - 78 edges
5. `TelemetryPresenter` - 66 edges
6. `QuickDataOptions` - 63 edges
7. `RendererTests` - 58 edges
8. `TelemetryPresenterTests` - 51 edges
9. `PixelRect` - 50 edges
10. `ReflectionTelemetrySourceTests` - 47 edges

## Surprising Connections (you probably didn't know these)
- `QuickData README (source copy)` --semantically_similar_to--> `QuickData Plugin (floating telemetry window)`  [INFERRED] [semantically similar]
  source/README.md → README.md
- `CountdownSmoother` --semantically_similar_to--> `Countdown`  [INFERRED] [semantically similar]
  source/CLAUDE.md → README.md
- `Owner's hard rules (read-only, stability first)` --rationale_for--> `Read-only guarantee`  [INFERRED]
  source/CLAUDE.md → README.md
- `Read-only audit verified by planted violations` --implements--> `Read-only guarantee`  [INFERRED]
  source/TESTING.md → README.md
- `CurrentLimitWatch` --conceptually_related_to--> `BatteryLimits`  [INFERRED]
  source/CLAUDE.md → README.md

## Import Cycles
- None detected.

## Hyperedges (group relationships)
- **Read-only guarantee enforcement** — readme_read_only_guarantee, readme_audit_mp_api, readme_e2e_run, readme_reflectiontelemetrysource, source_claude_hard_rules, source_testing_read_only_audit [INFERRED 0.85]
- **Current above 327 A handling** — readme_current_over_327a, readme_esccurrent, readme_batterylimits, source_claude_combinedcurrent, source_claude_currentlimitwatch [INFERRED 0.85]
- **Smoothed countdowns (Time left, Manual ETA, Range)** — readme_countdown, source_claude_countdownsmoother, readme_time_left, readme_manual_eta, readme_range, source_claude_rangeestimator [INFERRED 0.85]
- **Capacity-driven battery/time/range estimates** — quickdata_2_5_22_ru_batt_capacity, quickdata_2_5_22_ru_battery_panel, quickdata_2_5_22_ru_time_panel, quickdata_2_5_22_ru_extra_load [EXTRACTED 1.00]
- **GPS health monitoring** — quickdata_2_5_22_ru_gps_status, quickdata_2_5_22_ru_gps_accuracy, quickdata_2_5_22_ru_failure_examples, quickdata_2_5_22_ru_inflight_guidance [INFERRED 0.85]
- **Panel display states (live, RTL, AltHold, over-current, link lost)** — source_docs_states_state_live, source_docs_states_state_rtl, source_docs_states_state_althold, source_docs_states_state_sensor_overcurrent, source_docs_states_state_link_lost [EXTRACTED 1.00]
- **Battery endurance estimation (power, capacity, time left)** — source_docs_states_power_tile, source_docs_states_battery_capacity_tile, source_docs_states_time_left_tile [INFERRED 0.75]

## Communities (84 total, 22 thin omitted)

### Community 0 - "QuickDataForm UI Tests"
Cohesion: 0.06
Nodes (14): ExtraLoadAndSensorLimitTests, GpsHealthWindowTests, MenuChoicesAndRangeTests, NewPackTests, FakeSource, Next, Reads, Throw (+6 more)

### Community 1 - "Endurance & Unit Tests"
Cohesion: 0.07
Nodes (5): UnitNormaliser, EnduranceTests, ManualReturnTests, TelemetryPresenterTests, UnitNormaliserTests

### Community 2 - "GDI Drawing Primitives"
Cohesion: 0.08
Nodes (14): Box, Bottom, Height, Right, Width, X, Y, QuickDataRenderer (+6 more)

### Community 3 - "Window Layout Metrics"
Cohesion: 0.06
Nodes (40): WindowLayout, BatteryBar, BatteryCard, CardPadX, CardRadius, ChromeFontPx, ChromePadX, CloseButton (+32 more)

### Community 4 - "GPS Alert Model"
Cohesion: 0.06
Nodes (27): GpsAlert, JumpM, Kind, None, GpsAlertKind, Glitch, Jump, None (+19 more)

### Community 5 - "Battery Pack Tracker"
Cohesion: 0.10
Nodes (16): BatteryPackTracker, BaselineMah, PackUsedMah, ReferenceV, PackEvent, CounterReset, ManualReset, NewPack (+8 more)

### Community 6 - "Test Fakes Namespace"
Cohesion: 0.06
Nodes (39): QuickData.Tests.Fakes, HostilePort, compidcurrent, sysidcurrent, param, IntIndexedList, MainField, MainHostile (+31 more)

### Community 7 - "Telemetry Snapshot Fields"
Cohesion: 0.06
Nodes (31): TelemetrySnapshot, AltitudeM, Armed, BatteryVoltageV, BaudRate, CapacityMah, ClimbRateMps, ClosingSpeedMps (+23 more)

### Community 8 - "PixelRect & Placement"
Cohesion: 0.13
Nodes (9): PixelRect, Bottom, Height, Right, Width, X, Y, WindowPlacement (+1 more)

### Community 10 - "Comms Serial Stubs"
Cohesion: 0.06
Nodes (28): MissionPlanner.Comms, ICommsSerial, BaudRate, IsOpen, PortName, CurrentState, alt, battery_voltage (+20 more)

### Community 11 - "Telemetry Presenter Formatting"
Cohesion: 0.13
Nodes (8): TelemetryPresenter, DisplayField, Header, Id, Text, Tone, Unit, Value

### Community 12 - "Options & Thresholds"
Cohesion: 0.06
Nodes (29): QuickDataOptions, BatteryCriticalV, BatteryWarningV, Bounds, BoundsFromOlderLayout, CapacityAh, CapacityPresetsAh, CurrentAverageSeconds (+21 more)

### Community 13 - "Reflection Source Tests"
Cohesion: 0.13
Nodes (6): MAVLinkInterfaceMaster, BaseStream, compidcurrent, MAV, sysidcurrent, ReflectionTelemetrySourceTests

### Community 14 - "Core Module Files"
Cohesion: 0.15
Nodes (3): QuickData.Tests, QuickData.Core, NUnit.Framework

### Community 15 - "File Settings Store"
Cohesion: 0.16
Nodes (8): FileSettingsStore, DefaultPath, Path, TestWriteDelay, TestWriterIdle, SettingsWriteRaceTests, FileSettingsStoreTests, FilePath

### Community 16 - "Reflection Telemetry Source"
Cohesion: 0.14
Nodes (3): ReflectionTelemetrySource, Accessor, this[]

### Community 17 - "Plugin Namespace & Link State"
Cohesion: 0.11
Nodes (12): MissionPlanner, QuickData.Plugin, QuickData.Plugin.Tests, LinkState, Disconnected, Error, Ok, Stale (+4 more)

### Community 18 - "Bar Math"
Cohesion: 0.11
Nodes (7): BarMath, BarState, BatteryFill, BatteryTone, TimeFill, TimeTone, BarTests

### Community 19 - "MP Plugin Base Class"
Cohesion: 0.06
Nodes (21): Plugin, Author, FileName, Host, loopratehz, Name, NextRun, Version (+13 more)

### Community 20 - "Fake Mission Planner Host"
Cohesion: 0.11
Nodes (21): MissionPlanner.Plugin, MainV2, comPort, MainV2, comPort, MAVLinkInterface, BaseStream, compidcurrent (+13 more)

### Community 21 - "Fault & Current-Limit Tracking"
Cohesion: 0.15
Nodes (11): CurrentLimitWatch, Active, FaultAction, LogFailure, LogRecovery, None, FaultTracker, ConsecutiveFailures (+3 more)

### Community 22 - "QuickDataForm Window Core"
Cohesion: 0.08
Nodes (17): QuickDataForm, CaughtFaults, CreateParams, DpiScale, ExtendedStyle, InjectFault, MenuBuilt, Options (+9 more)

### Community 23 - "Solution & Projects"
Cohesion: 0.08
Nodes (18): Microsoft.NET.Sdk, Microsoft.NET.Sdk, Microsoft.NET.Sdk, Microsoft.NET.Sdk, net472, Microsoft.NET.Sdk, net472, Microsoft.NET.Sdk (+10 more)

### Community 24 - "Options Load Validation"
Cohesion: 0.20
Nodes (5): MenuSettingsOptionsTests, MemoryStore, Values, QuickDataOptionsTests, SettingsMigrationTests

### Community 25 - "Fake CurrentState"
Cohesion: 0.07
Nodes (24): CurrentState, alt, armed, battery_usedmah, battery_voltage, climbrate, current, DistToHome (+16 more)

### Community 26 - "Moving Average & Flight Current"
Cohesion: 0.18
Nodes (7): FlightCurrent, AverageA, MovingAverage, Count, LastTime, Value, MovingAverageTests

### Community 27 - "Test CurrentState"
Cohesion: 0.08
Nodes (26): CurrentState, alt, armed, battery_usedmah, battery_voltage, climbrate, current, DistToHome (+18 more)

### Community 28 - "ViewState Model"
Cohesion: 0.13
Nodes (8): ViewState, Bars, CurrentAtLimit, Fields, FooterLeft, FooterRight, FooterRightTone, Link

### Community 29 - "NUnit Shim"
Cohesion: 0.13
Nodes (12): NUnitShim, ApartmentAttribute, State, CategoryAttribute, Name, SetUpAttribute, TearDownAttribute, TestAttribute (+4 more)

### Community 30 - "Invalidation & Link Age"
Cohesion: 0.17
Nodes (4): Invalidation, PacketAgeLink, InvalidationTests, PacketAgeLinkTests

### Community 32 - "GPS Health Reader Tests"
Cohesion: 0.16
Nodes (7): GpsHealthReaderTests, Mavlink_Sensors, gps, Value, ScriptedMessages, Count, this[]

### Community 33 - "Russian Guide Screenshot"
Cohesion: 0.14
Nodes (22): BATT_CAPACITY parameter / Capacity selection, Battery Panel (BATTERY %, USED Ah), Bottom Row (SYSID, update rate, No data timer, Pack reset), Color Legend (green normal, yellow attention, red act now, gray stale), Extra Load setting, Failure State Examples (GPS interference, GPS glitch, GPS lost, link lost), Flight Panel (Altitude, Ground Speed, Vertical Speed, Distance), GPS Accuracy Row (position/speed error, GLITCH, GPS BAD, JUMP) (+14 more)

### Community 34 - "Window Menu Choices"
Cohesion: 0.13
Nodes (7): WindowMenu, Built, CapacityItems, ExtraLoadItems, Shared, Strip, Target

### Community 35 - "Hostile Param Fakes"
Cohesion: 0.11
Nodes (16): HostileParam, Name, Value, HostileParamList, this[], HostileState, armed, battery_usedmah (+8 more)

### Community 36 - "Renderer Static Cache"
Cohesion: 0.13
Nodes (9): StaticKey, Dpi, H, Hover, Link, ModeTone, Pinned, Title (+1 more)

### Community 37 - "log4net Shim"
Cohesion: 0.19
Nodes (4): log4net, ILog, LogImpl, LogManager

### Community 38 - "Manual ETA & Closing Speed"
Cohesion: 0.23
Nodes (5): ManualEtaTracker, Seconds, ClosingSpeed, Mps, ManualEtaTrackerTests

### Community 39 - "Vehicle Capacity Lookup"
Cohesion: 0.17
Nodes (9): CapacityResult, Failed, Problem, Value, Vehicle, VehicleParams, CapacityMah, Count (+1 more)

### Community 40 - "Countdown Smoother"
Cohesion: 0.27
Nodes (3): CountdownSmoother, Value, CountdownSmootherTests

### Community 41 - "Hit Zones"
Cohesion: 0.12
Nodes (15): HitZone, Bottom, BottomLeft, BottomRight, Caption, Client, CloseButton, Left (+7 more)

### Community 42 - "Async Log"
Cohesion: 0.23
Nodes (3): Log, Dropped, Synchronous

### Community 43 - "Core Feature Docs"
Cohesion: 0.17
Nodes (16): BATT_CAPACITY parameter / Capacity presets, Countdown, Endurance, GPS health (GLITCH / GPS BAD / JUMP), GpsHealth, Manual ETA, PerfMonitor / Invalidation, src/QuickData.Core (+8 more)

### Community 45 - "Field IDs"
Cohesion: 0.12
Nodes (15): FieldId, Altitude, BatteryVoltage, Current, DistanceToHome, GpsFix, GpsHealth, GroundSpeed (+7 more)

### Community 46 - "Hostile CurrentState Variant"
Cohesion: 0.13
Nodes (14): CurrentStateVariant, battery_voltage, DistToHome, groundspeed, lat, lng, mode, HostileMessages (+6 more)

### Community 47 - "Log Concurrency Tests"
Cohesion: 0.21
Nodes (3): LogTests, SlowListener, StuckListener

### Community 48 - "Plugin Architecture Docs"
Cohesion: 0.16
Nodes (11): FileSettingsStore, Log (late-bound log4net), src/QuickData.Plugin, QuickDataForm, QuickDataOptions, settings.ini (plugin's own settings file), Side-by-side Preview edition (QuickDataPlugin.Preview.dll), WindowMenu (+3 more)

### Community 49 - "Panel States Diagram"
Cohesion: 0.20
Nodes (14): states.png - QuickData panel state gallery, Battery % tile (bar, used Ah / Wh), Flight metrics tile (altitude, ground speed, vertical speed, distance), Flight mode badge (color per mode: Auto/RTL/AltHold), GPS fix status and accuracy (3D, ±m, ±m/s), Link footer (SYSID, update rate Hz, stale-data notice), Power tile (battery voltage, current), QuickData Telemetry Panel (vertical widget) (+6 more)

### Community 50 - "Perf Monitor"
Cohesion: 0.37
Nodes (4): PerfMonitor, FirstReport, Interval, PerfMonitorTests

### Community 51 - "Plugin Entry Point"
Cohesion: 0.22
Nodes (6): ITelemetrySource, QuickDataPlugin, Author, Name, UnavailableSource, Version

### Community 52 - "Tone Colours"
Cohesion: 0.19
Nodes (9): Tone, Accent, Critical, Good, Inactive, Info, Normal, Warning (+1 more)

### Community 54 - "Extra Load Counter"
Cohesion: 0.35
Nodes (4): ExtraLoadCounter, Amps, Mah, ExtraLoadCounterTests

### Community 56 - "Last Data Hold"
Cohesion: 0.44
Nodes (3): LastDataHold, Last, LastDataHoldTests

### Community 57 - "Range Estimator"
Cohesion: 0.29
Nodes (4): RangeEstimator, FlightKm, Km, WhPerKm

### Community 61 - "Current Limit Docs"
Cohesion: 0.24
Nodes (9): BatteryLimits, EscCurrent, Extra load (QuickData_ExtraLoadW), Link states (green/yellow/red dot), TelemetryPresenter, TelemetryPresenter.CombinedCurrent / EscCurrentTotal, CurrentLimitWatch, ExtraLoadCounter (+1 more)

### Community 62 - "Build & Release Docs"
Cohesion: 0.22
Nodes (8): Changelog 2.5.x, build-offline.sh script, step(), NUnit shim, Release checklist, QD_VERSION placeholder, Automated test suite (824 tests: 612 core, 212 plugin), display.sh script

### Community 64 - "Read-only Guarantee & E2E"
Cohesion: 0.25
Nodes (7): tools/audit-mp-api.sh (read-only audit), tools/e2e/run.sh (end-to-end check), Open at start (Loaded(), like MissionMap), QuickDataPlugin, IDENT_ALLOW (audit allowlist), End-to-end check (fake Mission Planner 1.3.83 and current), Read-only audit verified by planted violations

### Community 67 - "README & Guide Pages"
Cohesion: 0.36
Nodes (8): QuickData Plugin (floating telemetry window), Russian user guide (one PNG), Battery capacity warning (128000 / 120000 mAh in winter), Quick Data Russian guide page, QuickData README (source copy), .NET analyzers latest-all, warnings as errors, Mutation checks, Testing (TESTING.md)

### Community 71 - "MP Settings Stub"
Cohesion: 0.33
Nodes (4): MissionPlanner.Utilities, Settings, Instance, this[]

### Community 72 - "Pack Swap Detection Docs"
Cohesion: 0.40
Nodes (6): BatteryPackTracker, Hot-swapped pack detection / New pack, Mission Planner, ReflectionTelemetrySource, BatteryPackTracker.IsKnownCount / zero-count manual reset, Manual SITL checklist

### Community 73 - "Throwing State Fakes"
Cohesion: 0.33
Nodes (6): CurrentStateThrows, alt, MAVStateThrows, compid, lastvalidpacket, sysid

### Community 77 - "E2E Run Script"
Cohesion: 0.50
Nodes (4): LANG, LC_ALL, run_shape(), run.sh script

### Community 79 - "Side-by-side Script"
Cohesion: 0.50
Nodes (3): LANG, LC_ALL, side_by_side.sh script

## Knowledge Gaps
- **452 isolated node(s):** `BaudRate`, `IsOpen`, `PortName`, `Microsoft.NET.Sdk`, `Microsoft.NET.Sdk` (+447 more)
  These have ≤1 connection - possible missing edges or undocumented components. (Counts symbols only; 538 node(s) total have ≤1 connection when file, concept and rationale nodes are included.)
- **22 thin communities (<3 nodes) omitted from report** — run `graphify query` to explore isolated nodes.

## Suggested Questions
_Questions this graph is uniquely positioned to answer:_

- **Why does `QuickDataForm` connect `QuickDataForm Window Core` to `QuickDataForm UI Tests`, `GDI Drawing Primitives`, `Window Layout Metrics`, `Battery Pack Tracker`, `Test Fakes Namespace`, `PixelRect & Placement`, `Telemetry Presenter Formatting`, `Options & Thresholds`, `Plugin Namespace & Link State`, `MP Plugin Base Class`, `Fake Mission Planner Host`, `Fault & Current-Limit Tracking`, `Moving Average & Flight Current`, `ViewState Model`, `GPS Health Monitor`, `Window Menu Choices`, `log4net Shim`, `Manual ETA & Closing Speed`, `Countdown Smoother`, `Hit Zones`, `Async Log`, `Settings Store Interface`, `Perf Monitor`, `Plugin Entry Point`, `Mouse & Hit Testing`, `Extra Load Counter`, `Last Data Hold`, `Range Estimator`, `Presenter Build Pipeline`, `Form Closing & Pinning`, `Accuracy Hold`, `WndProc & Menu Messages`, `ESC Current Total`, `Menu Preparation`?**
  _High betweenness centrality (0.134) - this node is a cross-community bridge._
- **Are the 24 inferred relationships involving `QuickDataForm` (e.g. with `QuickDataPlugin.ShowWindow()` and `ExtraLoadAndSensorLimitTests.NewForm()`) actually correct?**
  _`QuickDataForm` has 24 INFERRED edges - model-reasoned connections that need verification._
- **What connects `BaudRate`, `IsOpen`, `PortName` to the rest of the system?**
  _452 weakly-connected nodes found - possible documentation gaps or missing edges._
- **Should `QuickDataForm UI Tests` be split into smaller, more focused modules?**
  _Cohesion score 0.06320482559664306 - nodes in this community are weakly interconnected._
- **Why does `QuickDataRenderer` connect `GDI Drawing Primitives` to `QuickDataForm UI Tests`, `Renderer Tests`, `Comms Serial Stubs`, `Plugin Namespace & Link State`, `Bar Math`, `QuickDataForm Window Core`, `ViewState Model`, `Renderer Static Cache`, `Vehicle Capacity Lookup`, `Field IDs`?**
  _High betweenness centrality (0.076) - this node is a cross-community bridge._
- **Are the 52 inferred relationships involving `WindowLayout` (e.g. with `CurrentLayout` and `GpsHealthWindowTests.HealthLine_IsGreyWhenNotLive_AndRepaintsWhenItChanges()`) actually correct?**
  _`WindowLayout` has 52 INFERRED edges - model-reasoned connections that need verification._
- **Should `Endurance & Unit Tests` be split into smaller, more focused modules?**
  _Cohesion score 0.07000686341798215 - nodes in this community are weakly interconnected._