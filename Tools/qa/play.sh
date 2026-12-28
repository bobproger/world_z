#!/usr/bin/env bash
# Запускает собранную игру под Linux по сценарию и печатает журнал проверки.
# Использование: play.sh <папка> "<сценарий>" [ключи игры]
#   REAL=1  - настоящее время вместо постоянного шага; звук пишется в <папка>/sound.wav
#   SAVE=файл - своё сохранение;  T=300 - предел времени, с;  SEED=5 - зерно потока;  BUILD=Output/LinuxDev - какая сборка
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd); D=$(realpath -m "$1"); SCRIPT=$2; shift 2
mkdir -p "$D"; rm -f "$D"/*.png "$D"/run.log "$D"/save.json* "$D"/sound.wav
if [ -n "${REAL:-}" ]; then
  printf '[general]\ndrivers = wave\nfrequency = 48000\nchannels = stereo\nsample-type = int16\n[wave]\nfile = %s/sound.wav\n' "$D" > "$D/alsoft.conf"; STEP=()
else
  printf '[general]\ndrivers = null\n' > "$D/alsoft.conf"; STEP=(-step)
fi
ALSOFT_CONF="$D/alsoft.conf" RUN_LOG="$D/run.log" "$ROOT/Tools/run_linux.sh" -t "${T:-300}" "${BUILD:-Output/LinuxDev}" -play="$SCRIPT" -shots="$D" -save="${SAVE:-$D/save.json}" -seed="${SEED:-5}" "${STEP[@]}" "$@" > /dev/null 2>&1
code=$?
grep -E "PLAY |STATE |CENSUS |LOOP |STUCK |Sessi|Udar" "$D/run.log" | sed -E 's/^\[ ([0-9:.]+) \]: \[Info\] /\1 /' | cut -c1-260
bad=$(grep -iE "\[error\]|exception|\[fatal\]|assert" "$D/run.log" | grep -vE "AL_INVALID_NAME" | sort | uniq -c | sort -rn | head -12)
[ -n "$bad" ] && { echo "ОШИБКИ В ЖУРНАЛЕ:"; echo "$bad"; code=1; }
exit $code
