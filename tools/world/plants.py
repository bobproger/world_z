"""Деревья, кусты, трава и сорняки. Ветвление породное: свой угол, длина и изгиб ветвей на каждом уровне, толщина — по закону Леонардо.
Кора у комля — настоящий рельеф по карте высот скана, корни выходят из ствола и уходят в землю."""
import functools, math, os
import cv2
import numpy as np
from scipy.spatial import cKDTree
from geo import Geo, norm

GOLD = math.pi * (3 - math.sqrt(5))


@functools.lru_cache(8)
def bark_height(path):
    """Высоты скана коры без крупных перепадов: 0,5 — средний уровень."""
    h = cv2.imread(path, cv2.IMREAD_UNCHANGED)
    h = (h[..., 0] if h.ndim == 3 else h).astype(np.float32)
    h = cv2.resize(h, (512, 512), interpolation=cv2.INTER_AREA)
    lo, hi = np.percentile(h, (1, 99))
    h = np.clip((h - lo) / max(1e-6, hi - lo), 0, 1)
    return h - cv2.GaussianBlur(np.pad(h, 128, 'wrap'), (0, 0), 60)[128:-128, 128:-128]


# Сканы коры: файл высот, ширина скана (м), глубина рельефа (м). Те же размеры стоят в tools/textures/pack.py.
BARK = {
    'bark_rough': ('.cache/ph/bark_brown_01_disp_1k.png', 1.00, .030),
    'bark_smooth': ('.cache/ms/cgbc_bark_001/height.png', .70, .010),
    'bark_brown': ('.cache/ph/bark_brown_02_disp_1k.png', 1.00, .024),
    'bark_birch': ('.cache/ms/acg_bark_009/height.png', .50, .008),
}


def rotate(d, ax, a):
    return d * math.cos(a) + np.cross(ax, d) * math.sin(a) + ax * np.dot(ax, d) * (1 - math.cos(a))


def side_of(d, roll):
    """Направление поперёк ветви под углом roll вокруг неё."""
    u = np.cross(d, [0, 1.0, 0])
    if np.linalg.norm(u) < 1e-3:
        u = np.array([1.0, 0, 0])
    u = u / np.linalg.norm(u)
    v = np.cross(u, d)
    return u * math.cos(roll) + v * math.sin(roll)


def shoot(rng, p, d, L, step, up, gnarl, droop=0.0):
    """Ветвь: чуть виляет, тянется к свету, конец тяжелеет и опускается."""
    n = max(3, int(math.ceil(L / step)) + 1)
    P = [np.array(p, float)]
    d = norm(np.array(d, float))
    w = np.zeros(3)
    for i in range(1, n):
        t = i / (n - 1)
        w = w * .72 + rng.normal(0, gnarl, 3)
        d = norm(d + w + np.array([0, up * (1 - t) - droop * t * t, 0]))
        P.append(P[-1] + d * L / (n - 1))
    return np.array(P)


ENVELOPE = {  # радиус кроны по высоте: 0 — низ кроны, 1 — макушка
    'round': lambda t: np.interp(t, [0, .12, .40, .75, 1], [.52, .84, 1, .72, .10]),
    'oval': lambda t: np.interp(t, [0, .15, .45, .8, 1], [.50, .80, 1, .62, .08]),
    'column': lambda t: np.interp(t, [0, .2, .5, .85, 1], [.55, .92, 1, .62, .10]),
    'bush': lambda t: np.interp(t, [0, .3, .7, 1], [.85, 1, .9, .3]),
}


def skeleton(rng, s):
    """Список ветвей: dict(P, level, parent, at). Узлы достаточно частые, чтобы изгиб был плавным."""
    H, clear, R = s['height'], s['clear'], s['radii']
    env = ENVELOPE[s.get('form', 'round')]
    B = []
    stems = s.get('stems', 1)
    leaders = []
    if stems > 1:
        for k in range(stems):
            a = k * GOLD + rng.uniform(-.3, .3)
            out = np.array([math.cos(a), 0, math.sin(a)])
            tilt = rng.uniform(.10, .62) * s.get('spread', 1)
            h = H * rng.uniform(.72, 1.0) * math.cos(tilt * .5)
            P = shoot(rng, out * s['base_r'] * rng.random() + [0, -.06, 0], norm(out * math.tan(tilt) + [0, 1, 0]), h, .14, .02, .05, .06)
            B.append(dict(P=P, level=0, parent=-1, at=0)); leaders.append((len(B) - 1, 0.0))
    else:
        fork = s.get('fork', 0)
        lean = np.array([rng.normal(0, s.get('lean', .03)), 1, rng.normal(0, s.get('lean', .03))])
        P = shoot(rng, (0, -.18, 0), lean, H * (fork or .985) + .18, .22, .03, s.get('wander', .012))
        B.append(dict(P=P, level=0, parent=-1, at=0)); leaders.append((0, clear / H))
        if fork:  # ствол делится на несколько восходящих скелетных ветвей — так растут старые липы и клёны
            m = s.get('limbs', 4)
            d0 = norm(P[-1] - P[-2])
            a0 = rng.uniform(0, 6.28)
            for k in range(m):
                a = a0 + k * 2 * math.pi / m + rng.normal(0, .28)
                tilt = rng.uniform(.26, .62) if k else rng.uniform(.04, .16)
                at = len(P) - 1 - (0 if k < 2 else int(rng.integers(1, 4)))
                d = rotate(d0, side_of(d0, a), tilt)
                L = (H - P[at][1]) * rng.uniform(.82, 1.0) / math.cos(tilt * .8)
                B.append(dict(P=shoot(rng, P[at], d, L, .24, .055, .035), level=0, parent=0, at=at)); leaders.append((len(B) - 1, 0.0))
    # Скелетные ветви первого порядка по спирали, длина — до огибающей кроны.
    n1, roll = s['n1'], rng.uniform(0, 6.28)
    for li, t0 in leaders:
        P = B[li]['P']
        y0, y1 = P[0][1], P[-1][1]
        cnt = max(3, int(round(n1 * (y1 - max(y0, clear)) / (H - clear))))
        for k in range(cnt):
            t = (k + rng.uniform(.15, .85)) / cnt
            y = max(y0 + .1 * (y1 - y0), clear) + (y1 - max(y0 + .1 * (y1 - y0), clear)) * t ** .92
            i = int(np.clip(np.searchsorted(P[:, 1], y), 1, len(P) - 2))
            d = norm(P[i + 1] - P[i - 1])
            roll += GOLD + rng.normal(0, .35)
            h = np.clip((P[i][1] - clear) / (H - clear), 0, 1)
            ang = s['a1'][0] + (s['a1'][1] - s['a1'][0]) * h + rng.normal(0, .10)
            dd = rotate(d, side_of(d, roll), ang)
            out = np.hypot(dd[0], dd[2])
            reach = env(min(1, h + .10)) * R - np.dot(P[i][[0, 2]], norm(dd[[0, 2]] + 1e-9))
            L = np.clip(reach / max(.35, out) * rng.uniform(.70, 1.06), .35, R * 1.5)
            if rng.random() < s.get('bare', .06):
                L *= .35  # отмершие и обломанные
            B.append(dict(P=shoot(rng, P[i], dd, L, max(.10, L / 9), s['up1'], s['gnarl'], s.get('droop', 0)), level=1, parent=li, at=i))
    # Второй порядок: почти в плоскости ветви, поочерёдно.
    for bi in [i for i, b in enumerate(B) if b['level'] == 1]:
        P = B[bi]['P']
        L = np.linalg.norm(np.diff(P, axis=0), axis=1).sum()
        cnt = int(L / s['gap2'])
        r0 = rng.uniform(-.5, .5)
        for k in range(cnt):
            t = .20 + .74 * (k + rng.uniform(.2, .8)) / cnt
            i = int(np.clip(round(t * (len(P) - 1)), 1, len(P) - 2))
            d = norm(P[i + 1] - P[i - 1])
            dd = rotate(d, side_of(d, (0 if k % 2 else math.pi) + r0 + rng.normal(0, .45)), rng.uniform(.55, .95))
            l2 = np.clip(L * (1 - t) * .62 + s['tip2'] * rng.uniform(.6, 1.2), .15, L * .6)
            B.append(dict(P=shoot(rng, P[i], dd, l2, max(.10, l2 / 5), s['up1'] * .8, s['gnarl'] * 1.4, s.get('droop', 0) * 1.6), level=2, parent=bi, at=i))
    return B


def radii(B, r_trunk, tip=.0035, e=2.3):
    """Сечение ветви равно сумме сечений того, что она несёт."""
    kids = {}
    for i, b in enumerate(B):
        if b['parent'] >= 0:
            kids.setdefault(b['parent'], []).append(i)
    acc = [None] * len(B)

    def load(i):
        n = len(B[i]['P'])
        a = np.linspace(1.0 + .25 * n, 1.0, n)  # сама ветвь тоже тяжелеет к основанию
        for k in kids.get(i, []):
            w = load(k)
            a[:B[k]['at'] + 1] += w
        acc[i] = a
        return a[0]
    roots = [i for i, b in enumerate(B) if b['parent'] < 0]
    top = max(load(i) for i in roots)
    for i, b in enumerate(B):
        b['R'] = tip + (acc[i] ** (1 / e) - 1) * (r_trunk - tip) / (top ** (1 / e) - 1)


def supple(P, R, m=2):
    """Плавный побег через те же узлы (Катмулл — Ром): листья, посаженные на узлы, остаются на ветке."""
    Q = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]])
    t = np.linspace(0, 1, m, endpoint=False)[None, :, None]
    a, b, c, d = (Q[i:len(Q) - 3 + i, None] for i in range(4))
    C = .5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3)
    x = np.arange((len(P) - 1) * m + 1) / m
    return np.vstack([C.reshape(-1, 3), P[-1:]]), np.interp(x, np.arange(len(P)), R)


def tube(g, mat, P, R, seg, paint, lobes=None, relief=None, size=1.0, rng=None, uoff=0.0, wav=.04):
    """Труба вдоль ветви. lobes — корневые наплывы у комля, relief — карта высот коры."""
    n = len(P)
    T = norm(np.gradient(P, axis=0))
    u = norm(np.cross(T[0], [0, 0, 1.0]) + 1e-9)
    a = np.linspace(0, 2 * np.pi, seg + 1)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]) + uoff
    f1, f2 = (rng.uniform(0, 6.28, 2) if rng is not None else (0, 0))
    per = 2 * math.pi * float(np.median(R[:max(1, n // 3)]))
    reps = max(1, round(per / size)) * size if per > size * .5 else per
    ring, U = [], []
    for i in range(n):
        u = norm(u - T[i] * np.dot(u, T[i])); v = np.cross(T[i], u)
        d = np.cos(a)[:, None] * u + np.sin(a)[:, None] * v
        k = 1 + wav * np.sin(a * 2 + f1 + L[i] * .9) + wav * .7 * np.sin(a * 5 + f2 + L[i] * 2.1)
        r = R[i] * k
        if lobes is not None:
            y = max(0, P[i][1])
            wa = np.arctan2(d[:, 2], d[:, 0])
            for la, lw, ls in lobes:
                q = np.angle(np.exp(1j * (wa - la)))
                r = r + ls * math.exp(-y / .17) * np.exp(-(q / lw) ** 2) + ls * .30 * math.exp(-y / .62) * np.exp(-(q / (lw * 1.6)) ** 2)
        if relief is not None:
            H, depth, fade = relief
            uu, vv = a / (2 * np.pi) * reps / size, L[i] / size
            r = r + H[(int(vv * 512) % 512), (uu * 512).astype(int) % 512] * depth * fade[i]
        r[-1] = r[0]
        ring.append(P[i] + d * r[:, None]); U.append(np.stack([a / (2 * np.pi) * reps, np.full(seg + 1, L[i])], 1))
    V = np.stack(ring)
    # Нормали — по самой поверхности: рельеф коры и наплывы дают настоящую светотень.
    du = np.roll(V[:, :-1], -1, 1) - np.roll(V[:, :-1], 1, 1)
    du = np.concatenate([du, du[:, :1]], 1)
    dv = np.gradient(V, axis=0)
    N = norm(np.cross(dv, du))
    if np.einsum('ij,ij->', N[0], V[0] - P[0]) < 0:
        N = -N
    w = seg + 1
    i, j = np.meshgrid(np.arange(n - 1), np.arange(seg), indexing='ij')
    q = (i * w + j).ravel()
    I = np.stack([q, q + 1, q + w + 1, q, q + w + 1, q + w], 1).reshape(-1, 3)
    V, N = V.reshape(-1, 3), N.reshape(-1, 3)
    if np.dot(np.cross(V[I[0, 1]] - V[I[0, 0]], V[I[0, 2]] - V[I[0, 0]]), N[I[0, 0]]) < 0:
        I = I[:, ::-1]
    pt = np.repeat(paint, w, 0)
    g.add(mat, V, N, np.concatenate(U), I, pt)


TWIG = [(0, 0), (.5, 0), (0, .5)]                                  # побеги крупно
CLUMP = [(.5, .5), (.75, .5), (.5, .75), (.75, .75)]               # скопления листвы


def cards(g, mat, at, dirs, size, nrm, rng, paint, cells, cell, fold=2):
    """Карточки с побегами: сложены вдоль жилки и прогнуты под весом; нормаль смотрит туда, откуда приходит свет."""
    n = len(at)
    if not n:
        return
    size = np.broadcast_to(size, n)
    d = norm(dirs)
    s = norm(np.cross(d, norm(rng.normal(size=(n, 3)) + [0, 1.2, 0])))
    up = np.cross(s, d)
    flip = up[:, 1] < 0
    up[flip] *= -1; s[flip] *= -1
    h, w = size[:, None], size[:, None] * .5
    base = at - d * h * .06
    c = np.array(cells)[rng.integers(0, len(cells), n)]
    mir = rng.random(n) < .5
    V, UV = [], []
    ys = np.linspace(0, 1, fold + 1)
    xs = (-1, 0, 1) if fold else (-1, 1)
    if not fold:
        ys = np.array([0., 1.])
    for x in xs:
        for y in ys:
            V.append(base + s * w * x - up * w * .26 * abs(x) * (fold > 0) + d * h * y - np.array([0, 1, 0]) * h * .16 * y * y)
            UV.append(np.stack([c[:, 0] + cell * np.where(mir, 1 - x, 1 + x) / 2, c[:, 1] + cell * (1 - y)], 1))
    my = len(ys)
    F = []
    for a in range(len(xs) - 1):
        for b in range(my - 1):
            q = a * my + b
            F += [[q, q + my, q + my + 1], [q, q + my + 1, q + 1]]
    m = len(V)
    V, UV = np.stack(V, 1).reshape(-1, 3), np.stack(UV, 1).reshape(-1, 2)
    P = np.repeat(paint, m, 0)
    P[:, 2] *= np.tile(np.tile(.45 + .75 * ys, len(xs)), n)
    N = np.repeat(norm(nrm * .8 + up * .45), m, 0)
    I = (np.arange(n)[:, None, None] * m + np.array(F)).reshape(-1, 3)
    o = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
    I[o] = I[o][:, ::-1]
    g.add(mat, V, N, UV, I, P)


def light_in_crown(Q, S, k=.62, step=.32, n=26, steps=11):
    """Сколько неба видит точка кроны и откуда: лучи сквозь листву. Возвращает затенение и среднее направление света."""
    lo = S.min(0) - 1
    vs = .4
    dim = np.ceil((S.max(0) + 1 - lo) / vs).astype(int)
    D = np.zeros(dim)
    np.add.at(D, tuple(((S - lo) / vs).astype(int).T), 1.0)
    D = cv2.blur(D.reshape(dim[0], -1).astype(np.float32), (1, 1)).reshape(dim)
    i = np.arange(n) + .5
    ph, z = i * GOLD, 1 - i / n * 1.25
    W = np.stack([np.cos(ph) * np.sqrt(np.clip(1 - z * z, 0, 1)), z, np.sin(ph) * np.sqrt(np.clip(1 - z * z, 0, 1))], 1)
    ao, bent = np.zeros(len(Q)), np.zeros((len(Q), 3))
    for w in W:
        t = np.zeros(len(Q))
        for j in range(1, steps + 1):
            c = ((Q + w * step * j - lo) / vs).astype(int)
            ok = np.all((c >= 0) & (c < dim), 1)
            t[ok] += D[tuple(c[ok].T)]
        T = np.exp(-t * k / 3) * (.45 + .55 * max(0, w[1]))
        ao += T; bent += T[:, None] * w
    return ao / ao.max(), norm(bent + 1e-6)


def tree(seed, height, clear, radii_, r_trunk, leaf, bark, **s):
    rng = np.random.default_rng(seed)
    s = dict(dict(height=height, clear=clear, radii=radii_, n1=20, a1=(1.15, .55), up1=.05, gnarl=.05, gap2=.30, tip2=.42, base_r=0.0, form='round', card=.58, dense=1.0, flare=1.0, leaves=2200), **s)
    B = skeleton(rng, s)
    radii(B, r_trunk)
    bush = s.get('stems', 1) > 1
    # Точки роста: вдоль ветвей второго порядка и на концах первого
    at, di, ph = [], [], []
    for b in B:
        b['phase'] = rng.random()
        P = b['P']
        L = np.linalg.norm(np.diff(P, axis=0), axis=1).sum()
        if b['level'] == 0 and not bush:
            continue
        f0 = .12 if b['level'] == 2 else (.30 if bush and b['level'] == 0 else .62)
        cnt = max(1, int(L * (1 - f0) / s['card'] * (5.2 if b['level'] == 2 else 3.4) * s['dense']))
        for k in range(cnt):
            t = f0 + (1 - f0) * (k + rng.random()) / cnt
            x = t * (len(P) - 1); i = min(len(P) - 2, int(x))
            p = P[i] + (P[i + 1] - P[i]) * (x - i)
            d = norm(P[i + 1] - P[i])
            dd = rotate(d, side_of(d, (k % 2) * math.pi + rng.normal(0, .7)), rng.uniform(.25, 1.0) * (1 - .6 * (k == cnt - 1)))
            at.append(p); di.append(norm(dd + [0, .12, 0])); ph.append(b['phase'])
    at, di, ph = np.array(at), np.array(di), np.array(ph)
    if len(at) > s['leaves']:  # лишние побеги убираем равномерно, остальные чуть крупнее: крона остаётся такой же плотной
        pick = np.sort(rng.choice(len(at), s['leaves'], replace=False)); at, di, ph = at[pick], di[pick], ph[pick]
    sc = 1 if not bush else .30
    ao, bent = light_in_crown(at / sc, at / sc)
    low = np.clip((at[:, 1] - clear) / (height - clear), 0, 1)
    lods = []
    lobes = None
    if not bush:
        m = int(rng.integers(5, 8))
        a0 = rng.uniform(0, 6.28)
        lobes = [(a0 + i * 6.283 / m + rng.normal(0, .22), rng.uniform(.20, .34), r_trunk * rng.uniform(.45, 1.05) * s['flare']) for i in range(m)]
    hp, size, depth = BARK[bark]
    depth *= min(1, r_trunk / .15)
    dirt = lambda y: np.exp(-np.maximum(y, 0) / .55)
    for lod, (rmin, seg) in enumerate(((.0080, 11), (.015, 7), (.034, 5), (.07, 4))):
        g = Geo()
        for bi, b in enumerate(B):
            P, R = b['P'], b['R']
            k = int(np.count_nonzero(R >= rmin * (1 if not bush else .45)))
            if k < 2:
                continue
            whip = lod == 0 and height < 4 and R.max() < .02  # гибкие побеги у самых глаз
            if whip:  # доводим до конца и сводим на нет: обрезанный прут выглядит проволокой
                k = min(len(P), k + 3)
            P, R = P[:k].copy(), R[:k].copy()
            if whip:
                R *= np.interp(np.linspace(0, 1, k), [0, .55, 1], [1, .85, .28])
            if b['parent'] >= 0:  # ветвь выходит изнутри материнской, у основания — воротник
                R[0] *= 1.28
                pr = B[b['parent']]['R'][b['at']]
                R[:2] = np.minimum(R[:2], pr * .98)
            if whip:
                P, R = supple(P, R)
            elif len(P) > 4 and (lod or R.max() < .02):
                q = np.unique(np.r_[0:len(P):max(2, lod + 1), len(P) - 1]); P, R = P[q], R[q]
            y = P[:, 1]
            inside = np.interp(y, [clear, clear + .5, height], [1, .72, .8])
            pt = np.stack([inside, .20 * dirt(y), dirt(y) * .9, np.full(len(P), b['phase'])], 1)
            sg = seg if R.max() > .07 else max(4, seg * 2 // 3) if R.max() > .03 else 4 if lod == 0 and R.max() > .016 else 3
            trunk = b['parent'] < 0 and not bush
            if trunk and lod == 0:  # комель до 2,6 м — частая сетка с рельефом коры
                hh = np.arange(-.18, 2.62, .044)
                Pf = np.stack([np.interp(hh, P[:, 1], P[:, c]) for c in range(3)], 1)
                Rf = np.interp(hh, P[:, 1], R)
                fade = np.clip((2.60 - hh) / .30, 0, 1)
                pf = np.stack([np.interp(hh, [-.1, .04, .30], [.45, .68, 1]), .30 * dirt(hh), np.clip(1.05 * np.exp(-np.maximum(hh, 0) / .40), 0, 1), np.full(len(hh), b['phase'])], 1)
                tube(g, bark, Pf, Rf, 24 if r_trunk < .06 else 54, pf, lobes, (bark_height(hp), depth, fade), size, np.random.default_rng(seed + 5), 0)
                i = int(np.searchsorted(P[:, 1], 2.45))
                Pu = np.vstack([[np.interp(2.50, P[:, 1], P[:, c]) for c in range(3)], P[i:]]); Ru = np.r_[np.interp(2.50, P[:, 1], R), R[i:]]
                pu = np.vstack([[1, .01, .02, b['phase']], pt[i:]])
                tube(g, bark, Pu, Ru, 20 if r_trunk > .06 else 10, pu, None, None, size, np.random.default_rng(seed + 5), 2.68)
                continue
            if trunk and lod < 3:
                hh = np.array([-.18, 0, .07, .15, .30, .60])
                Pf = np.stack([np.interp(hh, P[:, 1], P[:, c]) for c in range(3)], 1)
                keep = P[:, 1] > .8
                pf = np.stack([np.interp(hh, [-.1, .04, .30], [.45, .68, 1]), .30 * dirt(hh), np.exp(-np.maximum(hh, 0) / .40), np.full(6, b['phase'])], 1)
                P, pt, R = np.vstack([Pf, P[keep]]), np.vstack([pf, pt[keep]]), np.r_[np.interp(hh, b['P'][:, 1], b['R']), R[keep]]
                tube(g, bark, P, R, 20 if lod == 1 else 9, pt, lobes, None, size, np.random.default_rng(seed + 5), 0)
                continue
            tube(g, bark, P, R, sg, pt, None, None, size, np.random.default_rng(seed * 100 + bi), b['phase'] * 3, .05 if R.max() > .03 else 0)
        if not bush and lod < 2:  # корни: расходятся от наплывов, извиваются и ныряют в землю
            rr = np.random.default_rng(seed + 9)
            for la, lw, ls in lobes:
                if ls < r_trunk * .6:
                    continue
                L = r_trunk * rr.uniform(3.2, 6.0)
                t = np.linspace(0, 1, 13 if lod == 0 else 6)
                aa = la + np.interp(t, np.linspace(0, 1, 5), np.cumsum(rr.normal(0, .13, 5)))
                rad = r_trunk * .7 + L * t
                w0 = ls * rr.uniform(.34, .52)
                # Земля у ствола приподнята (soil в ground.py) и полого спадает: корень идёт вместе с ней, наружу выходит только хребет.
                y = w0 * .10 - .055 * (1 - np.exp(-(rad / .60) ** 2)) - (w0 * .95 + .07) * np.clip((t - .25) / .75, 0, 1) ** 1.2
                y = y + w0 * .38 * np.sin(t * rr.uniform(5, 9) + rr.uniform(0, 6)) * np.minimum(1, t * 3)
                P = np.stack([np.cos(aa) * rad, y, np.sin(aa) * rad], 1)
                R = w0 * (1 - .72 * t) * (1 + rr.normal(0, .07, len(t))) + .006
                tube(g, bark, P, R, 10 if lod == 0 else 6, np.stack([.60 + .2 * t, .55 + .3 * t, np.full(len(t), .34), np.full(len(t), .5)], 1), None, None, size, rr, rr.random() * 3, .10)
        lit = np.clip(.16 + .90 * ao ** .85, 0, 1)
        if lod == 0:
            pp = np.stack([lit, ph, np.full(len(at), .75), rng.random(len(at))], 1)
            cards(g, leaf, at, di, s['card'] * rng.uniform(.78, 1.18, len(at)), bent, rng, pp, TWIG, .5, fold=1)
        else:  # дальше листва собирается в скопления: число карточек падает, а размер листа на экране остаётся прежним
            K = max(6, int(len(at) * ((.26, .085, .030) if not bush else (.36, .13, .05))[lod - 1]))
            K = min(K, len(at))
            C = at[rng.choice(len(at), K, replace=False)]
            for _ in range(4):
                lab = cKDTree(C).query(at)[1]
                cn = np.bincount(lab, minlength=K).clip(1)
                C = np.stack([np.bincount(lab, at[:, c], K) / cn for c in range(3)], 1)
            mean = lambda A: np.stack([np.bincount(lab, A[:, c], K) / cn for c in range(3)], 1)
            D, Nn = norm(mean(di) + rng.normal(0, .25, (K, 3)) + [0, .15, 0]), norm(mean(bent) + 1e-6)
            spread = np.sqrt(np.bincount(lab, ((at - C[lab]) ** 2).sum(1), K) / cn)
            sz = np.clip(spread * (2.35, 2.35, 2.35)[lod - 1] + s['card'] * (.60, .8, 1.0)[lod - 1], .2, 4)
            ok = np.bincount(lab, minlength=K) > 0
            pp = np.stack([np.bincount(lab, lit, K) / cn, rng.random(K), np.full(K, .7), rng.random(K)], 1)
            cards(g, leaf, (C - D * sz[:, None] * .42)[ok], D[ok], sz[ok], Nn[ok], rng, pp[ok], CLUMP, .25, fold=1 if lod < 2 else 0)
        lods.append(g)
    return lods, dict(radius=float(max(radii_, height / 2) * 1.12), height=float(height), trunk=float(r_trunk))


def strip(g, mat, C, S, W, cell, size, nrm, paint, mirror=False):
    """Изогнутая полоса вдоль C: травинка или лист целиком. cell — угол ячейки атласа, size — её стороны."""
    n = len(C)
    v = cell[1] + size[1] * (1 - np.linspace(0, 1, n))
    u0, u1 = cell[0] + size[0] * .02, cell[0] + size[0] * .98
    if mirror:
        u0, u1 = u1, u0
    V = np.stack([C - S * W[:, None], C + S * W[:, None]], 1).reshape(-1, 3)
    UV = np.stack([np.stack([np.full(n, u0), v], 1), np.stack([np.full(n, u1), v], 1)], 1).reshape(-1, 2)
    N = np.repeat(np.broadcast_to(nrm, (n, 3)), 2, 0)
    I = np.array([[2 * i, 2 * i + 1, 2 * i + 3, 2 * i, 2 * i + 3, 2 * i + 2] for i in range(n - 1)]).reshape(-1, 3)
    c = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
    I[c] = I[c][:, ::-1]
    g.add(mat, V, N, UV, I, np.repeat(paint, 2, 0))


def grass_clump(seed, blades, h, spread, segs, tufts, tcells, wide=.44, dry=.12):
    """Кочка травы: несколько изогнутых пучков крест-накрест и поверх них отдельные широкие травинки."""
    rng = np.random.default_rng(seed)
    g = Geo()
    a0 = rng.uniform(0, 3.14)
    for k in range(tufts):  # пучки со сканами травы дают густоту
        a = a0 + k * math.pi / tufts + rng.normal(0, .2)
        s = np.array([math.cos(a), 0, math.sin(a)])
        f = np.array([-s[2], 0, s[0]]) * rng.choice([-1, 1])
        H = h * rng.uniform(.9, 1.15)
        t = np.linspace(0, 1, (3 if segs > 2 else 2))
        o = np.array([rng.normal(0, spread * .25), -.012, rng.normal(0, spread * .25)])
        C = o + np.outer(t, [0, H, 0]) + np.outer(t ** 2, f) * H * rng.uniform(.10, .32)
        q = int(rng.choice(tcells))
        pt = np.stack([.42 + .58 * t, np.full(len(t), rng.random()), t ** 2 * .8, np.full(len(t), rng.random())], 1)
        strip(g, 'grass', C, s, np.full(len(t), wide / 2 * H / h), ((q % 4) / 4, .5 + (q // 4) / 4), (.25, .25), norm(np.array([0, 1, 0]) + f * .25), pt, rng.random() < .5)
    for _ in range(blades):
        a, rr = rng.uniform(0, 6.28), spread * math.sqrt(rng.random())
        d = a + rng.normal(0, .8)
        L = h * rng.uniform(.45, 1.10)
        lean, arch = rng.uniform(.05, .45), rng.uniform(.10, .85)
        f = np.array([math.cos(d), 0, math.sin(d)])
        t = np.linspace(0, 1, segs + 1)
        th = lean + arch * t * 1.35
        st = np.stack([np.sin(th), np.cos(th)], 1) * L / segs
        q = np.vstack([[0, 0], np.cumsum(st[:-1], 0)])
        C = np.array([math.cos(a) * rr, -.012, math.sin(a) * rr]) + np.outer(q[:, 0], f) + np.outer(q[:, 1], [0, 1, 0])
        s = np.array([-f[2], 0, f[0]])
        s = norm(s + f * rng.normal(0, .5))
        W = np.full(segs + 1, rng.uniform(.0035, .0075) * (h / .2) ** .35)
        c = int(rng.integers(13, 16)) if rng.random() < dry else int(rng.integers(0, 13))
        N = norm(np.array([0, .9, 0]) - f * .35 + s * rng.normal(0, .25))
        strip(g, 'grass', C, s, W, (c / 16, 0), (1 / 16, .5), N, np.stack([.40 + .60 * t, np.full(segs + 1, rng.random()), t ** 2, np.full(segs + 1, rng.random())], 1))
    return g


def turf_tuft(seed):
    """Низкая густая травка у самых ног: девять коротких травинок без полупрозрачных карточек."""
    rng = np.random.default_rng(seed)
    g = Geo()
    for k in range(9):
        a, d = k * 2.4 + rng.normal(0, .4), rng.uniform(0, 6.28)
        L = rng.uniform(.035, .095)
        f = np.array([math.cos(d), 0, math.sin(d)])
        t = np.array([0, .5, 1.])
        th = rng.uniform(.15, .65) + rng.uniform(.2, 1.1) * t
        C = np.array([math.cos(a), 0, math.sin(a)]) * .045 * math.sqrt((k + .5) / 9) + np.array([0, -.006, 0]) + np.outer(np.sin(th) * t * L, f) + np.outer(np.cos(th * .8) * t * L, [0, 1, 0])
        s = norm(np.array([-f[2], 0, f[0]]) + f * rng.normal(0, .4))
        c = int(rng.integers(13, 16)) if rng.random() < .15 else int(rng.integers(0, 13))
        strip(g, 'grass', C, s, np.full(3, rng.uniform(.0022, .0042)), (c / 16, 0), (1 / 16, .5), norm(np.array([0, 1, 0]) - f * .25), np.stack([.45 + .55 * t, np.full(3, rng.random()), t ** 2 * .5, np.full(3, rng.random())], 1))
    return g


WCELL = lambda i: ((i % 4) / 4, (i // 4) / 4)


def leaf_strip(g, base, yaw, L, wid, cell, lean, arch, segs, rng, ao=.45, lift=0.0, cup=0.0):
    """Лист сорняка: отходит от розетки, поднимается и перегибается вниз."""
    f = np.array([math.cos(yaw), 0, math.sin(yaw)])
    t = np.linspace(0, 1, segs + 1)
    th = lean + arch * t
    st = np.stack([np.sin(th), np.cos(th)], 1) * L / segs
    q = np.vstack([[0, 0], np.cumsum(st[:-1], 0)])
    C = np.asarray(base, float) + np.outer(q[:, 0], f) + np.outer(q[:, 1], [0, 1, 0])
    s = norm(np.array([-f[2], rng.normal(0, .22), f[0]]))
    n = norm(np.stack([-np.cos(th)[:, None] * f + np.sin(th)[:, None] * np.array([0, 1, 0])], 0)[0] + [0, .35, 0])
    strip(g, 'weed', C, s, np.full(segs + 1, wid / 2), WCELL(cell), (.25, .25), n, np.stack([ao + (1 - ao) * t, np.full(segs + 1, rng.random()), t ** 2 * .5 + lift, np.full(segs + 1, rng.random())], 1), rng.random() < .5)


def round_leaf(g, at, yaw, L, cell, rng):
    """Круглый лист на черешке: воронка с провисшими краями, у каждого листа свой наклон."""
    u, v = np.meshgrid([-1., 0., 1.], [-1., 0., 1.]); r2 = (u ** 2 + v ** 2) / 2
    wave = rng.normal(0, .10, (3, 3)); wave[1, 1] = 0
    y = r2 * rng.uniform(.10, .38) + wave - .10 * u * v * rng.normal(0, 1)
    P = np.stack([u, y, v], -1).reshape(-1, 3) * L / 2
    N = norm(np.stack([-u * .75, np.ones_like(u), -v * .75], -1).reshape(-1, 3))
    tilt, ax = rng.uniform(.10, .62), yaw + rng.normal(0, .7)  # лист отворачивается от середины куста к свету
    c, s = math.cos(tilt), math.sin(tilt); k = np.array([math.sin(ax), 0, -math.cos(ax)])
    R = np.eye(3) * c + s * np.array([[0, -k[2], k[1]], [k[2], 0, -k[0]], [-k[1], k[0], 0]]) + (1 - c) * np.outer(k, k)
    cy, sy = math.cos(yaw), math.sin(yaw); Y = np.array([[cy, 0, -sy], [0, 1, 0], [sy, 0, cy]])
    M_ = R @ Y
    c0 = np.array(WCELL(cell)); uv = np.stack([c0[0] + .005 + (u.ravel() + 1) / 2 * .24, c0[1] + .005 + (v.ravel() + 1) / 2 * .24], 1)
    I = [t for i in (0, 1) for j in (0, 1) for q in [i * 3 + j] for t in ([q, q + 3, q + 4], [q, q + 4, q + 1])]
    pt = np.tile([.95, rng.random(), .45, rng.random()], (9, 1)); pt[4, 0] = .62
    g.add('weed', P @ M_.T + at, N @ M_.T, uv, np.array(I), pt)


def stalk(g, P, w, paint=(.8, .5, .3, .5)):
    """Стебель: узкая трёхгранная трубка с фактурой зелёного черешка."""
    P = np.asarray(P, float)
    n = len(P)
    for k in range(2):
        s = np.array([math.cos(k * 1.57), 0, math.sin(k * 1.57)])
        c = (4 + .47) / 16
        pt = np.tile(np.asarray(paint, float), (n, 1)); pt[:, 2] = np.linspace(0, paint[2], n)
        strip(g, 'weed', P, s, np.full(n, w), (.25 * 1 + .125 - .004, .25 + .06), (.008, .12), norm(np.array([-s[2], .5, s[0]])), pt)


def weed(kind, seed, lod=0):
    """Сорняки двора: одуванчик, подорожник, просвирник, сныть, крапива, ромашка."""
    rng = np.random.default_rng(seed)
    g = Geo()
    sg = 4 if lod == 0 else 2
    if kind == 'dandelion':
        for i in range(10 if lod == 0 else 6):
            leaf_strip(g, (rng.normal(0, .008), 0, rng.normal(0, .008)), i * GOLD, rng.uniform(.11, .20), .11 * rng.uniform(.8, 1.2), int(rng.integers(0, 4)), rng.uniform(.55, 1.05), rng.uniform(.4, .9), sg, rng)
    elif kind == 'plantain':
        for i in range(8 if lod == 0 else 5):
            leaf_strip(g, (0, 0, 0), i * GOLD, rng.uniform(.09, .15), .085 * rng.uniform(.8, 1.2), int(rng.integers(4, 6)), rng.uniform(.75, 1.25), rng.uniform(.1, .5), sg, rng)
        for i in range(2):
            a = rng.uniform(0, 6.28); leaf_strip(g, (0, 0, 0), a, .20, .05, 14, .12, .2, sg, rng, .6, .2)
    elif kind == 'mallow':
        for i in range(13 if lod == 0 else 8):
            a, rr = i * GOLD, .16 * math.sqrt((i + .5) / 13)
            h = rng.uniform(.05, .17)
            top = np.array([math.cos(a) * rr, h, math.sin(a) * rr])
            if lod == 0:
                stalk(g, [top * [.15, 0, .15], top * [.55, .6, .55], top], .0014)
            L = rng.uniform(.07, .105)
            round_leaf(g, top, a + rng.normal(0, .5), L * rng.uniform(.62, 1.05), int(rng.integers(7, 10)), rng)
    elif kind == 'gout':
        for i in range(11 if lod == 0 else 5):
            leaf_strip(g, (rng.normal(0, .05), 0, rng.normal(0, .05)), i * GOLD, rng.uniform(.22, .42), .24 * rng.uniform(.8, 1.2), int(rng.integers(10, 12)), rng.uniform(.15, .75), rng.uniform(.35, .9), sg, rng, .4)
    elif kind == 'nettle':
        for k in range(4 if lod == 0 else 2):
            a = rng.uniform(0, 6.28); H = rng.uniform(.40, .75)
            lean = np.array([math.cos(a) * .22, 1, math.sin(a) * .22])
            P = np.array([rng.normal(0, .07), 0, rng.normal(0, .07)]) + np.outer(np.linspace(0, 1, 5), lean * H)
            stalk(g, P, .0028)
            for j in range(9 if lod == 0 else 4):
                t = .18 + .82 * j / (8 if lod == 0 else 3)
                p = P[0] + (P[-1] - P[0]) * t
                for s in (0, math.pi):
                    L = .125 * (1.12 - .72 * t)
                    leaf_strip(g, p, j * 1.57 + s + rng.normal(0, .15), L, L * .72, int(rng.choice([6, 6, 4])), .95 + rng.normal(0, .12), .6, 2, rng, .45 + .5 * t, .4 * t)
    else:  # ромашка
        for i in range(8 if lod == 0 else 4):
            a, rr = i * GOLD, .10 * math.sqrt((i + .5) / 8)
            h = rng.uniform(.14, .30)
            p0, p1 = np.array([math.cos(a) * rr * .4, 0, math.sin(a) * rr * .4]), np.array([math.cos(a) * rr * 1.5, h, math.sin(a) * rr * 1.5])
            stalk(g, [p0, (p0 + p1) / 2 + [0, .02, 0], p1], .0012)
            leaf_strip(g, p0, a, h * .6, .06, 11, .3, .5, 2, rng)
            if i % 2 == 0:
                leaf_strip(g, p1 - [.015 * math.cos(a), 0, .015 * math.sin(a)], a, .032, .032, 12, 1.30, .05, 1, rng, 1, .5)
    return g


WEEDS = ('dandelion', 'plantain', 'mallow', 'gout', 'nettle', 'daisy')


def leaf_litter(seed, w=.050, n=4):
    """Опавший лист: выгнутая пластинка с загнутым краем. Рисунок листа выбирает шейдер по месту экземпляра."""
    rng = np.random.default_rng(seed)
    g = Geo()
    x, z = np.meshgrid(np.linspace(-1, 1, n + 1), np.linspace(-1, 1, n + 1))
    a, b, c = rng.uniform(.06, .26), rng.uniform(-.10, .24), rng.uniform(.02, .10)
    y = a * x ** 2 + b * z ** 2 + c * np.sin(x * 3 + z * 2 + seed)
    V = np.stack([x, y - y.min() + .012, z], -1).reshape(-1, 3) * w
    N = norm(np.stack([-2 * a * x - 3 * c * np.cos(x * 3 + z * 2 + seed), np.ones_like(x), -2 * b * z], -1).reshape(-1, 3))
    UV = np.stack([(x + 1) / 8, (z + 1) / 8], -1).reshape(-1, 2)
    I = []
    for i in range(n):
        for j in range(n):
            q = i * (n + 1) + j
            I += [[q, q + n + 1, q + n + 2], [q, q + n + 2, q + 1]]
    g.add('litter', V, N, UV, I, (.92, 0, 0, .5))
    return g


def stick(seed, L=.22, r=.0035, seg=5):
    """Сухая веточка: гнутая, с обломанным отростком, лежит на земле."""
    rng = np.random.default_rng(seed)
    g = Geo()
    P = np.stack([np.linspace(-L / 2, L / 2, 6), r * .8 + np.abs(rng.normal(0, r * .8, 6)), np.cumsum(rng.normal(0, L * .035, 6))], 1)
    tube(g, 'bark_brown', P, np.linspace(r, r * .55, 6), seg, np.tile([.85, .35, .3, rng.random()], (6, 1)), size=1.0, rng=rng, wav=.12)
    q = P[3]
    P2 = np.stack([q, q + [L * .10, r * .6, L * .09], q + [L * .17, r * 1.2, L * .19]])
    tube(g, 'bark_brown', P2, np.array([r * .6, r * .5, r * .35]), 4, np.tile([.85, .35, .3, rng.random()], (3, 1)), size=1.0, rng=rng, wav=.1)
    return g


def pebble(seed, mat, r=.008, sub=1, flat=.65, rough=.22):
    """Камешек или комок земли: многогранник, помятый шумом, без двух одинаковых сторон."""
    rng = np.random.default_rng(seed)
    t = (1 + math.sqrt(5)) / 2
    V = norm(np.array([(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]))
    F = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)]
    V = V.tolist()
    for _ in range(sub):
        mid, G = {}, []
        def m(a, b):
            k = (min(a, b), max(a, b))
            if k not in mid:
                V.append(norm(np.array(V[a]) + V[b]).tolist()); mid[k] = len(V) - 1
            return mid[k]
        for a, b, c in F:
            x, y, z = m(a, b), m(b, c), m(c, a)
            G += [(a, x, z), (b, y, x), (c, z, y), (x, y, z)]
        F = G
    V = np.array(V)
    for _ in range(5):  # сколотые грани
        n = norm(rng.normal(size=3)); d = rng.uniform(.62, .92)
        k = V @ n
        V = V - np.outer(np.clip(k - d, 0, None), n) * .85
    W = norm(rng.normal(size=(5, 3))) * rng.uniform(1.5, 4, (5, 1))
    V = V * (1 + rough * np.sin(V @ W.T + rng.uniform(0, 6, 5)).mean(1))[:, None]
    V = V * [r * rng.uniform(.85, 1.35), r * flat, r]
    F = np.array(F)
    fn = np.cross(V[F[:, 1]] - V[F[:, 0]], V[F[:, 2]] - V[F[:, 0]])
    if np.einsum('ij,ij->', fn, V[F[:, 0]]) < 0:
        F = F[:, ::-1]; fn = -fn
    N = np.zeros_like(V)
    for k in range(3):
        np.add.at(N, F[:, k], fn)
    N = norm(N)
    g = Geo()
    ao = .55 + .45 * np.clip(V[:, 1] / (r * flat) * .5 + .5, 0, 1)
    g.add(mat, V, N, V[:, [0, 2]] * 1.0 + V[:, [1, 1]] * .7 + rng.random(2), F, np.stack([ao, .25 * (1 - ao), np.full(len(V), .2), np.full(len(V), .5)], 1))
    return g


# Породы подобраны под средний двор: липа, клён, берёза, тополь и поросль у стен.
SPECIES = {
    'linden_a': dict(seed=1, leaves=2500, height=11.5, clear=2.6, radii_=3.5, r_trunk=.19, leaf='leaf_broad', bark='bark_rough', fork=.44, limbs=4, n1=34, form='round', a1=(1.20, .50)),
    'linden_b': dict(seed=2, leaves=1800, height=9.6, clear=2.2, radii_=3.1, r_trunk=.155, leaf='leaf_broad', bark='bark_brown', n1=26, form='oval', a1=(1.25, .55), lean=.05),
    'maple_a': dict(seed=3, leaves=2000, height=8.4, clear=2.0, radii_=3.1, r_trunk=.13, leaf='leaf_maple', bark='bark_smooth', fork=.40, limbs=3, n1=26, form='round', a1=(1.10, .45), card=.62),
    'birch_a': dict(seed=4, leaves=1900, height=12.5, clear=3.0, radii_=2.3, r_trunk=.13, leaf='leaf_small', bark='bark_birch', n1=30, form='oval', a1=(.85, .45), up1=.02, droop=.30, tip2=.5, card=.56),
    'poplar_a': dict(seed=5, leaves=2900, height=15.0, clear=3.2, radii_=3.0, r_trunk=.27, leaf='leaf_broad', bark='bark_rough', fork=.52, limbs=3, n1=40, form='column', a1=(.85, .35), up1=.10),
    'bush_a': dict(seed=6, leaves=420, height=1.9, clear=.10, radii_=1.05, r_trunk=.018, leaf='leaf_shrub', bark='bark_smooth', card=.33, stems=9, base_r=.30, n1=9, gap2=.16, tip2=.20, form='bush', a1=(.75, .55), dense=.75),
    'bush_b': dict(seed=7, leaves=320, height=1.25, clear=.06, radii_=.85, r_trunk=.012, leaf='leaf_small', bark='bark_smooth', card=.30, stems=9, base_r=.32, n1=8, gap2=.15, tip2=.18, form='bush', a1=(.80, .60), dense=.8),
    'sapling': dict(seed=8, leaves=280, height=3.4, clear=.8, radii_=1.0, r_trunk=.024, leaf='leaf_maple', bark='bark_smooth', card=.46, n1=17, gap2=.22, tip2=.24, form='oval', a1=(.95, .50), flare=.5),
}

if __name__ == '__main__':
    import sys, time
    for k in sys.argv[1:] or SPECIES:
        t = time.time(); L, i = tree(**SPECIES[k])
        print(k, [g.tris() for g in L], 'листва', [sum(len(p[5]) for m, l in g.parts.items() if m.startswith('leaf') for p in l) for g in L], f'{time.time() - t:.1f} с')
    for w in WEEDS:
        print(w, weed(w, 1).tris(), weed(w, 1, 1).tris(), end='; ')
