"""Панельная пятиэтажка (серии 1-464/1-468): настоящая конструкция — цоколь, панели, швы, проёмы, балконы, подъезды.

Локальные оси фасада: x — вдоль стены, y — вверх, z — наружу.
"""
import math
from dataclasses import dataclass, field
import numpy as np
from shapely.geometry import Polygon
from geo import Geo, trs, norm, resample
from ground import tri_mesh

FLOOR = 2.7
BASE = 0.92
PORCH = 0.60


class Atlas:
    """Развёртка фасадов: одна и та же uv1 служит и маске износа, и запечённому свету."""

    def __init__(self, w=4096, h=2048, pad=6):
        self.w, self.h, self.pad = w, h, pad
        self.x = self.y = pad
        self.row = 0
        self.rects = []

    def alloc(self, L, H, ppm):
        w, h = int(math.ceil(L * ppm)), int(math.ceil(H * ppm))
        if self.x + w + self.pad > self.w:
            self.x, self.y, self.row = self.pad, self.y + self.row + self.pad * 2, 0
        assert self.y + h + self.pad <= self.h and w + 2 * self.pad <= self.w, f'атлас переполнен: {L}x{H}'
        r = dict(x=self.x, y=self.y, w=w, h=h, L=L, H=H, ppm=ppm)
        self.x += w + self.pad * 2
        self.row = max(self.row, h)
        self.rects.append(r)
        return r


@dataclass
class Facade:
    L: float
    H: float
    rect: dict
    M: np.ndarray
    W: int
    Ht: int
    windows: list = field(default_factory=list)
    acs: list = field(default_factory=list)
    pipes: list = field(default_factory=list)
    balconies: list = field(default_factory=list)
    seams_v: list = field(default_factory=list)
    entrances: list = field(default_factory=list)
    spalls: list = field(default_factory=list)
    style: dict = field(default_factory=dict)

    def uv1(self, P):
        P = np.asarray(P, float)
        u = (self.rect['x'] + np.clip(P[:, 0], 0, self.L) * self.rect['ppm']) / self.W
        v = (self.rect['y'] + np.clip(P[:, 1], 0, self.H) * self.rect['ppm']) / self.Ht
        return np.stack([u, v], 1)

    def world(self, x, y, z):
        return (self.M @ np.array([x, y, z, 1.0]))[:3]


def wquad(g, f, mat, a, b, c, d, paint=(1, 0, 0, 0.5)):
    P = np.array([a, b, c, d], float)
    n = norm(np.cross(P[1] - P[0], P[3] - P[0]))
    ax = int(np.argmax(np.abs(n)))
    k = {0: (2, 1), 1: (0, 2), 2: (0, 1)}[ax]
    g.add(mat, P, np.tile(n, (4, 1)), P[:, k], [0, 1, 2, 0, 2, 3], paint, f.uv1(P))


def panel(g, f, mat, u0, u1, v0, v1, holes, var, z=0.0):
    """Лицо панели с проёмами и скошенными кромками у швов."""
    e, dz = 0.011, 0.016
    us = sorted({u0 + e, u1 - e, *[h[0] for h in holes], *[h[1] for h in holes]})
    vs = sorted({v0 + e, v1 - e, *[h[2] for h in holes], *[h[3] for h in holes]})
    p = (1, 0, 0, var)
    for i in range(len(us) - 1):
        for j in range(len(vs) - 1):
            cu, cv = (us[i] + us[i + 1]) / 2, (vs[j] + vs[j + 1]) / 2
            if any(h[0] < cu < h[1] and h[2] < cv < h[3] for h in holes):
                continue
            wquad(g, f, mat, (us[i], vs[j], z), (us[i + 1], vs[j], z), (us[i + 1], vs[j + 1], z), (us[i], vs[j + 1], z), p)
    a = [(u0, v0, z - dz), (u1, v0, z - dz), (u1, v1, z - dz), (u0, v1, z - dz)]
    b = [(u0 + e, v0 + e, z), (u1 - e, v0 + e, z), (u1 - e, v1 - e, z), (u0 + e, v1 - e, z)]
    q = (0.72, 0.25, 0, var)
    for k in range(4):
        m = (k + 1) % 4
        wquad(g, f, mat, a[k], a[m], b[m], b[k], q)


def blob(rng, cu, cv, a, b, n=44, rough=.16):
    """Контур отвалившегося куска: крупная форма и мелкие зубцы излома."""
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    r = np.ones(n)
    for k, q in ((2, .20), (3, .16), (5, .10), (9, .05)):
        r += q * np.sin(k * t + rng.uniform(0, 6.28)) * rng.uniform(.5, 1)
    r += rng.normal(0, rough * .28, n)
    return np.stack([cu + np.cos(t) * a * r, cv + np.sin(t) * b * r], 1)


def flat(g, f, mat, poly, z, paint, area, step=.3, bump=0., rng=None):
    """Плоский кусок стены по контуру; bump — неровность в метрах."""
    for V, T in tri_mesh(poly, area, step):
        P = np.column_stack([V, np.full(len(V), z)])
        N = np.tile([0, 0, 1.], (len(V), 1))
        if bump:
            P[:, 2] += rng.normal(0, bump, len(V)); N[:, :2] += rng.normal(0, .10, (len(V), 2))
        a, b, c = P[T[0]]
        if np.cross(b - a, c - a)[2] < 0:
            T = T[:, ::-1]
        g.add(mat, P, norm(N), V, T, paint, f.uv1(P))


def spall(g, f, mat, rng, cu, cv, w, h, var, zp=0., core='spall'):
    """Скол штукатурки: проём в лицевом слое, рваная кромка толщиной 12–20 мм и шершавый бетон под ней."""
    E = blob(rng, cu, cv, w * .33, h * .33)
    E = np.clip(E, (cu - w / 2 + .01, cv - h / 2 + .01), (cu + w / 2 - .01, cv + h / 2 - .01))
    q = Polygon(E).buffer(0)
    q = max(getattr(q, 'geoms', [q]), key=lambda a: a.area)
    E = np.array(q.exterior.coords)[:-1]
    n, dep = len(E), rng.uniform(.012, .020)
    flat(g, f, mat, Polygon([(cu - w / 2, cv - h / 2), (cu + w / 2, cv - h / 2), (cu + w / 2, cv + h / 2), (cu - w / 2, cv + h / 2)], [E]), zp, (1, .05, 0, var), .05)
    c = E.mean(0)
    rows = [(1, 0, (.95, .1)), (.975, -.35, (.75, .2)), (.93, -.62, (.62, .3)), (.90, -1, (.50, .4))]
    V, N, A = [], [], []
    d = norm(c - E)
    for k, (m, z, (ao, di)) in enumerate(rows):
        Q = c + (E - c) * (m + rng.normal(0, .008, n) * (k > 0))[:, None]
        V.append(np.column_stack([Q, np.full(n, zp + z * dep)])); N.append(np.column_stack([d * .75, np.full(n, .66)])); A.append(np.tile([ao, di, 0, .85], (n, 1)))
    V, N, A = np.concatenate(V), np.concatenate(N) + rng.normal(0, .12, (4 * n, 3)), np.concatenate(A)
    i = np.arange(n); j = (i + 1) % n
    I = np.concatenate([np.concatenate([np.stack([k * n + i, k * n + j, (k + 1) * n + j], 1), np.stack([k * n + i, (k + 1) * n + j, (k + 1) * n + i], 1)]) for k in range(3)])
    fl = np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]])[:, 2] < 0
    I[fl] = I[fl][:, ::-1]
    g.add(core, V, norm(N), V[:, :2], I, A, f.uv1(V))
    inner = Polygon(V[3 * n:, :2]).buffer(0)
    if not inner.is_empty:
        flat(g, f, core, inner, zp - dep, (.72, .25, .1, rng.random()), .0035, .08, .0013, rng)
    f.spalls.append((cu, cv, max(w, h) * .4))


def repair(g, f, rng, cu, cv, a, b, mat):
    """След ремонта: тонкий слой другого раствора или закрашенная надпись, край выступает на 2–4 мм."""
    z = rng.uniform(.0022, .0042)
    if rng.random() < .5:
        k = rng.normal(0, .012, 24)
        x = np.r_[np.linspace(-a, a, 7), np.full(5, a), np.linspace(a, -a, 7), np.full(5, -a)]; y = np.r_[np.full(7, -b), np.linspace(-b, b, 5), np.full(7, b), np.linspace(b, -b, 5)]
        q = Polygon(np.stack([cu + x + k, cv + y + np.roll(k, 5)], 1)).buffer(0)
    else:
        q = Polygon(blob(rng, cu, cv, a, b, 36, .08)).buffer(0)
    q = max(getattr(q, 'geoms', [q]), key=lambda t: t.area)
    flat(g, f, mat, q, z, (1, .08, 0, rng.random()), .04, .12)
    E = np.array(q.exterior.coords); n = len(E)
    V = np.concatenate([np.column_stack([E, np.zeros(n)]), np.column_stack([E, np.full(n, z)])])
    i = np.arange(n - 1)
    I = np.concatenate([np.stack([i, i + 1, i + 1 + n], 1), np.stack([i, i + 1 + n, i + n], 1)])
    o = norm(E - E.mean(0)); N = np.tile(np.column_stack([o, np.full(n, .3)]), (2, 1))
    fl = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
    I[fl] = I[fl][:, ::-1]
    g.add(mat, V, norm(N), V[:, :2], I, (.8, .2, 0, .5), f.uv1(V))


def clip_run(d, mat, P, r, step, bmat='metal_rust', seg=6, paint=(.95, .25, .1, .5)):
    """Труба или кабель по стене на скобах с двумя дюбелями."""
    P = np.asarray(P, float)
    d.tube(mat, P, r, seg, paint, cap=False)
    L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))]
    for q in np.arange(step * .4, L[-1], step):
        c = np.array([np.interp(q, L, P[:, k]) for k in range(3)])
        k = min(len(P) - 2, int(np.searchsorted(L, q) - 1))
        t = norm(P[k + 1] - P[k]); s = np.array([-t[1], t[0], 0])
        d.box(bmat, (c[0], c[1], c[2] / 2 + r * .5), (abs(s[0]) * (r * 5) + abs(t[0]) * .022, abs(s[1]) * (r * 5) + abs(t[1]) * .022, c[2] + r), .001, (.9, .5, .1, .5), skip='z-')
        for e in (-1, 1):
            d.bolt(bmat, c + s * e * r * 2.0 + [0, 0, -c[2] + .002], (0, 0, 1), .0055, .004, False)


FRAMES = {'pvc': ('metal_white', 0.062, 0.05), 'wood': ('wood_frame', 0.052, 0.045), 'brown': ('wood_brown', 0.052, 0.045)}


def window(g, d, f, rng, cu, v0, W, H, kind, wall, grille=False, sill=True, fine=True):
    """Окно в глубоком проёме: откосы, рама, створки, уплотнитель, отлив, стекло со своей комнатой."""
    u0, u1, v1 = cu - W / 2, cu + W / 2, v0 + H
    D = 0.17
    a = (0.80, 0.12, 0, 0.5)
    lo = (0.62, 0.45, 0.15, 0.5)
    wquad(g, f, wall, (u0, v0, 0), (u0, v0, -D), (u0, v1, -D), (u0, v1, 0), a)
    wquad(g, f, wall, (u1, v0, -D), (u1, v0, 0), (u1, v1, 0), (u1, v1, -D), a)
    wquad(g, f, wall, (u0, v1, -D), (u1, v1, -D), (u1, v1, 0), (u0, v1, 0), a)
    wquad(g, f, wall, (u0, v0, 0), (u1, v0, 0), (u1, v0, -D), (u0, v0, -D), lo)
    mat, fw, fd = FRAMES[kind]
    dirt = float(np.clip(rng.normal(0.35 if kind == 'pvc' else 0.6, 0.18), 0.05, 1))
    pt = (0.9, dirt * 0.45, 0, rng.random())
    zf = -D + 0.045
    ch = 0.006 if fine else 0.0  # фаски только там, где к раме можно подойти
    # Коробка
    g.box(mat, (cu, v0 + fw / 2, zf), (W, fw, fd), ch, pt, skip='z- y-')
    g.box(mat, (cu, v1 - fw / 2, zf), (W, fw, fd), ch, pt, skip='z- y+')
    g.box(mat, (u0 + fw / 2, (v0 + v1) / 2, zf), (fw, H - 2 * fw, fd), ch, pt, skip='z- x- y- y+')
    g.box(mat, (u1 - fw / 2, (v0 + v1) / 2, zf), (fw, H - 2 * fw, fd), ch, pt, skip='z- x+ y- y+')
    apt = int(rng.integers(3, 250))
    curtain = int(rng.choice([0, 1, 2, 3, 4, 5, 6], p=[.12, .24, .14, .2, .14, .08, .08]))
    gp = (1, dirt, curtain / 7, apt / 255)
    n = 1 if W < 0.75 else 2 if W < 1.75 else 3
    if n == 2 and rng.random() < 0.45:
        cuts = [u0 + fw, u0 + W * (0.36 if rng.random() < .5 else 0.64), u1 - fw]
    else:
        cuts = list(np.linspace(u0 + fw, u1 - fw, n + 1))
    op = rng.random()
    opened = rng.integers(0, n) if op < 0.13 else -1
    for i in range(n):
        a0, a1 = cuts[i], cuts[i + 1]
        if i:
            g.box(mat, (a0, (v0 + v1) / 2, zf), (fw * 0.9, H - 2 * fw, fd), ch, pt, skip='z- y- y+')
            a0 += fw * 0.45
        if i < n - 1:
            a1 -= fw * 0.45
        sash = kind != 'pvc' or i != 0 or n == 1
        splits = [(v0 + fw, v1 - fw)]
        if kind != 'pvc' and i == n - 1:  # форточка
            y = v1 - fw - 0.38
            splits = [(v0 + fw, y - 0.02), (y + 0.02, v1 - fw)]
            g.box(mat, ((a0 + a1) / 2, y, zf), (a1 - a0, 0.04, fd), ch * .7, pt, skip='z- x- x+')
        for (b0, b1) in splits:
            sw = 0.052 if sash else 0.008
            w, h = a1 - a0, b1 - b0
            if i == opened and sash:
                tilt = kind == 'pvc' and rng.random() < 0.6
                hinge = trs((0, b0, zf - 0.01), pitch=-0.13) if tilt else trs((a1, b0, zf - 0.01), yaw=-rng.uniform(0.35, 1.2))
                x0 = a0 if tilt else a0 - a1
                room(g, a0, a1, b0, b1, zf - 0.03, apt)
                g.push(hinge)
                sash_frame(g, d, mat, x0, x0 + w, 0, h, 0, sw, pt, gp, cu - W / 2 if tilt else -a1 + 0, v0 - b0, W, H, f, moved=True, fine=fine)
                g.pop()
            else:
                sash_frame(g, d, mat, a0, a1, b0, b1, zf + (0.012 if sash else 0), sw, pt, gp, u0, v0, W, H, f, fine=fine)
    if sill:
        s = 0.055 + rng.uniform(0, 0.03)
        t = -D + 0.07
        sp = (0.95, 0.35 + 0.3 * rng.random(), 0.25, rng.random())
        m = 'galvanised' if rng.random() < 0.6 else 'metal_sill'
        P = [(u0 - 0.035, v0 + 0.004, s), (u1 + 0.035, v0 + 0.004, s), (u1 + 0.035, v0 + 0.034, t), (u0 - 0.035, v0 + 0.034, t)]
        g.quad(m, *P, paint=sp)
        g.quad(m, (u0 - 0.035, v0 - 0.022, s - 0.003), (u1 + 0.035, v0 - 0.022, s - 0.003), P[1], P[0], paint=sp)
        g.quad(m, (u0 - 0.035, v0 - 0.022, s - 0.003), (u0 - 0.035, v0 + 0.004, 0), (u1 + 0.035, v0 + 0.004, 0), (u1 + 0.035, v0 - 0.022, s - 0.003), paint=(0.4, 0.6, 0.2, 0.5))
        for sx in (-1, 1):
            x = cu + sx * (W / 2 + 0.035)
            q = [(x, v0 - 0.022, s), (x, v0 - 0.022, 0), (x, v0 + 0.05, 0), (x, v0 + 0.006, s)]
            g.quad(m, *(q if sx > 0 else q[::-1]), paint=sp)
    if grille:
        window_grille(d, u0, u1, v0, v1, rng)
    f.windows.append((cu, v0, W, H, dirt))


def sash_frame(g, d, mat, a0, a1, b0, b1, z, sw, pt, gp, u0, v0, W, H, f, moved=False, fine=True):
    if sw > 0.02:
        sd, zz = 0.046, z + 0.012
        w, h = a1 - a0, b1 - b0
        for (c, s, sk) in (((a0 + w / 2, b0 + sw / 2, zz), (w - 0.006, sw, sd), 'z-'), ((a0 + w / 2, b1 - sw / 2, zz), (w - 0.006, sw, sd), 'z-'),
                           ((a0 + sw / 2, b0 + h / 2, zz), (sw, h - 2 * sw, sd), 'z- y- y+'), ((a1 - sw / 2, b0 + h / 2, zz), (sw, h - 2 * sw, sd), 'z- y- y+')):
            g.box(mat, c, s, 0.005 if fine else 0, pt, skip='' if moved else sk)
    x0, x1, y0, y1 = a0 + sw, a1 - sw, b0 + sw, b1 - sw
    P = np.array([(x0, y0, z), (x1, y0, z), (x1, y1, z), (x0, y1, z)])
    g.add('glass_window', P, np.tile([0, 0, 1.0], (4, 1)), P[:, :2] - [u0, v0], [0, 1, 2, 0, 2, 3], gp, np.tile([W, H], (4, 1)))
    if moved or not fine:
        return
    t = 0.006
    gk = (0.7, 0.4, 0, 0.5)
    for c, s in (((x0 + x1) / 2, y0 + t / 2), (x1 - x0, t)), (((x0 + x1) / 2, y1 - t / 2), (x1 - x0, t)), ((x0 + t / 2, (y0 + y1) / 2), (t, y1 - y0)), ((x1 - t / 2, (y0 + y1) / 2), (t, y1 - y0)):
        d.box('rubber', (c[0], c[1], z + 0.004), (s[0], s[1], 0.008), 0, gk, skip='z-')


def room(g, a0, a1, b0, b1, z, apt):
    """Неглубокая настоящая комната за открытой створкой: у окна светло, вглубь темнеет, в проёме висит занавеска."""
    x0, x1, y0, y1, zb = a0 - 0.5, a1 + 0.5, b0 - 0.5, b1 + 0.35, z - 1.7
    lit = lambda P, k: np.array([[k * (.95 if p[2] > z - .2 else .42), .1, 0, (apt % 7) / 7] for p in P])
    for q, k in (((x0, y0, zb), (x1, y0, zb), (x1, y1, zb), (x0, y1, zb)), 1.0), (((x0, y0, z), (x0, y0, zb), (x0, y1, zb), (x0, y1, z)), .8), \
            (((x1, y0, zb), (x1, y0, z), (x1, y1, z), (x1, y1, zb)), .8), (((x0, y1, zb), (x1, y1, zb), (x1, y1, z), (x0, y1, z)), .7), (((x0, y0, z), (x1, y0, z), (x1, y0, zb), (x0, y0, zb)), .9):
        g.quad('interior_room', *q, paint=lit(q, k))
    for (p, q) in ((x0, a0), (a1, x1)):
        g.quad('interior_room', (q, y0, z), (p, y0, z), (p, y1, z), (q, y1, z), paint=(0.05, 0, 0, 0.5))
    w = (a1 - a0) * (.34 + .05 * (apt % 5)); s = a0 if apt % 2 else a1 - w
    t = np.linspace(0, 1, 15); X = s + t * w; Z = z - .10 + .022 * np.sin(t * w * 52 + apt) + .010 * np.sin(t * w * 97)
    V = np.concatenate([np.stack([X, np.full(15, y), Z], 1) for y in (b0 - .3, b1 + .2)])
    N = norm(np.stack([-np.gradient(Z, X), np.zeros(15), np.ones(15)], 1))
    i = np.arange(14); I = np.concatenate([np.stack([i, i + 1, i + 16], 1), np.stack([i, i + 16, i + 15], 1)])
    pp = np.zeros((30, 4)); pp[:, 0] = np.tile(.72 + 9 * (Z - z + .10), 2).clip(.4, 1); pp[:, 3] = .5
    g.add(('cloth_a', 'cloth_b', 'cloth_c')[apt % 3], V, np.tile(N, (2, 1)), V[:, :2], I, pp)


def window_grille(d, u0, u1, v0, v1, rng):
    """Сварная решётка первого этажа: рамка, прутки, веер из угла, анкеры."""
    z, r = 0.035, 0.006
    pt = (0.95, 0.25, 0.1, rng.random())
    a0, a1, b0, b1 = u0 - 0.03, u1 + 0.03, v0 + 0.05, v1 + 0.03
    m = 'metal_white_old' if rng.random() < 0.7 else 'metal_rust'
    for A, B in (((a0, b0), (a1, b0)), ((a0, b1), (a1, b1)), ((a0, b0), (a0, b1)), ((a1, b0), (a1, b1))):
        d.bar(m, (*A, z), (*B, z), 0.016, 0.016, 0.002, pt)
    n = max(5, int((a1 - a0) / 0.13))
    if rng.random() < 0.6:
        c = np.array([(a0 + a1) / 2, b0])
        for k in range(n + 3):
            t = math.pi * (k + 0.5) / (n + 3)
            v = np.array([math.cos(t), math.sin(t)])
            s = min((a1 - a0) / 2 / max(abs(v[0]), 1e-3), (b1 - b0) / max(v[1], 1e-3))
            d.tube(m, [(*(c + v * 0.26), z), (*(c + v * s), z)], r, 6, pt, cap=False)
        ring = [(*(c + 0.26 * np.array([math.cos(t), math.sin(t)])), z) for t in np.linspace(0, math.pi, 14)]
        d.tube(m, ring, r, 6, pt, cap=False)
    else:
        for k in range(1, n):
            x = a0 + (a1 - a0) * k / n
            wv = 0.028
            P = [(x + wv * math.sin(t * math.pi * 2), b0 + (b1 - b0) * t, z) for t in np.linspace(0, 1, 11)]
            d.tube(m, P, r, 6, pt, cap=False)
        for y in (b0 + (b1 - b0) * 0.33, b0 + (b1 - b0) * 0.66):
            d.bar(m, (a0, y, z + 0.009), (a1, y, z + 0.009), 0.012, 0.004, 0, pt)
    for x in (a0, a1):
        for y in (b0 + 0.2, b1 - 0.2):
            d.tube('metal_rust', [(x, y, -0.02), (x, y, z + 0.004)], 0.008, 6, (0.8, 0.4, 0.2, 0.5))


def balcony(g, d, f, rng, cu, v0, W, wall):
    """Плита со сколами, ограждение, иногда остекление и вещи жильцов."""
    D = 0.92
    u0, u1 = cu - W / 2, cu + W / 2
    y = v0 - 0.02
    e = 10
    xs = np.linspace(u0, u1, e + 1)
    chip = np.where(rng.random(e + 1) < 0.28, rng.uniform(0.012, 0.05, e + 1), rng.uniform(0, 0.007, e + 1))
    sp = (0.8, 0.45, 0.35, rng.random())
    T, B = y, y - 0.13
    for i in range(e):
        a, b = xs[i], xs[i + 1]
        g.quad('concrete_rough', (a, T, D - chip[i]), (b, T, D - chip[i + 1]), (b, T, 0), (a, T, 0), sp)
        g.quad('concrete_rough', (a, B + chip[i] * .6, D), (b, B + chip[i + 1] * .6, D), (b, T - chip[i + 1], D), (a, T - chip[i], D), sp)
        g.quad('concrete_rough', (a, T - chip[i], D), (b, T - chip[i + 1], D), (b, T, D - chip[i + 1]), (a, T, D - chip[i]), (0.7, 0.2, 0, .8))
        g.quad('concrete_rough', (a, B, 0), (b, B, 0), (b, B + chip[i + 1] * .6, D), (a, B + chip[i] * .6, D), (0.55, 0.6, 0.6, 0.4))
    for s in (0, 1):
        x = (u0, u1)[s]
        q = [(x, B, 0), (x, B, D), (x, T, D), (x, T, 0)]
        g.quad('concrete_rough', *(q[::-1] if s else q), paint=sp)
    for _ in range(int(rng.integers(0, 3))):  # оголившаяся арматура на сколах
        i = int(np.argmax(chip + rng.random(e + 1) * 0.01))
        x = np.clip(xs[i], u0 + 0.2, u1 - 0.2)
        d.tube('metal_rust', [(x - 0.17, y - 0.035, D - 0.012), (x, y - 0.04, D + 0.001), (x + 0.16, y - 0.034, D - 0.012)], 0.005, 6, (0.8, 0.2, 0.2, 0.5))
    hr, st = 1.05, rng.random()
    pt = (0.95, 0.35, 0.1, rng.random())
    zr = D - 0.05
    fr = 'metal_grey' if st < 0.6 else 'metal_green'
    for A, Bp in (((u0 + .04, zr), (u1 - .04, zr)), ((u0 + .04, 0.0), (u0 + .04, zr)), ((u1 - .04, 0.0), (u1 - .04, zr))):
        for h, w in ((hr, 0.04), (0.10, 0.025)):
            g.bar(fr, (A[0], y + h, A[1]), (Bp[0], y + h, Bp[1]), w, 0.022, 0.003, pt)
    for x in np.linspace(u0 + .04, u1 - .04, 4):
        g.bar(fr, (x, y, zr), (x, y + hr, zr), 0.022, 0.022, 0.002, pt)
    if st < 0.62:  # листовой экран
        m = ['metal_sheet', 'metal_blue', 'metal_sill', 'metal_green'][int(rng.integers(0, 4))]
        ps = (0.9, 0.4 + 0.3 * rng.random(), 0.2, rng.random())
        corrugated(g, m, (u0 + .05, y + .12, zr + .02), (u1 - .05, y + .12, zr + .02), 0.88, ps, 0.009, 0.11)
        for x, s in ((u0 + .03, -1), (u1 - .03, 1)):
            q = [(x, y + .12, 0.02), (x, y + .12, zr), (x, y + 1.0, zr), (x, y + 1.0, 0.02)]
            g.quad(m, *(q[::-1] if s > 0 else q), paint=ps)
            g.quad(m, *(q if s > 0 else q[::-1]), paint=(.4, .4, 0, .5))
    else:
        for x in np.arange(u0 + .14, u1 - .1, 0.115):
            d.bar(fr, (x, y + .1, zr), (x, y + hr, zr), 0.012, 0.012, 0, pt)
        for k in (u0 + .04, u1 - .04):
            for zz in np.arange(0.1, zr, 0.115):
                d.bar(fr, (k, y + .1, zz), (k, y + hr, zz), 0.012, 0.012, 0, pt)
    if rng.random() < 0.42:  # остекление
        m = 'metal_white' if rng.random() < .6 else 'wood_brown'
        top = v0 + FLOOR - 0.2
        dirt = rng.uniform(.2, .8)
        apt = int(rng.integers(3, 250))
        n = 4
        for k in range(n + 1):
            x = u0 + .04 + (W - .08) * k / n
            g.bar(m, (x, y + hr, zr), (x, top, zr), 0.05, 0.05, 0.005, pt)
        for h in (y + hr + .03, top - .02):
            g.bar(m, (u0 + .04, h, zr), (u1 - .04, h, zr), 0.05, 0.05, 0.005, pt)
        P = np.array([(u0 + .05, y + hr, zr), (u1 - .05, y + hr, zr), (u1 - .05, top, zr), (u0 + .05, top, zr)])
        g.add('glass_window', P, np.tile([0, 0, 1.], (4, 1)), P[:, :2] - P[0, :2], [0, 1, 2, 0, 2, 3], (1, dirt, 0, apt / 255), np.tile([W, 1.5], (4, 1)))
        for x, s in ((u0 + .04, -1), (u1 - .04, 1)):
            q = [(x, y + hr, 0.0), (x, y + hr, zr), (x, top, zr), (x, top, 0.0)]
            q = q if s < 0 else q[::-1]
            P = np.array(q)
            g.add('glass_window', P, np.tile([s, 0, 0.], (4, 1)), np.stack([P[:, 2], P[:, 1] - y - hr], 1), [0, 1, 2, 0, 2, 3], (1, dirt, 0, apt / 255), np.tile([D, 1.5], (4, 1)))
        g.quad(m, (u0, top + .01, D), (u1, top + .01, D), (u1, top + .09, 0), (u0, top + .09, 0), paint=(.95, .5, .2, .5))
        g.quad(m, (u0, top + .08, 0), (u1, top + .08, 0), (u1, top, D), (u0, top, D), paint=(.5, .3, .0, .5))
    else:
        if rng.random() < 0.6:  # бельевые верёвки
            for zz in (0.35, 0.6, 0.85):
                P = [(u0 + .05 + (W - .1) * t, y + 1.75 - 0.05 * math.sin(math.pi * t), zz) for t in np.linspace(0, 1, 7)]
                d.tube('cable', P, 0.0022, 4, (1, 0, 0, .5), cap=False)
            for s in (u0 + .05, u1 - .05):
                d.bar('metal_grey', (s, y + 1.75, 0), (s, y + 1.75, .95), .018, .018, 0, pt)
        for _ in range(int(rng.integers(1, 4))):
            w, h, q = rng.uniform(.25, .5), rng.uniform(.25, .75), rng.uniform(.25, .4)
            g.box(['wood_brown', 'metal_sheet', 'plastic_grey'][int(rng.integers(0, 3))], (rng.uniform(u0 + .4, u1 - .4), y + h / 2, .4), (w, h, q), .01, (.6, .3, 0, rng.random()))
    f.balconies.append((cu, v0, W, D))


def corrugated(g, mat, a, b, h, paint, amp=0.012, pitch=0.1, up=(0, 1, 0), thick=True):
    """Профлист: трапеции настоящей геометрией."""
    a, b, up = map(lambda v: np.asarray(v, float), (a, b, up))
    d = b - a
    L = np.linalg.norm(d)
    d /= L
    n = norm(np.cross(d, up))
    xs, zs = [0.0], [0.0]
    x = 0.0
    while x < L:
        for dx, z in ((.32, 0), (.5, 1), (.82, 1), (1.0, 0)):
            xs.append(min(L, x + dx * pitch))
            zs.append(z)
        x += pitch
    xs, zs = np.array(xs), np.array(zs) * amp
    P0 = a + np.outer(xs, d) + np.outer(zs, n)
    P1 = P0 + up * h
    k = len(xs) - 1
    V, N, UV, I = [], [], [], []
    for i in range(k):
        if xs[i + 1] - xs[i] < 1e-6:
            continue
        nn = norm(np.cross(P0[i + 1] - P0[i], up))
        s = len(V)
        V += [P0[i], P0[i + 1], P1[i + 1], P1[i]]
        N += [nn] * 4
        UV += [[xs[i], 0], [xs[i + 1], 0], [xs[i + 1], h], [xs[i], h]]
        I += [s, s + 1, s + 2, s, s + 2, s + 3]
    g.add(mat, V, N, UV, I, paint)
    if thick:
        V2 = np.array(V) - n * 0.0015
        g.add(mat, V2, -np.array(N), UV, np.array(I).reshape(-1, 3)[:, ::-1], (paint[0] * .6, *paint[1:]))


def downpipe(g, d, f, rng, u, top):
    """Водосточная труба: звенья с раструбами, хомуты, отмёт."""
    r, z = 0.052, 0.10
    pt = (0.95, 0.35, 0.15, rng.random())
    y = top
    while y > 0.55:
        y1 = max(0.42, y - 1.25)
        off = rng.normal(0, 0.006, 2)
        g.tube('galvanised', [(u + off[0], y + .04, z), (u + off[1], y1, z + abs(off[0]))], [r * 1.07, r * 0.98], 12, pt, cap=False)
        yb = (y + y1) / 2
        d.tube('metal_rust', [(u + math.cos(t) * (r + .006), yb, z + math.sin(t) * (r + .006)) for t in np.linspace(0, 2 * math.pi, 13)], 0.006, 5, (.9, .4, .2, .5), cap=False, closed=True)
        d.bar('metal_rust', (u, yb, 0), (u, yb, z - r), .02, .006, 0, (.8, .5, .2, .5))
        y = y1
    g.tube('galvanised', [(u, .46, z), (u, .36, z + .01), (u, .27, z + .06), (u, .20, z + .17)], [r, r, r, r * 1.08], 12, pt, cap=False)
    f.pipes.append((u, top))


def porch(g, d, f, rng, u, z0, opened, number, out):
    """Подъезд: площадка, ступени со сколами, перила, козырёк, дверь, домофон, доска объявлений, светильник."""
    W, D, H = 2.7, 1.95, PORCH
    u0, u1 = u - W / 2, u + W / 2
    n = 4
    rise, run = H / n, 0.31
    cp = (0.9, 0.35, 0.25, 0.5)
    # Плита и ступени. Проступь стёрта посередине, кромка скруглена и выкрошена.
    def slab(x0, x1, a, b, top, seed):
        r = np.random.default_rng(seed)
        m = 18
        xs = np.linspace(x0, x1, m + 1)
        wear = 0.010 * np.exp(-((xs - (x0 + x1) / 2) / 0.45) ** 2) + r.uniform(0, 0.002, m + 1)
        c = 0.013 + r.uniform(0, 0.007, m + 1)
        c[r.random(m + 1) < 0.14] += r.uniform(0.012, 0.045)
        N1 = norm(np.array([0, 1.0, .35])); N2 = norm(np.array([0, .35, 1.0]))
        rows = [(np.stack([xs, top - wear * 0.3, np.full(m + 1, a)], 1), UP3), (np.stack([xs, top - wear, b - c], 1), N1), (np.stack([xs, top - wear - c * .8, np.full(m + 1, b)], 1), N2),
                (np.stack([xs, np.full(m + 1, -0.12), np.full(m + 1, b)], 1), np.array([0, 0, 1.0]))]
        for (P, na), (Q, nb) in zip(rows[:-1], rows[1:]):
            V = np.concatenate([P, Q])
            N = np.concatenate([np.tile(na, (m + 1, 1)), np.tile(nb, (m + 1, 1))])
            i = np.arange(m)
            I = np.concatenate([np.stack([i, i + m + 1, i + m + 2], 1), np.stack([i, i + m + 2, i + 1], 1)])
            uv = np.stack([V[:, 0], V[:, 2] - V[:, 1]], 1)
            pp = np.tile(cp, (len(V), 1))
            back = np.clip(1 - (V[:, 2] - a) / .10, 0, 1) if top < H else np.clip(1 - (V[:, 2] - a) / .06, 0, 1)  # в углу под следующей ступенью пыль и сырость
            foot = np.clip((top - V[:, 1]) / rise, 0, 1)
            pp[:, 0] = .95 - .45 * back - .40 * foot
            pp[:, 1] = np.clip(.30 + .55 * back + .45 * foot - .25 * wear.repeat(1)[np.arange(len(V)) % (m + 1)] / .010, 0, 1)
            pp[:, 2] = np.clip(.18 + .30 * back + .35 * foot, 0, 1)
            g.add('concrete_step', V, N, uv, I, pp)
        # Боковая грань с фаской и сколами: прямой край бетона бывает только на чертеже.
        k = max(4, int((b - a) / .13)); zs = np.linspace(a, b - .012, k + 1)
        for x, s in ((x0, -1), (x1, 1)):
            c = .010 + r.uniform(0, .006, k + 1); c[r.random(k + 1) < .16] += r.uniform(.012, .040)
            rows = [(np.stack([np.full(k + 1, x - s * .16), np.full(k + 1, top - .001), zs], 1), (0, 1., 0), .93, .28), (np.stack([x - s * c, np.full(k + 1, top + .0004), zs], 1), (s * .25, .97, 0), .95, .25), (np.stack([np.full(k + 1, x + s * .0015), top - c * 1.1, zs], 1), (s * .97, .25, 0), .92, .25),
                    (np.stack([np.full(k + 1, x + s * .0015), np.full(k + 1, (top - .12) * .35), zs], 1), (s, 0, 0), .85, .45), (np.stack([np.full(k + 1, x + s * .0015), np.full(k + 1, -.12), zs], 1), (s, 0, 0), .38, .95)]
            for (P, na, o0, d0), (Q, nb, o1, d1) in zip(rows[:-1], rows[1:]):
                V = np.concatenate([P, Q]); N = np.concatenate([np.tile(norm(np.array(na)), (k + 1, 1)), np.tile(norm(np.array(nb)), (k + 1, 1))])
                i = np.arange(k); I = np.concatenate([np.stack([i, i + k + 1, i + k + 2], 1), np.stack([i, i + k + 2, i + 1], 1)])
                fl = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I].sum(1)) < 0; I[fl] = I[fl][:, ::-1]
                pp = np.zeros((len(V), 4)); pp[:, 0] = np.repeat([o0, o1], k + 1); pp[:, 1] = np.repeat([d0, d1], k + 1); pp[:, 2] = np.repeat([d0 * .55, d1 * .72], k + 1); pp[:, 3] = .5
                g.add('concrete_step', V, N, np.stack([V[:, 2] + 7, np.abs(V[:, 0] - x) - V[:, 1]], 1), I, pp)
        for x, s in ((x0, -1), (x1, 1)):
            q = [(x, -0.12, a), (x, -0.12, b), (x, top - .02, b), (x, top, b - .02), (x, top, a)]
            V = np.array(q if s < 0 else q)
            I = [[0, 1, 2], [0, 2, 3], [0, 3, 4]] if s < 0 else [[0, 2, 1], [0, 3, 2], [0, 4, 3]]
            I = [t[::-1] for t in I] if np.cross(V[I[0][1]] - V[I[0][0]], V[I[0][2]] - V[I[0][0]])[0] * s < 0 else I
            g.add('concrete_step', V, np.tile([s, 0, 0.], (5, 1)), V[:, [2, 1]], I, (0.7, .6, .35, .5))
    UP3 = np.array([0, 1.0, 0])
    slab(u0, u1, 0, D, H, number * 7 + 1)
    for k in range(1, n):
        slab(u0 + .12, u1 - .12, D + run * (k - 1) - .02, D + run * k, H - rise * k, number * 7 + 1 + k)
    out['colliders'].append(box_collider(f, (u, H / 2 - .06, D / 2), (W / 2, H / 2 + .06, D / 2), 6))
    for k in range(1, n):
        h = H - rise * k
        out['colliders'].append(box_collider(f, (u, h / 2 - .06, (D + run * k) / 2), (W / 2 - .12, h / 2 + .06, (D + run * k) / 2), 6))
    # Козырёк на стойках: рама из уголка, профлист, ржавая кромка.
    post = 'metal_brown'
    hz, hw = 2.42 + H, 2.72 + H
    pp = (.9, .25, .1, .4)
    e0, e1, zo = u0 - .18, u1 + .18, D + .28
    for x in (u0 + .06, u1 - .06):
        g.box(post, (x, H + (hz - H) / 2, D - .07), (.05, hz - H + .08, .05), .004, pp)
        d.box(post, (x, H + .004, D - .07), (.14, .008, .14), .002, pp)
        for sx in (-1, 1):
            for sz in (-1, 1):
                d.bolt('metal_rust', (x + sx * .05, H + .008, D - .07 + sz * .05), (0, 1, 0))
        g.bar(post, (x, hw - .03, 0.0), (x, hz - .05, zo - .04), .045, .045, .003, pp)
        g.bar(post, (x, hz - .55, D - .07), (x, hz - .08, D - .55), .03, .03, .002, pp)
    for t in (0.04, .5, .97):
        y, z = hw - .03 + (hz - hw - .02) * t, zo * t
        g.bar(post, (e0 + .03, y + .035, z), (e1 - .03, y + .035, z), .04, .03, .003, pp)
    sl = np.array([0, hw - hz, -zo])
    corrugated(g, 'metal_roof', (e0, hz, zo), (e1, hz, zo), np.linalg.norm(sl), (.95, .4, .3, .4), .018, .15, up=norm(sl))
    g.box('metal_rust', ((e0 + e1) / 2, hz - .035, zo + .004), (e1 - e0, .085, .003), 0, (.9, .3, .3, .5))
    for x in (e0, e1):
        g.bar('metal_rust', (x, hw - .02, 0), (x, hz - .02, zo), .004, .07, 0, (.85, .3, .3, .5))
    out['colliders'].append(box_collider(f, (u0 + .06, 1.6, D - .07), (.035, 1.6, .035), 5))
    out['colliders'].append(box_collider(f, (u1 - .06, 1.6, D - .07), (.035, 1.6, .035), 5))
    # Перила: труба на стойках, вниз по ступеням, сварные стыки.
    rail = 'metal_grey'
    rp = (.95, .28, .15, round(number * .37 % 1, 3))
    end = D + run * (n - 1) - .06
    for x in (u0 + .17, u1 - .17):
        s = 1 if x > u else -1
        A, B, C = (x, H + .92, D - .14), (x, H + .92 - H + rise, end), (x, H + .92 - H + rise - .06, end + .07)
        g.tube(rail, [A, (x, H + .92, D - .10), B, C], .021, 10, rp)
        g.tube(rail, [(x, H + .48, D - .12), (x, .48 + rise, end)], .013, 8, rp)
        for zz, yb in ((D - .12, H), (D + run * 1.5 - .05, H - rise * 2), (end, 0.0)):
            t = np.clip((zz - (D - .1)) / (end - D + .1), 0, 1)
            yt = H + .92 - (H - rise) * t
            g.tube(rail, [(x, yb - .02, zz), (x, yt, zz)], .019, 10, rp)
            d.tube(rail, [(x, yb - .002, zz), (x, yb + .006, zz)], .038, 12, (.6, .9, .7, .5))
            d.tube(rail, [(x, yt - .032, zz), (x, yt - .018, zz)], [.019, .0265], 10, (.7, .4, .2, .5), cap=False)
        out['colliders'].append(box_collider(f, (x, .75, (D - .1 + end) / 2), (.03, .75, (end - D + .1) / 2), 5))
    # Боковое ограждение площадки
    for x in (u0 + .05, u1 - .05):
        for h in (.92, .5):
            g.tube(rail, [(x, H + h, .02), (x, H + h, D - .10)], .017 if h > .8 else .012, 8, rp)
        for zz in (.45, 1.1):
            g.tube(rail, [(x, H, zz), (x, H + .92, zz)], .013, 8, rp)
        out['colliders'].append(box_collider(f, (x, H + .5, D / 2), (.025, .5, D / 2 - .05), 5))
    door(g, d, f, rng, u, H, opened, number, out)
    # Доска объявлений справа от двери
    x, y = u + 1.02, H + 1.42
    d.box('metal_rust', (x, y, .018), (.46, .72, .03), .004, (.9, .3, .1, .6))
    for k in range(9):
        w, h = rng.uniform(.09, .15), rng.uniform(.10, .19)
        cx, cy = x + (k % 3 - 1) * .135 + rng.normal(0, .008), y + (k // 3 - 1) * .215 + rng.normal(0, .01)
        paper(d, cx, cy, .035 + k * .0006, w, h, rng, int(rng.integers(0, 16)))
    # Светильник над дверью, горит
    d.box('plastic_grey', (u, H + 2.42, .03), (.30, .13, .05), .012, (.9, .3, 0, .5))
    d.box('lamp_on', (u, H + 2.415, .068), (.25, .085, .03), .01, (1, 0, 0, .5))
    d.tube('cable', [(u + .15, H + 2.42, .02), (u + .5, H + 2.44, .012), (u + 1.2, H + 2.46, .012)], .006, 6, (.9, .2, 0, .5))
    f.entrances.append((u, H))


def paper(d, cx, cy, z, w, h, rng, idx):
    """Листок с объявлением: бумага чуть отогнута, картинка из атласа 4×4."""
    m = 4
    c = rng.uniform(.004, .022) * np.linspace(0, 1, m + 1) ** 2
    xs = np.linspace(-w / 2, w / 2, m + 1)
    u0, v0 = (idx % 4) / 4, (idx // 4) / 4
    V, UV, I = [], [], []
    a = rng.normal(0, .05)
    for j, y in enumerate((-h / 2, h / 2)):
        for i, x in enumerate(xs):
            V.append((cx + x * math.cos(a) - y * math.sin(a), cy + y * math.cos(a) + x * math.sin(a), z + (c[i] if j == 0 else c[i] * .2)))
            UV.append((u0 + .25 * i / m, v0 + .25 * (1 - j)))
    for i in range(m):
        I += [i, i + 1, i + m + 2, i, i + m + 2, i + m + 1]
    d.add('paper', V, np.tile([0, 0, 1.], (len(V), 1)), UV, I, (.95, .25, .1, rng.random()))


def door(g, d, f, rng, u, H, opened, number, out):
    """Стальная дверь подъезда в проёме; у первого подъезда открыта, за ней тамбур с почтовыми ящиками."""
    W, h, D = 1.32, 2.12, .22
    u0, u1 = u - W / 2, u + W / 2
    wall = f.style['wall']
    for q in (((u0, H, 0), (u0, H, -D), (u0, H + h, -D), (u0, H + h, 0)), ((u1, H, -D), (u1, H, 0), (u1, H + h, 0), (u1, H + h, -D)), ((u0, H + h, -D), (u1, H + h, -D), (u1, H + h, 0), (u0, H + h, 0))):
        wquad(g, f, wall, *q, (.7, .3, .1, .5))
    fr = (.9, .3, .1, .4)
    z = -.10
    for x in (u0 + .03, u1 - .03):
        g.box('metal_brown', (x, H + h / 2, z), (.06, h, .09), .004, fr)
    g.box('metal_brown', (u, H + h - .03, z), (W - .12, .06, .09), .004, fr)
    g.box('metal_brown', (u, H + .012, z), (W, .024, .12), .004, (.7, .6, .2, .4))
    lw = W - .13
    ang = -1.50 if opened else 0
    g.push(trs((u1 - .065, H + .03, z + .02), yaw=-ang)); d.push(trs((u1 - .065, H + .03, z + .02), yaw=-ang))
    lh = h - .10
    lp = (.95, .3, .1, .3)
    g.box('metal_door', (-lw / 2, lh / 2, 0), (lw, lh, .05), .004, lp)
    for yy in (.55, 1.45):
        g.box('metal_door', (-lw / 2, yy, .027), (lw - .2, .62, .008), .006, lp)
    d.tube('metal_grey', [(-lw + .10, .92, .03), (-lw + .10, .92, .075), (-lw + .10, 1.18, .075), (-lw + .10, 1.18, .03)], .010, 8, (1, .1, 0, .6))
    d.box('metal_grey', (-lw + .07, 1.32, .03), (.06, .12, .012), .003, (1, .1, 0, .6))
    for yy in (.2, 1.0, 1.85):
        d.tube('metal_brown', [(.012, yy - .06, .02), (.012, yy + .06, .02)], .013, 10, (.8, .4, .2, .5))
    g.pop(); d.pop()
    # Домофон: корпус, 12 кнопок, экран
    x, y = u0 - .20, H + 1.38
    d.box('metal_grey', (x, y, .014), (.115, .19, .028), .004, (1, .15, 0, .6))
    d.box('rubber', (x, y + .062, .029), (.075, .028, .003), 0, (.6, 0, 0, .5))
    for k in range(12):
        d.box('metal_grey', (x + (k % 3 - 1) * .026, y + .022 - (k // 3) * .024, .031), (.018, .016, .006), .002, (.85, .25, 0, .8))
    # Табличка с номерами квартир
    P = np.array([(u - .3, H + h + .06, .012), (u + .3, H + h + .06, .012), (u + .3, H + h + .21, .012), (u - .3, H + h + .21, .012)])
    d.add('signs', P, np.tile([0, 0, 1.], (4, 1)), sign_uv(3 + number % 4), [0, 1, 2, 0, 2, 3], (.95, .2, 0, .5))
    if opened:
        vestibule(g, d, u, H, h, W, D, rng)
        out['open_door'] = f.world(u, H, -D).tolist()
    # Дальше порога тамбура войти нельзя: там решётка второй двери.
    zc = -2.15 if opened else -.10
    out['colliders'].append(box_collider(f, (u, H + 1.1, zc), (W / 2 + .5, 1.1, .05), 5))
    if opened:
        for s in (-1, 1):
            out['colliders'].append(box_collider(f, (u + s * 1.15, H + 1.1, -1.15), (.05, 1.1, 1.0), 1))
        out['colliders'].append(box_collider(f, (u, H - .15, -1.1), (1.2, .15, 1.15), 1))


def sign_uv(i):
    u, v = (i % 4) / 4, (i // 4) / 4
    return np.array([(u, v + .25), (u + .25, v + .25), (u + .25, v), (u, v)])


def vestibule(g, d, u, H, h, W, D, rng):
    x0, x1, zb, top = u - 1.1, u + 1.1, -2.1, H + 2.45
    z = -D
    a0, a1 = u - W / 2, u + W / 2
    pt = lambda ao: (ao, .35, 0, .4)
    g.quad('interior_green', (x0, H, z), (x0, H, zb), (x0, H + 1.4, zb), (x0, H + 1.4, z), pt(.42))
    g.quad('interior', (x0, H + 1.4, z), (x0, H + 1.4, zb), (x0, top, zb), (x0, top, z), pt(.38))
    g.quad('interior_green', (x1, H, zb), (x1, H, z), (x1, H + 1.4, z), (x1, H + 1.4, zb), pt(.42))
    g.quad('interior', (x1, H + 1.4, zb), (x1, H + 1.4, z), (x1, top, z), (x1, top, zb), pt(.38))
    g.quad('interior_green', (x0, H, zb), (x1, H, zb), (x1, H + 1.4, zb), (x0, H + 1.4, zb), pt(.3))
    g.quad('interior', (x0, H + 1.4, zb), (x1, H + 1.4, zb), (x1, top, zb), (x0, top, zb), pt(.28))
    g.quad('interior', (x0, top, zb), (x1, top, zb), (x1, top, z), (x0, top, z), pt(.25))
    g.quad('concrete_rough', (x0, H, z), (x1, H, z), (x1, H, zb), (x0, H, zb), pt(.5))
    g.quad('concrete_rough', (a0, H, 0), (a1, H, 0), (a1, H, z), (a0, H, z), pt(.7))
    for p, q in ((x0, a0), (a1, x1)):
        g.quad('interior', (q, H, z), (p, H, z), (p, top, z), (q, top, z), pt(.2))
    g.quad('interior', (a1, H + h, z), (a0, H + h, z), (a0, top, z), (a1, top, z), pt(.2))
    # Ступени к первому этажу и вторая дверь
    for k in range(3):
        g.box('concrete_rough', (u + .35, H + .07 + k * .15, zb + .45 - k * .15 + .02), (1.4, .16, .3), .01, pt(.35))
    # Почтовые ящики 2×5 на левой стене
    for r in range(5):
        for c in range(2):
            y, zz = H + 1.05 + r * .13, z - .75 - c * .36
            d.box('metal_blue', (x0 + .08, y, zz), (.16, .122, .35), .003, (.5, .3, 0, rng.random()))
            d.box('rubber', (x0 + .162, y + .035, zz), (.003, .014, .24), 0, (.3, 0, 0, .5))
            d.tube('metal_grey', [(x0 + .16, y - .02, zz + .13), (x0 + .168, y - .02, zz + .13)], .008, 8, (.6, .1, 0, .6))


def box_collider(f, c, h, s):
    """Коллайдер-коробка в мировых координатах с поворотом фасада."""
    p = f.world(*c)
    yaw = math.atan2(f.M[0, 2], f.M[2, 2])
    return dict(p=[round(float(v), 4) for v in p], h=[round(float(v), 4) for v in h], q=[0, round(math.sin(yaw / 2), 6), 0, round(math.cos(yaw / 2), 6)], s=s)


SECTION = [(3.2, 'W'), (2.6, 'K'), (2.6, 'S'), (2.6, 'K'), (3.2, 'W'), (3.2, 'B')]


def build(name, M, sections, depth, style, atlas, rng, out, front_detail=True, back_detail=False, sides=(True, True), ppm=26, first_open=False, balcony_from=0):
    """Возвращает {узлы базовой геометрии}, детали по секциям, список фасадов и точек для реквизита."""
    base, sun = Geo(), Geo()
    details = {}
    H = BASE + FLOOR * 5
    top = H + .55
    L = sum(w for w, _ in SECTION) * sections
    wall = style['wall']
    facades = []

    def facade(FM, length, bays, front, det):
        f = Facade(length, top, atlas.alloc(length, top, ppm if det else ppm * .45), M @ FM, atlas.w, atlas.h, style=style)
        facades.append(f)
        base.push(M @ FM)
        w2 = np.random.default_rng([len(facades), 91])  # свой поток: следы износа не меняют окон и балконов
        u = 0.0
        ent = 0
        for bi, (w, kind) in enumerate(bays):
            seg = int(u // 17.4)
            dg = details.setdefault((len(facades) - 1, seg), Geo()) if det else Geo()
            if len(dg.stack) == 1:
                dg.push(M @ FM)
            c = u + w / 2
            f.seams_v.append(u)
            every = []
            for fl in range(5):
                v0 = BASE + fl * FLOOR
                holes, wins = [], []
                if kind in 'WK':
                    ww, wh = (1.5, 1.42) if kind == 'W' else (1.25, 1.42)
                    wins.append((c, v0 + .86, ww, wh))
                elif kind == 'B':
                    if fl == 0 or not front or seg < balcony_from:
                        wins.append((c, v0 + .86, 1.5, 1.42))
                    else:
                        wins.append((c + .42, v0 + .86, 1.32, 1.42))
                        wins.append((c - .62, v0 + .10, .72, 2.18))
                elif kind == 'S':
                    if front:
                        if fl == 0:
                            holes.append((c - .66, c + .66, v0, PORCH + 2.12))
                        if fl > 0:
                            wins.append((c, v0 - .55 + .35, 1.15, 1.15))
                    else:
                        wins.append((c, v0 + .86, 1.25, 1.42))
                y0, y1 = v0, v0 + FLOOR
                holes += [(cu - a / 2, cu + a / 2, b, b + h) for cu, b, a, h in wins]
                every += holes
                clipped = []
                for hh in holes:
                    clipped.append((hh[0], hh[1], max(hh[2], y0 + .011), min(hh[3], y1 - .011)))
                var = .35 + .3 * rng.random()
                free = lambda a, b, a2, b2: all(b + .05 < q[0] or a - .05 > q[1] or b2 + .05 < q[2] or a2 - .05 > q[3] for q in clipped)
                bad = []
                if kind != 'S' or not front:
                    for _ in range(int(w2.random() < ((.75 if fl == 0 else .16) if det else 0)) + int(w2.random() < (.30 if det and fl == 0 else 0))):
                        for _ in range(12):
                            sw, sh = w2.uniform(.35, 1.05), w2.uniform(.25, .75)
                            low = fl == 0 and w2.random() < .65
                            cu, cv = w2.uniform(u + sw / 2 + .05, u + w - sw / 2 - .05), (y0 + .03 + sh / 2 if low else w2.uniform(y0 + sh / 2 + .04, y1 - sh / 2 - .04))
                            if free(cu - sw / 2, cu + sw / 2, cv - sh / 2, cv + sh / 2):
                                clipped.append((cu - sw / 2, cu + sw / 2, cv - sh / 2, cv + sh / 2)); bad.append((cu, cv, sw, sh)); break
                panel(base, f, wall, u, u + w, y0, y1, clipped, var)
                for q in bad:
                    spall(base, f, wall, w2, *q, var)
                if det and w2.random() < (.42 if fl == 0 else .13):
                    for _ in range(8):
                        a_, b_ = w2.uniform(.18, .62), w2.uniform(.14, .42)
                        cu, cv = w2.uniform(u + a_ + .08, u + w - a_ - .08), w2.uniform(y0 + b_ + .06, y1 - b_ - .06)
                        if free(cu - a_ * 1.4, cu + a_ * 1.4, cv - b_ * 1.4, cv + b_ * 1.4):
                            repair(base, f, w2, cu, cv, a_, b_, str(w2.choice([wall + '_fix', 'fix_grey', 'fix_light'], p=[.5, .3, .2]))); break
                for i, (cu, b, a, h) in enumerate(wins):
                    k = rng.random()
                    fk = 'wood' if kind == 'S' else 'pvc' if k < .62 else 'wood' if k < .88 else 'brown'
                    window(base, dg, f, rng, cu, b, a, h, fk, wall, grille=(fl == 0 and det and kind != 'S' and rng.random() < .8), sill=h < 2, fine=det and fl < 2)
                if kind == 'B' and fl > 0 and front and seg >= balcony_from:
                    balcony(base, dg, f, rng, c, v0, 2.9, wall)
            # Швы между панелями и цоколь
            for fl in range(6):
                y = BASE + fl * FLOOR
                # Шов обрывается у проёмов: на двери и окнах ему делать нечего.
                run, x = [], u
                for q in sorted(q for q in every if q[2] - .06 < y < q[3] + .06):
                    run.append((x, q[0] - .01)); x = max(x, q[1] + .01)
                run = [(p, q) for p, q in [*run, (x, u + w)] if q - p > .04]
                for p, q in run:
                    wquad(base, f, 'sealant', (p, y - .02, -.015), (q, y - .02, -.015), (q, y + .02, -.015), (p, y + .02, -.015), (.5, .5, .1, .5))
                if rng.random() < .3 and det:
                    if len(run) == 1:
                        band(base, f, rng, (u + .05, y), (u + w - .05, y))
                    else:
                        band(Geo(), f, rng, (u + .05, y), (u + w - .05, y))  # поток случайных чисел тот же: остальной фасад не меняется
                        for p, q in run:
                            if q - p > .4:
                                band(base, f, w2, (p + .02, y), (q - .02, y))
            wquad(base, f, 'sealant', (u - .02, BASE, -.015), (u + .02, BASE, -.015), (u + .02, H, -.015), (u - .02, H, -.015), (.5, .5, .1, .5))
            if rng.random() < .35 and det:
                fl = int(rng.integers(0, 4))
                band(base, f, rng, (u, BASE + fl * FLOOR + .1), (u, BASE + (fl + 1) * FLOOR + .5))
            zp = .05
            hole = kind == 'S' and front
            cut = [(u, c - .66), (c + .66, u + w)] if hole else [(u, u + w)]
            for a, b in cut:
                m = max(1, int((b - a) / .65))
                xs = np.linspace(a, b, m + 1)
                for i in range(m):
                    if det and w2.random() < .16:  # цоколь отбит: проём в облицовке и сырой бетон
                        xa, xb = xs[i], xs[i + 1]
                        sh = w2.uniform(.24, .46); cv = w2.uniform(.10 + sh / 2, BASE - .10 - sh / 2); sw = min(xb - xa - .02, w2.uniform(.3, .62)); cu = (xa + xb) / 2
                        for q in ((xa, xb, -.35, cv - sh / 2), (xa, xb, cv + sh / 2, BASE - .07), (xa, cu - sw / 2, cv - sh / 2, cv + sh / 2), (cu + sw / 2, xb, cv - sh / 2, cv + sh / 2)):
                            wquad(base, f, 'plinth', (q[0], q[2], zp), (q[1], q[2], zp), (q[1], q[3], zp), (q[0], q[3], zp), (.9, .5, .4, .5))
                        spall(base, f, 'plinth', w2, cu, cv, sw, sh, .5, zp)
                    else:
                        wquad(base, f, 'plinth', (xs[i], -.35, zp), (xs[i + 1], -.35, zp), (xs[i + 1], BASE - .07, zp), (xs[i], BASE - .07, zp), (.9, .5, .4, .5))
                    wquad(base, f, 'plinth', (xs[i], BASE - .07, zp), (xs[i + 1], BASE - .07, zp), (xs[i + 1], BASE, 0), (xs[i], BASE, 0), (.9, .6, .4, .5))
            if not hole and kind != 'S' and det:
                vent(base, dg, f, c + .5, .42, zp)
            if hole:
                ent += 1
                porch(base, dg, f, rng, c, 0, first_open and ent == 1, ent + style.get('ent0', 0), out)
            u += w
        # Парапет: стенка и оцинкованный фартук
        wquad(base, f, wall, (0, H, 0), (length, H, 0), (length, top, 0), (0, top, 0), (1, .5, .3, .4))
        base.quad('galvanised', (-.05, top - .05, .05), (length + .05, top - .05, .05), (length + .05, top + .03, .04), (-.05, top + .03, .04), (.95, .4, .2, .5))
        base.quad('galvanised', (-.05, top + .03, .04), (length + .05, top + .03, .04), (length + .05, top + .04, -.35), (-.05, top + .04, -.35), (1, .5, .4, .5))
        base.quad('galvanised', (0, top - .05, .05), (0, top - .05, 0), (length, top - .05, 0), (length, top - .05, .05), (.4, .5, .2, .5))
        if det:
            for s in range(sections if length > 20 else 1):
                x = (s + 1) * 17.4 - .02 if length > 20 else length - .3
                dg = details.setdefault((len(facades) - 1, min(s, max(0, int(length // 17.4) - 1))), Geo())
                if len(dg.stack) == 1:
                    dg.push(M @ FM)
                downpipe(base, dg, f, rng, min(x, length - .25), H + .1)
            for s in range(sections if length > 20 else 0):  # газовая труба над окнами первого этажа и связки кабелей
                dg = details[(len(facades) - 1, s)]
                a, b = s * 17.4 + .4, (s + 1) * 17.4 - .4
                y = BASE + FLOOR * 1 + .02
                if style.get('gas', True) and front:
                    clip_run(dg, 'metal_gas', [(a - .4, y + .22, .075), (b + .4, y + .22, .075)], .0215, 2.2, seg=8)
                    for q in f.windows:
                        if a < q[0] < b and q[1] < BASE + 1.2 and w2.random() < .5:  # отвод в кухню с краном
                            x = q[0] - q[2] / 2 - .16
                            dg.tube('metal_gas', [(x, y + .22, .075), (x, y - .10, .075), (x, y - .14, .06), (x, y - .15, -.02)], .0125, 7, (.95, .25, .1, .5))
                            dg.tube('metal_grey', [(x, y + .06, .075), (x, y + .11, .075)], .02, 8, (.9, .4, 0, .5)); dg.box('metal_rust', (x + .035, y + .085, .078), (.07, .012, .006), .002)
                for k in range(int(w2.integers(1, 4))):
                    y1_ = BASE + FLOOR * (2 + int(w2.integers(0, 3))) - .16 + k * .016
                    X = np.linspace(a, b, 22)
                    clip_run(dg, 'cable', np.stack([X, y1_ - .030 * np.abs(np.sin((X - a) * 1.7)) + w2.normal(0, .003, 22), np.full(22, .014)], 1), .0045, 1.85, 'metal_grey', 4)
                x = a + w2.uniform(.2, 1.2)
                if front and all(abs(x - q[0]) > q[2] / 2 + .1 for q in f.windows):
                    Y = np.linspace(.9, H, 14)
                    clip_run(dg, 'cable', np.stack([x + w2.normal(0, .006, 14), Y, np.full(14, .016)], 1), .007, 1.3, 'metal_grey', 5)
        base.pop()
        return f

    bays = SECTION * sections
    front = facade(np.eye(4), L, bays, True, front_detail)
    back = facade(trs((L, 0, -depth), math.pi), L, [(w, 'W' if k in 'B' else k) for w, k in bays[::-1]], False, back_detail)
    end = [(3.0, 'P'), (3.0, 'K'), (3.0, 'P'), (depth - 9.0, 'P')]
    left = facade(trs((0, 0, -depth), -math.pi / 2), depth, end, False, sides[0])
    right = facade(trs((L, 0, 0), math.pi / 2), depth, end[::-1], False, sides[1])
    # Кровля: рулонный ковёр, шахты, антенны
    base.push(M)
    base.quad('roof_felt', (0, H + .12, 0), (L, H + .12, 0), (L, H + .12, -depth), (0, H + .12, -depth), (.9, .4, .3, .5))
    for a, b, z0, z1, n in ((0, L, -.35, -.35, 1), (L, 0, -depth + .35, -depth + .35, 1)):
        base.quad(wall, (b, H + .1, z0), (a, H + .1, z0), (a, top + .04, z0), (b, top + .04, z0), (.7, .5, .3, .5))
    for s in range(sections):
        x = s * 17.4 + 7.1
        for q in (4.6, 8.2):
            base.box('brick', (x + (q - 4) * .8, H + .75, -q), (.9, 1.3, .55), .01, (.9, .4, .3, rng.random()))
            base.box('concrete_rough', (x + (q - 4) * .8, H + 1.45, -q), (1.1, .08, .75), .01, (.9, .5, .3, .5))
        xx = x + rng.uniform(-3, 5)
        base.tube('metal_grey', [(xx, H, -2.2), (xx, H + 3.1, -2.2)], .018, 6, (1, .3, .1, .5))
        for k in range(6):
            ln = .75 - k * .07
            base.tube('metal_grey', [(xx - ln / 2, H + 2.95, -2.2 + (k - 2.5) * .16), (xx + ln / 2, H + 2.95, -2.2 + (k - 2.5) * .16)], .005, 4, (1, .2, 0, .5), cap=False)
        base.tube('metal_grey', [(xx, H + 2.95, -2.65), (xx, H + 2.95, -1.75)], .008, 4, (1, .2, 0, .5), cap=False)
    base.pop()
    # Простой объём для карты солнца
    sun.push(M)
    sun.box('concrete_rough', (L / 2, top / 2 - .15, -depth / 2), (L - .06, top + .3, depth - .06))
    for cu, v0, W, D in front.balconies:
        sun.box('concrete_rough', (cu, v0 - .08, D / 2), (W, .13, D))
        sun.box('concrete_rough', (cu, v0 + .5, D - .05), (W, .95, .03))
    for u, h in front.entrances:
        sun.box('concrete_rough', (u, 3.18, 1.1), (3.0, .05, 2.25))
        sun.box('concrete_rough', (u, h / 2, .97), (2.7, h, 1.95))
    sun.pop()
    out['colliders'].append(world_box(M, (L / 2, 3, -depth / 2), (L / 2, 3.4, depth / 2), 1) if not first_open else None)
    if first_open:  # проём тамбура остаётся проходимым
        e = front.entrances[0][0]
        for a, b in ((0, e - 1.1), (e + 1.1, L)):
            out['colliders'].append(world_box(M, ((a + b) / 2, 3, -depth / 2), ((b - a) / 2, 3.4, depth / 2), 1))
        out['colliders'].append(world_box(M, (e, 3, -depth / 2 - 1.2), (1.2, 3.4, depth / 2 - 1.2), 1))
        for s in (-1, 1):
            out['colliders'].append(world_box(M, (e + s * .9, 3, -.12), (.22, 3.4, .1), 1))
    out['colliders'][:] = [c for c in out['colliders'] if c]
    return base, sun, details, facades


def world_box(M, c, h, s):
    p = (M @ np.array([*c, 1.0]))[:3]
    yaw = math.atan2(M[0, 2], M[2, 2])
    return dict(p=[round(float(v), 4) for v in p], h=[round(float(v), 4) for v in h], q=[0, round(math.sin(yaw / 2), 6), 0, round(math.cos(yaw / 2), 6)], s=s)


def vent(g, d, f, u, y, z):
    """Продух в цоколе с решёткой."""
    w, h = .34, .20
    g.quad('interior', (u - w / 2, y - h / 2, z + .001), (u + w / 2, y - h / 2, z + .001), (u + w / 2, y + h / 2, z + .001), (u - w / 2, y + h / 2, z + .001), (.12, 0, 0, .5))
    p = (.85, .4, .2, .5)
    for q, s in (((u, y - h / 2, z + .008), (w + .03, .02, .016)), ((u, y + h / 2, z + .008), (w + .03, .02, .016)), ((u - w / 2, y, z + .008), (.02, h, .016)), ((u + w / 2, y, z + .008), (.02, h, .016))):
        d.box('metal_rust', q, s, .002, p)
    for k in range(1, 9):
        d.tube('metal_rust', [(u - w / 2 + w * k / 9, y - h / 2, z + .008), (u - w / 2 + w * k / 9, y + h / 2, z + .008)], .004, 5, p, cap=False)
    for k in (1, 2):
        d.tube('metal_rust', [(u - w / 2, y - h / 2 + h * k / 3, z + .012), (u + w / 2, y - h / 2 + h * k / 3, z + .012)], .004, 5, p, cap=False)


def band(g, f, rng, a, b):
    """Заделка шва мастикой: полоса с неровными краями, выступает на 4 мм."""
    a, b = np.array(a), np.array(b)
    d = b - a
    L = np.linalg.norm(d)
    d /= L
    n2 = np.array([-d[1], d[0]])
    m = max(3, int(L / .22))
    t = np.linspace(0, L, m + 1)
    w0, w1 = .05 + rng.normal(0, .011, m + 1), .05 + rng.normal(0, .011, m + 1)
    C = a + np.outer(t, d)
    A, B = C - n2 * w0[:, None], C + n2 * w1[:, None]
    z = .004
    var = rng.random()
    if d[0] < .5:
        A, B = B, A
    for i in range(m):
        q = [(*A[i], z), (*A[i + 1], z), (*B[i + 1], z), (*B[i], z)]
        if np.cross(np.subtract(q[1], q[0]), np.subtract(q[3], q[0]))[2] < 0:
            q = q[::-1]
        wquad(g, f, 'mastic', *q, (.95, .2, .1, var))
