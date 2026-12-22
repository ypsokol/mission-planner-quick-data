#!/usr/bin/env bash
# Audits the compiled plugin so it stays strictly read-only towards Mission Planner.
# Fails if the DLL references any Mission Planner member outside the allowlist, any
# input hook / message filter, any native (P/Invoke) import other than the see-through background's
# six window-drawing calls (user32 and gdi32 only), or anything that sends to the vehicle or saves config.xml. Requires `monodis` (mono-utils). On Windows, point MONODIS
# at monodis.exe from Mono for Windows (an administrative extract of its MSI is enough):
#   MONODIS=/c/path/Mono/bin/monodis.exe tools/audit-mp-api.sh
set -euo pipefail
DLL="${1:-src/QuickData.Plugin/bin/Release/net472/QuickDataPlugin.dll}"
MONODIS_BIN="${MONODIS:-monodis}"
command -v "$MONODIS_BIN" >/dev/null || { echo "AUDIT FAIL: $MONODIS_BIN not found (install mono-utils or set MONODIS)"; exit 1; }
[ -f "$DLL" ] || { echo "AUDIT FAIL: $DLL not found (build first)"; exit 1; }
# Windows monodis ends lines with CR LF; the patterns below expect LF.
monodis() { "$MONODIS_BIN" "$@" | tr -d '\r'; }

ALLOW=(
  # plugin plumbing (the only compile-time Mission Planner references)
  "MissionPlanner.Plugin.Plugin..ctor"
  "MissionPlanner.Plugin.Plugin.get_Host"
  "MissionPlanner.Plugin.Plugin.get_Version"
  "MissionPlanner.Plugin.PluginHost.get_FDMenuMap"
)

# Vehicle data is read by name (version tolerant). Reflection is limited to reading fields
# and property getters; no SetValue, no method invocation, no member/method lookup by name
# other than GetProperty/GetField. Delegate.CreateDelegate binds Mission Planner's log4net.
REFLECTION_ALLOW=(
  "System.Delegate.CreateDelegate"
  "System.Reflection.Assembly.GetName"
  "System.Reflection.Assembly.GetType"
  "System.Reflection.AssemblyName.get_Version"
  "System.Reflection.FieldInfo.GetValue"
  "System.Reflection.FieldInfo.op_Inequality"
  "System.Reflection.MemberInfo.get_Name"
  "System.Reflection.MethodInfo.op_Inequality"
  "System.Reflection.PropertyInfo.GetGetMethod"
  "System.Reflection.PropertyInfo.GetIndexParameters"
  "System.Reflection.PropertyInfo.GetValue"
  "System.Reflection.PropertyInfo.op_Inequality"
  "System.Runtime.InteropServices.Marshal.Copy"
  "System.Type.GetField"
  "System.Type.GetProperty"
  "System.Type.GetType"
  "System.Type.GetTypeFromHandle"
  "System.Type.get_Assembly"
  "System.Type.get_BaseType"
  "System.Type.op_Inequality"
  "System.Type.op_Equality"
)

# Every identifier-like string literal in the DLL. ("verticalspeed" is deliberately absent:
# its getter writes to Mission Planner's backing field.) Any new name (for example a Mission
# Planner method name) must be reviewed and added here deliberately.
IDENT_ALLOW="Range QuickData_BackgroundOpacityPct QuickData_RoundedCorners shape km capacity QuickData_OpenAtStart QuickData_CapacityAh QuickData_Cells QuickData_Profile QuickData_Profiles QuickData_InterfaceSizePct QuickData_PackExtraMah QuickData_ExtraLoadW esc1_curr esc2_curr esc3_curr esc4_curr esc5_curr esc6_curr esc7_curr esc8_curr esc9_curr esc10_curr esc11_curr esc12_curr esc13_curr esc14_curr esc15_curr esc16_curr A Ag0 last DGPS GPS QuickData_MarginCriticalMin QuickData_MarginWarnMin gpsstatus p values closing paint pin placement read refresh Ah BATT_CAPACITY Item QuickData_PackBaselineMah QuickData_PackRestV QuickData_RemainCriticalPct QuickData_RemainWarnPct Remaining Used Value armed battery_usedmah param timestampFrequency alt Altitude AUTO Batt battery_voltage climbrate compid compidcurrent comPort Connected cs
culture Current current Distance DistToHome Error F false faultThreshold g GetLogger
groundspeed Info lastvalidpacket lat layout lng logEvery LOITER ALTHOLD ALT_HOLD GUIDED STABILIZE m mainType MAVlist
MissionPlanner.MainV2 Mode mode multiplieralt multiplierdist multiplierspeed options path
QuickData QuickData_BattCriticalV QuickData_BattWarnV QuickData_Bounds
QuickData_CurrentAvgSeconds QuickData_CurrentCriticalA QuickData_CurrentWarnA
QuickData_RefreshHz QuickData_SettingsVersion QuickData_StaleSeconds QuickData_TopMost R RTL s
settings.ini source Speed state store sysid sysidcurrent true V Warn window workAreas GLITCH glitch prearm QuickData_GpsAccWarnM QuickData_GpsAccCriticalM QuickData_GpsSpeedAccWarnMps QuickData_GpsSpeedAccCriticalMps QuickData_GroundSpeedWarningMps QuickData_GroundSpeedCriticalMps gpsh_acc gpsvel_acc sensors_health sensors_enabled sensors_present seen messages menu snapshot sameColour QuickData_Theme Theme theme Improved Graphite Ocean
Battery Cancel Capacity Default Delete Name New Off Profile profile Save Series series S yellow red form next present"

fail=0
refs=$(monodis --memberref "$DLL" 2>/dev/null | sed -n 's/.*Resolved: \[\(MissionPlanner[^]]*\|Interfaces\|MAVLink\)\]\(.*\)$/\2/p' | sort -u)
used=0
while IFS= read -r r; do
  [ -z "$r" ] && continue
  used=$((used+1))
  ok=0
  for a in "${ALLOW[@]}"; do [ "$r" == "$a" ] && ok=1 && break; done
  if [ $ok -eq 0 ]; then echo "AUDIT FAIL: Mission Planner member not on read-only allowlist: $r"; fail=1; fi
done <<< "$refs"

all=$(monodis --memberref "$DLL" 2>/dev/null)
for bad in "AddMessageFilter" "RemoveMessageFilter" "SetWindowsHookEx" "RegisterHotKey" "ProcessCmdKeyCallback" \
           "MissionPlanner.Utilities.Settings" "sendPacket" "setParam" "doCommand" "setMode" "doARM" "set_rcoverridech" \
           "Joystick" "BaseStream" "get_IsOpen" "get_connected" "MAVLinkInterface.get_MAV" "set_loopratehz"; do
  if grep -q "$bad" <<< "$all"; then echo "AUDIT FAIL: forbidden API referenced: $bad"; fail=1; fi
done

# Event subscriptions: only on the plugin's own windows, timer and menu items. The three control events
# (Click, TextChanged, SelectedIndexChanged) are for the fields of its battery settings window.
EVENTS_ALLOW=(
  "System.Windows.Forms.Form.add_FormClosed"
  "System.Windows.Forms.Control.add_Click"
  "System.Windows.Forms.Control.add_TextChanged"
  "System.Windows.Forms.ComboBox.add_SelectedIndexChanged"
  "System.Windows.Forms.Timer.add_Tick"
  "System.Windows.Forms.ToolStripItem.add_Click"
  "System.Windows.Forms.ToolStripItem.remove_Click"
)
events=$(sed -n 's/.*Resolved: \[[^]]*\]\(.*\.\(add\|remove\)_[A-Za-z]*\)$/\1/p' <<< "$all" | sort -u)
while IFS= read -r ev; do
  [ -z "$ev" ] && continue
  ok=0
  for a in "${EVENTS_ALLOW[@]}"; do [ "$ev" == "$a" ] && ok=1 && break; done
  if [ $ok -eq 0 ]; then echo "AUDIT FAIL: event subscription not allowed: $ev"; fail=1; fi
done <<< "$events"

# Window ownership (Show/ShowDialog with an owner, Owner property, AddOwnedForm) couples
# z-order with Mission Planner's window; editing the map menu beyond one Add is not allowed.
if grep -q "IWin32Window" <<< "$all"; then echo "AUDIT FAIL: window shown with an owner (IWin32Window)"; fail=1; fi
for bad in "Form.set_Owner" "Form.AddOwnedForm" "PluginHost.get_MainForm" "MainV2.instance" \
           "ToolStripItemCollection.Remove" "ToolStripItemCollection.Insert" "ToolStripItemCollection.Clear" \
           "ToolStripItemCollection.AddRange"; do
  if grep -q "$bad" <<< "$all"; then echo "AUDIT FAIL: forbidden API referenced: $bad"; fail=1; fi
done

refl=$(grep -oE "System\.(Reflection\.[A-Za-z]+|Type|Delegate|Activator|Runtime\.InteropServices\.[A-Za-z]+)\.[A-Za-z_]+" <<< "$all" | sort -u)
while IFS= read -r r; do
  [ -z "$r" ] && continue
  ok=0
  for a in "${REFLECTION_ALLOW[@]}"; do [ "$r" == "$a" ] && ok=1 && break; done
  if [ $ok -eq 0 ]; then echo "AUDIT FAIL: reflection/interop API not allowed: $r"; fail=1; fi
done <<< "$refl"

idents=$(monodis --userstrings "$DLL" 2>/dev/null | sed -n 's/^[0-9a-f]*: "\(.*\)"$/\1/p' | grep -E '^[A-Za-z_][A-Za-z0-9_.]*$' | sort -u)
while IFS= read -r w; do
  [ -z "$w" ] && continue
  if ! grep -qxF -- "$w" <<< "$(tr ' ' '\n' <<< "$IDENT_ALLOW")"; then
    echo "AUDIT FAIL: unreviewed identifier string in DLL: $w"; fail=1
  fi
done <<< "$idents"

# Native imports: only the see-through background's calls, from user32 and gdi32 (owner-approved exception,
# 2026-12-20): UpdateLayeredWindow, CreateCompatibleDC, CreateDIBSection, SelectObject, DeleteObject, DeleteDC.
# They draw this plugin's own window only. Any other library, or more than six imports, fails.
mods=$(monodis --moduleref "$DLL" 2>/dev/null | sed -n 's/^[0-9]*: *//p' | tr 'A-Z' 'a-z' | sed 's/\.dll$//' | sort -u)
while IFS= read -r m; do
  [ -z "$m" ] && continue
  if [ "$m" != "user32" ] && [ "$m" != "gdi32" ]; then echo "AUDIT FAIL: native (P/Invoke) library not allowed: $m"; fail=1; fi
done <<< "$mods"
imports=$(monodis "$DLL" 2>/dev/null | grep -c "pinvokeimpl" || true)
if [ "$imports" -gt 6 ]; then echo "AUDIT FAIL: $imports native (P/Invoke) imports; only the six window-drawing calls are allowed"; fail=1; fi

if [ $fail -ne 0 ]; then exit 1; fi
echo "API audit passed: $used compile-time Mission Planner members (plugin plumbing); reflection limited to field/getter reads; all name strings reviewed; no hooks, P/Invoke only for the see-through background (user32/gdi32, six calls), no sends, no Mission Planner settings, no link-object access, no event subscriptions on Mission Planner objects, no window ownership."
