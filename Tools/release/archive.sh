#!/usr/bin/env bash
# Архив проекта без кешей и сборок: ровно то, что лежит в git на этом коммите. Использование: archive.sh [папка]
set -euo pipefail
cd "$(dirname "$0")/../.."; OUT=$(realpath -m "${1:-Output/Release}"); mkdir -p "$OUT"
[ -z "$(git status --porcelain)" ] || { echo "Есть незакоммиченные изменения: архив не соответствовал бы коммиту"; exit 1; }
V=$(python3 -c "import json;v=json.load(open('ShashkiGorod.flaxproj'))['Version'];print('%d.%d.%d'%(v['Major'],v['Minor'],v['Revision']))"); F="$OUT/ShashkiGorod-$V-project.zip"
git archive --format=zip --prefix="ShashkiGorod-$V/" -o "$F" HEAD
(cd "$OUT" && sha256sum "$(basename "$F")" | tee "$(basename "$F").sha256"); ls -la "$F"; git rev-parse HEAD
