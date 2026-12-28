"""Деревья, кусты и трава. Ветвление растёт к свету (space colonization), толщина — по закону Леонардо."""
import math
import numpy as np
from scipy.spatial import cKDTree
from geo import Geo, norm


def grow(rng, height, clear, radii, r_trunk, n=900, step=.27, reach=2.4, kill=.6, stems=1, lean=.05, base_r=0.0):
    """Возвращает узлы, родителей и радиусы."""
    c = np.array([0, clear + (height - clear) * .52, 0])
    R = np.array([radii, (height - clear) * .54, radii * rng.uniform(.86, 1.1)])
    P = rng.normal(size=(n * 3, 3))
    P = norm(P) * rng.random((n * 3, 1)) ** .42
    lump = np.sin(P[:, 0] * 4.1 + rng.uniform(0, 6)) * np.sin(P[:, 1] * 3.7 + rng.uniform(0, 6)) * np.sin(P[:, 2] * 4.4 + rng.uniform(0, 6))
    P = P[lump > -.32][:n]  # просветы в кроне
    P[:, :2] *= 1 - .22 * np.clip(P[:, 1:2], 0, 1)
    A = c + P * R + rng.normal(0, .12, (len(P), 3))
    A = A[A[:, 1] > clear * .8]
    pos, par = [], []
    for s in range(stems):
        a = rng.uniform(0, 6.28)
        q = np.array([math.cos(a) * base_r * rng.random(), -.12, math.sin(a) * base_r * rng.random()])
        d = norm(np.array([rng.normal(0, lean) + (math.cos(a) * .45 if stems > 1 else 0), 1, rng.normal(0, lean) + (math.sin(a) * .45 if stems > 1 else 0)]))
        prev = -1
        while q[1] < clear + .2:
            pos.append(q.copy()); par.append(prev); prev = len(pos) - 1
            d = norm(d + rng.normal(0, .05, 3) + [0, .03, 0])
            q = q + d * step
    pos = np.array(pos)
    par = list(par)
    alive = np.ones(len(A), bool)
    for _ in range(110):
        if not alive.any():
            break
        T = cKDTree(pos)
        d, i = T.query(A[alive])
        ok = d < reach if _ > 14 else np.ones(len(d), bool)
        if not ok.any():
            break
        v = norm(A[alive][ok] - pos[i[ok]])
        s = np.zeros_like(pos)
        np.add.at(s, i[ok], v)
        idx = np.unique(i[ok])
        g = norm(norm(s[idx]) + rng.normal(0, .16, (len(idx), 3)) + [0, .05, 0])
        new = pos[idx] + g * step
        nd, _i = T.query(new)
        keep = nd > step * .45
        if not keep.any():
            break
        pos = np.vstack([pos, new[keep]])
        par += idx[keep].tolist()
        d2, _i = cKDTree(pos).query(A)
        alive &= d2 > kill
    par = np.array(par)
    e = 2.35
    acc = np.zeros(len(pos))
    kids = np.zeros(len(pos), int)
    for k in range(len(pos) - 1, -1, -1):
        acc[k] = acc[k] if acc[k] > 0 else 1.0
        if par[k] >= 0:
            acc[par[k]] += acc[k]
            kids[par[k]] += 1
    r = acc ** (1 / e)
    r = .0045 + (r - 1) * (r_trunk - .0045) / (r[0] - 1)
    return pos, par, r, kids, c, R


def chains(pos, par, r):
    """Разбивает дерево на непрерывные ветви, чтобы каждая была одной гладкой трубой."""
    child = {}
    for k, p in enumerate(par):
        if p >= 0:
            child.setdefault(p, []).append(k)
    out, todo = [], [(k, -1) for k, p in enumerate(par) if p < 0]
    while todo:
        k, frm = todo.pop()
        c = [frm, k] if frm >= 0 else [k]
        while k in child:
            ks = sorted(child[k], key=lambda j: -r[j])
            todo += [(j, k) for j in ks[1:]]
            k = ks[0]
            c.append(k)
        if len(c) > 1:
            out.append(c)
    return out


def trunk_tube(g, mat, P, R, seg, rng, flare, paint):
    """Ствол с корневыми выступами и неровностями: кольца отклоняются от окружности."""
    n = len(P)
    T = norm(np.gradient(P, axis=0))
    u = norm(np.cross(T[0], [0, 0, 1.0]))
    a = np.linspace(0, 2 * np.pi, seg + 1)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])
    f1, f2 = rng.uniform(0, 6.28, 2)
    V, N, UV = [], [], []
    per = max(.12, 2 * math.pi * R[0])
    reps = max(1, round(per / .5)) * .5  # целое число повторов коры по окружности
    for i in range(n):
        u = norm(u - T[i] * np.dot(u, T[i]))
        v = np.cross(T[i], u)
        k = 1 + flare * math.exp(-max(0, P[i][1]) / .22) * (.55 + .45 * np.cos(a * 5 + f1)) + .05 * np.sin(a * 3 + f2 + L[i] * 1.3) + .03 * np.sin(a * 7 + L[i] * 3.1)
        k[-1] = k[0]
        d = np.cos(a)[:, None] * u + np.sin(a)[:, None] * v
        V.append(P[i] + d * (R[i] * k)[:, None]); N.append(d); UV.append(np.stack([a / (2 * np.pi) * reps, np.full(seg + 1, L[i])], 1))
    w = seg + 1
    i, j = np.meshgrid(np.arange(n - 1), np.arange(seg), indexing='ij')
    q = (i * w + j).ravel()
    I = np.stack([q, q + 1, q + w + 1, q, q + w + 1, q + w], 1)
    g.add(mat, np.concatenate(V), np.concatenate(N), np.concatenate(UV), I, np.repeat(paint, w, 0))


def cards(g, mat, at, dirs, size, out, rng, paint, fold=True):
    """Веточки с листьями: сложенная вдоль карточка, нормаль наклонена наружу кроны — свет ложится объёмно."""
    n = len(at)
    if not n:
        return
    size = np.broadcast_to(size, n)
    d = norm(dirs + rng.normal(0, .45, (n, 3)) + [0, -.10, 0])
    s = norm(np.cross(d, norm(rng.normal(size=(n, 3)))))
    up = np.cross(s, d)
    h, w = size[:, None], size[:, None] * .5
    base = at - d * h * .10
    cell = rng.integers(0, 4, n)
    u0, v0 = (cell % 2) * .5, (cell // 2) * .5
    nrm = norm(norm(out) * .85 + up * .35)
    V, UV = [], []
    if fold:
        for x, drop in ((-1, .22), (0, 0), (1, .22)):
            for y in (0, 1):
                V.append(base + s * w * x - up * w * drop + d * h * y - up * h * .14 * y)
                UV.append(np.stack([u0 + .25 * (x + 1), v0 + .5 * (1 - y)], 1))
        F = [[0, 2, 3], [0, 3, 1], [2, 4, 5], [2, 5, 3]]
    else:
        for x in (-1, 1):
            for y in (0, 1):
                V.append(base + s * w * x + d * h * y)
                UV.append(np.stack([u0 + .25 * (x + 1), v0 + .5 * (1 - y)], 1))
        F = [[0, 2, 3], [0, 3, 1]]
    m = len(V)
    V, UV = np.stack(V, 1).reshape(-1, 3), np.stack(UV, 1).reshape(-1, 2)
    P = np.repeat(paint, m, 0)
    if fold:
        P[1::2, 2] = np.minimum(1, P[1::2, 2] * 1.35)
    I = (np.arange(n)[:, None, None] * m + np.array(F)).reshape(-1, 3)
    # Обход согласуем с нормалью: лицевая сторона листа смотрит наружу кроны.
    N = np.repeat(nrm, m, 0)
    c = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
    I[c] = I[c][:, ::-1]
    g.add(mat, V, N, UV, I, P)


def tree(seed, height, clear, radii, r_trunk, leaf, bark, card=.62, density=1.0, stems=1, base_r=0.0, n=900, step=.27, flare=.75, lean=.05):
    rng = np.random.default_rng(seed)
    pos, par, r, kids, c, R = grow(rng, height, clear, radii, r_trunk, n=n, step=step, stems=stems, base_r=base_r, lean=lean, reach=9 * step, kill=2.2 * step)
    ch = chains(pos, par, r)
    phase = rng.random(len(ch))
    rel = np.linalg.norm((pos - c) / R, axis=1)
    lods = []
    tips = np.where((r < .017) & (pos[:, 1] > clear * .75))[0]
    dirs = norm(pos - pos[np.maximum(par, 0)] + 1e-6)
    ph = np.zeros(len(pos))
    for k, cc in enumerate(ch):
        ph[cc[1:]] = phase[k]
    for lod, (rmin, seg, share, scale) in enumerate(((.0062, 12, 1.0, 1.0), (.016, 8, .42, 1.5), (.035, 6, .15, 2.4), (.07, 4, .05, 3.9))):
        g = Geo()
        for k, cc in enumerate(ch):
            q = [j for j in cc if r[j] >= rmin]
            if len(q) < 2:
                continue
            if lod:
                q = q[::lod + 1] + ([q[-1]] if (len(q) - 1) % (lod + 1) else [])
            P, Q = pos[q], r[q].copy()
            if len(q) > 1 and cc[0] == q[0] and k and Q[0] > Q[1] * 1.6:
                Q[0] = Q[1] * 1.35  # воротник у развилки
            sg = seg if Q.max() > .06 else max(3, int(seg * .5)) if Q.max() > .02 else 3
            y = P[:, 1]
            pt = np.stack([np.clip(1.05 - .5 * (1 - rel[q]) * (y > clear), .45, 1), .35 * np.exp(-np.maximum(y, 0) / .5), .5 * np.exp(-np.maximum(y, 0) / .35), np.full(len(q), phase[k])], 1)
            if len(q) > 1:
                trunk_tube(g, bark, P, Q, sg, rng, flare if par[cc[0]] < 0 and lod < 3 else 0, pt)
        m = max(8, int(len(tips) * share * density))
        pick = rng.choice(tips, m, replace=m > len(tips))
        out = (pos[pick] - c) / R
        ao = np.clip(.30 + .72 * rel[pick] ** 1.5 + .10 * out[:, 1], .22, 1)
        pp = np.stack([ao, ph[pick], np.full(m, .7), rng.random(m)], 1)
        cards(g, leaf, pos[pick] + rng.normal(0, .05, (m, 3)), dirs[pick], card * scale * rng.uniform(.75, 1.2, m), out + [0, .25, 0], rng, pp, fold=lod < 2)
        lods.append(g)
    return lods, dict(radius=float(max(radii, height / 2) * 1.1), height=float(height), trunk=float(r_trunk))


def grass_clump(seed, blades, h, spread, segs, width=.0045):
    """Пучок травы: каждая травинка — изогнутая сужающаяся лента, часть сухая."""
    rng = np.random.default_rng(seed)
    g = Geo()
    for _ in range(blades):
        a, rr = rng.uniform(0, 6.28), spread * math.sqrt(rng.random())
        b = np.array([math.cos(a) * rr, -.015, math.sin(a) * rr])
        d = rng.uniform(0, 6.28)
        L = h * rng.uniform(.45, 1.15)
        bend = rng.uniform(.15, .75)
        f = np.array([math.cos(d), 0, math.sin(d)])
        s = np.array([-f[2], 0, f[0]])
        w = width * rng.uniform(.7, 1.5)
        t = np.linspace(0, 1, segs + 1)
        C = b + np.outer(t, [0, L, 0]) * (1 - .30 * bend * t[:, None]) + np.outer(t ** 2, f) * L * bend
        W = w * (1 - t ** 1.7 * .92)
        col = rng.integers(0, 8)
        V = np.stack([C - s * W[:, None], C + s * W[:, None]], 1).reshape(-1, 3)
        UV = np.stack([np.stack([np.full(segs + 1, (col + .12) / 8), 1 - t], 1), np.stack([np.full(segs + 1, (col + .88) / 8), 1 - t], 1)], 1).reshape(-1, 2)
        N = np.repeat(norm(np.stack([np.zeros(segs + 1), np.ones(segs + 1), np.zeros(segs + 1)], 1) * .8 - f * .3 + s * rng.normal(0, .15)), 2, 0)
        I = []
        for i in range(segs):
            q = 2 * i
            I += [[q, q + 1, q + 3], [q, q + 3, q + 2]]
        I = np.array(I)
        c = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
        I[c] = I[c][:, ::-1]
        T = np.repeat(t, 2)
        g.add('grass', V, N, UV, I, np.stack([.35 + .65 * T, np.full(len(T), rng.random()), T ** 2 * .9, np.full(len(T), rng.random())], 1))
    return g


def leaf_litter(seed, w=.055, cell=0):
    """Опавший лист: выгнутая пластинка, а не плоский прямоугольник."""
    rng = np.random.default_rng(seed)
    g = Geo()
    n = 4
    x, z = np.meshgrid(np.linspace(-1, 1, n + 1), np.linspace(-1, 1, n + 1))
    y = .16 * x ** 2 * rng.uniform(.4, 1.4) + .12 * z ** 2 * rng.uniform(-.4, 1.2) + .05 * np.sin(x * 3 + z * 2)
    V = np.stack([x, y + .03, z], -1).reshape(-1, 3) * w
    N = norm(np.stack([-.32 * x, np.ones_like(x), -.2 * z], -1).reshape(-1, 3))
    u0, v0 = (cell % 4) / 4, (cell // 4) / 4
    UV = np.stack([u0 + (x + 1) / 8, v0 + (z + 1) / 8], -1).reshape(-1, 2)
    I = []
    for i in range(n):
        for j in range(n):
            q = i * (n + 1) + j
            I += [[q, q + n + 1, q + n + 2], [q, q + n + 2, q + 1]]
    g.add('litter', V, N, UV, I, (.92, 0, 0, rng.random()))
    return g


# Породы подобраны под средний двор: липа, клён, берёза, тополь и поросль у стен.
SPECIES = {
    'linden_a': dict(seed=1, height=11.5, clear=2.5, radii=3.4, r_trunk=.19, leaf='leaf_broad', bark='bark_rough'),
    'linden_b': dict(seed=2, height=9.6, clear=2.1, radii=3.0, r_trunk=.155, leaf='leaf_broad', bark='bark_rough', lean=.10),
    'maple_a': dict(seed=3, height=8.4, clear=1.9, radii=3.1, r_trunk=.13, leaf='leaf_maple', bark='bark_smooth'),
    'birch_a': dict(seed=4, height=12.5, clear=3.0, radii=2.3, r_trunk=.13, leaf='leaf_small', bark='bark_birch', card=.55),
    'poplar_a': dict(seed=5, height=15.0, clear=3.4, radii=3.0, r_trunk=.27, leaf='leaf_broad', bark='bark_rough', n=1100, step=.31),
    'bush_a': dict(seed=6, height=1.9, clear=.12, radii=1.05, r_trunk=.020, leaf='leaf_small', bark='bark_smooth', card=.34, stems=7, base_r=.35, n=420, step=.12, flare=.1),
    'bush_b': dict(seed=7, height=1.25, clear=.08, radii=.85, r_trunk=.014, leaf='leaf_broad', bark='bark_smooth', card=.30, stems=8, base_r=.35, n=360, step=.10, flare=.1),
    'sapling': dict(seed=8, height=3.4, clear=.7, radii=1.1, r_trunk=.028, leaf='leaf_maple', bark='bark_smooth', card=.42, n=320, step=.17, stems=2, base_r=.15, flare=.2),
}
