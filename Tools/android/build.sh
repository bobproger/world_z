#!/usr/bin/env bash
# Полная сборка APK: игра под Android ARM64, затем подпись и проверка.
# Использование: ANDROID_HOME=... ANDROID_NDK=... JAVA_HOME=... Tools/android/build.sh [Release|Development]
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd); CFG=${1:-Release}
export JAVA_HOME=${JAVA_HOME:-$(dirname "$(dirname "$(readlink -f "$(command -v javac)")")")}
[ -d "${ANDROID_HOME:-}" ] || { echo "ANDROID_HOME не указывает на Android SDK: '${ANDROID_HOME:-}'"; exit 1; }
DIR=Android; [ "$CFG" = Development ] && DIR=AndroidDev
"$ROOT/Tools/editor.sh" -t "${LIMIT:-1500}" -build="$CFG.Android"
[ -f "$ROOT/Output/$DIR/ShashkiGorod.apk" ] || { echo "APK не появился, журнал: Logs/editor.log"; exit 1; }
"$ROOT/Tools/android/package.sh" "$ROOT/Output/$DIR/ShashkiGorod.apk" "$ROOT/Output/Release"
