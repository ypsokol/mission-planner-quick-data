#!/usr/bin/env bash
# Usage: tools/perf/run.sh [path/to/QuickDataPlugin.dll] [seconds]
set -euo pipefail
cd "$(dirname "$0")"
DLL="${1:-../../src/QuickData.Plugin/bin/Release/net472/QuickDataPlugin.dll}"; SECS="${2:-10}"
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1); R=/usr/lib/mono/4.7.2-api
QD_CSC="$PWD/../cached-csc.sh" # every script has cd-ed into its own folder by now
source "$PWD/../display.sh"
REFS="-nostdlib -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Windows.Forms.dll -r:$R/System.Drawing.dll"
out=$(mktemp -d)
"$QD_CSC" -nologo -t:library -define:MASTER -out:"$out/MissionPlanner.dll" $REFS ../e2e/fake_mp.cs >/dev/null
"$QD_CSC" -nologo -t:library -out:"$out/log4net.dll" $REFS ../e2e/fake_log4net.cs >/dev/null
"$QD_CSC" -nologo -langversion:latest -out:"$out/bench.exe" $REFS -r:"$out/MissionPlanner.dll" bench.cs >/dev/null
cp "$DLL" "$out/QuickDataPlugin.dll"
"$QD_CSC" -nologo -t:library -out:"$out/log4net.dll" $REFS ../e2e/fake_log4net.cs >/dev/null
(cd "$out" && HOME="$out" $XRUN mono bench.exe "$SECS" 2>&1 | grep -vE "locale|Gtk")
rm -rf "$out"
