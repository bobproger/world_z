#!/usr/bin/env bash
# Готовит Flax Engine 1.13.2 (сборка 7015) из исходников на Ubuntu 24.04 без Git LFS: клон, библиотеки, служебный контент, заплаты, редактор и рантайм.
# Использование: Tools/engine/setup_engine.sh <папка движка> [шаги через запятую]
# Шаги по порядку: packages,source,tools,deps,content,patches,editor,game. packages ставит пакеты Ubuntu и требует root.
set -euo pipefail
ENGINE=${1:?куда положить движок}; STEPS=${2:-packages,source,tools,deps,content,patches,editor,game}
HERE=$(cd "$(dirname "$0")" && pwd); COMMIT=f0ff36d6496d4310d8a4d891b4ced741e189ecdb
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 GIT_LFS_SKIP_SMUDGE=1 DEBIAN_FRONTEND=noninteractive
has() { [[ ",$STEPS," == *",$1,"* ]] && echo "=== $1 $(date +%T)"; }

if has packages; then
  apt-get update -qq
  apt-get install -y -qq git curl unzip python3-pip dotnet-sdk-10.0 clang-18 cmake ninja-build meson nasm autoconf automake libtool gettext dos2unix xvfb \
    libvulkan-dev mesa-vulkan-drivers libx11-dev libxcursor-dev libxinerama-dev libxi-dev libxrandr-dev libxss-dev libxtst-dev libxfixes-dev libxkbcommon-dev \
    libwayland-dev libwayland-bin wayland-protocols libdecor-0-dev libegl-dev libdbus-1-dev libibus-1.0-dev libudev-dev libglib2.0-dev zlib1g-dev \
    libpulse-dev libasound2-dev python3-setuptools fonts-roboto-unhinted fonts-inconsolata
  # Flax.Build зовёт компилятор по имени clang-14; Ubuntu 24.04 даёт 18-й, код собирается им без правок
  for t in clang clang++; do ln -sfn "/usr/bin/$t-18" "/usr/local/bin/$t-14"; done
  pip install --break-system-packages -r "$HERE/../requirements.txt"
fi
if has source; then
  [ -d "$ENGINE/.git" ] || git clone -q --single-branch -b 1.13 https://github.com/FlaxEngine/FlaxEngine.git "$ENGINE"
  git -C "$ENGINE" checkout -q "$COMMIT"
fi
if has tools; then
  python3 "$HERE/fetch_managed.py" "$ENGINE"
  # Newtonsoft.Json - форк Flax: обычная сборка и вариант без генерации кода для AOT
  N="$ENGINE/Cache/Intermediate/Deps/newtonsoft"; [ -d "$N" ] || git clone -q --depth 1 -b flax-net100 https://github.com/FlaxEngine/Newtonsoft.Json.git "$N"
  P="$N/Src/Newtonsoft.Json/Newtonsoft.Json.csproj"; B="$N/Src/Newtonsoft.Json/bin/Release/net10.0"; D="$ENGINE/Source/Platforms/DotNet"
  git -C "$N" checkout -q -- .; rm -f "$N/Src/global.json"; dotnet build "$P" -c Release -v q -clp:ErrorsOnly; cp "$B"/Newtonsoft.Json.{dll,pdb,xml} "$D/"
  sed -i 's/HAVE_REFLECTION_EMIT;/;/g;s/HAVE_DYNAMIC;/;/g;s/HAVE_EXPRESSIONS;/;/g;s/HAVE_REGEX;/;/g' "$P"; dotnet build "$P" -c Release -v q -clp:ErrorsOnly; cp "$B/Newtonsoft.Json.dll" "$D/AOT/"
  (cd "$ENGINE" && dotnet msbuild /nologo /verbosity:quiet Source/Tools/Flax.Build/Flax.Build.csproj /property:Configuration=Release /target:Restore,Build /property:RestorePackagesConfig=True /p:RuntimeIdentifiers=linux-x64)
fi
if has deps; then "$HERE/build_deps_linux.sh" "$ENGINE" all; fi
if has content; then
  T="$ENGINE/Cache/Intermediate/smaa"; [ -d "$T" ] || git clone -q --depth 1 https://github.com/iryoku/smaa.git "$T"
  python3 "$HERE/make_engine_content.py" "$ENGINE" --smaa "$T/Textures"
fi
if has patches; then
  for p in "$HERE"/patches/*.patch; do
    if git -C "$ENGINE" apply --reverse --check "$p" 2>/dev/null; then echo "уже наложена: $(basename "$p")"; else git -C "$ENGINE" apply "$p"; echo "наложена: $(basename "$p")"; fi
  done
fi
if has editor; then "$HERE/build_engine_linux.sh" "$ENGINE" editor; fi
if has game; then "$HERE/build_engine_linux.sh" "$ENGINE" game Development; "$HERE/build_engine_linux.sh" "$ENGINE" game Release; fi
echo "Готово. Запишите путь: echo 'FLAX_ENGINE=$ENGINE' > Tools/local.env"
