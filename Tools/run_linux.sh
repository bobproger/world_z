#!/usr/bin/env bash
# Запуск собранной Linux-версии без экрана: Tools/run_linux.sh [-t секунд] <папка сборки> <аргументы игры>
set -euo pipefail
LIMIT=120; [ "${1:-}" = -t ] && { LIMIT=$2; shift 2; }
DIR=$(cd "$1" && pwd); shift
export XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/tmp/shashki-xdg}; mkdir -p "$XDG_RUNTIME_DIR"; chmod 700 "$XDG_RUNTIME_DIR"
if [ -z "${DISPLAY:-}" ]; then
  export DISPLAY=:7; pgrep -f "Xvfb :7" >/dev/null || { Xvfb :7 -screen 0 2400x1200x24 >/dev/null 2>&1 & sleep 1; }
fi
[ -e /dev/dri ] || export VK_ICD_FILENAMES=${VK_ICD_FILENAMES:-/usr/share/vulkan/icd.d/lvp_icd.json}
LOG=${RUN_LOG:-$LOG}   # RUN_LOG нужен при одновременных запусках одной сборки
cd "$DIR"; RC=0
EXE=$(find . -maxdepth 1 -type f ! -name "*.*" | head -1); [ -n "$EXE" ] || { echo "В $DIR нет исполняемого файла игры"; exit 1; }
chmod +x "$EXE"
timeout -k 5 "$LIMIT" stdbuf -oL "$EXE" -std -x11 -windowed "$@" > "$LOG" 2>&1 & PID=$!
# после критической ошибки движок показывает окно и ждёт: завершаем процесс сразу
while kill -0 $PID 2>/dev/null; do
  if grep -q "Critical error" "$LOG"; then sleep 1; kill $PID 2>/dev/null; grep -A1 "Critical error" "$LOG" | head -3; break; fi
  sleep 0.5
done
wait $PID || RC=$?
[ $RC -eq 0 ] || echo "Игра завершилась с кодом $RC, журнал: $LOG"
exit $RC
