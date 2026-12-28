#!/usr/bin/env bash
# Записи звука из запущенной игры: разгон с переключениями, сброс газа, обгоны. Пишется сам микс OpenAL, без колонок.
# Использование: audio.sh <папка>. Результат: Docs/Evidence/audio_*.m4a и таблица уровней.
set -euo pipefail
Q=$(cd "$(dirname "$0")" && pwd); ROOT=$(cd "$Q/../.." && pwd); D=$(realpath -m "$1"); OUT=${EVIDENCE:-$ROOT/Docs/Evidence}; mkdir -p "$OUT"
REAL=1 T=200 "$Q/play.sh" "$D" "3:play;8:speed,45;17:speed,190;18:state;31:speed,50;32:state;40:speed,120;41:state;62:state;62.5:exit" -pilot=45 -size=160x72 -quality=Low | grep -E "speed|STATE|ОШИБ" || true
python3 - "$D" "$OUT" <<'P'
import re, subprocess, sys, wave
import numpy as np
d, out = sys.argv[1:]; w = wave.open(d + '/sound.wav'); rate, n = w.getframerate(), w.getnframes(); x = np.frombuffer(w.readframes(n), '<i2').reshape(-1, w.getnchannels()) / 32768.0
stamp = lambda s: sum(float(p) * m for p, m in zip(s.split(':'), (3600, 60, 1))); log = open(d + '/run.log', errors='replace').read(); marks = {m[2] + m[3]: stamp(m[1]) for m in re.finditer(r'\[ ([0-9:.]+) \]: \[Info\] PLAY [0-9.]+ (speed|exit) ?([0-9]*)', log)}
end = marks['exit']; at = lambda t: len(x) / rate - (end - t)
print('| Запись | Длина, с | Пик | Средний уровень, дБ | Отсчётов на пределе |\n|---|---|---|---|---|')
for name, title, a, b in (('accelerate', 'Разгон 45 - 190 км/ч с переключениями', marks['speed190'] - 1, marks['speed190'] + 12), ('lift', 'Сброс газа', marks['speed50'] - 2, marks['speed50'] + 7), ('pass', 'Обгоны в потоке', marks['speed120'] + 5, marks['speed120'] + 21)):
    i, j = int(at(a) * rate), int(at(b) * rate); s = x[i:j]; subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-ss', str(at(a)), '-t', str(b - a), '-i', d + '/sound.wav', '-c:a', 'aac', '-b:a', '160k', f'{out}/audio_{name}.m4a'], check=True)
    print(f'| {title} | {len(s) / rate:.1f} | {np.abs(s).max():.2f} | {20 * np.log10(np.sqrt((s ** 2).mean()) + 1e-9):.1f} | {int((np.abs(s) >= 0.999).sum())} |')
P
