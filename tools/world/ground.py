"""Земля квартала: план, рельеф, лужи, трещины, заплатки, бордюры и маски поверхности."""
import json, math, os
import numpy as np
import triangle
from PIL import Image, ImageChops, ImageDraw
from scipy import ndimage as ndi
from scipy.spatial import cKDTree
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
# Деревья стоят на своих местах из trees.json: земля поднимается к комлю, под кроной лежит опад.
_T = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'trees.json')))
TREES = np.array([(q[0], q[2], q[4], {'linden_a': 3.5, 'linden_b': 3.1, 'maple_a': 3.1, 'birch_a': 2.3, 'poplar_a': 3.0, 'sapling': 1.0}[k]) for k, v in _T.items() if 'bush' not in k for q in v])
BUSHES = np.array([(q[0], q[2]) for k, v in _T.items() if 'bush' in k for q in v])
_tree_kd = cKDTree(TREES[:, :2])
# Люди срезают углы: протоптанные тропинки через газон и вытоптанные места у скамеек и качелей.
TRAILS = [([(-15.6, .2), (-9.5, 3.4), (-4.4, 6.4)], .42), ([(-2.7, 7.6), (5.0, 11.2), (12.5, 13.0), (22.4, 18.2)], .45), ([(4.4, 21.8), (6.0, 15.5), (5.6, 9.4), (9.0, 1.5), (10.4, -2.6)], .36),
          ([(-15.4, -12.4), (-8.0, -15.2), (3.0, -14.6), (17.8, -19.0)], .44), ([(-4.0, -24.2), (-7.9, -17.2), (-15.4, -9.0)], .40), ([(6.4, -28.8), (12.0, -33.6), (15.6, -38.4)], .42), ([(-14.8, -30.5), (-9.0, -35.2)], .36),
          ([(20.0, -34.5), (17.5, -35.4)], .5), ([(21.6, -20.0), (24.4, -21.0)], .5), ([(24.7, 4.0), (27.2, 4.4)], .5), ([(24.9, 22.0), (27.6, 22.4)], .45), ([(36.8, -33.5), (33.0, -30.0), (27.8, -27.6)], .42)]
BARE = [(5.5, 9.0, 1.9), (6.4, 14.2, 1.1), (-8.5, -14.0, 1.1), (-2.2, 4.5, .8), (-2.2, 9.0, .8), (-4.9, 14.5, .8), (-8.0, -34.0, .8), (-1.5, -38.1, .8)]


def trod(x, z):
    """Насколько вытоптано место: 1 — голая утрамбованная земля."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    d = np.full(np.broadcast(x, z).shape, 9.0)
    for P, w in TRAILS:
        for (ax, az), (bx, bz) in zip(P[:-1], P[1:]):
            vx, vz = bx - ax, bz - az
            t = np.clip(((x - ax) * vx + (z - az) * vz) / (vx * vx + vz * vz), 0, 1)
            d = np.minimum(d, np.hypot(x - ax - vx * t, z - az - vz * t) - w)
    for bx, bz, r in BARE:
        d = np.minimum(d, np.hypot(x - bx, z - bz) - r)
    return np.clip(.5 - (d + .55 * N1.fbm(x, z, .8, 3)) / .55, 0, 1)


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
        yy = float(dry(bx, bz)) - dep * .27
        planes.append([bx, round(yy, 4), bz])
        m = ((x - bx) ** 2 + (z - bz) ** 2) < (max(rx, rz) * 1.7) ** 2
        y = np.where(m, np.maximum(y, yy), y)
    return y, planes


class Rim:
    """Растр расстояний до кромки газона: у бордюра земля осаживается и не торчит над камнем."""
    F = .0625

    def __init__(self):
        lawns, _, _ = layout.zones(N1, N2)
        w, h = int(RECT[2] / self.F), int(RECT[3] / self.F)
        m, t = Image.new('L', (w, h), 0), Image.new('L', (w, h), 0)
        for l in lawns:
            q = [((a - RECT[0]) / self.F, (b - RECT[1]) / self.F) for a, b in l['poly'].exterior.coords]
            ImageDraw.Draw(m).polygon(q, fill=1); ImageDraw.Draw(t).polygon(q, fill=10 if l['curb'] > .1 else 3)
            for r in l['poly'].interiors:  # у дорожки посреди газона земля тоже опускается к бордюру
                ImageDraw.Draw(m).polygon([((a - RECT[0]) / self.F, (b - RECT[1]) / self.F) for a, b in r.coords], fill=0)
        self.d = ndi.distance_transform_edt(np.array(m, bool)).astype(np.float32) * self.F
        self.top = np.array(t, np.float32) / 100

    def __call__(self, x, z):
        sh = np.shape(x)
        q = [np.atleast_1d((z - RECT[1]) / self.F - .5), np.atleast_1d((x - RECT[0]) / self.F - .5)]
        return ndi.map_coordinates(self.d, q, order=1, mode='nearest').reshape(sh), ndi.map_coordinates(self.top, q, order=0, mode='nearest').reshape(sh)


_rim = None


def soil(x, z):
    """Газон: пологие бугры, кочки, ямки; тропинки ниже дёрна, у стволов земля приподнята корнями.
    Волны короче 60 см сетке не передать — они превратились бы в грани, их рисуют комья, параллакс и нормали."""
    global _rim
    _rim = _rim or Rim()
    x, z = np.broadcast_arrays(np.asarray(x, float), np.asarray(z, float))
    t = trod(x, z)
    d = _tree_kd.query(np.stack([x, z], -1))[0]
    q, top = _rim(x, z)
    h = .085 + .085 * N1.fbm(x, z, .35, 3) + .020 * N2(x, z, 1.25) * (1 - .75 * t) - .042 * t + .055 * np.exp(-(d / .60) ** 2)
    k = np.clip(q / .55, 0, 1); k = k * k * (3 - 2 * k)
    return dry(x, z) + h * k + (top + .016 * N1(x, z, 1.3)) * (1 - k)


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
        for px, pz, pr, _, wet in POTHOLES:  # в выбоинах — земля и крошка
            k = np.exp(-(np.hypot(X - px, Z - pz) / (pr * 1.25)) ** 4)
            g = np.maximum(g, .9 * k)
        self.G = np.clip(g * (.75 + .9 * lo(lambda x, z: N2.fbm(x, z, 2.3, 3))), 0, 1)
        self.garden(lo, cx, cz)

    def garden(self, lo, cx, cz):
        """Газон: где держится дёрн, где лежит листва, где сыро и где натоптано. У каждой границы есть причина."""
        inner = ndi.distance_transform_edt(self.lawn).astype(np.float32) * PX   # от бордюра вглубь газона
        wall = cv2.resize(ndi.distance_transform_edt(~self.wall[::4, ::4]).astype(np.float32) * PX * 4, (self.nx, self.nz), interpolation=cv2.INTER_LINEAR)
        t = lo(trod)
        d, i = _tree_kd.query(np.stack([cx, cz], -1), workers=4)
        near = cv2.resize(d.astype(np.float32), (self.nx, self.nz), interpolation=cv2.INTER_LINEAR)
        crown = np.zeros(cx.shape, np.float32)
        for tx, tz, s_, r in TREES:
            r2 = r * s_ * 1.15
            a, b = np.searchsorted(cx[0], (tx - r2 * 2.2, tx + r2 * 2.2)); c, e = np.searchsorted(cz[:, 0], (tz - r2 * 2.2, tz + r2 * 2.2))
            crown[c:e, a:b] += np.exp(-((cx[c:e, a:b] - tx) ** 2 + (cz[c:e, a:b] - tz) ** 2) / r2 ** 2)
        crown = cv2.resize(np.minimum(crown, 1.4), (self.nx, self.nz), interpolation=cv2.INTER_LINEAR)
        n1, n2, n3 = lo(lambda x, z: N1.fbm(x, z, .23, 4)), lo(lambda x, z: N2.fbm(x, z, .75, 3)), lo(lambda x, z: N3.fbm(x, z, .5, 4))
        self.turf = np.clip(.90 + .50 * n1 + .42 * n2 - .16 * np.clip(crown - .5, 0, 1) - 1.25 * t - .95 * np.exp(-(near / .55) ** 2) - .50 * np.exp(-inner / .13) - .8 * np.exp(-(wall / 1.0) ** 2), 0, 1)
        self.leafy = np.clip(.02 + .50 * np.clip(crown, 0, 1.2) * (.55 + 1.1 * n3) + .42 * np.exp(-inner / .20) * (.5 + n2) + .45 * np.exp(-(near / .75) ** 2) + .38 * np.exp(-(wall / 1.3) ** 2) - .85 * t, 0, 1)
        moist = np.clip(.34 + .75 * lo(lambda x, z: N2.fbm(x, z, .33, 4)) + .30 * np.exp(-(near / .6) ** 2) - .22 * t, 0, 1)
        self.trod = t
        self.near, self.inner, self.walld, self.crown = near, inner, wall, crown
        L = ndi.binary_dilation(self.lawn, iterations=2)
        for c, v in zip('RGBA', (self.turf, self.leafy, moist, t)):
            setattr(self, c, np.where(L, v, getattr(self, c)).astype(np.float32))

    def second(self, rng):
        """Вторая маска вдвое мельче: R следы шин и масла, G мох и зелень, B затенение у стыков (дальше его дополняет build.py)."""
        nx, nz = self.nx // 2, self.nz // 2
        half = lambda a: cv2.resize(a.astype(np.float32), (nx, nz), interpolation=cv2.INTER_AREA)
        P = PX * 2
        R = np.zeros((nz, nx), np.float32)

        def line(C, w, v, blur):
            m = np.zeros((nz, nx), np.uint8)
            q = ((np.asarray(C) - RECT[:2]) / P * 16).astype(np.int32)
            cv2.polylines(m, [q.reshape(-1, 1, 2)], False, 255, max(1, int(round(w / P))), cv2.LINE_AA, 4)
            return cv2.GaussianBlur(m.astype(np.float32) / 255 * v, (0, 0), blur)
        n = lambda f, o=3, k=N1: cv2.resize(k.fbm(self.X[::8, ::8], self.Z[::8, ::8], f, o).astype(np.float32), (nx, nz), interpolation=cv2.INTER_CUBIC)
        for name, lanes in (('street', (-1.75, 1.75)), ('streetN', (0,)), ('streetS', (0,)), ('driveW', (0,)), ('driveN', (0,)), ('driveS', (0,)), ('cross', (0,))):
            tot = layout.along(name, 0)[2]
            for l in lanes:
                for side in (-.72, .72):  # накатанная колея
                    C = []
                    for q in np.arange(0, tot, .6):
                        p, t, _ = layout.along(name, q)
                        C.append(p + np.array([t[1], -t[0]]) * (l + side + .16 * math.sin(q * .21 + l) + .10 * math.sin(q * .53)))
                    R = np.maximum(R, line(C, .24, .55, 2.0) * np.clip(.55 + 1.5 * n(.35), 0, 1))
        for p0, p1, p2 in (((-17.6, -12.0), (-17.0, -5.6), (-8.5, -4.9)), ((-15.6, -3.9), (-16.9, -2.0), (-17.2, 6.0)), ((24.0, -46.5), (24.6, -40.0), (25.2, -33.0)), ((24.4, 4.5), (28.5, -2.0), (30.8, -12.0)), ((-15.8, 21.2), (-9.0, 21.9), (-2.0, 21.5))):
            t = np.linspace(0, 1, 40)[:, None]
            C = (1 - t) ** 2 * np.array(p0) + 2 * t * (1 - t) * np.array(p1) + t ** 2 * np.array(p2)
            T_ = norm(np.gradient(C, axis=0)); O = np.stack([-T_[:, 1], T_[:, 0]], 1)
            for o in (-.71, .71):  # торможение и разворот: чёткие полосы резины
                R = np.maximum(R, line(C + O * o, .15, .85, .8) * np.clip(.70 + 1.3 * n(1.1, 3, N2), 0, 1))
        for _ in range(420):  # капли и пятна масла
            x, z = rng.uniform(RECT[0], RECT[0] + RECT[2]), rng.uniform(RECT[1], RECT[1] + RECT[3])
            if self.at(self.asph, x, z):
                r = float(rng.lognormal(-2.6, .7))
                m = np.zeros((1, 1)); j, i = int((z - RECT[1]) / P), int((x - RECT[0]) / P); k = max(1, int(r / P))
                y, xx = np.ogrid[-k * 2:k * 2 + 1, -k * 2:k * 2 + 1]
                b = np.exp(-((xx / k) ** 2 + (y / k) ** 2) ** 1.5) * rng.uniform(.3, .9)
                a0, a1, b0, b1 = max(0, j - 2 * k), min(nz, j + 2 * k + 1), max(0, i - 2 * k), min(nx, i + 2 * k + 1)
                R[a0:a1, b0:b1] = np.maximum(R[a0:a1, b0:b1], b[a0 - j + 2 * k:a1 - j + 2 * k, b0 - i + 2 * k:b1 - i + 2 * k])
        edge = half(np.where(self.asph, self.edge, 0))
        G = np.where(half(self.asph) > .5, np.exp(-edge / .10) * np.clip(.50 + 1.6 * n(.55), 0, 1), .5)
        B = 1 - .42 * np.exp(-edge / .045) * (half(self.asph) > .3) - .30 * np.exp(-half(self.inner) / .05) * (half(self.lawn) > .3) - .45 * np.exp(-(half(self.near) / .32) ** 2)
        self.M2 = np.stack([np.clip(R, 0, 1), np.clip(G, 0, 1), np.clip(B, 0, 1)], -1)

    def shade(self, x, z, rx, rz, yaw, v, soft=.5):
        """Контактная тень предмета: мягкое затемнение вокруг опоры."""
        P = PX * 2
        h, w = self.M2.shape[:2]
        k = int((max(rx, rz) * 2 + .2) / P)
        i, j = int((x - RECT[0]) / P), int((z - RECT[1]) / P)
        a0, a1, b0, b1 = max(0, j - k), min(h, j + k + 1), max(0, i - k), min(w, i + k + 1)
        if a1 <= a0 or b1 <= b0:
            return
        X, Z = np.meshgrid(RECT[0] + (np.arange(b0, b1) + .5) * P - x, RECT[1] + (np.arange(a0, a1) + .5) * P - z)
        c, s = math.cos(yaw), math.sin(yaw)
        u, q = np.abs(X * c - Z * s) / rx, np.abs(X * s + Z * c) / rz
        e = (u ** 4 + q ** 4) ** .25
        self.M2[a0:a1, b0:b1, 2] *= 1 - v * np.clip((1 + soft - e) / soft, 0, 1) ** 1.6

    def fill(self, polys):
        im = Image.new('L', (self.nx, self.nz), 0)
        q = lambda r: [((a - RECT[0]) / PX, (b - RECT[1]) / PX) for a, b in r.coords]
        for p in polys:
            m = Image.new('L', im.size, 0) if p.interiors else im
            ImageDraw.Draw(m).polygon(q(p.exterior), fill=1)
            for r in p.interiors:  # дорожка посреди газона — не газон
                ImageDraw.Draw(m).polygon(q(r), fill=0)
            if p.interiors:
                im = ImageChops.lighter(im, m)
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


def pothole_ring(p, n=72):
    """Рваный контур выбоины: асфальт ломается кусками, поэтому край угловатый."""
    x, z, r, a, _ = p
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    k = 1 + .30 * N1.fbm(np.cos(t) * 1.3 + x, np.sin(t) * 1.3 + z, 1.0, 2) * 2 + .16 * np.sign(np.sin(t * 7 + x)) * np.abs(np.sin(t * 3.5 + z)) * .6 + .05 * N2(np.cos(t) * 9 + x, np.sin(t) * 9, 1.0) * 2
    u, v = np.cos(t) * r * k, np.sin(t) * r * k * .68
    return np.stack([x + u * math.cos(a) - v * math.sin(a), z + u * math.sin(a) + v * math.cos(a)], 1)


# x, z, радиус, поворот, есть ли вода
POTHOLES = [(-16.72, -10.55, .40, .5, True), (-18.2, 3.9, .52, 1.2, True), (25.35, -47.6, .46, 2.0, False), (23.2, -36.2, .55, .3, True), (-15.9, -31.2, .42, 1.8, False), (4.5, -5.0, .50, .2, True), (29.6, -8.5, .58, 1.4, False), (-6.0, 21.9, .44, .1, True), (31.0, 12.6, .50, 1.1, True)]


def pothole_mesh(g, p, rng, coll):
    """Выбоина: отвесный излом верхнего слоя, осыпь и дно из щебня; в части ям стоит вода."""
    E = pothole_ring(p)
    n = len(E)
    c = np.array(p[:2])
    dep = p[2] * rng.uniform(.085, .115)
    base = surface_height(E[:, 0], E[:, 1])
    lv = float(base.min()) - dep * .30 if p[4] else -9
    rows = [(1.0, 0), (.985, .30), (.955, .62), (.90, .74), (.78, .86), (.60, .97), (.38, 1.0), (.17, .96)]
    P, A = [], []
    for k, (f, d) in enumerate(rows):
        jit = 1 + rng.normal(0, .010, n) * (0 < k) * (1 + 1.2 * (k > 2))
        Q = c + (E - c) * (f * jit)[:, None]
        y = base * f + float(base.mean()) * (1 - f) - dep * d + (rng.normal(0, .0042, n) if k > 1 else rng.normal(0, .0012, n) * (k > 0))
        P.append(np.stack([Q[:, 0], np.maximum(y, lv), Q[:, 1]], 1))
        A.append(np.tile([(1, .55, .50, .62, .74, .82, .86, .88)[k], (.0, .25, .6, .8, .8, .8, .8, .8)[k], .1, .5], (n, 1)))
    V = np.concatenate(P + [[[c[0], max(lv, float(base.mean()) - dep), c[1]]]])
    A = np.concatenate(A + [[[.88, .8, .1, .5]]])
    I = []
    for a in range(len(rows) - 1):
        i = np.arange(n); j = (i + 1) % n
        I += [np.stack([a * n + i, a * n + j, (a + 1) * n + j], 1), np.stack([a * n + i, (a + 1) * n + j, (a + 1) * n + i], 1)]
    i = np.arange(n) + (len(rows) - 1) * n
    I.append(np.stack([i, np.roll(i, -1), np.full(n, len(V) - 1)], 1))
    I = np.concatenate(I)
    f = np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]])
    fl = f[:, 1] < 0
    I[fl] = I[fl][:, ::-1]; f[fl] *= -1
    N = np.zeros_like(V)
    for k in range(3):
        np.add.at(N, I[:, k], f)
    N[:n] = (0, 1, 0)
    g.add('asphalt', V, N, V[:, [0, 2]], I, A)
    coll.append((V, I, 0))
    return lv


LIP = .012  # м: на такую ширину кромка нависает над щелью и крошится по камням


def crack_cut(lines, masks, limit=95):
    """Крупные трещины вырезаются из асфальта насквозь: контур шириной 5–22 мм, у каждой свой рисунок."""
    from shapely.geometry import MultiPolygon
    rng = np.random.default_rng(77)
    out = []
    for P, w in sorted(lines, key=lambda a: -a[1] * len(a[0])):
        if len(out) >= limit or w < .55 or len(P) < 10:
            continue
        ok = masks.at(masks.asph, P[:, 0], P[:, 1]) & (masks.at(masks.edge, P[:, 0], P[:, 1]) > .10) & (masks.at(masks.depth, P[:, 0], P[:, 1]) < -.004)
        ok &= np.all([np.hypot(P[:, 0] - p[0], P[:, 1] - p[1]) > p[2] * 1.7 for p in POTHOLES], 0)
        i = np.where(ok)[0]
        if len(i) < 10:
            continue
        run = max(np.split(i, np.where(np.diff(i) > 1)[0] + 1), key=len)
        if len(run) < 10:
            continue
        P = P[run]
        m = len(P) * 4
        F = np.stack([np.interp(np.linspace(0, len(P) - 1, m), np.arange(len(P)), P[:, k]) for k in (0, 1)], 1)
        F += np.cumsum(rng.normal(0, .0030, F.shape), 0) * .35 + rng.normal(0, .0034, F.shape)
        F = F[np.r_[True, np.hypot(*np.diff(F, axis=0).T) > .008]]
        T = norm(np.gradient(F, axis=0)); O = np.stack([-T[:, 1], T[:, 0]], 1)
        m = len(F)
        fade = np.minimum(1, np.minimum(np.arange(m), np.arange(m)[::-1]) / 14)
        wide = 1.0 + 1.1 * max(0, w - .85) * 2
        h = lambda: wide * (.0022 + .0058 * w * np.abs(np.convolve(rng.normal(0, 1, m), np.ones(7) / 7, 'same')) * 2.4 + rng.uniform(0, .0022, m)) * fade + .0009
        q = Polygon(np.concatenate([F + O * h()[:, None], (F - O * h()[:, None])[::-1]]))
        q = q.buffer(0)
        if hasattr(q, 'geoms'):
            q = max(q.geoms, key=lambda a: a.area)
        if w > .7:  # крупные сколы — контуром, зерно щебня вырежет шейдер по высоте скана на кромке шириной LIP
            q = Polygon(q.buffer(LIP * .5, join_style='mitre').exterior)
            r = np.array([q.exterior.interpolate(t, True).coords[0] for t in np.linspace(0, 1, max(12, int(q.exterior.length / .017)), endpoint=False)])
            big = np.stack([np.convolve(rng.normal(0, 1, len(r)), np.ones(5) / 5, 'same') for _ in (0, 1)], 1)
            bite = np.convolve((rng.random(len(r)) < .05) * rng.uniform(.4, 1, len(r)), [.35, 1, 1, .5], 'same')  # выпавшие зёрна и сколы кромки
            T = norm(np.roll(r, -1, 0) - np.roll(r, 1, 0)); out_ = np.stack([-T[:, 1], T[:, 0]], 1) * (-1 if q.exterior.is_ccw else 1)
            q2 = Polygon(r + (big * .0050 + rng.normal(0, .0010, r.shape) + out_ * bite[:, None] * .010) * min(1.6, wide)).buffer(0).buffer(-.0008, join_style='mitre').buffer(.0008, join_style='mitre').simplify(.0012)  # без перемычек толщиной в волос: на них падает триангуляция
            q2 = max(q2.geoms, key=lambda a: a.area) if hasattr(q2, 'geoms') else q2
            if q2.is_valid and q2.area > q.area * .7:
                q = Polygon(q2.exterior)
        if q.area > .004 and all(not q.intersects(o[0]) for o in out):
            out.append((q, F, w))
    return out


def crack_trench(g, cuts, rng):
    """Стенки трещины и её дно: внутри темно и лежит крошка, глубина меняется с взглядом."""
    for q, F, w in cuts:
        for r in [q.exterior, *q.interiors]:
            E = np.array(r.segmentize(.024 if w > .9 else .03 if w > .7 else .05).coords)
            n = len(E)
            y = surface_height(E[:, 0], E[:, 1])
            d = np.hypot(*np.diff(E, axis=0).T).cumsum()
            dep = .024 + .014 * w + .006 * np.sin(np.r_[0, d] * 5)
            T = norm(np.gradient(E, axis=0)); O = np.stack([-T[:, 1], T[:, 0]], 1)
            s = 1 if contains_xy(q, *(E[n // 2] + O[n // 2] * .002)) else -1
            if w > .7:
                L_ = np.concatenate([np.stack([E[:, 0] - O[:, 0] * s * .004, y + .0004, E[:, 1] - O[:, 1] * s * .004], 1), np.stack([E[:, 0] + O[:, 0] * s * LIP, y - .0012, E[:, 1] + O[:, 1] * s * LIP], 1)])
                i = np.arange(n - 1); I = np.concatenate([np.stack([i, i + 1, i + 1 + n], 1), np.stack([i, i + 1 + n, i + n], 1)])
                c = np.cross(L_[I[:, 1]] - L_[I[:, 0]], L_[I[:, 2]] - L_[I[:, 0]])[:, 1] < 0; I[c] = I[c][:, ::-1]
                g.add('asphalt', L_, np.concatenate([np.tile([0., 1, 0], (n, 1)), np.stack([O[:, 0] * s * .25, np.ones(n), O[:, 1] * s * .25], 1)]), L_[:, [0, 2]], I, np.repeat([[1, 0, 0, .5], [1, 0, 0, 1.]], n, 0))
            half = np.minimum(.007, np.sqrt(q.area / max(q.length, 1e-3)) * .22)
            E1 = E + O * s * (half * rng.uniform(.10, .55, n))[:, None]  # осыпавшийся уступ, ниже — отвесная стенка
            V = np.concatenate([np.stack([E[:, 0], y + (.0004 if w <= .7 else -.0010), E[:, 1]], 1), np.stack([E1[:, 0], y - rng.uniform(.004, .011, n), E1[:, 1]], 1), np.stack([E1[:, 0], y - dep, E1[:, 1]], 1)])
            N = np.concatenate([np.stack([O[:, 0] * s, np.full(n, k), O[:, 1] * s], 1) for k in (.42, .34, .20)]) + rng.normal(0, .16 if w > .9 else .10, (3 * n, 3))
            A = np.concatenate([np.tile(p, (n, 1)) for p in ([.32, .06, .1, .5], [.10, .20, .15, .5], [.03, .60, .2, .5])])
            U = np.stack([np.tile(np.r_[0, d], 3), np.repeat([0, .009, .009], n) - V[:, 1]], 1)
            m = 3
            if w > .9:  # излом крупной трещины идёт по щебню: зёрна выступают, между ними провалы
                fr = np.array([.42]); mid = [np.stack([E1[:, 0] + O[:, 0] * s * b, y - .009 - (dep - .009) * f + rng.normal(0, .0016, n), E1[:, 1] + O[:, 1] * s * b], 1) for f, b in ((f, rng.normal(0, .0030, n)) for f in fr)]
                V = np.concatenate([V[:2 * n], *mid, V[2 * n:]])
                N = np.concatenate([N[:2 * n], np.repeat(N[n:2 * n], 1, 0) + rng.normal(0, .30, (n, 3)), N[2 * n:]])
                A = np.concatenate([A[:2 * n], np.tile([.05, .30, .16, .5], (n, 1)), A[2 * n:]])
                U = np.stack([np.tile(np.r_[0, d], 4), np.repeat([0, .009, .009, .009], n) - V[:, 1]], 1)
                m = 4
            if w <= .8:  # узкой щели уступ не виден
                m = 2; keep = np.r_[0:n, 2 * n:3 * n]; V, N, A, U = V[keep], N[keep], A[keep], U[keep]
            i = np.arange(n - 1)
            I = np.concatenate([np.concatenate([np.stack([k * n + i, k * n + i + 1, k * n + i + 1 + n], 1), np.stack([k * n + i, k * n + i + 1 + n, k * n + i + n], 1)]) for k in range(m - 1)])
            c = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]]) < 0
            I[c] = I[c][:, ::-1]
            g.add('asphalt', V, N, U, I, A)
        for V, T in tri_mesh(q.buffer(.004).simplify(.0045), .05, .10):
            f = lambda x, z: surface_height(x, z) - .021 - .010 * w + .006 * N1.fbm(x, z, 14, 2)
            lay(g, 'asphalt', V, T, f, (.20, .85, .2, .5))


def berm(g, C, O, y0, mat, rng, wide, tall, paint, lift=None, cover=.72):
    """Валик наноса вдоль стыка: песок и мусор у бордюра, земля через край. Прерывается и меняет ширину."""
    n = len(C)
    if n < 3:
        return
    a = np.clip(.5 + 1.5 * N1.fbm(C[:, 0], C[:, 1], .9, 3) + .5 * N2(C[:, 0], C[:, 1], 5.0) + (cover - .5), 0, 1)
    a[[0, -1]] = 0
    W = wide * (.30 + .95 * a) * (a > .02) + .002
    H = tall * a
    rows = [(C, y0 + H, (0, .9)), (C + O * (W * .45)[:, None], None, (.25, .95)), (C + O * W[:, None], None, (.45, .9))]
    base = lift if lift is not None else (lambda x, z: surface_height(x, z))
    V, N = [], []
    for k, (Q, y, (o, u)) in enumerate(rows):
        yy = y if y is not None else base(Q[:, 0], Q[:, 1]) + (H * .62 + .0012 if k == 1 else -.0012)
        V.append(np.stack([Q[:, 0], yy, Q[:, 1]], 1)); N.append(np.stack([O[:, 0] * o, np.full(n, u), O[:, 1] * o], 1))
    V, N = np.concatenate(V), np.concatenate(N) + rng.normal(0, .06, (3 * n, 3))
    i = np.arange(n - 1)
    I = np.concatenate([np.concatenate([np.stack([k * n + i, k * n + i + 1, (k + 1) * n + i + 1], 1), np.stack([k * n + i, (k + 1) * n + i + 1, (k + 1) * n + i], 1)]) for k in range(2)])
    c = np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]])[:, 1] < 0
    I[c] = I[c][:, ::-1]
    A = np.tile(np.asarray(paint, float), (3 * n, 1))
    fade = np.r_[np.zeros(n), np.full(n, .55), np.ones(n)][:, None]  # край наноса сходит на нет: ни тени, ни грязи, иначе он читается ступенькой
    A = A * (1 - fade) + np.array([1, 0, A[0, 2], .5]) * fade
    g.add(mat, V, N, V[:, [0, 2]], I, A)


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
        V, u = np.unique(np.array(V), axis=0, return_inverse=True); S = u.ravel()[np.array(S)]  # касания колец: одинаковые вершины роняют triangle
        d = dict(vertices=V, segments=S[S[:, 0] != S[:, 1]])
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
    """Бордюрные камни. Каждый со своей осадкой, наклоном и зазором; рёбра стёсаны, углы отбиты, на сколах неровный излом."""
    ring = np.array(line.segmentize(.08).coords)
    if Polygon(ring).exterior.is_ccw:
        ring = ring[::-1]
    L = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(ring, axis=0).T))])
    road = width > .1
    n = max(3, int(round(L[-1] / (1.0 if road else .98))))
    ln = L[-1] / n
    sink = 0.
    for k in range(n):
        gap0, gap1 = rng.uniform(.002, .009, 2)
        s0, s1 = k * ln + gap0, (k + 1) * ln - gap1
        m = 12 if road else 9
        t = np.linspace(s0, s1, m + 1)
        t[1:-1] += rng.uniform(-.018, .018, m - 1)
        C = np.stack([np.interp(t, L, ring[:, 0]), np.interp(t, L, ring[:, 1])], 1)
        T = norm(np.gradient(C, axis=0))
        O = np.stack([-T[:, 1], T[:, 0]], 1)
        mid = C[m // 2]
        if contains_xy(poly, *(mid + O[m // 2] * .15)):
            O = -O
        q = mid + O[m // 2] * .28
        if not other(q[0], q[1]):
            continue
        base = dry(C[:, 0], C[:, 1])
        base = np.linspace(base[0], base[-1], m + 1)
        sink = sink * .55 + rng.normal(0, .0065) - (.022 if rng.random() < .05 else 0)  # соседние камни проседают вместе
        tilt, roll = rng.normal(0, .0055), rng.normal(0, .006) + (rng.normal(0, .03) if rng.random() < .06 else 0)
        top = base + (.135 if road else .055) + np.clip(sink, -.032, .014) + np.linspace(-tilt, tilt, m + 1)
        shift = rng.normal(0, .005)
        e = (t - s0) / (s1 - s0)
        wear = .5 + N2.fbm(t * 2.1 + ring[0, 0] * 7, np.full(m + 1, ring[0, 1]), 1.0, 3) * 1.6
        r = (.013 if road else .009) + .016 * np.clip(wear, 0, 1) ** 2 * (1.0 if road else .55)
        chip = np.zeros(m + 1)
        for end in (0., 1.):  # отбитые углы
            if rng.random() < .42:
                chip = np.maximum(chip, rng.uniform(.018, .070) * np.clip(1 - np.abs(e - end) / rng.uniform(.05, .20), 0, 1) ** .7)
        for _ in range(rng.poisson(.9)):  # выщербины от колёс и ковшей
            chip = np.maximum(chip, rng.uniform(.010, .042) * np.clip(1 - np.abs(e - rng.random()) / rng.uniform(.03, .10), 0, 1) ** .6)
        chip = np.minimum(chip * rng.uniform(.75, 1.2, m + 1), width * .62) * (1 if road else .7)
        r = r + chip
        if os.environ.get('CHIPS') and road and chip.max() > .05:  # для выбора ракурса на сколотый бордюр
            j = int(chip.argmax()); print(*np.round([chip[j], C[j, 0], C[j, 1], O[j, 0], O[j, 1], base[j]], 3), file=open(os.environ['CHIPS'], 'a'))
        cr = chip / (chip + .012)
        w = width
        ri = np.full(m + 1, .008) + rng.uniform(0, .010, m + 1) + (rng.uniform(.01, .03) * (e > .8) if rng.random() < .15 else 0)
        jag = rng.normal(0, 1, (4, m + 1)) * (.0012 + .0050 * cr)
        lo_ = np.minimum(r * rng.uniform(.9, 1.5), .09)
        # поперечный профиль снаружи внутрь: низ, грань, верх грани, излом скола, верх, внутренняя кромка, низ
        prof = [(np.full(m + 1, w / 2), base - .16, (1, 0)), (np.full(m + 1, w / 2) + jag[0] * .3, top - lo_, (1, .05)),
                (w / 2 - r * (.34 + .22 * cr) + jag[1], top - lo_ * (.34 + .26 * cr) + jag[2], (.72, .70)), (w / 2 - r + jag[3] * .5, top - .0008 * cr, (.05, 1)),
                (np.full(m + 1, -w / 2) + ri, top.copy(), (-.05, 1)), (np.full(m + 1, -w / 2), top - ri, (-1, .08)), (np.full(m + 1, -w / 2), base - .16, (-1, 0))]
        rows, nr = [], []
        for off, y, nn in prof:
            o = off + shift
            rows.append(np.stack([C[:, 0] + O[:, 0] * o, y + off * roll * 6, C[:, 1] + O[:, 1] * o], 1))
            nr.append(np.stack([O[:, 0] * nn[0], np.full(m + 1, nn[1]), O[:, 1] * nn[0]], 1))
        V, N = np.concatenate(rows), np.concatenate(nr)
        W = m + 1
        rough = np.zeros(len(V)); rough[W:4 * W] = np.tile(cr, 3)
        N = N + rng.normal(0, 1, N.shape) * (.03 + .42 * rough)[:, None]
        i = np.arange(m)
        I = np.concatenate([np.concatenate([np.stack([a * W + i, a * W + i + 1, (a + 1) * W + i + 1], 1), np.stack([a * W + i, (a + 1) * W + i + 1, (a + 1) * W + i], 1)]) for a in range(len(rows) - 1)])
        fl = np.einsum('ij,ij->i', np.cross(V[I[:, 1]] - V[I[:, 0]], V[I[:, 2]] - V[I[:, 0]]), N[I[:, 0]] + N[I[:, 2]]) < 0
        I[fl] = I[fl][:, ::-1]
        R3 = np.stack(rows); v = np.concatenate([[np.zeros(W)], np.cumsum(np.linalg.norm(np.diff(R3, axis=0), axis=2), 0)]).ravel()  # длина по камню: скол и грань без растянутой фактуры
        var = rng.random()
        joint = np.exp(-np.minimum(t - s0, s1 - t) / .035)
        damp = rng.random() < .35
        pa = np.zeros((len(V), 4)); pa[:, 3] = var
        for a, (ao, di, mo) in enumerate(((.55, .85, .62), (.92, .42, .22), (.90, .34, .20), (1, .24, .30), (1, .28, .42), (.75, .55, .62), (.5, .9, .7))):
            q0 = slice(a * W, (a + 1) * W)
            pa[q0, 0] = ao * (1 - .35 * joint)
            pa[q0, 1] = np.clip(di + .35 * joint - .35 * cr * (0 < a < 4), 0, 1)  # свежий скол чище старой грани
            pa[q0, 2] = np.clip(mo * (1.15 if damp else .72) + .30 * joint - .4 * cr * (0 < a < 4), 0, 1)
        g.add('curb', V, N, np.stack([np.tile(t, len(rows)), v], 1), I, pa)
        for e_, sgn in ((0, -1), (m, 1)):
            E = V[e_::W]
            nn = np.array([T[e_, 0] * sgn, 0, T[e_, 1] * sgn])
            f = [[0, j, j + 1] for j in range(1, len(E) - 1)]
            if np.dot(np.cross(E[2] - E[0], E[3] - E[0]), nn) < 0:
                f = [t3[::-1] for t3 in f]
            g.add('curb', E, np.tile(nn, (len(E), 1)), np.stack([(E[:, [0, 2]] - E[0, [0, 2]]) @ O[e_], E[:, 1]], 1), f, (.35, .9, .6, var))
        coll.append((C[0], C[-1], w, float(top.mean())))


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


def edge_strip(ring, side, step=.10):
    """Точки вдоль контура со смещением наружу (side > 0) или внутрь и направление смещения."""
    R_ = np.array(ring.segmentize(step).coords)[:-1]
    if Polygon(R_).exterior.is_ccw:
        R_ = R_[::-1]
    T = norm(np.roll(R_, -1, 0) - np.roll(R_, 1, 0))
    O = np.stack([-T[:, 1], T[:, 0]], 1)
    if contains_xy(Polygon(R_), *(R_[0] + O[0] * .02)):
        O = -O
    return R_ + O * side, O * np.sign(side)


def runs(ok):
    i = np.where(ok)[0]
    return [r for r in np.split(i, np.where(np.diff(i) > 1)[0] + 1) if len(r) > 4] if len(i) else []


def build(rng):
    lawns, paving, walls = layout.zones(N1, N2)
    M = Masks(lawns, paving, walls, rng)
    M.second(np.random.default_rng(14))
    x0, z0, w, h = RECT
    L, W, Pv = unary_union([l['poly'] for l in lawns]), unary_union(walls), unary_union(paving)
    holes = [Polygon(pothole_ring(p)) for p in POTHOLES]
    A = sbox(x0, z0, x0 + w, z0 + h).difference(unary_union([L.buffer(-.02), W.buffer(-.3), Pv.buffer(-.02), *holes]))
    cuts = crack_cut(M.lines, M)
    cracks = unary_union([c[0] for c in cuts])
    cells, whole, coll = {}, {}, []
    S = 22.0
    walk = unary_union([LineString(l).buffer(3.5) for l, _ in layout.ROUTES.values()])
    for i in range(4):
        for j in range(6):
            cell = sbox(x0 + i * S, z0 + j * S, x0 + (i + 1) * S, z0 + (j + 1) * S)
            g, full = Geo(), Geo()
            near = cell.intersection(walk).area > 60
            a = A.intersection(cell)
            for V, T in tri_mesh(a.difference(cracks), .10 if near else .35, .5):
                lay(g, 'asphalt', V, T, surface_height, (1, 0, 0, .5))
            for V, T in tri_mesh(a, .10 if near else .35, .5):  # в столкновениях трещин нет: нога в щель не проваливается
                lay(full, 'asphalt', V, T, surface_height, (1, 0, 0, .5))  # и вдали щели тоже ни к чему: рисунок даёт маска
                coll.append((np.stack([V[:, 0], surface_height(V[:, 0], V[:, 1]), V[:, 1]], 1), T, 0))
            for V, T in tri_mesh(L.intersection(cell), .034 if near else .3, .22):
                lay(g, 'soil', V, T, soil, (1, 0, .2, .5)); lay(full, 'soil', V, T, soil, (1, 0, .2, .5))
                coll.append((np.stack([V[:, 0], soil(V[:, 0], V[:, 1]), V[:, 1]], 1), T, 4))
            for V, T in tri_mesh(Pv.intersection(cell), .5, .6):
                lay(g, 'soil', V, T, lambda x, z: dry(x, z) + .02, (.7, .2, .4, .5))
                coll.append((np.stack([V[:, 0], dry(V[:, 0], V[:, 1]) + .045, V[:, 1]], 1), T, 1))
            cells[(i, j)] = g; whole[(i, j)] = full
    extra = Geo()
    stones = []
    for l in lawns:
        curbs(extra, l['poly'], l['curb'], lambda x, z: bool(M.at(M.asph | M.pave, x, z)), rng, stones)
    for p in paving:
        slabs(extra, p, rng)
    pr = np.random.default_rng(15)
    for p in POTHOLES:
        pothole_mesh(extra, p, pr, coll)
    crack_trench(extra, cuts, pr)
    patch_geometry(extra, [p for p in M.patch_polys if not any(p.intersects(q.buffer(.05)) for q in holes)], rng)
    for l in lawns:  # песок у бордюра снаружи, земля с газона — через край камня
        for r in [l['poly'].exterior, *l['poly'].interiors]:
            if r.length < 3:
                continue
            C, O = edge_strip(r, l['curb'] / 2 + .002, .15)
            for q in runs(M.at(M.asph, *(C + O * .06).T) & (M.at(M.depth, *(C + O * .05).T) < .002)):
                berm(extra, C[q], O[q], surface_height(*C[q].T), 'asphalt', pr, .15 if l['curb'] > .1 else .10, .016 if l['curb'] > .1 else .011, (.72, .35, 0, .5))
            C, O = edge_strip(r, -(l['curb'] / 2 - .012), .19)
            for q in runs(M.at(M.lawn, *(C + O * .10).T)):
                berm(extra, C[q], O[q], np.maximum(soil(*C[q].T), dry(*C[q].T) + (.132 if l['curb'] > .1 else .052)), 'soil', pr, .10, .012, (.8, .2, .2, .5), lift=soil, cover=.62)
    del M.X, M.Z
    return dict(cells=cells, whole=whole, extra=extra, masks=M, lawns=lawns, paving=paving, walls=walls, stones=stones, coll=coll, cracks=len(cuts), crack_area=cracks, crack_lines=[(F, w_) for _, F, w_ in cuts])
