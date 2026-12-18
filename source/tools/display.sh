# Sourced by the GUI scripts. Gives them one virtual X display: the caller's (QD_SHARED_DISPLAY,
# set by build-offline.sh) or one started here and stopped on exit. One display started once,
# instead of `xvfb-run -a` per run, which races when two runs pick a display number together.
if [ -z "${QD_SHARED_DISPLAY:-}" ]; then
  for _n in $(seq 90 199); do
    if [ ! -e "/tmp/.X$_n-lock" ] && [ ! -e "/tmp/.X11-unix/X$_n" ]; then
      Xvfb ":$_n" -screen 0 1920x1080x24 -nolisten tcp >/dev/null 2>&1 &
      _QD_XPID=$!
      trap 'kill $_QD_XPID 2>/dev/null || true' EXIT
      for _ in $(seq 1 50); do [ -e "/tmp/.X11-unix/X$_n" ] && break; sleep 0.1; done
      if kill -0 $_QD_XPID 2>/dev/null; then export QD_SHARED_DISPLAY=":$_n"; break; fi
    fi
  done
fi
[ -n "${QD_SHARED_DISPLAY:-}" ] || { echo "no X display could be started" >&2; exit 1; }
XRUN="env DISPLAY=$QD_SHARED_DISPLAY"
