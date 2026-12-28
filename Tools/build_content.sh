#!/usr/bin/env bash
# Собирает Content/ из ArtSource: текстуры, материалы, модели, сцены. Порядок важен: материалы ссылаются на ID текстур, модели - на материалы.
# Использование: Tools/build_content.sh [шаги через запятую]; по умолчанию settings,textures,materials,models,collision,scenes
set -euo pipefail
cd "$(dirname "$0")/.."
STEPS=${1:-settings,textures,materials,models,collision,scenes}
has() { [[ ",$STEPS," == *",$1,"* ]]; }
if has materials; then
  has textures && Tools/editor.sh -shashki=textures
  python3 Tools/flaxcontent/game_materials.py .
  # Изредка редактор не может закрыть файл материала, который ещё держит поток загрузки, и не сохраняет его. Готовые материалы
  # второй раз не переводятся, поэтому один повтор безопасен; настоящая ошибка графа повторится и остановит сборку.
  Tools/editor.sh -shashki=materials || Tools/editor.sh -shashki=materials
  STEPS=$(echo "$STEPS" | tr , '\n' | grep -vxE "textures|materials" | paste -sd, || true)
fi
[ -z "$STEPS" ] || Tools/editor.sh -shashki="$STEPS"
