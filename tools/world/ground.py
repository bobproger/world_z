"""Земля квартала: план, рельеф, лужи, трещины, заплатки, бордюры и маски поверхности."""
import math
import numpy as np
import triangle
from PIL import Image, ImageDraw
from scipy import ndimage as ndi
from shapely import contains_xy
from shapely.geometry import LineString, Polygon, box as sbox, MultiPolygon
from shapely.ops import unary_union
import cv2
import layout
from geo import Geo, norm

RECT = layout.RECT
PX = 1 / 32.0  # сетка масок: 3,1 см


class Noise:
    def __init__(self, seed):
        self.g = np.random.default_rng(seed).random((256, 256))

    def __call__(self, x, z, f):
        x, z = np.asarray(x) * f, np.asarray(z) * f
        i, j = np.floor(x).astype(int), np.floor(z).astype(int)
        u, v = x - i, z - j
        u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v)
        g = lambda a, b: self.g[a & 255, b & 255]
        return (g(i, j) * (1 - u) + g(i + 1, j) * u) * (1 - v) + (g(i, j + 1) * (1 - u) + g(i + 1, j + 1) * u) * v - .5

    def fbm(self, x, z, f, o=4):
        return sum(self(x + 17.3 * k, z - 9.1 * k, f * 2 ** k) / 2 ** k for k in range(o))


N1, N2, N3 = Noise(11), Noise(23), Noise(37)


def wob(poly, amp, f, seed=0, step=.4):
    """Слегка неровная граница: в жизни линейных газонов не бывает."""
    r = poly.exterior.segmentize(step)
    P = np.array(r.coords)[:-1]
    return Polygon(np.stack([P[:, 0] + amp * 2 * N1(P[:, 0] + seed, P[:, 1], f), P[:, 1] + amp * 2 * N2(P[:, 0], P[:, 1] - seed, f)], 1))


BASINS = layout.basins()


def basin_field(x, z):
    d = np.zeros(np.broadcast(x, z).shape)
    for bx, bz, rx, rz, a, dep in BASINS:
        dx, dz = x - bx, z - bz
        u, v = dx * math.cos(a) + dz * math.sin(a), -dx * math.sin(a) + dz * math.cos(a)
        q = np.sqrt((u / (rx * 1.45)) ** 2 + (v / (rz * 1.45)) ** 2) + .55 * N1.fbm(x, z, 1.1, 3)
        d = np.maximum(d, dep * np.clip(1 - q ** 2, 0, 1) ** .8)
    return d


def dry(x, z):
    """Поверхность без низин: гребень улицы, уклоны двора к проездам, просадки."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    d = np.abs(x - layout.street_x(np.clip(z, -68, 41)))
    t = np.clip((d - 3.3) / 2.4, 0, 1)
    k = t * t * (3 - 2 * t)
    street = -.070 - .022 * (np.minimum(d, 4) / 3.5) ** 2
    yard = .012 * np.sin(x * .19 + .6) * np.cos(z * .13)
    return street + (yard - street) * k + .034 * N3.fbm(x, z, .13, 3) + .010 * N2.fbm(x, z, .9, 2)


def asphalt(x, z):
    return dry(x, z) - basin_field(x, z)


def water_level(x, z):
    """Уровень зеркала ближайшей лужи и маска её области."""
    y = np.full(np.broadcast(x, z).shape, -9.0)
    planes = []
    for bx, bz, rx, rz, a, dep in BASINS:
        yy = float(dry(bx, bz)) - dep * .36
        planes.append([bx, round(yy, 4), bz])
        m = ((x - bx) ** 2 + (z - bz) ** 2) < (max(rx, rz) * 1.7) ** 2
        y = np.where(m, np.maximum(y, yy), y)
    return y, planes


def soil(x, z):
    return dry(x, z) + .085 + .075 * N1.fbm(x, z, .35, 4) + .02 * N2.fbm(x, z, 2.2, 2)


# --- маски -----------------------------------------------------------------
class Masks:
    def __init__(self, lawns, paving, walls, rng):
        x0, z0, w, h = RECT
        self.nx, self.nz = int(w / PX), int(h / PX)
        X, Z = np.meshgrid(x0 + (np.arange(self.nx) + .5) * PX, z0 + (np.arange(self.nz) + .5) * PX)
        self.X, self.Z = X, Z
        cx, cz = X[1::4, 1::4], Z[1::4, 1::4]
        lo = lambda fn: cv2.resize(np.asarray(fn(cx, cz), np.float32), (self.nx, self.nz), interpolation=cv2.INTER_LINEAR)
        self.lawn = self.fill([l['poly'] for l in lawns])
        self.pave = self.fill(paving)
        self.wall = self.fill(walls)
        self.asph = ~(self.lawn | self.pave | self.wall)
        self.edge = ndi.distance_transform_edt(self.asph) * PX  # расстояние от бордюра или стены
        self.cracks(rng)
        self.patches(rng)
        # Вода
        _, self.planes = water_level(cx, cz)
        depth = np.maximum(lo(lambda x, z: np.maximum(water_level(x, z)[0], -1) - asphalt(x, z)), -.05)
        depth = np.where(self.asph, depth, -.05)
        self.depth = depth
        damp = .10 + .16 * np.clip(lo(lambda x, z: N2.fbm(x, z, .22, 4)) + .25, 0, 1) + .10 * np.exp(-self.edge / .35)
        damp += .07 * np.clip(-(lo(dry) + .055) / .05, 0, 1)
        b = (np.clip(depth / .021, -.62, 1.28) + .62) / 1.9
        self.B = np.clip(np.maximum(b, damp), 0, 1)
        # Грязь копится у бордюров и по берегам луж, смывается с середины дорожки.
        shore = np.exp(-np.abs(depth + .004) / .004) * (depth > -.045)
        g = .62 * np.exp(-self.edge / .16) + .30 * np.exp(-self.edge / .55) + .42 * shore * np.clip(.6 + 2 * lo(lambda x, z: N3.fbm(x, z, 1.6, 3)), 0, 1)
        g += .22 * np.clip(lo(lambda x, z: N1.fbm(x, z, .45, 4)) + .1, 0, 1) + .30 * np.clip(.012 - self.crackd, 0, .012) / .012
        self.G = np.clip(g * (.75 + .9 * lo(lambda x, z: N2.fbm(x, z, 2.3, 3))), 0, 1)

    def fill(self, polys):
        im = Image.new('L', (self.nx, self.nz), 0)
        d = ImageDraw.Draw(im)
        for p in polys:
            d.polygon([((a - RECT[0]) / PX, (b - RECT[1]) / PX) for a, b in p.exterior.coords], fill=1)
        return np.array(im, bool)

    def cracks(self, rng):
        """Поперечные температурные, продольные у края и сетка «крокодиловой кожи» на просадках."""
        L = []

        def walk(x, z, a, n, step=.09, turn=.30, bias=None, branch=.05, w=1.0):
            P = [(x, z)]
            for _ in range(n):
                a += rng.normal(0, turn) * .55 + (0 if bias is None else math.sin(bias - a) * .12)
                x, z = x + math.cos(a) * step * rng.uniform(.6, 1.4), z + math.sin(a) * step * rng.uniform(.6, 1.4)
                P.append((x, z))
                if rng.random() < branch and n > 12:
                    walk(x, z, a + rng.choice([-1, 1]) * rng.uniform(.5, 1.2), int(n * rng.uniform(.15, .4)), step, turn, None, 0, w * .55)
            L.append((np.array(P), w))
        for name, (_, w) in layout.ROUTES.items():
            total = layout.along(name, 0)[2]
            q = rng.uniform(1, 4)
            while q < total:  # поперечные
                p, t, _ = layout.along(name, q)
                e = p + np.array([t[1], -t[0]]) * (w / 2)
                c = math.atan2(t[0], -t[1])
                walk(e[0], e[1], c + rng.normal(0, .15), int(w / .09 * rng.uniform(.5, 1.05)), bias=c, w=rng.uniform(.6, 1.3))
                q += rng.uniform(2.8, 7.5)
            for side in (-.36, .38):  # продольные у кромки
                q = rng.uniform(0, 6)
                while q < total:
                    p, t, _ = layout.along(name, q)
                    e = p + np.array([t[1], -t[0]]) * (w * side + rng.normal(0, .12))
                    c = math.atan2(t[1], t[0])
                    n = int(rng.uniform(25, 80))
                    walk(e[0], e[1], c, n, bias=c, turn=.24, w=rng.uniform(.5, 1.2))
                    q += n * .09 + rng.uniform(2, 9)
        from scipy.spatial import Voronoi
        for cx, cz, r in [(b[0], b[1], rng.uniform(.7, 1.4)) for b in BASINS[::3]]:
            P = rng.normal(0, r * .75, (int(60 * r), 2)) + (cx, cz)
            v = Voronoi(P)
            for a, b in v.ridge_vertices:
                if a >= 0 and b >= 0:
                    A, B = v.vertices[a], v.vertices[b]
                    if max(np.hypot(*(A - (cx, cz))), np.hypot(*(B - (cx, cz)))) < r * 1.5 and rng.random() < .85:
                        m = (A + B) / 2 + rng.normal(0, .012, 2)
                        L.append((np.array([A, m, B]), .6))
        self.lines = L
        s = 2
        im = Image.new('L', (self.nx * s, self.nz * s), 255)
        d = ImageDraw.Draw(im)
        for P, w in L:
            d.line([((a - RECT[0]) / PX * s, (b - RECT[1]) / PX * s) for a, b in P], fill=0, width=1)
        dist = ndi.distance_transform_edt(np.array(im) > 0).astype(np.float32) * PX / s
        self.crackd = dist.reshape(self.nz, s, self.nx, s).mean((1, 3))
        self.A = np.clip(self.crackd / .16, 0, 1)

    def patches(self, rng):
        """Заплатки ремонта: рваные прямоугольники свежего асфальта; R = 0,5 на границе."""
        im = Image.new('L', (self.nx, self.nz), 0)
        d = ImageDraw.Draw(im)
        self.patch_polys = []
        spots = []
        for name, (_, rw) in layout.ROUTES.items():
            q = rng.uniform(4, 14)
            while q < layout.along(name, 0)[2] - 3:
                p, t, _ = layout.along(name, q)
                w = min(rw * .7, rng.uniform(.9, 2.8))
                o = rng.uniform(-1, 1) * max(0, rw / 2 - w / 2 - .15)
                spots.append((p[0] + t[1] * o, p[1] - t[0] * o, w, rng.uniform(.9, 4.2), math.atan2(-t[0], t[1]) + rng.normal(0, .06)))
                q += rng.uniform(11, 26)
        for cx, cz, w, h, a in spots:
            c, s = math.cos(a), math.sin(a)
            p = Polygon([(cx + u * w / 2 * c - v * h / 2 * s, cz + u * w / 2 * s + v * h / 2 * c) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
            p = wob(p.buffer(-.08).buffer(.08), .045, 2.2, cx, .1)
            self.patch_polys.append(p)
            d.polygon([((q - RECT[0]) / PX, (r - RECT[1]) / PX) for q, r in p.exterior.coords], fill=1)
        m = np.array(im, bool)
        sd = (ndi.distance_transform_edt(m) - ndi.distance_transform_edt(~m)) * PX
        self.R = np.clip(.5 + sd / .8, 0, 1)

    def image(self):
        return np.stack([self.R, self.G, self.B, self.A], -1)

    def at(self, a, x, z):
        i = np.clip(((np.asarray(x) - RECT[0]) / PX).astype(int), 0, self.nx - 1)
        j = np.clip(((np.asarray(z) - RECT[1]) / PX).astype(int), 0, self.nz - 1)
        return a[j, i]


# --- сетки -----------------------------------------------------------------
def tri_mesh(poly, area, step):
    """Триангуляция Делоне с ограничениями по границе и отверстиям."""
    polys = poly.geoms if hasattr(poly, 'geoms') else [poly]
    out = []
    for p in polys:
        if p.geom_type != 'Polygon' or p.area < 1e-3:
            continue
        p = p.simplify(.002).segmentize(step)
        V, S, H = [], [], []
        for ri, r in enumerate([p.exterior, *p.interiors]):
            c = np.round(np.array(r.coords)[:-1], 5)
            c = c[np.any(np.abs(c - np.roll(c, 1, 0)) > 1e-5, 1)]
            if len(c) < 3:
                continue
            o = len(V)
            V += c.tolist()
            S += [(o + i, o + (i + 1) % len(c)) for i in range(len(c))]
            if ri > 0:  # только внутренние кольца — дыры
                q = Polygon(r).representative_point()
                H.append((q.x, q.y))
        d = dict(vertices=np.array(V), segments=np.array(S))
        if H:
            d['holes'] = np.array(H)
        t = triangle.triangulate(d, f'pq20a{area:.4f}Q')
        if 'triangles' in t:
            out.append((t['vertices'], t['triangles']))
    return out


def lay(g, mat, V, T, hf, paint, uv=1.0):
    y = hf(V[:, 0], V[:, 1])
    e = .05
    nx = -(hf(V[:, 0] + e, V[:, 1]) - hf(V[:, 0] - e, V[:, 1])) / (2 * e)
    nz = -(hf(V[:, 0], V[:, 1] + e) - hf(V[:, 0], V[:, 1] - e)) / (2 * e)
    P = np.stack([V[:, 0], y, V[:, 1]], 1)
    I = T[:, ::-1] if np.cross(P[T[0, 1]] - P[T[0, 0]], P[T[0, 2]] - P[T[0, 0]])[1] < 0 else T
    g.add(mat, P, np.stack([nx, np.ones_like(nx), nz], 1), V * uv, I, paint)


def surface_height(x, z):
    lv, _ = water_level(x, z)
    return np.maximum(asphalt(x, z), lv)


def curbs(g, poly, width, other, rng, coll):
    for r in [poly.exterior, *poly.interiors]:
        if r.length > 2:
            curb_ring(g, r, poly, width, other, rng, coll)


def curb_ring(g, line, poly, width, other, rng, coll):
    """Бордюрные камни: каждый отдельный, со скруглённым ребром, сколами, стыком и своей осадкой."""
    ring = np.array(line.segmentize(.12).coords)
    if Polygon(ring).exterior.is_ccw:
        ring = ring[::-1]
    L = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(ring, axis=0).T))])
    stone = 1.0 if width > .1 else .98
    n = max(3, int(round(L[-1] / stone)))
    ln = L[-1] / n
    road = width > .1
    for k in range(n):
        s0, s1 = k * ln + .004, (k + 1) * ln - .004
        m = 6
        t = np.linspace(s0, s1, m + 1)
        C = np.stack([np.interp(t, L, ring[:, 0]), np.interp(t, L, ring[:, 1])], 1)
        T = norm(np.gradient(C, axis=0))
        O = np.stack([-T[:, 1], T[:, 0]], 1)
        mid = C[m // 2]
        pr = contains_xy(poly, *(mid + O[m // 2] * .15))
        if pr:
            O = -O
        q = mid + O[m // 2] * .28
        if not other(q[0], q[1]):
            continue
        base = dry(C[:, 0], C[:, 1])
        base = np.linspace(base[0], base[-1], m + 1)
        rise = (.135 if road else .055) + rng.normal(0, .007)
        tilt, roll = rng.normal(0, .004, 2)
        top = base + rise + np.linspace(-tilt, tilt, m + 1)
        r = np.full(m + 1, .016 if road else .011) + rng.uniform(0, .004, m + 1)
        if rng.random() < .30:  # скол угла
            i = 0 if rng.random() < .5 else m
            r[i] += rng.uniform(.02, .055)
            r[min(m, max(0, i + (1 if i == 0 else -1)))] += rng.uniform(.0, .02)
        if rng.random() < .18:
            r[rng.integers(1, m)] += rng.uniform(.015, .04)
        w = width
        ri = np.full(m + 1, .010)
        prof = [(w / 2, -.16, None), (w / 2, None, r), (w / 2, 'c', r), (-w / 2, 'c', ri), (-w / 2, None, ri), (-w / 2, -.16, None)]
        rows, nr = [], []
        for off, kind, rr in prof:
            sg = np.sign(off)
            if kind == -.16:
                y, o = base - .16, np.full(m + 1, off)
                nn = (sg, 0)
            elif kind is None:
                y, o = top - rr, np.full(m + 1, off)
                nn = (sg * .92, .38)
            else:
                y, o = top - (rr * .15), off - sg * rr
                nn = (sg * .30, .95)
            y = y + o * roll * 8
            rows.append(np.stack([C[:, 0] + O[:, 0] * o, y, C[:, 1] + O[:, 1] * o], 1))
            nr.append(np.stack([O[:, 0] * nn[0], np.full(m + 1, nn[1]), O[:, 1] * nn[0]], 1))
        V, N = np.concatenate(rows), np.concatenate(nr)
        N += rng.normal(0, .05, N.shape)
        W = m + 1
        I = []
        for a in range(len(rows) - 1):
            for i in range(m):
                p, q2, r2, s2 = a * W + i, a * W + i + 1, (a + 1) * W + i + 1, (a + 1) * W + i
                f = [[p, q2, r2], [p, r2, s2]]
                c = np.cross(V[q2] - V[p], V[r2] - V[p])
                if np.dot(c, N[p] + N[r2]) < 0:
                    f = [t3[::-1] for t3 in f]
                I += f
        u = np.tile(t, len(rows))
        v = np.repeat([0, .16, .17 + 0, .17 + w, .18 + w, .34 + w], W)
        var = rng.random()
        pa = np.tile([.95, .25, .30, var], (len(V), 1))
        pa[:W, 1] = .9; pa[-W:, 1] = .9
        pa[W:2 * W, 1] = .30 + 6 * np.clip(r - .02, 0, .05)
        g.add('curb', V, N, np.stack([u, v], 1), I, pa)
        for e, sgn in ((0, -1), (m, 1)):
            E = V[e::W]
            nn = np.array([T[e, 0] * sgn, 0, T[e, 1] * sgn])
            f = [[0, i, i + 1] for i in range(1, 5)]
            if np.dot(np.cross(E[1] - E[0], E[2] - E[0]), nn) < 0:
                f = [t3[::-1] for t3 in f]
            g.add('curb', E, np.tile(nn, (6, 1)), E[:, [0, 1]], f, (.45, .8, .4, var))
        coll.append((C[0], C[-1], w, float(top.mean())))


def crack_geometry(g, lines, masks, rng, limit):
    """Крупные трещины: приподнятые кромки, обрыв и дно из крошки — видно сбоку и против света."""
    made = 0
    for P, w in sorted(lines, key=lambda a: -a[1] * len(a[0])):
        if made > limit or w < .75 or len(P) < 14:
            continue
        ok = masks.at(masks.asph, P[:, 0], P[:, 1]) & (masks.at(masks.edge, P[:, 0], P[:, 1]) > .12) & (masks.at(masks.depth, P[:, 0], P[:, 1]) < -.004)
        P = P[ok]
        if len(P) < 12 or np.hypot(*np.diff(P, axis=0).T).max() > .4:
            continue
        F = np.stack([np.interp(np.linspace(0, len(P) - 1, len(P) * 3), np.arange(len(P)), P[:, k]) for k in (0, 1)], 1)
        F += rng.normal(0, .006, F.shape)
        T = norm(np.gradient(F, axis=0))
        O = np.stack([-T[:, 1], T[:, 0]], 1)
        n = len(F)
        fade = np.minimum(1, np.minimum(np.arange(n), np.arange(n)[::-1]) / 6)
        half = (.0045 + .0075 * w * (.5 + np.abs(np.convolve(rng.normal(0, 1, n), np.ones(5) / 5, 'same')))) * fade + .0008
        lip = (.0065 + rng.uniform(0, .005)) * fade
        rows = []
        for off, dy, ao, ny in ((-.17, 0, 1, 0), (-.05, .55, 1, -.10), (-1, 1, .85, -.2), (-.55, -.7, .3, .95), (.55, -.7, .3, -.95), (1, 1, .85, .2), (.05, .55, 1, .10), (.17, 0, 1, 0)):
            o = off if abs(off) < .5 else off * half
            if abs(off) == .55:
                o = off * half
            Q = F + O * (o if np.ndim(o) else np.full(n, o))[:, None]
            j = rng.normal(0, .0012, n) * (abs(off) >= .5)
            y = surface_height(Q[:, 0], Q[:, 1]) + lip * dy + j + (.0006 if dy == 0 else 0)
            rows.append((Q, y, ao, ny))
        V = np.concatenate([np.stack([q[:, 0], y, q[:, 1]], 1) for q, y, _, _ in rows])
        N = np.concatenate([np.stack([O[:, 0] * ny, np.full(n, max(.3, 1 - abs(ny))), O[:, 1] * ny], 1) for _, _, _, ny in rows])
        A = np.concatenate([np.tile([ao, .1 if ao > .5 else .9, 0, .5], (n, 1)) for _, _, ao, _ in rows])
        I = []
        for a in range(7):
            i = np.arange(n - 1)
            I.append(np.stack([a * n + i, a * n + i + 1, (a + 1) * n + i + 1], 1))
            I.append(np.stack([a * n + i, (a + 1) * n + i + 1, (a + 1) * n + i], 1))
        I = np.concatenate(I)
        c = np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]])[:, 1] < 0
        I[c] = I[c][:, ::-1]
        g.add('asphalt', V, N, V[:, [0, 2]], I, A)
        made += 1
    return made


def patch_geometry(g, polys, rng):
    """Заплатка лежит поверх старого асфальта на 8–14 мм и имеет настоящий край."""
    for p in polys:
        t = rng.uniform(.008, .014)
        ins = p.buffer(-.03)
        if ins.is_empty:
            continue
        for V, T in tri_mesh(ins, .10, .15):
            lay(g, 'asphalt', V, T, lambda x, z: surface_height(x, z) + t, (1, .1, 0, .3))
        r = np.array(p.exterior.segmentize(.08).coords)
        q = np.array([ins.exterior.interpolate(ins.exterior.project(__import__('shapely').Point(a))).coords[0] for a in r])
        ya, yb = surface_height(r[:, 0], r[:, 1]) + .0005, surface_height(q[:, 0], q[:, 1]) + t
        n = len(r)
        V = np.concatenate([np.stack([r[:, 0], ya, r[:, 1]], 1), np.stack([q[:, 0], yb, q[:, 1]], 1)])
        o = norm(r - q)
        N = np.concatenate([np.stack([o[:, 0] * .5, np.full(n, .86), o[:, 1] * .5], 1), np.tile([0, 1., 0], (n, 1))])
        i = np.arange(n - 1)
        I = np.concatenate([np.stack([i, i + 1, i + 1 + n], 1), np.stack([i, i + 1 + n, i + n], 1)])
        c = np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]])[:, 1] < 0
        I[c] = I[c][:, ::-1]
        g.add('asphalt', V, N, V[:, [0, 2]], I, np.concatenate([np.tile([.8, .5, 0, .5], (n, 1)), np.tile([1, .1, 0, .5], (n, 1))]))


def slabs(g, poly, rng, size=.5):
    """Плиточная дорожка: плиты просели и повернулись вразнобой, часть расколота, в швах земля."""
    x0, z0, x1, z1 = poly.bounds
    P = []
    nx, nz = int(round((x1 - x0) / size)), int(round((z1 - z0) / size))
    sx, sz = (x1 - x0) / nx, (z1 - z0) / nz
    M = np.eye(4)
    for i in range(nx):
        for j in range(nz):
            cx, cz = x0 + (i + .5) * sx, z0 + (j + .5) * sz
            y = float(dry(cx, cz)) + .045 + rng.normal(0, .004) + .012 * float(N1.fbm(cx, cz, .8, 2))
            R = np.eye(4)
            a, b, c = rng.normal(0, .010), rng.normal(0, .010), rng.normal(0, .006)
            R[:3, :3] = np.array([[1, -b, c], [b, 1, -a], [-c, a, 1]])
            R[:3, 3] = (cx, y, cz)
            g.push(R)
            var = rng.random()
            pt = (.95, .28 + .2 * rng.random(), .3, var)
            if rng.random() < .13:  # плита треснула: две половины с зазором
                k = rng.uniform(-.1, .1)
                g.box('paving', (-sx / 4 + k / 2, -.03, 0), (sx / 2 + k - .010, .06, sz - .012), .006, pt, skip='y-', uvoff=(cx, cz))
                g.box('paving', (sx / 4 + k / 2, -.034, .002), (sx / 2 - k - .010, .06, sz - .012), .006, pt, skip='y-', uvoff=(cx, cz))
            else:
                g.box('paving', (0, -.03, 0), (sx - .012, .06, sz - .012), .006, pt, skip='y-', uvoff=(cx, cz))
            g.pop()


def build(rng):
    lawns, paving, walls = layout.zones(N1, N2)
    M = Masks(lawns, paving, walls, rng)
    x0, z0, w, h = RECT
    L, W, Pv = unary_union([l['poly'] for l in lawns]), unary_union(walls), unary_union(paving)
    A = sbox(x0, z0, x0 + w, z0 + h).difference(unary_union([L.buffer(-.02), W.buffer(-.3), Pv.buffer(-.02)]))
    cells, coll = {}, []
    S = 22.0
    walk = unary_union([LineString(l).buffer(3.5) for l, _ in layout.ROUTES.values()])
    for i in range(4):
        for j in range(6):
            cell = sbox(x0 + i * S, z0 + j * S, x0 + (i + 1) * S, z0 + (j + 1) * S)
            g = Geo()
            near = cell.intersection(walk).area > 60
            for V, T in tri_mesh(A.intersection(cell), .10 if near else .35, .5):
                lay(g, 'asphalt', V, T, surface_height, (1, 0, 0, .5))
                coll.append((np.stack([V[:, 0], surface_height(V[:, 0], V[:, 1]), V[:, 1]], 1), T, 0))
            for V, T in tri_mesh(L.intersection(cell), .16 if near else .4, .5):
                lay(g, 'soil', V, T, soil, (1, 0, .2, .5))
                coll.append((np.stack([V[:, 0], soil(V[:, 0], V[:, 1]), V[:, 1]], 1), T, 4))
            for V, T in tri_mesh(Pv.intersection(cell), .5, .6):
                lay(g, 'soil', V, T, lambda x, z: dry(x, z) + .02, (.7, .2, .4, .5))
                coll.append((np.stack([V[:, 0], dry(V[:, 0], V[:, 1]) + .045, V[:, 1]], 1), T, 1))
            cells[(i, j)] = g
    extra = Geo()
    stones = []
    for l in lawns:
        curbs(extra, l['poly'], l['curb'], lambda x, z: bool(M.at(M.asph | M.pave, x, z)), rng, stones)
    for p in paving:
        slabs(extra, p, rng)
    n = crack_geometry(extra, M.lines, M, rng, 60)
    patch_geometry(extra, M.patch_polys, rng)
    return dict(cells=cells, extra=extra, masks=M, lawns=lawns, paving=paving, walls=walls, stones=stones, coll=coll, cracks=n)
