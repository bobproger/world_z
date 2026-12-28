#!/usr/bin/env bash
# Пересобирает все исходники ассетов из кода: модели, текстуры, звук, описания материалов. Шаги идут по очереди: каждый дописывает общий манифест.
# Использование: Tools/art/build_all.sh [папка с наборами ambientCG]. Без папки текстуры из фотоматериалов не трогаются.
# Дальше: Tools/build_content.sh
set -euo pipefail
cd "$(dirname "$0")/../.."; RAW=${1:-}; K=ArtSource/kit
step() { echo "== $1 $(date +%T)"; shift; "$@"; }
step "проверочные фигуры" python3 $K/test_assets.py ArtSource/build
step "автомобили" python3 $K/build_cars.py
step "оболочки столкновений" python3 $K/hulls.py
step "мелкие объекты" python3 $K/props.py
if [ -n "$RAW" ]; then
  step "текстуры машин и приборов" python3 $K/textures.py "$RAW"
  step "небо и окружение" python3 Tools/flaxcontent/environment.py .
  step "фасады" python3 $K/facades.py "$RAW"
  step "дорога, знаки, листва" python3 $K/street_textures.py "$RAW"
fi
step "дома" python3 $K/city.py
step "улица" python3 $K/street.py
step "значки интерфейса" python3 $K/ui_art.py
step "значок приложения" python3 $K/icon.py
step "звуки" python3 ArtSource/audio/synth.py
step "материалы" python3 Tools/flaxcontent/game_materials.py .
step "реестр" python3 Tools/art/asset_register.py
