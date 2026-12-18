#!/usr/bin/env bash
# Usage: tools/e2e/side_by_side.sh QuickDataPlugin.dll QuickDataPlugin.Preview.dll
set -euo pipefail
export LANG=C.UTF-8 LC_ALL=C.UTF-8
N=$(realpath "$1"); PV=$(realpath "$2")
cd "$(dirname "$0")"
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
QD_CSC="$PWD/../cached-csc.sh" # every script has cd-ed into its own folder by now
source "$PWD/../display.sh"
R=/usr/lib/mono/4.7.2-api
REFS="-nostdlib -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Drawing.dll"
out=$(mktemp -d)
"$QD_CSC" -nologo -t:library -define:MASTER -out:"$out/MissionPlanner.dll" $REFS fake_mp.cs >/dev/null
"$QD_CSC" -nologo -t:library -out:"$out/log4net.dll" $REFS fake_log4net.cs >/dev/null
"$QD_CSC" -nologo -out:"$out/sbs.exe" $REFS -r:"$out/MissionPlanner.dll" side_by_side.cs >/dev/null
cp "$N" "$out/QuickDataPlugin.dll"; cp "$PV" "$out/QuickDataPlugin.Preview.dll"
result=$(cd "$out" && HOME="$out" XDG_DATA_HOME="$out/data" timeout 60 $XRUN mono sbs.exe 2>&1 || true)
fail=0
for expect in "plugin: Quick Data 2.5.22" "plugin: Quick Data (new) 2.5.22" "menu: Quick Data window | Quick Data window (new)" \
              "windows: Quick Data | Quick Data · new" "Quick Data link=Ok Altitude: 42.66 m" "Quick Data · new link=Ok Altitude: 42.66 m" \
              "settings files: settings-new.ini settings.ini" "setters=0 list size=1 windows left=0"; do
  if ! grep -qF -- "$expect" <<< "$result"; then echo "SIDE-BY-SIDE FAIL: missing '$expect'"; fail=1; fi
done
rm -rf "$out"
[ $fail -eq 0 ] && echo "Side-by-side passed: both builds load together, each with its own menu entry, window and settings file." || { echo "$result"; exit 1; }
