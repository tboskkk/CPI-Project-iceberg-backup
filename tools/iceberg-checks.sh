#!/usr/bin/env bash
# Runs a headless editor check class: tools/iceberg-checks.sh <ClassName>
# Unity exits 0 even when scripts fail to compile (and -executeMethod never runs),
# so a run passes only if the log says "CHECKS DONE failures=0".
# Close the Unity editor on this project first (project lock).
set -u
[ $# -eq 1 ] || { echo "usage: $0 <CheckClassName>" >&2; exit 2; }
root="$(cd "$(dirname "$0")/.." && pwd)"
unity="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity}"
log="$root/CPI-Check-$1.log"
rm -f "$log"
"$unity" -batchmode -nographics -projectPath "$root/CPI Project" -executeMethod "$1.Run" -logFile "$log"
code=$?
grep -E "CHECK FAILED:|error CS[0-9]+" "$log" | sort -u
if [ $code -eq 0 ] && grep -q "CHECKS DONE failures=0" "$log"; then
  echo "PASS: $1 ($(grep -c 'CHECK OK:' "$log") checks)"
  exit 0
fi
echo "FAIL: $1 (unity exit $code; see $log)"
exit 1
