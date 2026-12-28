#!/usr/bin/env bash
# Собирает сторонние библиотеки Flax для Android ARM64 из исходников (замена Git LFS-бинарников) и ставит рантайм Mono из NuGet.
# Использование: build_deps_android.sh <корень FlaxEngine> [dotnet|physx|nvcloth|openal|vorbis|freetype|msdfgen|all]
# Нужны ANDROID_HOME и ANDROID_NDK (r27 или новее). Исходники PhysX и NvCloth берутся там же, где для Linux.
set -uo pipefail
ENGINE=${1:?путь к FlaxEngine}; WHAT=${2:-all}
OUT="$ENGINE/Source/Platforms/Android/Binaries/ThirdParty/ARM64"; DEPS="$ENGINE/Cache/Intermediate/DepsAndroid"
HERE=$(cd "$(dirname "$0")" && pwd); mkdir -p "$DEPS" "$OUT"; FAILED=()
API=24
want() { [ "$WHAT" = all ] || [ "$WHAT" = "$1" ]; }
need_ndk() { [ -f "${ANDROID_NDK:-}/source.properties" ] || { echo "ANDROID_NDK не указывает на NDK: '${ANDROID_NDK:-}'"; exit 1; }; }
clone() { [ -d "$3/.git" ] || git clone -q "$1" "$3" && git -C "$3" checkout -q "$2"; }   # адрес, коммит или тег, папка
ndk_cmake() { # исходники, папка сборки, ключи
  local src=$1 build=$2; shift 2
  cmake -G Ninja -S "$src" -B "$build" -DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK/build/cmake/android.toolchain.cmake" -DANDROID_ABI=arm64-v8a -DANDROID_PLATFORM=android-$API \
    -DANDROID_STL=c++_shared -DCMAKE_BUILD_TYPE=Release -DCMAKE_POSITION_INDEPENDENT_CODE=ON -DCMAKE_POLICY_VERSION_MINIMUM=3.5 "$@" && cmake --build "$build" -j"${JOBS:-$(nproc)}"
}
run() { # имя, команда
  want "$1" || return 0; [ "$1" = dotnet ] || need_ndk
  echo "== $1 $(date +%T)"; if "dep_$1" >"$ENGINE/Cache/android_$1.out" 2>&1; then echo "== $1 готово $(date +%T)"; else echo "== $1 НЕ СОБРАНО, журнал $ENGINE/Cache/android_$1.out"; FAILED+=("$1"); fi
}

dep_dotnet() ( # Flax.Build ищет рантайм Mono в packs рядом с SDK; версия - как у установленного .NET
  set -e; local root ver id=microsoft.netcore.app.runtime.mono.android-arm64
  root=$(dirname "$(readlink -f "$(command -v dotnet)")"); ver=$(dotnet --list-runtimes | awk '/NETCore.App 10\./{print $2}' | sort -V | tail -1)
  local dst="$root/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/$ver"; [ -d "$dst/runtimes" ] && { echo "уже есть $dst"; exit 0; }
  local tmp; tmp=$(mktemp -d); curl -fsSL "https://api.nuget.org/v3-flatcontainer/$id/$ver/$id.$ver.nupkg" -o "$tmp/p.zip"; mkdir -p "$dst"; unzip -q "$tmp/p.zip" -d "$dst"; rm -r "$tmp"
  ls "$dst/runtimes/android-arm64/native" | head
)
dep_physx() ( set -e; "$HERE/build_physx.sh" "$ENGINE" android )
dep_nvcloth() ( # тот же форк и ключи, что в NvCloth.cs
  set -e; local d="$DEPS/NvCloth"; clone https://github.com/FlaxEngine/NvCloth.git 2a8cccde430da164447b54579353fbfd3d6a4383 "$d"; mkdir -p "$d/PxShared/src/foundation/include"
  export ANDROID_NDK_HOME="$ANDROID_NDK" PM_ANDROIDNDK_PATH="$ANDROID_NDK" GW_DEPS_ROOT="$d"
  ndk_cmake "$d/NvCloth/compiler/cmake/android" "$d/build-android" -DTARGET_BUILD_PLATFORM=android -DBUILD_SHARED_LIBS=OFF -DNV_CLOTH_ENABLE_CUDA=0 -DNV_CLOTH_ENABLE_DX11=0 \
    -DPX_GENERATE_GPU_PROJECTS=0 -DPX_STATIC_LIBRARIES=1 -DPX_OUTPUT_DLL_DIR="$d/bin" -DPX_OUTPUT_LIB_DIR="$d/lib" -DPX_OUTPUT_EXE_DIR="$d/bin"
  cp "$(find "$d/lib" "$d/build-android" -name 'libNvCloth*.a' | head -1)" "$OUT/libNvCloth.a"
)
dep_openal() ( # вывод через OpenSL ES, ключи из OpenAL.cs
  set -e; local d="$DEPS/openal"; clone https://github.com/kcat/openal-soft.git 1.24.3 "$d"
  ndk_cmake "$d" "$d/build-android" -DLIBTYPE=STATIC -DALSOFT_REQUIRE_OPENSL=ON -DALSOFT_REQUIRE_OBOE=OFF -DALSOFT_EMBED_HRTF_DATA=YES -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_TESTS=OFF
  cp "$d/build-android/libopenal.a" "$OUT/"
)
dep_vorbis() (
  set -e; local d="$DEPS/vorbis"; clone https://github.com/xiph/ogg.git 4380566a44b8d5e85ad511c9c17eb04197863ec5 "$d/ogg"; clone https://github.com/xiph/vorbis.git 98eddc72d36e3421519d54b101c09b57e4d4d10d "$d/vorbis"
  ndk_cmake "$d/ogg" "$d/ogg/build" -DCMAKE_INSTALL_PREFIX="$d/install" -DBUILD_TESTING=OFF; cmake --install "$d/ogg/build"
  ndk_cmake "$d/vorbis" "$d/vorbis/build" -DOGG_INCLUDE_DIR="$d/install/include" -DOGG_LIBRARY="$d/install/lib/libogg.a"
  cp "$d/install/lib/libogg.a" "$d"/vorbis/build/lib/libvorbis{,enc,file}.a "$OUT/"
)
dep_freetype() (
  set -e; local d="$DEPS/freetype"; clone https://github.com/freetype/freetype.git VER-2-13-2 "$d"; sed -i 's/#define FT_CONFIG_OPTION_ENVIRONMENT_PROPERTIES//' "$d/include/freetype/config/ftoption.h"
  ndk_cmake "$d" "$d/build-android" -DFT_DISABLE_BZIP2=ON -DFT_DISABLE_ZLIB=ON -DFT_DISABLE_PNG=ON -DFT_DISABLE_BROTLI=ON -DFT_DISABLE_HARFBUZZ=ON; cp "$d/build-android/libfreetype.a" "$OUT/"
)
dep_msdfgen() (
  set -e; local d="$DEPS/msdfgen"; clone https://github.com/Chlumsky/msdfgen.git 1874bcf7d9624ccc85b4bc9a85d78116f690f35b "$d"
  ndk_cmake "$d" "$d/build-android" -DMSDFGEN_BUILD_STANDALONE=OFF -DMSDFGEN_USE_VCPKG=OFF -DMSDFGEN_CORE_ONLY=ON -DMSDFGEN_USE_SKIA=OFF -DMSDFGEN_INSTALL=ON -DMSDFGEN_DISABLE_SVG=ON -DMSDFGEN_DISABLE_PNG=ON -DBUILD_SHARED_LIBS=OFF
  cp "$d/build-android/libmsdfgen-core.a" "$OUT/"
)

for d in dotnet physx nvcloth openal vorbis freetype msdfgen; do run $d; done
find "$OUT" -name '*.a' -size -2k -printf 'остался указатель LFS: %f\n'
[ ${#FAILED[@]} -eq 0 ] || { echo "Не собрано: ${FAILED[*]}"; exit 1; }
