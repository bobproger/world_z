"""Сводит результаты bake.py в карты движка: lightpack.py <каталог мира> <PNG> <каталог geo>"""
import json, sys
import cv2
import numpy as np
from scipy import ndimage as ndi
W, PNG, GEO = sys.argv[1:4]
R = W + '/raw/'
w = json.load(open(W + '/world.json'))
LUM = np.array([.2126, .7152, .0722])


def fill(a, bad):
    """Точки внутри стен и под бордюрами берут значение ближайшей открытой точки, иначе вдоль стен ляжет чёрная кайма."""
    i = ndi.distance_transform_edt(bad, return_distances=False, return_indices=True)
    return a[tuple(i)]


def smooth(a, s):
    return np.stack([cv2.GaussianBlur(a[..., c], (0, 0), s) for c in range(3)], -1)


def png(name, a):
    s = float(np.percentile(a, 99.8)) * 1.05
    cv2.imwrite(f'{PNG}/{name}.png', (np.sqrt(np.clip(a / s, 0, 1)) * 255 + .5).astype('u1')[..., ::-1])
    return round(s, 4)


def calm(a):
    """Глаз и камера подстраиваются под тень: синеву неба оставляем, но слабее."""
    y = (a @ LUM)[..., None]
    return y + (a - y) * .70


g = calm(np.load(R + 'light_ground.npy').astype(np.float32))
l = g @ LUM
close = ndi.grey_closing(ndi.median_filter(l, 3), 7)
bad = (l < close * .72) | (l < .05)
gz, gx = np.mgrid[0:l.shape[0], 0:l.shape[1]].astype(np.float32)
x0, z0, iw, ih = w['light']['ground']['rect']
gx, gz = x0 + (gx + .5) / l.shape[1] / iw, z0 + (gz + .5) / l.shape[0] / ih
for k, v in w['instances'].items():  # под машиной темно по-настоящему, это не ошибка запекания
    if k.startswith('car_'):
        for q in np.array(v).reshape(-1, 8):
            bad &= (gx - q[0]) ** 2 + (gz - q[2]) ** 2 > 2.6 ** 2
g = smooth(fill(g, bad), .7)
w['light']['ground'].update(url='tex/light_ground.ktx2', scale=png('light_ground', g))
f = calm(np.load(R + 'light_walls.npy').astype(np.float32))
f = smooth(fill(f, (f @ LUM) < .012), .7)
f = f + np.float32(.15) * np.percentile(g @ LUM, 90) * np.exp(-(f @ LUM)[..., None] / .30)  # многократные отскоки между листвой и стеной, которых упрощённая крона не даёт
w['light']['walls'].update(url='tex/light_walls.ktx2', scale=png('light_walls', f))
p = calm(np.load(R + 'light_probe.npy').astype(np.float32))  # [2, ny, nz, nx, 3]
for k in range(2):
    for y in range(p.shape[1]):
        q = p[k, y]
        t = q @ LUM
        q = fill(q, t < (.10 if k == 0 else .035) * np.median(t[t > .02]))
        p[k, y] = smooth(q, .55)
s = float(np.percentile(p, 99.8)) * 1.05
v = np.sqrt(np.clip(p / s, 0, 1)) * 255 + .5
v = np.concatenate([v[0], v[1]], 0).transpose(1, 0, 2, 3)  # [nz, 2·ny, nx]: ось Y текстуры — высота, затем половина
out = np.full((*v.shape[:3], 4), 255, 'u1'); out[..., :3] = v
out.tofile(GEO + '/probe.bin')
w['light']['probe'].update(dims=[v.shape[2], v.shape[1], v.shape[0]], scale=round(s, 4))
w['light']['open'] = round(float(np.percentile(g @ LUM, 90)), 4)
json.dump(w, open(W + '/world.json', 'w'), ensure_ascii=False, separators=(',', ':'))
print({k: v for k, v in w['light'].items()})
