#!/usr/bin/env bash
# Runs the C# compiler only when its inputs changed; otherwise copies the cached output.
# Usage: tools/cached-csc.sh <csc args...>   (exactly one -out:<file>)
# The key is the compiler, every argument, and the content of every file named in the
# arguments (sources and -r: references), so a temp-folder path never defeats the cache.
# Cache: ${QUICKDATA_CACHE:-$HOME/.cache/quickdata}/csc (delete it to force a rebuild).
set -euo pipefail
CSC=$(ls /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll | head -1)
cache="${QUICKDATA_CACHE:-$HOME/.cache/quickdata}/csc"
mkdir -p "$cache"
out=""
{
  echo "$CSC"
  for a in "$@"; do
    case "$a" in
      -out:*) out="${a#-out:}"; echo "-out:$(basename "$out")" ;;
      -r:*) f="${a#-r:}"; if [ -f "$f" ]; then echo "-r:$(sha256sum < "$f")"; else echo "$a"; fi ;;
      *) if [ -f "$a" ]; then echo "src:$(sha256sum < "$a")"; else echo "$a"; fi ;;
    esac
  done
} > "$cache/.key.$$"
key=$(sha256sum < "$cache/.key.$$" | cut -c1-40); rm -f "$cache/.key.$$"
[ -n "$out" ] || { echo "cached-csc: no -out:" >&2; exit 2; }
if [ -f "$cache/$key" ]; then cp "$cache/$key" "$out"; exit 0; fi
dotnet "$CSC" "$@"
cp "$out" "$cache/$key.tmp.$$" && mv "$cache/$key.tmp.$$" "$cache/$key"
