#!/bin/sh
# Скачивает исходники ассетов в .cache (около 2 ГБ) — нужно только для пересборки мира, для игры и APK всё уже лежит в public/assets.
# N=1 tools/fetch-sources.sh — по одному файлу каждого вида, чтобы проверить доступ.
set -e
cd "$(dirname "$0")/.."
HF=https://huggingface.co/datasets
BPY=${BPY:-/opt/bpy-venv/bin/python}
N=${N:-999}
get() { [ -s "$2" ] || { mkdir -p "$(dirname "$2")"; curl -fsSL --retry 5 --retry-delay 10 -o "$2.part" "$1" && mv "$2.part" "$2"; }; }

SKY=kloofendal_48d_partly_cloudy_puresky
get "$HF/leodriesch/open-hdri-1k/resolve/main/data/polyhaven/$SKY/${SKY}_1k.exr" .cache/hd/k48.exr
python3 tools/world/sky.py .cache/hd/k48.exr .cache/sky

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
