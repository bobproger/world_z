#!/bin/sh
# Сборка APK: build-android.sh [debug|release] — собирает веб-часть, копирует её в проект Android, запускает Gradle и проверяет файл.
set -e
cd "$(dirname "$0")/.."
MODE=${1:-debug}
SDK=${ANDROID_HOME:-${ANDROID_SDK_ROOT:-/opt/android-sdk}}
[ -d "$SDK/platforms" ] || { echo "Не найден Android SDK: задайте ANDROID_HOME" >&2; exit 1; }
printf 'sdk.dir=%s\n' "$SDK" > android/local.properties
npm run build --silent
npx cap sync android
cd android
# Пакет собираем с нуля: дозапись в старый файл оставляет в нём пустоты.
rm -rf app/build/outputs/apk app/build/intermediates/incremental/package*
./gradlew --console=plain -q "assemble$(echo "$MODE" | sed 's/^./\U&/')"
APK=$(ls -t app/build/outputs/apk/"$MODE"/*.apk | head -1)
cd ..
mkdir -p build
cp "android/$APK" "build/quarter-$MODE.apk"
BT=$(ls -d "$SDK"/build-tools/* | tail -1)
"$BT/aapt2" dump badging "build/quarter-$MODE.apk" | grep -E "^package|sdkVersion|targetSdk|launchable|uses-gl"
"$BT/zipalign" -c 4 "build/quarter-$MODE.apk" && echo "выравнивание в порядке"
[ "$MODE" = release ] || "$BT/apksigner" verify --print-certs "build/quarter-$MODE.apk" | head -2
ls -la "build/quarter-$MODE.apk"
# THIN=1 — облегчённый APK: похожие блоки текстур объединены, файлы сжаты сильнее. Нужны Python-пакеты из requirements.txt и отладочный ключ.
if [ -n "$THIN" ] && [ "$MODE" = debug ]; then
  python3 tools/bake/thin.py public/assets/v3/pages .cache/v3/thin 5
  python3 tools/pack-apk.py build/quarter-debug.apk .cache/v3/thin build/quarter-thin.apk
fi
