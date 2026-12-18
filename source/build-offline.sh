#!/usr/bin/env bash
# Offline build (Linux/Mono, no NuGet): builds against Mono's .NET 4.7.2 reference
# assemblies and runs the unit tests with the bundled NUnit-compatible shim.
# On Windows just open QuickData.sln in Visual Studio, or run `dotnet test`.
#
#   ./build-offline.sh           full release gate: every test incl. the long soak/stress ones
#   ./build-offline.sh --quick   development loop: skips the tests marked [Category("Long")]
#                                (24 h soak, resize storm, 300 open/close, big fuzz runs);
#                                builds, audits, end-to-end and side-by-side checks still run
set -euo pipefail
cd "$(dirname "$0")"
QUICK=0; [ "${1:-}" == "--quick" ] && QUICK=1
[ $QUICK -eq 1 ] && export QUICKDATA_SKIP_CATEGORY=Long
mkdir -p /tmp/emptyfeed
P="-c Release --nologo -v q --source /tmp/emptyfeed -p:FrameworkPathOverride=/usr/lib/mono/4.7.2-api -p:AutomaticallyUseReferenceAssemblyPackages=false"
T0=$(date +%s); STEPS=""

# One virtual display for every GUI step (end-to-end runs and plugin tests), started once.
source tools/display.sh
step() { local s=$(date +%s); "$@"; STEPS+=$(printf "\n  %4ss  %s" $(( $(date +%s) - s )) "$1 ${2:-}" | cut -c1-80); }

NORMAL=src/QuickData.Plugin/bin/Release/net472/QuickDataPlugin.dll
PREVIEW=src/QuickData.Plugin/bin/Preview/Release/net472/QuickDataPlugin.Preview.dll

step dotnet build tests/QuickData.Tests/QuickData.Tests.csproj $P -p:UseNUnitShim=true
step mono tests/QuickData.Tests/bin/Release/net472/QuickData.Tests.exe
step dotnet build src/QuickData.Plugin/QuickData.Plugin.csproj $P -p:UseRefStubs=true
step tools/audit-mp-api.sh "$NORMAL"
step tools/e2e/run.sh
# Side-by-side edition (QuickDataPlugin.Preview.dll): same source, only names differ, so the
# analyzers that already passed on the normal build are not run again (set in the csproj).
# Own obj/bin folders, so neither edition forces the other to recompile.
step dotnet build src/QuickData.Plugin/QuickData.Plugin.csproj $P -p:UseRefStubs=true -p:QuickDataEdition=Preview
step tools/audit-mp-api.sh "$PREVIEW"
step tools/e2e/run.sh "$PREVIEW" preview
step tools/e2e/side_by_side.sh "$NORMAL" "$PREVIEW"
step dotnet build tests/QuickData.Plugin.Tests/QuickData.Plugin.Tests.csproj $P -p:UseNUnitShim=true -p:UseRefStubs=true
step env DISPLAY="$QD_SHARED_DISPLAY" mono tests/QuickData.Plugin.Tests/bin/Release/net472/QuickData.Plugin.Tests.exe
echo "Build time: $(( $(date +%s) - T0 )) s$([ $QUICK -eq 1 ] && echo ' (quick: long tests skipped)')$STEPS"
