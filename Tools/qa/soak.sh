#!/usr/bin/env bash
# Длинный заезд в настоящем времени и сводка по памяти. Использование: soak.sh <папка> [минуты] [ключи игры]
set -uo pipefail
Q=$(cd "$(dirname "$0")" && pwd); D=$(realpath -m "$1"); M=${2:-30}; shift; shift || true; S=$((M * 60 + 15))
REAL=1 T=$((S * 2)) "$Q/play.sh" "$D" "3:play;$S:state;$((S + 1)):exit" -pilot=125 -loop -size=240x108 -quality=Low -diag="$D/diag.csv" "$@"; code=$?
rm -f "$D/sound.wav"; python3 "$Q/soak_report.py" "$D/diag.csv" "$D/run.log" | tee "$D/soak.md"; exit $code
