#!/usr/bin/env bash
# Builds the Russian user guide image (QuickData-<version>-RU.png) from this folder's page and a
# fresh window render (the plugin tests write state previews to QUICKDATA_PREVIEW_DIR).
# Needs: a built tests/QuickData.Plugin.Tests (./build-offline.sh), mono, xvfb, python3 with
# playwright, and Chrome ($CHROME). Usage: docs/guide-ru/build.sh [output folder, default: here]
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="$(cd "$here/../.." && pwd)"
out="$(realpath "${1:-$here}")"
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props" | head -1)"
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT

QUICKDATA_SKIP_CATEGORY=Long QUICKDATA_PREVIEW_DIR="$work" \
  xvfb-run -a mono "$root/tests/QuickData.Plugin.Tests/bin/Release/net472/QuickData.Plugin.Tests.exe" >/dev/null
for img in $(grep -o 'src="[^"]*\.png"' "$here/index.html" | sed 's/src="//;s/"//' | sort -u); do
  cp "$work/$img" "$work/page-$img" 2>/dev/null || { echo "missing render: $img" >&2; exit 1; }
done
sed "s/QD_VERSION/$version/g; s/src=\"\([^\"]*\.png\)\"/src=\"page-\1\"/g" "$here/index.html" > "$work/index.html"
python3 "$here/render.py" "$work/index.html" "$out/QuickData-$version-RU.png"
echo "$out/QuickData-$version-RU.png"
