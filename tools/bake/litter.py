"""Опавшие листья и окурки у ног: litter.py <.cache/v3>. На странице земли лист занимает два десятка точек и вблизи размыт,
поэтому ближе десяти метров ровно поверх него лежит настоящий — изогнутая сетка с чётким снимком. Раскладка та же, что в ground_page.debris:
те же ячейки и те же случайные числа, поэтому лист при подходе не меняет места, а только становится объёмным."""
import json
import math
import os
import sys

import cv2
import numpy as np

sys.path[:0] = [os.path.dirname(os.path.abspath(__file__)), os.path.join(os.path.dirname(os.path.abspath(__file__)), '../textures')]
import ground_page as gp  # noqa: E402
import pages  # noqa: E402
import flora  # noqa: E402

S, COLS = 200, 5                                                # сторона спрайта, столбцов в атласе 1024×2048


def sprites():
    """Те же листья, что на страницах, только крупнее."""
    c = lambda n, up, pick, k: [np.concatenate([t[..., :3] * k, t[..., 5:]], -1) for t in flora.cut(n, up, S, pick=pick)]
    dry = c('LeafSet008', 'r', None, .75) + c('LeafSet011', 'u', (0, 3, 4), .8) + c('LeafSet028', 'u', (5, 9), .7)
    yel = c('LeafSet007', 'r', (0, 1, 3), .62) + c('LeafSet021', 'u', (1, 4), .7) + c('LeafSet027', 'u', (3, 6), .7) + c('LeafSet006', 'r', None, .75)
    grn = c('LeafSet004', 'u', None, .8) + c('LeafSet014', 'u', (0, 2), .8)
    return dry, yel, grn


def butt():
    """Окурок: пробковый фильтр, мятая бумага, пепел на конце. Верх картинки — обугленный край."""
    r = np.random.default_rng(5); t = np.zeros((S, S, 4), np.float32); y, x = np.mgrid[0:S, 0:S].astype(np.float32); u, v = (x - S / 2) / (S * .13), y / S
    n = cv2.GaussianBlur(r.normal(0, 1, (S, S)).astype(np.float32), (0, 0), 2.2); n /= n.std(); wob = cv2.GaussianBlur(r.normal(0, 1, (S, 1)).astype(np.float32), (0, 0), 14); wob = wob / wob.std() * .06
    inside = np.clip((1 - np.abs(u + wob)) * 12, 0, 1) * np.clip((v - .03 + .02 * n) * 40, 0, 1) * np.clip((.985 - v) * 60, 0, 1)
    paper = np.array([.50, .47, .42]) * (1 + .10 * n)[..., None]; cork = np.array([.42, .20, .07]) * (1 + .22 * (n > .9) - .10 * n)[..., None]; ash = np.array([.05, .045, .04]) * (1 + .4 * n)[..., None]
    c = np.where(v[..., None] > .66, cork, paper); k = np.clip((.10 + .03 * n - v) * 30, 0, 1)[..., None]; c = c * (1 - k) + ash * k
    c = c * (.35 + .65 * np.sqrt(np.clip(1 - (u + wob) ** 2, 0, 1)))[..., None]                                                                # круглый бок темнее
    t[..., :3] = c; t[..., 3] = inside
    return t


def run(d):
    w = gp.world(d); sets = sprites(); sets = [[np.concatenate([(s[..., :3] + (s[..., :3].mean(-1, keepdims=True) - s[..., :3]) * .25) * np.float32(k), s[..., 3:]], -1) for s in g] for g, k in zip(sets, ((.55, .52, .46), (.66, .58, .5), (.7, .7, .7)))]   # мокрый лист темнее скана
    flat = [s for g in sets for s in g] + [butt()]; base = np.cumsum([0] + [len(g) for g in sets]); print('спрайтов', len(flat))
    assert len(flat) <= COLS * 10
    A = np.zeros((2048, 1024, 4), np.float32)
    for i, s in enumerate(flat):
        y, x = i // COLS * (S + 4) + 2, i % COLS * (S + 4) + 2; A[y:y + S, x:x + S] = s
    import assemble
    out = []; rgb, a = A[..., :3], A[..., 3:]
    for l in range(5):
        out.append(pages.astc((np.concatenate([gp.srgb(np.clip(assemble.spread(rgb, a), 0, 1)), a], -1) * 255 + .5).astype(np.uint8), 6, True))
        if l < 4:
            a2 = pages.half(a).astype(np.float32); rgb = pages.half(rgb * a).astype(np.float32) / np.maximum(a2, 1e-4); a = a2
    H = np.load(d + '/height.npy'); sc = 88 / H.shape[1]; at = lambda k, x, z: w.f[k][min(4223, max(0, int((z + 80) / .03125))), min(2815, max(0, int((x + 38) / .03125)))]
    bil = lambda a, x, z, s: cv2.remap(a, ((x + 38) / s - .5).astype(np.float32)[:, None], ((z + 80) / s - .5).astype(np.float32)[:, None], cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE).reshape(len(x), -1).astype(np.float32)
    R = []
    for cz in range(-80, 52):
        for cx in range(-38, 50):
            r = np.random.default_rng(((cx + 5000) * 73856093) ^ ((cz + 5000) * 19349663))
            for _ in range(26):
                x, z, q, a_, s, k = cx + r.random(), cz + r.random(), r.random(), r.uniform(0, 6.283), r.random(), r.random()
                t0, t1, t2 = r.normal(0, .35), r.normal(0, .35), int(r.integers(0, 64)); e, inner, crown = at('edge', x, z), at('inner', x, z), at('crown', x, z); lawn = inner > 0
                if e <= 0 and not lawn:
                    continue
                if q > ((.030 + .10 * min(crown, 1) + .42 * math.exp(-e / .11) * (.35 + .65 * min(crown, 1))) if not lawn else (.10 + .30 * min(crown, 1)) * (.4 + at('leafy', x, z))):
                    continue
                if k < .60:
                    g = (0, 0, 1, 1, 2)[t2 % 5]; sp = base[g] + t2 % len(sets[g]); size = .030 + .050 * s; dim = .62 + .5 * r.random(); ang, turn, tip = a_, float(np.clip(t0, -.9, .9)), float(np.clip(t1, -.9, .9))
                elif k < .78:
                    r.normal(0, .5); continue
                elif k < .985:
                    r.random(); continue
                elif not lawn:
                    sp, size, dim, ang, turn, tip = len(flat) - 1, .029, 1., math.atan2(-math.cos(a_), math.sin(a_)) + math.pi, 0., 0.
                else:
                    continue
                dep = float(at('depth', x, z)); R.append([x, z, size * (-1 if t2 & 8 else 1), ang, sp, turn, tip, dim, dep if not lawn and dep > .004 else 0, .012 if lawn else .003])
    R = np.array(R, np.float64); x, z, dim, dep = R[:, 0], R[:, 1], R[:, 7:8], R[:, 8]; floats = dep > 0
    y = bil(H.astype(np.float32), x, z, sc)[:, 0] + np.where(floats, dep, R[:, 9]); cx, cz = x + np.sin(R[:, 3]) * np.abs(R[:, 2]) * .5, z - np.cos(R[:, 3]) * np.abs(R[:, 2]) * .5   # свет берём под серединой листа, а не под черешком
    sun = bil(w.sun, cx, cz, .02) / 255; amb = np.maximum(bil(w.sky, cx, cz, .04), .02)
    X = np.concatenate([x[:, None], y[:, None], z[:, None], R[:, 2:4], (R[:, 4] + .5 * floats)[:, None], R[:, 5:7], amb * dim, sun * dim], 1); C = {}
    for q in X:
        C.setdefault((int(math.floor(q[0] / 4)), int(math.floor(q[2] / 4))), []).append(q)
    L, cells = [], []
    for (i, j), v in sorted(C.items()):
        cells.append([i * 4, j * 4, round(min(q[1] for q in v), 2), round(max(q[1] for q in v), 2), len(L), len(v)]); L += v
    X = np.array(L, np.float32); print('листьев и окурков', len(X), 'окурков', int((X[:, 5] >= len(flat) - 1).sum()), 'ячеек', len(cells), 'больше всего', max(c[5] for c in cells), 'свет', X[:, 8:].mean(0).round(2))
    os.makedirs(d + '/out', exist_ok=True); open(d + '/out/litter.bin', 'wb').write(X.tobytes() + b''.join(out)); json.dump(dict(count=len(X), cells=cells, cols=COLS, step=S + 4, side=S), open(d + '/out/litter.json', 'w'))


if __name__ == '__main__':
    run(sys.argv[1])
