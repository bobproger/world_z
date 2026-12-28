"""Планировка квартала — собственная, не повторяет кадр эталона. Фото задаёт только уровень качества.

Изогнутая улица прячет свои концы за поворотами; к западу от неё двор, замкнутый тремя домами,
с проездом по периметру и двумя зелёными участками. x — восток, z — юг, 1 единица = 1 м.
"""
import math
import numpy as np
from shapely.affinity import affine_transform
from shapely.geometry import LineString, Polygon, box as sbox
from shapely.ops import unary_union
from geo import trs

RECT = (-38.0, -80.0, 88.0, 132.0)  # x0, z0, ширина, длина
SECTION_LEN = 17.4
PORCH_U = 7.1  # ось подъезда внутри секции


def street_x(z):
    return 27.0 + 4.5 * np.sin((np.asarray(z, float) + 12.0) / 26.0)


# id, угол фасада (0 — на юг, 90 — на восток), начало фасада, секций, стиль
def _b(id, yaw, p, n, style, **k):
    return dict(id=id, M=trs((p[0], 0, p[1]), math.radians(yaw)), n=n, L=n * SECTION_LEN, depth=12.0, style=style, **k)


BUILDINGS = [
    _b('west', 90, (-24.0, 24.0), 4, 'a', open_door=True),
    _b('north', -3, (-20.5, -53.0), 2, 'b'),
    _b('south', 176, (14.5, 31.5), 2, 'c'),
    _b('east', -86, (40.5, -58.0), 4, 'd'),
    _b('northend', 0, (8.0, -79.0), 2, 'c', far=True),
    _b('southend', 180, (47.0, 51.0), 2, 'b', far=True),
]


def footprint(b, grow=0.0):
    g = grow
    M = b['M']
    q = [(-g, g), (b['L'] + g, g), (b['L'] + g, -b['depth'] - g), (-g, -b['depth'] - g)]
    return Polygon([tuple((M @ np.array([x, 0, z, 1.0]))[[0, 2]]) for x, z in q])


def blocks():
    """Дома как повёрнутые прямоугольники: центр, половины сторон, поворот. По ним мокрый асфальт узнаёт, что небо закрыто."""
    out = []
    for b in BUILDINGS:
        c = b['M'] @ np.array([b['L'] / 2, 0, -b['depth'] / 2, 1.0]); u = b['M'] @ np.array([1.0, 0, 0, 0])
        out.append([round(float(v), 4) for v in (c[0], c[2], b['L'] / 2, b['depth'] / 2, u[0], u[2])])
    return out


def local_rect(b, u0, u1, w0, w1):
    M = b['M']
    return Polygon([tuple((M @ np.array([x, 0, z, 1.0]))[[0, 2]]) for x, z in ((u0, w0), (u1, w0), (u1, w1), (u0, w1))])


def porches(b):
    return [k * SECTION_LEN + PORCH_U for k in range(b['n'])]


_z = np.linspace(-68, 41, 80)
STREET = np.stack([street_x(_z), _z], 1)


def _off(line, d):
    t = np.gradient(line, axis=0)
    t /= np.linalg.norm(t, axis=1, keepdims=True)
    return line + np.stack([t[:, 1], -t[:, 0]], 1) * d


ROUTES = {
    'street': (STREET, 7.0),
    'streetN': (np.array([[street_x(-68), -68.0], [18, -70.5], [2, -71.0], [-24, -70.0]]), 6.4),
    'streetS': (np.array([[street_x(41), 41.0], [30, 43.0], [44, 43.6], [49.5, 43.6]]), 6.4),
    'driveW': (np.array([[-17.0, 21.0], [-17.4, -12.0], [-16.9, -45.0]]), 4.4),
    'driveN': (np.array([[-16.9, -45.0], [0.0, -44.2], [11.5, -43.6]]), 4.2),
    'driveS': (np.array([[-17.0, 21.0], [-2.0, 22.4], [12.5, 23.6]]), 4.2),
    'cross': (np.array([[-17.2, -4.5], [2.0, -5.6], [float(street_x(-7)), -7.0]]), 5.0),
    'sidewalkW': (_off(STREET, -7.2), 2.3),
    'sidewalkE': (_off(STREET[6:-8], 6.6), 2.1),
    'pathMid': (np.array([[-15.0, -27.0], [-4.0, -24.5], [6.0, -28.5], [float(street_x(-29)) - 7.2, -29.5]]), 1.6),
}
PARKING = [Polygon([(-15.2, 9.5), (-10.4, 9.7), (-10.4, 19.6), (-15.2, 19.8)]), Polygon([(4.0, -46.5), (13.5, -46.0), (13.5, -38.4), (4.0, -38.8)])]
# Плиточные дорожки: к скамейкам и поперёк южного сквера
PAVING = [np.array([[-3.5, 1.0], [-3.5, 20.0]]), np.array([[-12.0, -36.0], [2.5, -36.0]])]
PAVE_W = 1.5


def _wob(poly, amp, f, n1, n2, step=.4):
    def ring(r):
        P = np.array(r.segmentize(step).coords)[:-1]
        return np.stack([P[:, 0] + amp * 2 * n1(P[:, 0], P[:, 1], f), P[:, 1] + amp * 2 * n2(P[:, 0], P[:, 1], f)], 1)
    return Polygon(ring(poly.exterior), [ring(i) for i in poly.interiors])


def zones(n1, n2):
    """Асфальт строится от маршрутов людей и машин, газоны — всё, что осталось между ними и домами."""
    walls = [footprint(b) for b in BUILDINGS]
    hard = [LineString(l).buffer(w / 2, cap_style='flat', join_style='round') for l, w in ROUTES.values()] + PARKING
    for b in BUILDINGS:
        hard.append(footprint(b, .8))  # отмостка
        for u in porches(b):
            hard.append(local_rect(b, u - 1.75, u + 1.75, 0, 6.2 if b['id'] in ('west', 'north', 'south') else 5.0))
    a = unary_union(hard)
    a = a.buffer(.9, quad_segs=6).buffer(-1.7, quad_segs=6).buffer(.8, quad_segs=6)  # закруглённые углы
    pave = [LineString(l).buffer(PAVE_W / 2, cap_style='flat') for l in PAVING]
    frame = sbox(RECT[0], RECT[1], RECT[0] + RECT[2], RECT[1] + RECT[3])
    rest = frame.difference(unary_union([a, *walls, *[p.buffer(.02) for p in pave]]))
    lawns = []
    for p in (rest.geoms if hasattr(rest, 'geoms') else [rest]):
        if p.area > 1.2:
            q = _wob(p, .03, .5, n1, n2)
            q = q if q.is_valid else max(getattr(q.buffer(0), 'geoms', [q.buffer(0)]), key=lambda s: s.area)
            c = q.representative_point()
            lawns.append(dict(id=f'lawn{len(lawns)}', poly=q, curb=.15 if q.distance(LineString(STREET)) < 3.9 else .08, at=(c.x, c.y)))
    return lawns, pave, walls


# маршрут, место вдоль него (м), смещение поперёк, радиусы (поперёк, вдоль), глубина — вода стоит у бордюров и в просадках
_PUDDLES = [
    ('driveW', 6, 1.3, .7, 1.9, .034), ('driveW', 15, -.9, 1.1, .9, .028), ('driveW', 27, .5, 1.3, 1.6, .036), ('driveW', 38, -1.5, .5, 2.2, .030), ('driveW', 52, 1.2, .9, 1.4, .032), ('driveW', 61, -.2, 1.0, .8, .024),
    ('driveN', 9, -1.1, .8, 1.7, .032), ('driveN', 20, .8, 1.1, 1.0, .030), ('driveS', 8, 1.2, .7, 2.0, .034), ('driveS', 21, -.7, 1.2, 1.1, .030),
    ('cross', 5, 0, 1.4, 1.2, .036), ('cross', 16, 1.6, .7, 2.1, .034), ('cross', 29, -1.4, .8, 1.5, .030),
    ('street', 12, 2.9, .5, 3.0, .034), ('street', 27, -2.8, .6, 2.4, .034), ('street', 44, 2.8, .6, 2.6, .036), ('street', 58, -.8, 1.3, 1.6, .028), ('street', 71, -2.9, .5, 2.8, .034), ('street', 90, 2.8, .6, 2.2, .034),
    ('sidewalkW', 14, .5, .5, .9, .022), ('sidewalkW', 33, -.5, .5, 1.3, .024), ('sidewalkW', 49, .3, .7, .8, .024), ('sidewalkW', 74, -.4, .6, 1.1, .024), ('sidewalkE', 30, .3, .6, .9, .022),
    ('pathMid', 9, .1, .5, .8, .020), ('streetN', 14, 1.6, 1.0, 1.8, .032), ('streetN', 33, -1.4, 1.1, 1.4, .032), ('streetS', 12, 1.2, 1.0, 1.7, .030),
]


def along(name, s):
    """Точка маршрута на расстоянии s от начала и единичное направление."""
    P = ROUTES[name][0]
    d = np.hypot(*np.diff(P, axis=0).T)
    L = np.concatenate([[0], np.cumsum(d)])
    s = min(s, L[-1] - .01)
    i = int(np.searchsorted(L, s, 'right') - 1)
    t = (P[i + 1] - P[i]) / d[i]
    return P[i] + t * (s - L[i]), t, L[-1]


def basins():
    out = []
    for r, s, o, a, b, dep in _PUDDLES:
        p, t, _ = along(r, s)
        q = p + np.array([t[1], -t[0]]) * o
        out.append((float(q[0]), float(q[1]), a, b, math.atan2(-t[0], t[1]), dep))
    return out
