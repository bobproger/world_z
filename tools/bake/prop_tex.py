"""Слои материалов предметов 1024×1024: prop_tex.py <куда>. Цвет — sRGB, альфа — «под краской»: где 1, цвет берётся из вершины, где 0, виден сам скан (ржавчина, дерево, шпаклёвка)."""
import json, os, sys
import cv2
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from scans import LUM, Noise, Scan, lin, read, smooth, srgb, wrap  # noqa: E402
import pages  # noqa: E402

N = 1024
# имя: (номер, сторона плитки в метрах, блеск)
LAYERS = dict(paint=(0, 1.3, .55), worn=(1, 1.1, .40), rust=(2, 1.0, .12), zinc=(3, 1.2, .45), wood=(4, .9, .30), plastic=(5, .8, .55), concrete=(6, 1.7, .12), curb=(7, 1.3, .22), brick=(8, 1.0, .08), plaster=(9, 1.8, .08),
              bark_rough=(10, 1.1, .10), bark_birch=(11, 1.2, .12), bark_smooth=(12, 1.0, .14), bark_brown=(13, .9, .08), cloth=(14, .5, .05), prints=(15, 1.0, .25), felt=(16, 1.4, .15), rubber=(17, .6, .25))
CARS = ['car_2104', 'car_2105', 'car_2107', 'car_hatch', 'car_logan', 'car_sedan', 'car_uaz', 'car_volga']
for i, c in enumerate(CARS):
    LAYERS[c] = (18 + i, 0, .9)


def sc(name, mean=None, tile=1.0, **k):
    s = Scan(name, tile, tile / N, mean=mean, **k); return cv2.resize(s.c, (N, N)), cv2.resize(s.h, (N, N))


def rgba(c, a):
    return np.dstack([c, np.broadcast_to(np.asarray(a, np.float32), c.shape[:2])]).astype(np.float32)


def cavity(h, k=.35):
    pad = 64; d = h - wrap(lambda q: cv2.GaussianBlur(q, (0, 0), 5), h, pad); return np.clip(1 + k * d, .4, 1.3)[..., None]


def grain(seed, fx, fy):
    """Волокно дерева: шум, растянутый вдоль доски и замкнутый по краям."""
    r = np.random.default_rng(seed); a = r.random((fy, fx)).astype(np.float32); a = np.tile(a, (3, 3)); a = cv2.resize(a, (N * 3, N * 3), interpolation=cv2.INTER_CUBIC); return a[N:2 * N, N:2 * N] - .5


def build():
    L = {}
    d012, h012 = sc('PaintedMetal012', .5, sat=0, even=.9); r3, _ = sc('Rust003', .075, sat=1.0); r6, h6 = sc('Rust006', .085, sat=1.0)
    c10 = cv2.resize(read('PaintedMetal010', 'Color'), (N, N)); chip = smooth(.12, .35, c10[..., 0] - c10[..., 2])
    dust, _ = sc('PaintedPlaster012', .5, sat=0, contrast=.8)
    # краска почти целая: редкие сколы и точки ржавчины
    e = cv2.erode(chip.astype(np.float32), np.ones((5, 5)))
    halo = wrap(lambda q: cv2.GaussianBlur(q, (0, 0), 7), e, 64)
    p = dust * .8 + .1; p = p * (1 - .35 * halo[..., None] * np.array([.3, .8, 1.3], np.float32))
    L['paint'] = rgba(p * (1 - e[..., None]) + r6 * e[..., None], 1 - e)
    c6 = cv2.resize(read('PaintedMetal006', 'Color'), (N, N)); m = smooth(-.02, .05, c6[..., 0] - c6[..., 1] * .9); g = (c6 @ LUM)[..., None]
    keep = g / np.maximum(g[m < .5].mean(), .01) * .5; keep = keep * (1 - .30 * wrap(lambda q: cv2.GaussianBlur(q, (0, 0), 9), m, 64)[..., None] * np.array([.2, .8, 1.3], np.float32))
    L['worn'] = rgba(np.clip(keep, .05, .95) * (1 - m[..., None]) + np.clip(c6 * 1.0, .02, .4) * m[..., None], 1 - m)
    L['rust'] = rgba((r3 * .5 + r6 * .5) * cavity(h6) * .85, 1)
    z, _ = sc('Concrete015', .40, sat=.2, contrast=1.4); L['zinc'] = rgba(z * (1 + .25 * grain(3, 90, 5))[..., None], 1)
    # облупившаяся краска по дереву: трещины вдоль волокна
    f = grain(5, 260, 6) + .6 * grain(6, 120, 4); k = grain(7, 26, 5) + .8 * f; k = (k - k.min()) / np.ptp(k); cr = smooth(.80, .86, k); hair = smooth(.62, .8, f - f.min()) * .0
    wood = np.array([.20, .165, .125], np.float32) * (1 + .9 * f)[..., None]; pnt = dust * (1 + .10 * f)[..., None] * .95
    ed = np.clip(wrap(lambda q: cv2.GaussianBlur(q, (0, 0), 2.2), cr.astype(np.float32), 32) - cr, 0, 1)
    L['wood'] = rgba(pnt * (1 - .5 * ed[..., None]) * (1 - cr[..., None]) + wood * cr[..., None], 1 - cr)
    L['plastic'] = rgba(dust * .5 + .25, 1)
    a, ha = sc('ms:acg_concrete_039', .19, sat=.55, contrast=1.15); b, hb = sc('ph:concrete_wall_008', .17, sat=.6, contrast=1.1); w = np.clip(.5 + 1.5 * (ha - hb), 0, 1)[..., None]
    L['concrete'] = rgba((a * w + b * (1 - w)) * cavity(ha), 1)
    a, ha = sc('Concrete025', .19, sat=.6, hue=(1.04, 1, .94), contrast=1.1); b, hb = sc('ph:rough_concrete', .165, sat=.55, contrast=1.2); w = np.clip(.45 + 1.2 * hb, 0, 1)[..., None]
    L['curb'] = rgba((a * w + b * (1 - w)) * cavity(ha, .5), 1)
    T = '.cache/tex'
    im = lambda n: lin(cv2.resize(cv2.imread(f'{T}/{n}', cv2.IMREAD_UNCHANGED)[..., [2, 1, 0]], (N, N), interpolation=cv2.INTER_AREA).astype(np.float32) / 255)
    L['brick'] = rgba(im('s_brick_c.png') * .5, 1)
    a, h = sc('ms:th_plastered_wall', .5, sat=.3); L['plaster'] = rgba(a * .7 + dust * .3, 1)
    for n, s, mean, k in (('bark_rough', 'ph:bark_brown_02', .085, dict(sat=.8, contrast=1.25)), ('bark_birch', None, 0, 0), ('bark_smooth', 'Bark007', .13, dict(sat=.6)), ('bark_brown', 'ph:bark_brown_01', .075, dict(sat=.8, contrast=1.2))):
        if s:
            c, h = sc(s, mean * .5, **k); L[n] = rgba(c * cavity(h, .9), 1)
    f = [x for x in ('s_bark_birch_c.png',) if os.path.exists(f'{T}/{x}')]
    c, h = sc('Bark009', .17, sat=.35, contrast=.8); s1 = grain(11, 9, 90) + .7 * grain(12, 5, 34) + .5 * grain(13, 60, 260); mk = smooth(.55, .72, (s1 - s1.min()) / np.ptp(s1))[..., None]
    L['bark_birch'] = rgba(im(f[0]) * .5 if f else c * (1 - mk) + np.array([.018, .015, .012], np.float32) * mk, 1)
    wv = (np.sin(np.arange(N) * np.pi * 2 * 128 / N)[None] * np.sin(np.arange(N) * np.pi * 2 * 128 / N)[:, None]).astype(np.float32); L['cloth'] = rgba(np.full((N, N, 3), .5, np.float32) * (1 + .10 * wv)[..., None], 1)
    s, q = im('s_signs_c.png'), im('s_paper_c.png'); pr = np.zeros((N, N, 3), np.float32); pr[:, :512] = cv2.resize(s, (512, N), interpolation=cv2.INTER_AREA); pr[:, 512:] = cv2.resize(q, (512, N), interpolation=cv2.INTER_AREA); L['prints'] = rgba(pr * .5, 1)
    a, _ = sc('ph:clean_asphalt' if read('ph:clean_asphalt', 'Color') is not None else 'Asphalt015', .5, sat=.3); L['felt'] = rgba(a, 1)
    L['rubber'] = rgba(dust * .6 + .2, 1)
    for c in CARS:
        # у машин альфа — гладкость лака: краска зеркалит, пластик и резина нет
        r = cv2.imread(f'{T}/s_{c}_n.png', cv2.IMREAD_UNCHANGED); r = cv2.resize(r[..., 0], (N, N), interpolation=cv2.INTER_AREA).astype(np.float32) / 255
        L[c] = rgba(np.clip(im(f's_{c}_c.png'), .004, 1) * .5, np.clip(1.15 - r * 1.25, .02, 1))
    return L


if __name__ == '__main__':
    out = sys.argv[1]; L = build(); O = [None] * len(LAYERS)
    for k, (i, _, _) in LAYERS.items():
        O[i] = L[k]
    B = b''
    for a in O:
        q = np.dstack([a[..., :3], a[..., 3:]])
        for l in pages.levels(q, 8):
            B += pages.astc(np.dstack([(np.clip(srgb(np.clip(l[..., :3], 0, 1)), 0, 1) * 255 + .5), l[..., 3] * 255 + .5]).astype(np.uint8), 6, True)
    open(out + '/prop_tex.bin', 'wb').write(B); json.dump(LAYERS, open(out + '/prop_layers.json', 'w'))
    s = [np.dstack([srgb(np.clip(a[..., :3], 0, 1)) * 255]).astype('u1')[::4, ::4, ::-1] for a in O]
    while len(s) % 9:
        s.append(np.zeros_like(s[0]))
    if len(sys.argv) > 2:
        cv2.imwrite(sys.argv[2], np.vstack([np.hstack(s[i:i + 9]) for i in range(0, len(s), 9)]))
    print('слоёв', len(O), len(B) // 1024, 'КБ')
