"""Готовит звуки из реальных записей Freesound: audio.py <каталог fsd> <выход> <world.json> — режет шаги по ударам, зацикливает фон."""
import json, os, subprocess, sys
import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfiltfilt, resample_poly
from math import gcd
SRC, OUT = sys.argv[1:3]
SR = 44100
os.makedirs(OUT, exist_ok=True)
for f in os.listdir(OUT):
    os.unlink(f'{OUT}/{f}')
used = {}


def read(id, stereo=False):
    x, r = sf.read(f'{SRC}/clips/{id}.wav', always_2d=True)
    m = json.load(open(f'{SRC}/clips/{id}.wav.json'))
    x = x[:, :2] if stereo else x.mean(1, keepdims=True)
    if stereo and x.shape[1] == 1:
        x = np.repeat(x, 2, 1)
    if r != SR:
        g = gcd(SR, r); x = resample_poly(x, SR // g, r // g, axis=0)
    return x.astype(np.float64), m


def filt(x, lo=None, hi=None):
    if lo: x = sosfiltfilt(butter(3, lo, 'high', fs=SR, output='sos'), x, axis=0)
    if hi: x = sosfiltfilt(butter(3, hi, 'low', fs=SR, output='sos'), x, axis=0)
    return x


def save(name, x, m, what, q=4):
    x = np.clip(x, -.985, .985)
    sf.write('/dev/shm/a.wav', x, SR, subtype='PCM_16')
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', '/dev/shm/a.wav', '-c:a', 'libvorbis', '-q:a', str(q), f'{OUT}/{name}.ogg'], check=True)
    used.setdefault(m['id'], dict(m, files=[], changes=what))['files'].append(f'audio/{name}.ogg')
    return f'audio/{name}.ogg'


def env(x, ms=8):
    n = int(SR * ms / 1000)
    return np.sqrt(np.convolve((x ** 2).mean(1), np.ones(n) / n, 'same') + 1e-12)


def steps(name, sources, n=8, ln=.42, lo=60, hi=None, gain_db=-17, pre=.030):
    """Удары ищем по огибающей; берём отдельно стоящие, выравниваем громкость, края гасим."""
    C = []
    for id in sources:
        x, m = read(id)
        x = filt(x, lo, hi)
        e = env(x)
        i, pk = 0, np.percentile(e, 99.7)
        last = -SR
        w = int(.12 * SR)
        L = []
        while i < len(e) - int(.12 * SR):
            if e[i] > pk * .28 and i - last > .26 * SR:
                j = i + int(np.argmax(e[i:i + w]))
                a = max(0, i - int(pre * SR)); b = min(len(x), a + int(ln * SR))
                L.append((e[j] / (np.median(e[max(0, a - 2000):a + 1]) + 1e-6), x[a:b])); last = j; i = j + int(.18 * SR)
            i += 64
        L.sort(key=lambda t: -t[0])
        C.append([(c, m) for _, c in L])
    out, k = [], 0
    while len(out) < n and any(C):
        l = C[k % len(C)]; k += 1
        if not l:
            continue
        c, m = l.pop(0)
        if len(c) < .10 * SR:
            continue
        c = c.copy(); f = int(.006 * SR); t = int(.4 * len(c))
        c[:f] *= np.linspace(0, 1, f)[:, None]; c[-t:] *= (np.cos(np.linspace(0, np.pi, t)) * .5 + .5)[:, None]
        r = np.sqrt((c[:int(.22 * SR)] ** 2).mean())
        c *= 10 ** (gain_db / 20) / r
        p = np.abs(c).max()
        if p > .95:
            c = np.tanh(c / p * 1.6) / np.tanh(1.6) * .95
        out.append(save(f'{name}_{len(out)}', c, m, 'вырезаны отдельные шаги, срезан гул, выровнена громкость'))
    print(name, len(out))
    return out


def loop(name, id, a=0, b=None, lo=60, hi=None, db=-24, fade=1.5, stereo=True):
    x, m = read(id, stereo)
    x = filt(x[int(a * SR):int(b * SR) if b else None], lo, hi)
    f = int(min(fade, len(x) / SR / 4) * SR)
    t = np.linspace(0, np.pi / 2, f)[:, None]
    y = x[:-f].copy(); y[:f] = x[:f] * np.sin(t) + x[-f:] * np.cos(t)  # равномощный стык без щелчка
    y *= 10 ** (db / 20) / np.sqrt((y ** 2).mean())
    return [save(name, y, m, 'сделан бесшовный повтор, срезан гул', 3)]


def one(name, id, a=0, b=None, lo=80, hi=None, peak=.7, fi=.02, fo=.25):
    x, m = read(id)
    x = filt(x[int(a * SR):int(b * SR) if b else None], lo, hi)
    i, o = int(fi * SR), int(min(fo, len(x) / SR / 2) * SR)
    x[:i] *= np.linspace(0, 1, i)[:, None]; x[-o:] *= np.linspace(1, 0, o)[:, None]
    return [save(name, x * peak / np.abs(x).max(), m, 'обрезано, края сглажены')]


B = {}
B['step_asphalt'] = dict(files=steps('asphalt', ['431902', '270251', '76187', '166509'], 8), gain=.55)
B['step_concrete'] = dict(files=steps('concrete', ['422756', '388504', '72030', '270257'], 8), gain=.55)
B['step_soil'] = dict(files=steps('soil', ['422854', '31153'], 7, hi=9000), gain=.55)
B['step_gravel'] = dict(files=steps('gravel', ['422758', '422747', '422743', '398778'], 8), gain=.5)
B['step_grass'] = dict(files=steps('grass', ['48248', '335176', '85603', '274679'], 8), gain=.42)
B['step_metal'] = dict(files=steps('metal', ['421134'], 1), gain=.5)
B['step_stairs'] = dict(files=steps('stairs', ['425672', '209474'], 7), gain=.5)
B['step_wet'] = dict(files=steps('wet', ['215990', '335760'], 6, lo=300), gain=.4)
B['step_puddle'] = dict(files=steps('puddle', ['204013', '204017', '204034', '68729'], 7, ln=.55), gain=.6)
B['bed_city'] = dict(files=loop('bed_city', '425077', 0, None, 45, 900, -30, 2.0), gain=.55)
B['bed_yard'] = dict(files=loop('bed_yard', '387964', 0, None, 180, None, -34, 2.0), gain=.6)
B['leaves'] = dict(files=loop('leaves', '371719', 0, None, 250, None, -27, 1.0, False), gain=.55, ref=4, max=26, rolloff=1.3)
B['ac_hum'] = dict(files=loop('ac_hum', '417421', 0, None, 70, 3500, -25, 1.0, False), gain=.30, ref=1.2, max=17, rolloff=1.5)
B['drip'] = dict(files=one('drip_0', '418009', 0, 3) + one('drip_1', '418009', 5, 8) + one('drip_2', '418009', 10, 13.5), gain=.35, ref=1.0, max=11, rolloff=1.6)
B['gutter'] = dict(files=loop('gutter', '398742', 0, None, 250, 9000, -28, 1.5, False), gain=.22, ref=.9, max=9, rolloff=1.8)
B['sparrow'] = dict(files=one('sparrow_0', '30338', 0, 5, 1200) + one('sparrow_1', '30338', 7, 12, 1200) + one('sparrow_2', '30338', 14, 19.5, 1200), gain=.30, ref=4, max=55)
B['blackbird'] = dict(files=one('blackbird_0', '397061', 0, 7, 700) + one('blackbird_1', '397061', 9, 17, 700), gain=.28, ref=6, max=90)
B['crow'] = dict(files=one('crow_0', '274078', 0, 6, 300), gain=.35, ref=10, max=140, rolloff=1.0)
B['wings'] = dict(files=one('wings_0', '24639', 0, 4, 200), gain=.35, ref=2.5, max=30)
B['dog'] = dict(files=one('dog_0', '433697', 0, 7, 200, 5000), gain=.35, ref=14, max=200, rolloff=.9)
B['kids'] = dict(files=one('kids_0', '210877', 0, 10, 250, 4200, fi=1.2, fo=2.5), gain=.22, ref=12, max=200, rolloff=1.0)
B['car'] = dict(files=one('car_0', '138277', 0, 12, 60, fi=1.0, fo=2.0) + one('car_1', '257031', 0, 12, 60, fi=1.0, fo=2.0), gain=.5, ref=7, max=160, rolloff=1.1)
B['door'] = dict(files=one('door_0', '334684', 0, 6, 70), gain=.35, ref=3, max=60)
w = json.load(open(sys.argv[3]))
h = w['audioHints']
rng = np.random.default_rng(4)
E = [dict(sound='ac_hum', p=p, mode='loop') for p in h['ac'] if p[1] < 9][:16]
T = np.array(h['trees'])
pick = []
for t in T[rng.permutation(len(T))]:
    if all(np.hypot(*(t - q)) > 13 for q in pick):
        pick.append(t)
E += [dict(sound='leaves', p=[float(t[0]), 6.0, float(t[1])], mode='loop') for t in pick[:14]]
E += [dict(sound='sparrow', p=[float(t[0]), 4.5, float(t[1])], mode='random', every=[7, 34], spread=3) for t in pick[2:11]]
E += [dict(sound='blackbird', p=[float(t[0]), 9.0, float(t[1])], mode='random', every=[24, 80], spread=4) for t in pick[11:14]]
E += [dict(sound='wings', p=[float(t[0]), 3.0, float(t[1])], mode='random', every=[50, 160], spread=5) for t in pick[:3]]
for i, d in enumerate(h['doors']):
    E.append(dict(sound='drip', p=[d[0], .4, d[2]], mode='random', every=[3, 9], spread=.8))
    if i % 3 == 0:
        E.append(dict(sound='door', p=d, mode='random', every=[70, 260]))
    if i % 4 == 1:
        E.append(dict(sound='gutter', p=[d[0] + 1.5, .4, d[2]], mode='loop'))
E += [dict(sound='crow', p=[-10, 17, 20], mode='random', every=[30, 110], spread=30), dict(sound='dog', p=[75, 1, -40], mode='random', every=[45, 150], spread=15), dict(sound='kids', p=[-60, 1, -20], mode='random', every=[40, 120], spread=12)]
E += [dict(sound='car', p=[58, 1, 47], mode='random', every=[25, 75], spread=6), dict(sound='car', p=[30, 1, -95], mode='random', every=[35, 95], spread=6)]
json.dump(dict(sounds=B, beds=['bed_city', 'bed_yard'], emitters=E), open(OUT + '/../audio.json', 'w'))
json.dump(sorted(used.values(), key=lambda m: int(m['id'])), open(OUT + '/../audio_credits.json', 'w'), ensure_ascii=False, indent=1)
print('записей', len(used), 'файлов', len(os.listdir(OUT)), 'источников', len(E), f"{sum(os.path.getsize(f'{OUT}/{f}') for f in os.listdir(OUT)) / 1e6:.1f} МБ")
