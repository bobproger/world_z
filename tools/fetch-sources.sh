#!/bin/sh
# Скачивает исходники ассетов в .cache (несколько гигабайт) — нужно только для пересборки мира, для игры и APK всё уже лежит в public/assets.
# N=1 tools/fetch-sources.sh — по одному файлу каждого вида, чтобы проверить доступ.
set -e
cd "$(dirname "$0")/.."
HF=https://huggingface.co/datasets
BPY=${BPY:-/opt/bpy-venv/bin/python}
N=${N:-999}
get() { [ -s "$2" ] || { mkdir -p "$(dirname "$2")"; curl -fsSL --retry 5 --retry-delay 10 -o "$2.part" "$1" && mv "$2.part" "$2"; }; }

get "$HF/TontonTremblay/env_map_hdri/resolve/main/yellow_field_2k.hdr" .cache/hd2/yellow_field_2k.hdr
python3 tools/world/sky.py .cache/hd2/yellow_field_2k.hdr .cache/sky 36 .72 1.9

# Poly Haven, карты 1K: земля, дёрн, прелая листва, мох на бетоне, кора.
for t in brown_mud_02 forrest_ground_01 forest_leaves_03 concrete_moss bark_brown_01 bark_brown_02; do
  for m in diff_1k.jpg nor_gl_1k.jpg rough_1k.jpg disp_1k.png; do get "$HF/hanshuo123i/polyhaven-textures-1k/resolve/main/$t/${t}_$m" ".cache/ph/${t}_$m"; done
done

# ambientCG: сканы листьев, трав и цветов. Набор лежит восемью архивами по порядку, поэтому читаем поток и берём только нужное.
mkdir -p .cache/acg
LEAVES=$(grep -oE "'(Leaf|LeafSet|Foliage|FlowerSet|Grass|Twig|Moss)[0-9]+'" tools/textures/flora.py | sort -u | tr -d "'")
if [ ! -f .cache/acg/ready ]; then
  for i in $([ "$N" = 999 ] && echo 0 1 2 3 4 5 6 7); do
    curl -fsSL --retry 5 --retry-delay 45 "$HF/nyuuzyou/ambientcg/resolve/main/dataset_0$i.tar" | tar -x --wildcards --no-same-owner -C .cache/acg -f - $(for l in $LEAVES; do printf '*%s_* ' "$l"; done) 2>/dev/null || true
  done
  [ "$N" = 999 ] && touch .cache/acg/ready
fi

# Указатель всего набора большой, поэтому строки нужных сканов хранятся в репозитории.
python3 tools/textures/matsynth.py get tools/textures/scans.jsonl .cache/ms $(python3 -c "import json; [print(json.loads(l)['name']) for l in open('tools/textures/scans.jsonl')]" 2>/dev/null | head -n "$N")

for s in dev eval; do get "$HF/Fhrozen/FSD50k/resolve/main/metadata/${s}_clips_info_FSD50K.json" ".cache/fsd/${s}_clips_info_FSD50K.json"; done
python3 tools/audio_fetch.py .cache/fsd $(python3 -c "import json; [print(c['id']) for c in json.load(open('public/assets/audio_credits.json'))]" 2>/dev/null | head -n "$N")

get "$HF/allenai/objaverse/resolve/main/object-paths.json.gz" .cache/obja/paths.json.gz
[ -f .cache/obja/cars.json ] || echo '[]' > .cache/obja/cars.json
CARS=$(grep -oE "^    'car_[a-z0-9]+': \('[0-9a-f]{32}'" tools/world/cars.py | tr -d "':(," | head -n "$N")
python3 tools/world/objaverse.py get .cache/obja/cars.json .cache/obja/glb $(echo "$CARS" | awk '{print $2}')
mkdir -p .cache/cars .cache/cartex .cache/tex
for c in $(echo "$CARS" | awk '{print $1}'); do
  [ -f ".cache/cars/$c.npz" ] || "$BPY" -I tools/world/cars.py .cache/obja/glb .cache/cars "$PWD/.cache/cartex" "$c" | grep -E "МАШИНА|Error" || true
done
cp -u .cache/cartex/*.png .cache/tex/
