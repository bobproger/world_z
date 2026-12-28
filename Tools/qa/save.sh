#!/usr/bin/env bash
# Сохранения в запущенной игре: рекорд после принудительного закрытия, повреждённый файл, чужая версия. Использование: save.sh <папка>
set -uo pipefail
Q=$(cd "$(dirname "$0")" && pwd); D=$(realpath -m "$1"); mkdir -p "$D"; rm -f "$D"/keep.json*; RC=0
export SAVE="$D/keep.json"; OPT=(-size=160x72 -quality=Low); check() { if eval "$2"; then echo "ДА   $1"; else echo "НЕТ  $1"; RC=1; fi; }
outcome() { grep -oE "Sohranenie: \w+" "$1/run.log" | cut -d' ' -f2; }
best() { grep -oE "^records.score=[0-9]+" "$D/keep.json" 2>/dev/null | cut -d= -f2; }
# 1. Заезд с аварией, затем kill -9 во время следующего заезда
T=400 "$Q/play.sh" "$D/run1" "1:play;16:mode,crash;60:exit" -pilot=110 -pilotrecord -loop "${OPT[@]}" > /dev/null & PID=$!
until grep -q "LOOP 1" "$D/run1/run.log" 2>/dev/null || ! kill -0 $PID 2>/dev/null; do sleep 1; done; sleep 3
for p in $(pgrep -f -- "-save=$SAVE"); do case $(readlink "/proc/$p/exe") in */bash|*/timeout|*/stdbuf|"") ;; *) kill -9 "$p" ;; esac; done; wait $PID 2>/dev/null
check "рекорд записан до принудительного закрытия: $(best)" '[ "$(best)" -gt 0 ]'; B=$(best)
"$Q/play.sh" "$D/run2" "1:exit" "${OPT[@]}" > /dev/null; check "после принудительного закрытия файл читается: $(outcome "$D/run2")" '[ "$(outcome "$D/run2")" = Loaded ]'; check "рекорд прежний: $(best)" '[ "$(best)" = "$B" ]'
# 2. Обрезанный файл: берётся резервная копия
cp "$D/keep.json" "$D/good.json"; cp "$D/keep.json" "$D/keep.json.bak"; head -c 60 "$D/good.json" > "$D/keep.json"
"$Q/play.sh" "$D/run3" "1:exit" "${OPT[@]}" > /dev/null; check "обрезанный файл: $(outcome "$D/run3")" '[ "$(outcome "$D/run3")" = RestoredFromBackup ]'
# 3. Повреждены оба файла: значения по умолчанию, игра запускается
echo "мусор" > "$D/keep.json"; echo "мусор" > "$D/keep.json.bak"
"$Q/play.sh" "$D/run4" "1:exit" "${OPT[@]}" > /dev/null; check "повреждены оба файла: $(outcome "$D/run4")" '[ "$(outcome "$D/run4")" = ResetToDefaults ]'
exit $RC
