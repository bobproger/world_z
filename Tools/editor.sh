#!/usr/bin/env bash
# Пакетный запуск редактора Flax без экрана (Linux, программный Vulkan).
# Использование: FLAX_ENGINE=<корень движка> Tools/editor.sh [-t секунд] <аргументы редактора>
#   Tools/editor.sh -shashki=settings,import,scenes
#   Tools/editor.sh -t 600 -build=Release.Linux
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd); [ -f "$ROOT/Tools/local.env" ] && . "$ROOT/Tools/local.env"; ENGINE=${FLAX_ENGINE:?укажите FLAX_ENGINE - корень исходников Flax Engine 1.13}
LIMIT=240; [ "${1:-}" = -t ] && { LIMIT=$2; shift 2; }
export DOTNET_CLI_TELEMETRY_OPTOUT=1 XDG_RUNTIME_DIR=${XDG_RUNTIME_DIR:-/tmp/shashki-xdg}
mkdir -p "$XDG_RUNTIME_DIR" "$ROOT/Logs"; chmod 700 "$XDG_RUNTIME_DIR"
# Сначала скрипты: при ошибке C# редактор открылся бы без плагина и ждал бы до конца лимита
(cd "$ROOT" && "$ENGINE/Binaries/Tools/Flax.Build" -build -log -mutex -workspace="$ROOT" -arch=x64 -platform=Linux -configuration=Development \
  -buildtargets=GameEditorTarget > "$ROOT/Logs/scripts.log" 2>&1) || true
if grep -E "error (CS|FLX)|error:|Exception" "$ROOT/Logs/scripts.log" | sort -u | head -20 | grep .; then echo "Скрипты не собрались, см. Logs/scripts.log"; exit 1; fi
if [ -z "${DISPLAY:-}" ]; then
  export DISPLAY=:7; pgrep -f "Xvfb :7" >/dev/null || { Xvfb :7 -screen 0 1920x1080x24 >/dev/null 2>&1 & sleep 1; }
fi
[ -e /dev/dri ] || export VK_ICD_FILENAMES=${VK_ICD_FILENAMES:-/usr/share/vulkan/icd.d/lvp_icd.json}
cd "$ENGINE"; RC=0
timeout -k 5 "$LIMIT" stdbuf -oL Binaries/Editor/Linux/Development/FlaxEditor -project="$ROOT" -std -x11 -mute "$@" > "$ROOT/Logs/editor.log" 2>&1 || RC=$?
grep -E "SHASHKI|Critical|Unhandled" "$ROOT/Logs/editor.log" | cut -c1-400 || true
[ $RC -eq 0 ] || echo "Редактор завершился с кодом $RC, журнал: Logs/editor.log"
exit $RC
