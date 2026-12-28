#!/bin/sh
# Полная сборка мира: build-world.sh [bake] — с bake заново считает рассеянный свет в Cycles.
set -e
cd "$(dirname "$0")/.."
W=.cache/world; PY="python3 -B"; BPY=${BPY:-/opt/bpy-venv/bin/python}
$PY tools/world/build.py $W .cache/sky/sky.json > .cache/build.log 2>&1 || { tail -20 .cache/build.log; exit 1; }
tail -2 .cache/build.log
[ "$1" = bake ] && $BPY -I tools/world/bake.py $W .cache/sky/sky.hdr "${Q:-1.2}" 2>&1 | grep -E "^\[|Error"
$PY tools/world/lightpack.py $W .cache/tex $W/geo
for m in ground detail walls; do cmp -s $W/raw/mask_$m.png .cache/tex/mask_$m.png || cp $W/raw/mask_$m.png .cache/tex/; done
node tools/textures/encode.mjs .cache/tex public/assets/tex 4
cp .cache/tex/materials.json public/assets/materials.json
cmp -s .cache/sky/sky.hdr public/assets/sky.hdr || cp .cache/sky/sky.hdr public/assets/sky.hdr
node tools/world/optimize.mjs $W public/assets
