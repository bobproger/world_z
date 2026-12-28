#!/usr/bin/env bash
# Собирает игровой рантайм Flax для Android ARM64. Сначала нужен build_deps_android.sh.
# Использование: ANDROID_HOME=... ANDROID_NDK=... build_engine_android.sh <корень FlaxEngine> [Development|Release]
set -euo pipefail
ENGINE=${1:?путь к FlaxEngine}; CFG=${2:-Release}; LOG="Cache/build_android_$CFG"
[ -d "${ANDROID_HOME:-}" ] || { echo "ANDROID_HOME не указывает на Android SDK: '${ANDROID_HOME:-}'"; exit 1; }
[ -f "${ANDROID_NDK:-}/source.properties" ] || { echo "ANDROID_NDK не указывает на NDK r27+: '${ANDROID_NDK:-}'"; exit 1; }
cd "$ENGINE"; export DOTNET_CLI_TELEMETRY_OPTOUT=1
Binaries/Tools/Flax.Build -build -log -logfile="$LOG.log" -dotnet=10 -arch=ARM64 -platform=Android -configuration="$CFG" -buildtargets=FlaxGame > "$LOG.out" 2>&1 \
  || { echo "Сборка FlaxGame для Android не удалась, журнал $ENGINE/$LOG.out"; grep -iE "error" "$LOG.out" | head -20; exit 1; }
if grep -qE "failed with exit code|error:" "$LOG.out"; then grep -E "error:" "$LOG.out" | head -20; exit 1; fi
tail -2 "$LOG.out"; ls -l "Source/Platforms/Android/Binaries/Game/ARM64/$CFG"/*.so
