"""Кварталы вдоль сегмента 150 м: по 4 варианта на район и 2 перехода (сквер). city.py [имена] -> ArtSource/build/city_*.glb

Чанк строится для правой стороны: x - от линии ограждения наружу (фасады на 1000 см), z вдоль дороги, центр сегмента в нуле.
Для левой стороны та же модель поворачивается на 180 градусов.
"""
import json, os, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import geo
from geo import Surf, Model
from facade_canvas import BAY, GROUND, FLOOR, TOP, BLOCK_W, BLOCK_H
from facades import DISTRICTS, PATCHES

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build'); LINE = 1000.0; HALF = 7500.0
UNIFORM = {(1, 0): (0, 1, 2, 3), (1, 2): (0, 1, 2, 3), (2, 0): (0, 2, 1, 3), (2, 1): (0, 1, 3, 2), (2, 2): (0, 2), (2, 3): (0, 1, 2, 3), (0, 2): (0, 2)}   # стили, где оси взаимозаменяемы


class Quads:
    """Набор прямоугольников с готовыми нормалями и UV."""
    def __init__(self): self.p, self.n, self.uv, self.c = [], [], [], []

    def add(self, q, n, uv, c=(1, 1, 1)):
        q = np.asarray(q, float); n = np.asarray(n, float); uv = np.asarray(uv, float)
        if np.dot(np.cross(q[1] - q[0], q[2] - q[0]), n) < 0: q, uv = q[::-1], uv[::-1]
        self.p.append(q); self.n.append(np.tile(n, (4, 1))); self.uv.append(uv); self.c.append(np.tile(np.r_[c, 1.0], (4, 1)) if np.ndim(c) == 1 else np.c_[c, np.ones(4)])

    def surf(self):
        k = len(self.p); i = np.arange(k)[:, None] * 4; t = np.concatenate([i + [0, 1, 2], i + [0, 2, 3]]); s = Surf(np.concatenate(self.p), np.concatenate(self.n), t, np.concatenate(self.uv)); s.c = np.concatenate(self.c); return s


def tile_uv(style, x, y):
    """Метры блока стиля -> UV атласа, с отступом в полпикселя от границ блока."""
    x = np.clip(x, 0.008, BLOCK_W - 0.008); y = np.clip(y, 0.008, BLOCK_H - 0.008); return np.stack([((style % 2) * 1024 + x * 80) / 2048, ((style // 2) * 960 + (BLOCK_H - y) * 80) / 2048], -1)


def patch_uv(name, a, b):
    i = PATCHES.index(name); a = np.asarray(a, float); b = np.asarray(b, float); return np.stack([(i * 128 + 3 + np.clip(a, 0, 1) * 122) / 2048, (1920 + 3 + (1 - np.clip(b, 0, 1)) * 122) / 2048], -1)


class Building:
    """Дом: фасад на дорогу, два торца, крыша. Начало - левый нижний угол фасада, если смотреть с дороги."""
    def __init__(self, district, style, meta, bays, floors, z0, setback, tint, rng, depth_bays=4):
        self.d, self.s, self.meta, self.bays, self.floors, self.z0, self.x0, self.tint, self.rng, self.db = district, style, meta, bays, floors, z0, LINE + setback * 100, np.asarray(tint), rng, depth_bays
        self.w = bays * BAY; sh = UNIFORM.get((district, style)); self.bands = [(0.0, 0.0, GROUND, 0)]; y = GROUND
        for f in range(floors): k = 0 if sh is None else sh[(f // 2) % len(sh)]; self.bands.append((y, GROUND + (f % 2) * FLOOR, FLOOR, k)); y += FLOOR
        self.bands.append((y, TOP, BLOCK_H - TOP, 0)); self.h = y + BLOCK_H - TOP

    def at(self, s, y, d): return np.array([self.x0 - d, y * 100, self.z0 - s * 100])     # s, y в метрах; d - вынос к дороге в см

    def shade(self, y): return self.tint * (0.80 + 0.20 * min(1.0, y / 5.0))               # к тротуару темнее

    def front(self, q, detail, least=6):
        """least - наименьшая глубина рельефа в см: вблизи видны оконные откосы, на среднем плане остаются лоджии и эркеры."""
        rects = [r for r in self.meta['geo'] if abs(r[4]) >= least] if detail else []; N = np.array([-1.0, 0, 0])
        if not detail:
            for y, ty, h, k in self._pairs():
                a = 0
                while a < self.bays:
                    b = min(self.bays, a + 4 - (a + k) % 4); t0 = ((a + k) % 4) * BAY; t1 = t0 + (b - a) * BAY; c = [self.shade(v) for v in (y, y, y + h, y + h)]
                    q.add([self.at(a * BAY, y, 0), self.at(b * BAY, y, 0), self.at(b * BAY, y + h, 0), self.at(a * BAY, y + h, 0)], N, tile_uv(self.s, np.array([t0, t1, t1, t0]), np.array([ty, ty, ty + h, ty + h])), np.array(c)); a = b
            return
        # общая сетка фасада: разрывы по всем прямоугольникам глубины
        col, colmap = [], []
        for b in range(self.bays):
            ks = {k for _, _, _, k in self.bands}; pts = {0.0, BAY}
            for k in ks:
                t = ((b + k) % 4) * BAY
                for r in rects: pts |= {round(v - t, 3) for v in (r[0], r[2]) if 0 < v - t < BAY}
            pts = sorted(pts); col += [(b, u, v) for u, v in zip(pts[:-1], pts[1:]) if v - u > 1e-3]
        row = []
        for i, (y, ty, h, k) in enumerate(self.bands):
            pts = {0.0, round(h, 3)}
            for r in rects: pts |= {round(v - ty, 3) for v in (r[1], r[3]) if 0 < v - ty < h - 1e-3}
            pts = sorted(pts); row += [(i, u, v) for u, v in zip(pts[:-1], pts[1:]) if v - u > 1e-3]
        nc, nr = len(col), len(row); D = np.zeros((nr, nc)); cb = np.array([c[0] for c in col]); cm = np.array([(c[1] + c[2]) / 2 for c in col])
        for j, (i, u, v) in enumerate(row):
            _, ty, _, k = self.bands[i]; tx = ((cb + k) % 4) * BAY + cm; yy = ty + (u + v) / 2
            for r in rects:
                if r[1] < yy < r[3]: m = (tx > r[0]) & (tx < r[2]); D[j, m] = r[4]
        X0 = np.array([c[0] * BAY + c[1] for c in col]); X1 = np.array([c[0] * BAY + c[2] for c in col]); Y0 = np.array([self.bands[r[0]][0] + r[1] for r in row]); Y1 = np.array([self.bands[r[0]][0] + r[2] for r in row]); rb = np.array([r[0] for r in row])
        def uvp(x, y, c, r):
            _, ty, _, k = self.bands[rb[r]]; return tile_uv(self.s, ((cb[c] + k) % 4) * BAY + x - cb[c] * BAY, ty + y - self.bands[rb[r]][0])
        used = np.zeros((nr, nc), bool)
        for r in range(nr):
            for c in range(nc):
                if used[r, c]: continue
                d = D[r, c]; c2 = c + 1
                while c2 < nc and not used[r, c2] and D[r, c2] == d and self._same_tile(cb[c], cb[c2], rb[r]): c2 += 1
                r2 = r + 1
                while r2 < nr and rb[r2] == rb[r] and (D[r2, c:c2] == d).all() and not used[r2, c:c2].any(): r2 += 1
                used[r:r2, c:c2] = True; x0, x1, y0, y1 = X0[c], X1[c2 - 1], Y0[r], Y1[r2 - 1]
                uv = np.stack([uvp(x0, y0, c, r), uvp(x1, y0, c2 - 1, r), uvp(x1, y1, c2 - 1, r), uvp(x0, y1, c, r)]); q.add([self.at(x0, y0, d), self.at(x1, y0, d), self.at(x1, y1, d), self.at(x0, y1, d)], N, uv, np.array([self.shade(v) for v in (y0, y0, y1, y1)]))
        # откосы и торцы выступов
        E = np.zeros((nr + 2, nc + 2)); E[1:-1, 1:-1] = D; E[0] = E[1]; E[-1, 1:-1] = np.where(D[-1] > 0, 0, D[-1])
        for c in range(nc + 1):
            r = 0
            while r < nr:
                a, b = E[r + 1, c], E[r + 1, c + 1]
                if a == b: r += 1; continue
                r2 = r + 1
                while r2 < nr and rb[r2] == rb[r] and E[r2 + 1, c] == a and E[r2 + 1, c + 1] == b: r2 += 1
                hi = c - 1 if a > b else c; sg = -1 if a > b else 1; hi = min(max(hi, 0), nc - 1); x = X1[c - 1] if c > 0 else X0[0]; k = min(abs(a - b) / 100, 0.28) * sg; lo, up = min(a, b), max(a, b); y0, y1 = Y0[r], Y1[r2 - 1]
                uv = np.stack([uvp(x + 0.004 * sg, y0, hi, r), uvp(x + k, y0, hi, r), uvp(x + k, y1, hi, r), uvp(x + 0.004 * sg, y1, hi, r)]); n = np.array([0, 0, -1.0]) if a > b else np.array([0, 0, 1.0]); s0, s1 = self.shade(y0) * 0.9, self.shade(y1) * 0.9
                q.add([self.at(x, y0, up), self.at(x, y0, lo), self.at(x, y1, lo), self.at(x, y1, up)], n, uv, np.array([s0, s0, s1, s1])); r = r2
        for r in range(1, nr + 1):
            c = 0
            while c < nc:
                a, b = E[r, c + 1], E[r + 1, c + 1]
                if a == b: c += 1; continue
                c2 = c + 1
                while c2 < nc and E[r, c2 + 1] == a and E[r + 1, c2 + 1] == b and self._same_tile(cb[c], cb[c2], rb[min(r, nr - 1)]) and self._same_tile(cb[c], cb[c2], rb[r - 1]): c2 += 1
                hi = r - 1 if a > b else min(r, nr - 1); sg = -1 if a > b else 1; y = Y1[r - 1]; k = min(abs(a - b) / 100, 0.28) * sg; lo, up = min(a, b), max(a, b); x0, x1 = X0[c], X1[c2 - 1]
                uv = np.stack([uvp(x0, y + 0.004 * sg, c, hi), uvp(x1, y + 0.004 * sg, c2 - 1, hi), uvp(x1, y + k, c2 - 1, hi), uvp(x0, y + k, c, hi)]); n = np.array([0, 1.0, 0]) if a > b else np.array([0, -1.0, 0]); s = self.shade(y) * (1.0 if a > b else 0.6)
                q.add([self.at(x0, y, up), self.at(x1, y, up), self.at(x1, y, lo), self.at(x0, y, lo)], n, uv, s); c = c2

    def _same_tile(self, b0, b1, band): k = self.bands[band][3]; return (b0 + k) // 4 == (b1 + k) // 4

    def _pairs(self):
        """Полосы для дальнего фасада: первый этаж, пары этажей, карниз."""
        out = [self.bands[0]]; f = 0
        while f < self.floors:
            y, ty, h, k = self.bands[1 + f]; two = f % 2 == 0 and f + 1 < self.floors; out.append((y, ty, h * (2 if two else 1), k)); f += 2 if two else 1
        return out + [self.bands[-1]]

    def rest(self, q, detail):
        W, H, dp = self.w, self.h, self.db * BAY * 100
        for side in (0, 1):  # торцы - плоские, с тем же рисунком этажей
            z = self.z0 if side == 0 else self.z0 - W * 100; n = np.array([0, 0, 1.0 if side == 0 else -1.0])
            for y, ty, h, k in self._pairs():
                for a in range(0, self.db, 4):
                    b = min(self.db, a + 4); xa, xb = self.x0 + a * BAY * 100, self.x0 + b * BAY * 100; q.add([[xa, y * 100, z], [xb, y * 100, z], [xb, (y + h) * 100, z], [xa, (y + h) * 100, z]], n, tile_uv(self.s, np.array([0, (b - a) * BAY, (b - a) * BAY, 0])[[0, 1, 2, 3] if side else [1, 0, 3, 2]], np.array([ty, ty, ty + h, ty + h])), np.array([self.shade(v) for v in (y, y, y + h, y + h)]))
        z1 = self.z0 - W * 100; y = H * 100; t = self.tint
        if self.d == 1:  # скатная металлическая кровля
            rise = 260; xm = self.x0 + dp * 0.42; k = max(1, int(W / 6.4))
            for i in range(k):
                za, zb = self.z0 + (z1 - self.z0) * i / k, self.z0 + (z1 - self.z0) * (i + 1) / k; n = np.array([-rise, xm - self.x0, 0]) / np.hypot(rise, xm - self.x0); q.add([[self.x0 - 5, y - 12, za], [self.x0 - 5, y - 12, zb], [xm, y + rise, zb], [xm, y + rise, za]], n, patch_uv('metal_roof', [0, 1, 1, 0], [0, 0, 1, 1]), t)
            for z, s in ((self.z0, 1.0), (z1, -1.0)): q.add([[self.x0, y - 12, z], [self.x0 + dp, y - 12, z], [xm + 1, y + rise, z], [xm, y + rise, z]], np.array([0, 0, s]), patch_uv('metal_roof', [0, 1, 0.5, 0.5], [0, 0, 1, 1]), t * 0.9)
            if detail:
                for i in range(1, self.bays, 3):  # слуховые окна и трубы
                    z = self.z0 - (i + 0.5) * BAY * 100; self._box(q, (self.x0 + 150, y + 25, z), (150, 130, 130), 'trim', front='glass'); self._box(q, (xm, y + rise - 30, z - 160), (60, 150, 90), 'wall2')
        else:
            q.add([[self.x0, y - 60, self.z0], [self.x0 + dp, y - 60, self.z0], [self.x0 + dp, y - 60, z1], [self.x0, y - 60, z1]], np.array([0, 1.0, 0]), patch_uv('roof', [0, 1, 1, 0], [0, 0, 1, 1]), t)
            zc = self.z0 - W * 50; self._box(q, (self.x0 + dp * 0.55, y - 60, zc + W * 18), (480, 330, 520), f'wall{self.s}')
            if detail:
                for i in range(3): self._box(q, (self.x0 + 220, y - 60, zc - W * 12 + i * 260), (150, 170, 190), 'unit_side', front='unit')
                for i in range(2): self._box(q, (self.x0 + dp * 0.55 + i * 90, y + 270, zc + W * 18), (6, 420 - i * 150, 6), 'pipe')
        if detail and self.d < 2:  # водосточные трубы
            for z in (self.z0 - 14, z1 + 14): self._box(q, (self.x0 - 14, 25, z), (12, H * 100 - 90, 12), 'pipe')

    def _box(self, q, c, size, patch, front=None):
        box(q, c, size, patch, front, self.tint)


def box(q, c, size, patch, front=None, tint=(1, 1, 1)):
    """Коробка без дна: c - середина низа, front - заплата для стороны к дороге."""
    x, y, z = c; a, h, b = size[0] / 2, size[1], size[2] / 2; P = lambda i, j, k: [x + i * a, y + j * h, z + k * b]; t = np.asarray(tint, float)
    for n, v in (((-1, 0, 0), [(-1, 0, 1), (-1, 0, -1), (-1, 1, -1), (-1, 1, 1)]), ((1, 0, 0), [(1, 0, -1), (1, 0, 1), (1, 1, 1), (1, 1, -1)]), ((0, 0, 1), [(1, 0, 1), (-1, 0, 1), (-1, 1, 1), (1, 1, 1)]), ((0, 0, -1), [(-1, 0, -1), (1, 0, -1), (1, 1, -1), (-1, 1, -1)]), ((0, 1, 0), [(-1, 1, -1), (1, 1, -1), (1, 1, 1), (-1, 1, 1)])):
        q.add([P(*w) for w in v], n, patch_uv(front if front and n[0] == -1 else patch, [0, 1, 1, 0], [0, 0, 1, 1]), t * (1.0 if n[1] or n[0] else 0.92))


def railing(q, b, bal):
    """Кованая решётка общего балкона: поручень, пояс и прутья через 14 см."""
    a, c, y, h, d = bal; g = np.array([1.0, 1, 1]) * 0.8
    for k in range(0, b.bays - 3, 4):
        u0, u1 = k * BAY + a, k * BAY + c
        for yy, t in ((y + h, 0.05), (y + 0.1, 0.03), (y + h - 0.16, 0.025)):
            q.add([b.at(u0, yy - t, d - 3), b.at(u1, yy - t, d - 3), b.at(u1, yy, d - 3), b.at(u0, yy, d - 3)], [-1, 0, 0], patch_uv('rail', [0, 1, 1, 0], [0, 0, 1, 1]), g)
        for u in np.arange(u0 + 0.07, u1, 0.14): q.add([b.at(u - 0.011, y, d - 3), b.at(u + 0.011, y, d - 3), b.at(u + 0.011, y + h, d - 3), b.at(u - 0.011, y + h, d - 3)], [-1, 0, 0], patch_uv('rail', [0, 1, 1, 0], [0, 0, 1, 1]), g)


FLOORS = [(8, 17), (3, 5), (9, 22)]; GAPS = [(5.0, 11.0), (0.0, 0.0), (6.0, 12.0)]; WIDTH = [(6, 13), (5, 9), (6, 11)]; SETBACK = [(0.0, 5.0), (0.0, 0.0), (0.0, 4.0)]


def layout(d, variant, rng):
    """Дома чанка: (стиль, оси, этажи, отступ, z левого угла). Сумма длин равна 150 м."""
    total = 150.0; items = []; order = list(rng.permutation(4)) + list(rng.permutation(4)); used = 0.0; n = 0; edge = GAPS[d][1] / 2 * rng.uniform(0.6, 1.0) if d != 1 else 0.0; used = edge
    while True:
        bays = int(rng.integers(WIDTH[d][0], WIDTH[d][1] + 1)); left = total - used - (edge if d != 1 else 0)
        if left < WIDTH[d][0] * BAY: break
        bays = min(bays, int(left / BAY)); rem = left - bays * BAY
        if rem < (WIDTH[d][0] * BAY + GAPS[d][0]): bays = min(int(left / BAY), WIDTH[d][1] + 3)
        lo, hi = FLOORS[d]; fl = int(rng.integers(lo, hi + 1)); fl = fl if d != 1 else fl // 1; items.append([int(order[n % 8]), bays, fl, rng.uniform(*SETBACK[d]), used]); used += bays * BAY + rng.uniform(*GAPS[d]); n += 1
    s = items[-1]; end = s[4] + s[1] * BAY; slack = total - edge - end        # остаток распределяется по разрывам, у исторической застройки уходит в арку-проезд
    k = max(1, len(items) - 1)
    for i, it in enumerate(items): it[4] += slack * i / k if len(items) > 1 else slack / 2
    return items


def chunk(d, variant):
    name, _ = DISTRICTS[d]; meta = json.load(open(os.path.join(OUT, f'facade_{name}.json'))); rng = np.random.default_rng(100 * d + variant * 17 + 5); items = layout(d, variant, rng); m = Model(f'city_{name}{variant}'); near, mid, far = Quads(), Quads(), Quads()
    for st, bays, fl, back, z in items:
        tint = 1 + rng.uniform(-0.10, 0.04) + rng.uniform(-0.03, 0.03, 3); b = Building(d, st, meta[st], bays, fl, HALF - z * 100, back, tint, rng); b.front(near, True); b.rest(near, True); b.front(mid, True, 24); b.rest(mid, False); b.front(far, False); b.rest(far, False)
        if meta[st].get('balcony'): railing(near, b, meta[st]['balcony'])
    # задний ряд: дома во дворах закрывают разрывы, рисуются плоскими на всех расстояниях
    z = 0.0
    while z < 150:
        st = int(rng.integers(0, 4)); bays = min(int(rng.integers(6, 10)), int((150 - z) / BAY)); fl = int(rng.integers(*[(9, 18), (4, 8), (14, 26)][d])); b = Building(d, st, meta[st], bays, fl, HALF - z * 100, 32 + rng.uniform(0, 14), np.full(3, 0.93), rng); [(b.front(q, False), b.rest(q, False)) for q in (near, mid, far)]; z += bays * BAY + rng.uniform(4, 12)
        if z + 6 * BAY > 150: break
    # дальний план: глухие силуэты через квартал, чтобы в разрывах не открывался пустой горизонт
    z = rng.uniform(0, 8)
    while z < 128:
        w = min(rng.uniform(22, 46), 150 - z); st = int(rng.integers(0, 4)); b = Building(d, st, meta[st], max(3, int(w / BAY)), int(rng.integers(*[(12, 22), (5, 10), (16, 30)][d])), HALF - z * 100, 88 + rng.uniform(0, 25), np.full(3, 0.9), rng); [b.front(q, False) for q in (near, mid, far)]; z += w + rng.uniform(1, 9)
    # глухой забор во дворах между домами
    ends = sorted([(it[4], it[4] + it[1] * BAY) for it in items]); prev = 0.0
    for a, e in ends + [(150.0, 150.0)]:
        if a - prev > 0.3:
            for q in (near, mid, far): box(q, (LINE + 620, 0, HALF - (prev + a) * 50), (18, 210, (a - prev) * 100), 'fence')
        prev = e
    m.add('Facade_' + name, near.surf(), 0); m.add('Facade_' + name, mid.surf(), 1); m.add('Facade_' + name, far.surf(), 2); return m


def park(v):
    """Переход между районами: сквер с оградой, павильон и дальние дома обоих соседних типов за деревьями."""
    m = Model(f'city_park{v}'); rng = np.random.default_rng(900 + v)
    for d in (0, 2 if v else 1):
        name, _ = DISTRICTS[d]; meta = json.load(open(os.path.join(OUT, f'facade_{name}.json'))); q = Quads(); z = 6.0 + (40 if d else 0)
        for i in range(3):
            bays = int(rng.integers(6, 10)); b = Building(d, int(rng.integers(0, 4)), meta[0], bays, int(rng.integers(*[(9, 16), (4, 7), (12, 22)][d])), HALF - z * 100, 45 + rng.uniform(0, 25), np.full(3, 0.95), rng); b.front(q, False); b.rest(q, False); z += bays * BAY + rng.uniform(18, 30)
            if z > 125: break
        if d == 0:
            for a in np.arange(-HALF + 200, HALF, 400): box(q, (LINE - 20, 0, a), (34, 140, 34), 'trim')
            for a in np.arange(-HALF + 200, HALF - 1, 400):
                box(q, (LINE - 20, 0, a + 200), (16, 40, 366), 'slab')
                for h in (62, 118): box(q, (LINE - 20, h, a + 200), (5, 6, 366), 'rail')
                for u in np.arange(a + 40, a + 370, 22): q.add([[LINE - 20, 40, u - 1.2], [LINE - 20, 40, u + 1.2], [LINE - 20, 118, u + 1.2], [LINE - 20, 118, u - 1.2]], [-1, 0, 0], patch_uv('rail', [0, 1, 1, 0], [0, 0, 1, 1]))
        m.add('Facade_' + name, q.surf(), 0)
    return m


def job(a):
    t = time.time(); m = park(a[1]) if a[0] == 'park' else chunk(*a)
    for lod in m.parts.values() if isinstance(m.parts, dict) else m.parts:      # трубы и карнизы крайних домов не выходят в соседний сегмент
        for s in lod.values(): s.p[:, 2] = np.clip(s.p[:, 2], -HALF, HALF)
    m.write_glb(os.path.join(OUT, m.name + '.glb')); p = np.concatenate([s.p for s in m.parts[0].values()]); size = [round(float(v), 2) for v in p.max(0) - p.min(0)]
    print(m.name, size, [m.tris(i) for i in m.parts], round(time.time() - t, 1), 'с', flush=True); return dict(Source=f'build/{m.name}.glb', Asset=f'Game/City/{m.name}', Kind='model', Bounds=size, Lods=len(m.parts), LodSizes=[10.0, 0.95, 0.45][:len(m.parts)])


if __name__ == '__main__':
    jobs = [(d, v) for d in range(3) for v in range(4)] + [('park', 0), ('park', 1)]
    if len(sys.argv) > 1: jobs = [j for j in jobs if (f'park{j[1]}' if j[0] == 'park' else f'{DISTRICTS[j[0]][0]}{j[1]}') in sys.argv[1:]]
    with ProcessPoolExecutor(4) as ex: res = list(ex.map(job, jobs))
    man = os.path.join(OUT, '..', 'manifest.json'); data = json.load(open(man)); names = {e['Asset'] for e in res}; data = [x for x in data if x['Asset'] not in names] + res; open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')
