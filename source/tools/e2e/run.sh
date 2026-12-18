#!/usr/bin/env bash
# End-to-end check of the compiled plugin against fake Mission Planner builds of two shapes:
#   tag    = 1.3.83 release (int sysidcurrent, byte sysid)
#   master = current builds (uint sysidcurrent, uint sysid)
# Loads the real DLL, clicks its map-menu item, lets the window poll at 10 Hz, then checks
# the values shown and that nothing in Mission Planner was touched.
set -euo pipefail
export LANG=C.UTF-8 LC_ALL=C.UTF-8 # the vertical-speed arrow must survive console output
HERE="$(cd "$(dirname "$0")" && pwd)"
DLL=$(realpath "${1:-$HERE/../../src/QuickData.Plugin/bin/Release/net472/QuickDataPlugin.dll}") # before cd: relative paths work
cd "$HERE"
EDITION="${2:-normal}"   # "preview" for the side-by-side build (QuickDataPlugin.Preview.dll)
if [ "$EDITION" == preview ]; then export QD_MENU="Quick Data window (new)" QD_TITLE="Quick Data · new" QD_SETTINGS="settings-new.ini"; TAG="QuickData(new)"; else TAG="QuickData"; fi
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
QD_CSC="$PWD/../cached-csc.sh" # every script has cd-ed into its own folder by now
source "$PWD/../display.sh"
R=/usr/lib/mono/4.7.2-api
REFS="-nostdlib -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Drawing.dll"
# The two Mission Planner shapes run at the same time (each mostly waits on the window's timer).
run_shape() {
  local shape=$1 out; out=$(mktemp -d)
  local D=""; [ "$shape" == master ] && D="-define:MASTER"
  "$QD_CSC" -nologo -t:library $D -out:"$out/MissionPlanner.dll" $REFS fake_mp.cs >/dev/null
  "$QD_CSC" -nologo -t:library -out:"$out/log4net.dll" $REFS fake_log4net.cs >/dev/null
  "$QD_CSC" -nologo -out:"$out/harness.exe" $REFS -r:"$out/MissionPlanner.dll" -r:"$out/log4net.dll" harness.cs >/dev/null
  cp "$DLL" "$out/QuickDataPlugin.dll"
  local result; result=$(cd "$out" && HOME="$out" timeout 60 $XRUN mono harness.exe 2>&1 || true)
  # Rarely (about 1 run in 50) Mono's Windows Forms fails to start against the shared test display
  # before the plugin is even loaded (no "Loaded=" line). That is the test machine, not the plugin:
  # retry that case once. Anything after the plugin loaded is never retried.
  if ! grep -q "Loaded=" <<< "$result"; then
    echo "note ($shape): harness did not start, retrying once: $(tail -c 300 <<< "$result" | tr '\n' ' ')" >&2
    result=$(cd "$out" && HOME="$out" timeout 60 $XRUN mono harness.exe 2>&1 || true)
  fi
  printf '%s\n' "$result"
  rm -rf "$out"
}
results=$(mktemp -d)
pids=""
for shape in tag master; do run_shape $shape > "$results/$shape" & pids="$pids $!"; done
wait $pids # only the two runs: a bare wait would also wait for the display server
fail=0
for shape in tag master; do
  result=$(cat "$results/$shape"); shapefail=0
  for expect in "Loaded=True" "Link=Ok" "Altitude: 42.66 m [Normal]" "Ground speed: 8.44 m/s [Normal]" "Vertical speed: ↑ 1.50 m/s [Normal]" \
                "Distance: 326.40 m [Normal]" "Batt: 48.60 V [Warning]" "Current: 380.00 A [" "Mode: Loiter  [Warning]" \
                "Used: 64.0 / 12.34" "Remaining: 80.71 % [Good]" \
                "Time left: --  [Inactive]" "Manual ETA: --  [Inactive]" "GPS: 3D  [Good]" \
                "  GPS health: ±1.20 m ±0.20 m/s [Normal]" "after glitch: GPS health: GLITCH ±1.20 m [Critical]" "sensor gps getter reads=0" \
                "Owner=none  setters=0  MAV/BaseStream reads=0  MAVlist indexer=0  list size 2->2  verticalspeed reads=0  param writes=0  param lookups<=2:True" \
                "INFO $TAG: loaded" "window closed after Exit: True" "lifecycle ok=True unhandled=0 windows=0" "open at start ok=True" "mission planner exit ok=True"; do
    if ! grep -qF -- "$expect" <<< "$result"; then echo "E2E FAIL ($shape): missing '$expect'"; fail=1; shapefail=1; fi
  done
  if [ $shapefail == 1 ]; then echo "---- $shape output:"; head -c 3000 <<< "$result"; echo; grep -E "mp-style|EXCEPTION" <<< "$result"; fi
done
rm -rf "$results"
[ $fail -eq 0 ] && echo "E2E passed: tag and master Mission Planner shapes read correctly; nothing in Mission Planner touched." || exit 1
