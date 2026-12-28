#!/usr/bin/env bash
# Собирает сторонние библиотеки Flax для Linux x64 из исходников (замена Git LFS-бинарников).
# Использование: build_deps_linux.sh <корень FlaxEngine> [группа a|b|c|openal|freetype|curl|all]
set -uo pipefail
ENGINE=${1:?путь к FlaxEngine}; GROUP=${2:-all}
OUT="$ENGINE/Source/Platforms/Linux/Binaries/ThirdParty/x64"
DEPS="$ENGINE/Cache/Intermediate/Deps"
HERE=$(cd "$(dirname "$0")" && pwd)
cd "$ENGINE" || exit 1
mkdir -p "$DEPS" "$OUT"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 GIT_LFS_SKIP_SMUDGE=1

flax_dep() { # имя библиотеки в терминах Flax.Build
  echo "== $1 $(date +%T)"
  Binaries/Tools/Flax.Build -BuildDeps -depsToBuild="$1" -platform=Linux -arch=x64 -log -logfile="$ENGINE/Cache/deps_$1.log" >"$ENGINE/Cache/deps_$1.out" 2>&1
  local rc=$?; echo "== $1 rc=$rc $(date +%T)"; return $rc
}

freetype_lib() { # FreeType 2.13.2 с GitHub вместо sourceforge; ключи из freetype.cs, плюс отключены системные Brotli и HarfBuzz
  echo "== freetype $(date +%T)"
  local d="$DEPS/freetype-lib"; mkdir -p "$d"
  [ -d "$d/src" ] || git clone -q --depth 1 -b VER-2-13-2 https://github.com/freetype/freetype.git "$d/src"
  (cd "$d/src" && sed -i 's/#define FT_CONFIG_OPTION_ENVIRONMENT_PROPERTIES//' include/freetype/config/ftoption.h && \
     CC=clang-14 cmake -G Ninja -B build -DCMAKE_POSITION_INDEPENDENT_CODE=ON -DCMAKE_BUILD_TYPE=Release -DFT_DISABLE_BZIP2=ON -DFT_DISABLE_ZLIB=ON \
     -DFT_DISABLE_PNG=ON -DFT_DISABLE_BROTLI=ON -DFT_DISABLE_HARFBUZZ=ON && cmake --build build) >"$ENGINE/Cache/deps_freetype.out" 2>&1
  cp "$d/src/build/libfreetype.a" "$OUT/"; echo "== freetype rc=$? $(date +%T)"
}

openal_lib() { # OpenAL Soft 1.24.3: openal-soft.org заменён на официальный git, коммит из OpenAL.cs
  echo "== openal $(date +%T)"
  local d="$DEPS/OpenAL/src"; mkdir -p "$DEPS/OpenAL"
  [ -d "$d" ] || git clone -q --depth 1 -b 1.24.3 https://github.com/kcat/openal-soft.git "$d"
  (cd "$d" && CC=clang-14 CXX=clang++-14 cmake -G Ninja -B build -DLIBTYPE=STATIC -DCMAKE_POSITION_INDEPENDENT_CODE=ON -DCMAKE_BUILD_TYPE=Release \
     -DALSOFT_REQUIRE_ALSA=ON -DALSOFT_REQUIRE_PULSEAUDIO=ON -DALSOFT_EMBED_HRTF_DATA=YES -DALSOFT_UTILS=OFF -DALSOFT_EXAMPLES=OFF -DALSOFT_TESTS=OFF \
     -DALSOFT_BACKEND_PIPEWIRE=OFF -DALSOFT_BACKEND_JACK=OFF -DALSOFT_BACKEND_PORTAUDIO=OFF -DALSOFT_BACKEND_WAVE=ON && cmake --build build -j2) >"$ENGINE/Cache/deps_openal.out" 2>&1
  cp "$d/build/libopenal.a" "$OUT/"; echo "== openal rc=$? $(date +%T)"
}

curl_lib() { # curl 7.88.1 из официального репозитория. Без TLS и сжатия: игре сеть не нужна, а лишние .so ломают линковку редактора
  echo "== curl $(date +%T)"
  local d="$DEPS/curl"; mkdir -p "$d"
  [ -d "$d/src" ] || git clone -q --depth 1 -b curl-7_88_1 https://github.com/curl/curl.git "$d/src"
  (cd "$d/src" && autoreconf -fi && CC=clang-14 ./configure --without-librtmp --without-ssl --without-zlib --disable-ipv6 --disable-manual \
     --disable-verbose --disable-shared --enable-static --with-pic --disable-ldap --disable-sspi --disable-ftp --disable-file --disable-dict \
     --disable-telnet --disable-tftp --disable-rtsp --disable-pop3 --disable-imap --disable-smtp --disable-gopher --disable-smb \
     --without-brotli --without-zstd --without-nghttp2 --without-libidn2 --without-libpsl --without-libssh2 --prefix="$d/install" && make -j2 -C lib && make -C lib install) >"$ENGINE/Cache/deps_curl.out" 2>&1
  cp "$d/install/lib/libcurl.a" "$OUT/"; echo "== curl rc=$? $(date +%T)"
}

case $GROUP in a|all) "$HERE/build_physx.sh" "$ENGINE" linux >"$ENGINE/Cache/deps_physx.out" 2>&1; flax_dep nvcloth;; esac
case $GROUP in openal) openal_lib;; curl) curl_lib;; esac
case $GROUP in b|all) flax_dep libportal; flax_dep sdl; openal_lib; flax_dep vorbis; flax_dep msdfgen; freetype_lib;; esac
case $GROUP in freetype) freetype_lib;; esac
case $GROUP in c|all) flax_dep glslang; flax_dep astc; flax_dep basis_universal; flax_dep assimp; curl_lib;; esac
echo "== done $GROUP"; find "$OUT" -name '*.a' -size -2k -printf 'НЕ СОБРАНО: %f\n'
