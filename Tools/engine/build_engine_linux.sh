#!/usr/bin/env bash
# Собирает редактор и/или игровой рантайм Flax для Linux x64.
# Использование: build_engine_linux.sh <корень FlaxEngine> [editor|game] [Development|Release]
set -euo pipefail
ENGINE=${1:?путь к FlaxEngine}; WHAT=${2:-editor}; CFG=${3:-Development}
cd "$ENGINE"; export DOTNET_CLI_TELEMETRY_OPTOUT=1
TARGET=FlaxEditor; [ "$WHAT" = game ] && TARGET=FlaxGame
Binaries/Tools/Flax.Build -build -log -logfile="Cache/build_$WHAT.log" -dotnet=10 -arch=x64 -platform=Linux \
  -configuration="$CFG" -buildtargets="$TARGET" > "Cache/build_$WHAT.out" 2>&1 || { echo "Сборка $TARGET не удалась:"; grep -iE "error" "Cache/build_$WHAT.out" | head -20; exit 1; }
if grep -qE "failed with exit code|error:" "Cache/build_$WHAT.out"; then grep -E "error:" "Cache/build_$WHAT.out" | head -20; exit 1; fi
tail -2 "Cache/build_$WHAT.out"
