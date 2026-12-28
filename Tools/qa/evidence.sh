#!/usr/bin/env bash
# Снимки и видео из запущенной игры для отчёта и регрессии: зерно и моменты съёмки постоянны.
# Использование: evidence.sh <папка с рабочими файлами> [шаги: street,views,hits,post,screens,aspect,studio,film]
set -uo pipefail
Q=$(cd "$(dirname "$0")" && pwd); ROOT=$(cd "$Q/../.." && pwd); D=$(realpath -m "$1"); STEPS=${2:-street,views,hits,post,screens,aspect,studio,film}
OUT=${EVIDENCE:-$ROOT/Docs/Evidence}; mkdir -p "$D" "$OUT"; cd "$ROOT"; BUILD=${BUILD:-Output/LinuxDev}
has() { [[ ",$STEPS," == *",$1,"* ]]; }
jpg() { python3 - "$1" "$2" "${3:-1600}" <<'P'
import sys; from PIL import Image
im = Image.open(sys.argv[1]).convert('RGB'); w = int(sys.argv[3]); im = im if im.width <= w else im.resize((w, round(im.height * w / im.width)), 3); im.save(sys.argv[2], quality=88)
P
}
game() { T=${T:-1800} "$Q/play.sh" "$D/$1" "$2" "${@:3}" | grep -E "STATE|ОШИБКИ|PASS|rror" || true; }
scene() { mkdir -p "$D/$1"; rm -f "$D/$1"/*.png; RUN_LOG="$D/$1/run.log" Tools/run_linux.sh -t "${T:-900}" "$BUILD" -scene="$2" -shots="$D/$1" "-views=$3" "${@:4}" > /dev/null 2>&1 || echo "сцена $2: код $?"; }

if has street; then # три квартала и переходы между ними, асфальт с высоты колеса
  for i in 0 1 2; do scene street$i Test/Street "wide:-175,150,-600:-175,120,2000:58;wheel:-20,32,-120:60,8,600:52;side:-300,170,0:1600,420,1500:62" -at=$((300 + i * 1350)) -seed=5 -size=1600x720 -quality=High; for v in wide wheel side; do jpg "$D/street$i/$v.png" "$OUT/street_$((i + 1))_$v.jpg"; done; done
fi
if has views; then # три вида одного заезда
  for v in Chase Hood Cabin; do game view_$v "1:play;10:shot,v;10.1:state;10.2:exit" -pilot=120 -view=$v -size=1600x720 -quality=High; jpg "$D/view_$v/v.png" "$OUT/view_${v,,}.jpg"; done
fi
if has post; then # один и тот же замерший кадр без постобработки и с ней, затем проходы видеокарты
  game post "1:play;11:freeze;11.1:post,off;11.4:shot,off;11.5:post,on;11.8:shot,on;11.9:exit" -pilot=120 -size=1600x720 -quality=High
  jpg "$D/post/off.png" "$OUT/post_off.jpg"; jpg "$D/post/on.png" "$OUT/post_on.jpg"
fi
if has hits; then # лёгкое касание, бок, ограждение, лобовой удар
  for m in touch side barrier crash; do game hit_$m "1:play;7:mode,$m;24:state;24.1:exit" -pilot=100 -size=1280x576 -quality=High -hitshots; [ -f "$D/hit_$m/hit_1.png" ] && jpg "$D/hit_$m/hit_1.png" "$OUT/hit_$m.jpg" 1280; done
fi
if has screens; then # меню, настройки, отсчёт, пауза, итоги
  game screens "0.8:shot,menu;0.9:settings;1.5:shot,settings;1.6:settings,off;1.8:play;3.2:shot,countdown;9:pause;9.4:shot,pause;9.5:resume;9.6:mode,crash;22:shot,results;22.1:exit" -pilot=120 -size=1600x720 -quality=High -tilt=0
  for v in menu settings countdown pause results; do [ -f "$D/screens/$v.png" ] && jpg "$D/screens/$v.png" "$OUT/screen_$v.jpg"; done
fi
if has aspect; then # 4:3, 20:9 с вырезом, 21:9, 16:9
  game aspect_4x3 "1:play;8:shot,v;8.1:exit" -pilot=110 -size=1024x768 -quality=Medium; game aspect_20x9 "1:play;8:shot,v;8.1:exit" -pilot=110 -size=1600x720 -quality=Medium -safe=88,0,88,30
  game aspect_21x9 "1:play;8:shot,v;8.1:exit" -pilot=110 -size=1680x720 -quality=Medium; game aspect_16x9 "1:play;8:shot,v;8.1:exit" -pilot=110 -size=1280x720 -quality=Medium
  for v in 4x3 20x9 21x9 16x9; do jpg "$D/aspect_$v/v.png" "$OUT/aspect_$v.jpg" 1200; done
fi
if has studio; then # краска на машине, шаре и плоскости под нейтральным светом с трёх сторон
  scene studio Test/Studio "a:330,150,520:0,62,20:30;b:-420,110,-420:0,62,0:30;c:400,95,-360:0,62,0:30" -size=1600x720 -quality=High; for v in a b c; do jpg "$D/studio/$v.png" "$OUT/paint_$v.jpg" 1200; done
fi
if has film; then # видео заезда с постоянным шагом
  rm -rf "$D/film"; mkdir -p "$D/film/frames"; T=${T:-5000} game film "0.5:play;27:exit" -pilot=125 -size=960x432 -quality=High -film="$D/film/frames" -fps=30
  ffmpeg -loglevel error -y -framerate 30 -i "$D/film/frames/%05d.png" -c:v libx264 -crf 23 -preset slow -pix_fmt yuv420p "$OUT/run.mp4"
fi
