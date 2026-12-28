#!/usr/bin/env bash
# Двадцать заездов подряд, каждый кончается аварией. Использование: restarts.sh <папка> [сколько]
set -uo pipefail
Q=$(cd "$(dirname "$0")" && pwd); D=$(realpath -m "$1"); N=${2:-20}; S=$((N * 26 + 20))
REAL=1 T=$((S * 2)) "$Q/play.sh" "$D" "3:play;$S:state;$((S + 1)):exit" -pilot=140 -pilotmode=crash -loop -size=240x108 -quality=Low -diag="$D/diag.csv"; code=$?
rm -f "$D/sound.wav"; python3 "$Q/soak_report.py" "$D/diag.csv" "$D/run.log" | tee "$D/restarts.md"; exit $code
