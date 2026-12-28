#!/usr/bin/env bash
# Камера при 30 и 60 кадрах в секунду: один и тот же заезд, три вида, пауза. Использование: camera.sh <папка>
set -euo pipefail
Q=$(cd "$(dirname "$0")" && pwd); D=$(realpath -m "$1")
for fps in 30 60; do T=600 "$Q/play.sh" "$D/$fps" "1:play;8:camera;12:camera;16:camera;20:pause;22:resume;26:exit" -pilot=110 -size=160x72 -quality=Low -fps=$fps -track="$D/$fps.csv" > /dev/null; done
python3 "$Q/camera_report.py" "$D/30.csv" "$D/60.csv" | tee "$D/camera.md"
