#!/usr/bin/env bash
# Печатает версии всего, чем собрана игра. Использование: Tools/versions.sh > Docs/Build/VERSIONS.md
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd); [ -f "$ROOT/Tools/local.env" ] && . "$ROOT/Tools/local.env"
E=${FLAX_ENGINE:?укажите FLAX_ENGINE}; row() { printf '| %s | %s |\n' "$1" "${2:-не установлено}"; }
engine() { grep -oE "\"$1\": [0-9]+" "$E/Flax.flaxproj" | head -1 | grep -oE '[0-9]+'; }
echo "# Версии сборки"; echo; echo "Файл создан командой \`Tools/versions.sh\` $(date -u +%F)."; echo; echo "| Что | Версия |"; echo "|---|---|"
row "Flax Engine" "$(engine Major).$(engine Minor).$(engine Revision) сборка $(engine Build)"
row "Исходники Flax, коммит" "\`$(git -C "$E" rev-parse HEAD)\`"
row "Заплаты движка" "$(cd "$ROOT/Tools/engine/patches" && sha256sum *.patch | awk '{print "`" $2 "` " substr($1,1,16)}' | paste -sd ';' | sed 's/;/; /g')"
row ".NET SDK" "$(dotnet --version 2>/dev/null)"
row ".NET runtime" "$(dotnet --list-runtimes 2>/dev/null | awk '/NETCore.App/{print $2}' | paste -sd ',')"
row "Mono для Android ARM64" "$(ls "$(dirname "$(readlink -f "$(command -v dotnet)")")/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64" 2>/dev/null | paste -sd ',')"
row "clang" "$(clang-14 --version 2>/dev/null | head -1)"
row "CMake" "$(cmake --version 2>/dev/null | head -1 | awk '{print $3}')"
row "JDK" "$(javac -version 2>&1 | grep -oE '[0-9]+\.[0-9.]+' | tail -1)"
row "Android SDK build-tools" "$(ls "${ANDROID_HOME:-/нет}/build-tools" 2>/dev/null | sort -V | tail -1)"
row "Android SDK platform" "$(ls "${ANDROID_HOME:-/нет}/platforms" 2>/dev/null | sort -V | tail -1)"
row "Android platform-tools" "$(awk -F= '/Pkg.Revision/{print $2}' "${ANDROID_HOME:-/нет}/platform-tools/source.properties" 2>/dev/null)"
row "Android NDK" "$(awk -F' = ' '/Pkg.Revision/{print $2}' "${ANDROID_NDK:-/нет}/source.properties" 2>/dev/null)"
row "Gradle, плагин Android" "$(grep -oE 'gradle-[0-9.]+' "$E/Source/Platforms/Android/Binaries/Project/gradle/wrapper/gradle-wrapper.properties" | head -1 | cut -d- -f2), $(grep -oE 'gradle:[0-9.]+' "$E/Source/Platforms/Android/Binaries/Project/build.gradle" | cut -d: -f2)"
row "Python" "$(python3 --version | awk '{print $2}')"
row "Система" "$(. /etc/os-release && echo "$PRETTY_NAME"), $(uname -m), ядер $(nproc)"
row "Видеокарта проверок" "$(VK_ICD_FILENAMES=${VK_ICD_FILENAMES:-/usr/share/vulkan/icd.d/lvp_icd.json} vulkaninfo --summary 2>/dev/null | awk -F= '/deviceName|driverInfo/{gsub(/^ +/,"",$2); print $2}' | paste -sd ',')"
