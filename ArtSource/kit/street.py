"""Улица: полотно, обочины, ограждения, мебель, деревья, припаркованные машины. street.py -> ArtSource/build/street_*.glb

Боковые модели построены для правой стороны (x - от линии ограждения наружу) и для левой поворачиваются на 180 градусов.
Поперечник: лоток до 40, бордюр, газон 55-200, бордюр, карман для машин 215-450, бордюр, тротуар 465-1000, фасады.
"""
import json, os, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from shapely.geometry import Polygon, Point
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import geo, trees, car_build, cars, build_cars
from geo import Surf, Model
from car_build import part, X, Y, Z

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build'); HALF = 7500.0
STEEL = ((0.36, 0.37, 0.38), 0.45, 0.6); DARK = ((0.035, 0.037, 0.040), 0.5, 0.2); ZINC = ((0.44, 0.455, 0.465), 0.42, 0.7); WOOD = ((0.20, 0.10, 0.05), 0.6, 0.0); GREEN = ((0.03, 0.10, 0.07), 0.5, 0.0); WHITE = ((0.72, 0.72, 0.70), 0.5, 0.0); ORANGE = ((0.75, 0.16, 0.02), 0.45, 0.0); CONC = ((0.36, 0.35, 0.33), 0.85, 0.0)
L_BAR, R_BAR = -800.0, 950.0


def flat(x0, x1, z0, z1, y=0.0, nx=1, nz=1, scale=100.0, tint=(1, 1, 1)):
    """Горизонтальная площадка с UV в метрах."""
    xs, zs = np.linspace(x0, x1, nx + 1), np.linspace(z0, z1, nz + 1); G = np.array([(x, y, z) for z in zs for x in xs]); q = np.array([(j * (nx + 1) + i, (j + 1) * (nx + 1) + i, (j + 1) * (nx + 1) + i + 1, j * (nx + 1) + i + 1) for j in range(nz) for i in range(nx)]); s = Surf.from_quads(G, q, np.tile(Y, (len(G), 1))); s.uv = G[:, [0, 2]] / scale; s.c[:, :3] = tint; return s


def sweep_z(profile, z0, z1, tint, smooth=30, period=0.0):
    """Профиль (x, y) вдоль дороги; UV: длина профиля и z в метрах."""
    p = np.asarray(profile, float); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))] / 100; s = Surf()
    for i in range(len(p) - 1):
        a, b = p[i], p[i + 1]; t = b - a
        if np.linalg.norm(t) < 1e-6: continue
        n = np.array([-t[1], t[0], 0]) / np.linalg.norm(t); q = Surf([[*a, z0], [*b, z0], [*b, z1], [*a, z1]], np.tile(n, (4, 1)), [(0, 1, 2), (0, 2, 3)], [(L[i], z0 / 100), (L[i + 1], z0 / 100), (L[i + 1], z1 / 100), (L[i], z1 / 100)]); q.c[:, :3] = tint; q.c[:, 3] = period / 10; s = s + q
    return s


def road(v):
    m = Model(f'street_road{v}'); m.add(f'Road{v}', flat(L_BAR - 40, R_BAR + 40, -HALF, HALF, 0, 2, 12)); return m


def side():
    """Обочина справа: одна модель на все сегменты."""
    m = Model('street_side'); k = (0.92, 0.92, 0.92); h = 14.0; bev = 2.0
    def kerb(x, up): return [(x, 0), (x, h - bev), (x + bev, h), (x + 15, h)] if up else [(x, h), (x + 13, h), (x + 15, h - bev), (x + 15, 0)]
    for lod in (0,):
        m.add('Kerb', sweep_z(kerb(40, True), -HALF, HALF, k, period=1.0) + sweep_z(kerb(200, False), -HALF, HALF, k, period=1.0) + sweep_z(kerb(450, True), -HALF, HALF, k, period=1.0), lod)
        m.add('Grass', flat(55, 200, -HALF, HALF, h + 1.5, 1, 6), lod); m.add('SideRoad', flat(215, 450, -HALF, HALF, 0, 1, 6), lod); m.add('Paving', flat(465, 1080, -HALF, HALF, h, 1, 6), lod); m.add('SideRoad', flat(1080, 26000, -HALF, HALF, h - 6, 2, 2, tint=(0.9, 0.9, 0.9)), lod)
    return m


def guard_right():
    """Барьерное ограждение: двухволновая балка на стойках через 2 м, световозвращатели."""
    m = Model('street_guard'); W = [(0, 44), (-5.5, 47), (-8, 51), (-8, 55), (-3, 59.5), (-3, 62.5), (-8, 67), (-8, 71), (-5.5, 75), (0, 78)]
    for lod in (0, 1):
        prof = W if lod == 0 else W[::3]; s = sweep_z(prof, -HALF, HALF, ZINC[0]); s = s.recompute_normals(50); face = s.painted(ZINC[0], ZINC[1], (ZINC[2], 0)); back = face.flipped(); m.add('Parts', face + back, lod)
        for z in np.arange(-HALF + 100, HALF, 200 if lod == 0 else 400):
            if lod == 0: m.add('Parts', part(rb((5, 74, 9), 0.4, 1, (6, 37, z)), ZINC), lod); m.add('Parts', part(rb((7, 8, 9), 0.4, 1, (1, 61, z)), ZINC), lod)
            else: m.add('Parts', part(_box((6, 74, 9), (6, 37, z)), ZINC), lod)
        if lod == 0:
            for z in np.arange(-HALF + 200, HALF, 800): m.add('Parts', part(rb((1.2, 7, 6), 0.3, 1, (-9, 53, z)), ORANGE), lod)
    return m


def rb(size, r, seg, c=(0, 0, 0)):
    """Скруглённая коробка для крупных деталей, простая - для мелких: на скорости фаска в сантиметр не видна."""
    return geo.rbox(size, r, seg, c) if min(size) >= 26 else _box(size, c)


def _box(size, c):
    a = np.asarray(size, float) / 2; c = np.asarray(c, float); s = Surf(); low = c[1] - a[1] < 100
    for ax in range(3):
        for sg in (-1, 1):
            if ax == 1 and sg < 0 and low: continue
            n = np.zeros(3); n[ax] = sg; u, v = (ax + 1) % 3, (ax + 2) % 3; P = []
            for p, q in ((-1, -1), (1, -1), (1, 1), (-1, 1)): d = np.zeros(3); d[ax] = sg; d[u] = p; d[v] = q; P.append(c + d * a)
            t = [(0, 1, 2), (0, 2, 3)]
            if np.dot(np.cross(P[1] - P[0], P[2] - P[0]), n) < 0: t = [(0, 2, 1), (0, 3, 2)]
            s = s + Surf(P, np.tile(n, (4, 1)), t, np.zeros((4, 2)))
    return s


def guard_left():
    """Бетонный парапет типа «Нью-Джерси», секции по 3 м, обращён к дороге (к +x)."""
    m = Model('street_wall'); p = [(0, 0), (0, 8), (-16, 33), (-21, 81), (-36, 81), (-41, 33), (-57, 8), (-57, 0)]
    q = [(-x, y) for x, y in p]; s = sweep_z(q, -HALF, HALF, (1.0, 1.0, 1.0), period=3.0); m.add('Kerb', s); m.add('Kerb', s, 1)
    for z in np.arange(-HALF + 300, HALF, 600): m.add('Parts', part(rb((2, 9, 7), 0.4, 1, (13, 62, z)), WHITE))
    return m


# ---- мебель; каждая функция возвращает {материал: Surf}, начало - на земле
SIGNS = {}


def sign_uv(name): return SIGNS[name]


def board(c, w, h, name, facing=-1, depth=2.0, flip=False):
    """Щит лицом к водителю (к -z при facing = -1): x вправо - вправо по картинке."""
    u0, v0, u1, v1 = SIGNS[name]; c = np.asarray(c, float); s = 1 if facing < 0 else -1; P = [c + [-w / 2 * s, -h / 2, facing * depth / 2], c + [w / 2 * s, -h / 2, facing * depth / 2], c + [w / 2 * s, h / 2, facing * depth / 2], c + [-w / 2 * s, h / 2, facing * depth / 2]]; n = np.array([0, 0, float(facing)]); t = [(0, 1, 2), (0, 2, 3)]
    if np.dot(np.cross(P[1] - P[0], P[2] - P[0]), n) < 0: t = [(0, 2, 1), (0, 3, 2)]
    e = 0.0008; face = Surf(P, np.tile(n, (4, 1)), t, [(u0 + e, v1 - e), (u1 - e, v1 - e), (u1 - e, v0 + e), (u0 + e, v0 + e)]); return face


def disc(c, r, name, facing=-1, seg=20):
    u0, v0, u1, v1 = SIGNS[name]; a = np.linspace(0, 2 * np.pi, seg, endpoint=False); P = np.c_[c[0] + np.cos(a) * r, c[1] + np.sin(a) * r, np.full(seg, c[2] + facing)]; s = 1 if facing < 0 else -1; uv = np.c_[(u0 + u1) / 2 + s * np.cos(a) * (u1 - u0) * 0.49, (v0 + v1) / 2 - np.sin(a) * (v1 - v0) * 0.49]; t = [(0, i, i + 1) if True else 0 for i in range(1, seg - 1)]; q = Surf(P, np.tile([0, 0, float(facing)], (seg, 1)), t, uv)
    g = np.cross(q.p[q.t[:, 1]] - q.p[q.t[:, 0]], q.p[q.t[:, 2]] - q.p[q.t[:, 0]])[:, 2] * facing < 0; q.t[g] = q.t[g][:, ::-1]; return q


def lay(c, r, name, seg=18, square=False):
    """Люк или решётка: выступает над асфальтом на 0,7 см, поэтому не мерцает."""
    u0, v0, u1, v1 = SIGNS[name]; a = np.linspace(0, 2 * np.pi, 4 if square else seg, endpoint=False) + (np.pi / 4 if square else 0); k = r * (np.sqrt(2) if square else 1); P = np.c_[c[0] + np.cos(a) * k, np.full(len(a), c[1] + 0.7), c[2] + np.sin(a) * k]; e = 0.485 * (np.sqrt(2) if square else 1); uv = np.c_[(u0 + u1) / 2 + np.cos(a) * (u1 - u0) * e, (v0 + v1) / 2 - np.sin(a) * (v1 - v0) * e]; q = Surf(P, np.tile(Y, (len(a), 1)), [(0, i + 1, i) for i in range(1, len(a) - 1)], uv); q.c[:, 3] = 0.55; q.c[:, :3] = 0.55; return q


def tube(path, r, seg, m): return part(geo.tube(path, r, seg), m)


def lamp_post(lod=0):
    """Опора 9,5 м, консоль над дорогой (к -x), светодиодная голова."""
    n = (8, 5, 3)[lod]
    if lod == 2: return {'Parts': part(_box((14, 1000, 14), (0, 500, 0)), STEEL) + part(_box((250, 9, 24), (-150, 1003, 0)), DARK)}
    s = part(geo.revolve([(11, 0), (11, 60), (8.2, 66), (4.6, 940)], n, 'y', smooth=60), STEEL); arm = [(0, 930, 0), (-30, 975, 0), (-120, 1000, 0), (-210, 1006, 0)]; s = s + tube(arm, [4.2, 3.8, 3.2, 2.8], 6 if lod == 0 else 3, STEEL); s = s + part(rb((92, 9, 32), 3, 1, (-245, 1006, 0)) if lod == 0 else _box((92, 9, 32), (-245, 1006, 0)), DARK)
    if lod == 0: s = s + part(rb((62, 1.5, 24), 0.4, 1, (-250, 1000.6, 0)), WHITE) + part(rb((14, 40, 1.5), 0.4, 1, (0, 55, -10.6)), DARK)
    return {'Parts': s}


def sign_post(names, h=240, r=35):
    s = tube([(0, 0, 0), (0, h + 40 + 78 * (len(names) - 1), 0)], 3.0, 6, ZINC); g = Surf(); b = Surf()
    for i, n in enumerate(names):
        y = h + i * 78
        if n in ('limit80', 'limit60', 'nostop'): g = g + disc((0, y, -4), r, n); b = b + part(disc((0, y, -3.4), r, n, 1), ZINC)
        elif n == 'main': q = board((0, y, -4), 74, 74, n); g = g + q; b = b + part(board((0, y, -4), 74, 74, n, 1), ZINC)
        else: hh = 70 * (1.4 if n == 'bus' else 1); g = g + board((0, y, -4), 70, hh, n); b = b + part(board((0, y, -4), 70, hh, n, 1), ZINC)
    g.c[:, 3] = 0.45; return {'Parts': s + b, 'Signs': g}


def billboard_far(name):
    d = {'Parts': part(_box((34, 480, 34), (0, 240, 0)), STEEL) + part(_box((640, 340, 24), (0, 640, 0)), DARK)}; g = board((0, 640, 0), 604, 302, name, -1, 27); g.c[:, 3] = 0.4; d['Signs'] = g; return d


def bus_stop():
    """Павильон 5 м: спиной к тротуару, открыт к дороге (-x)."""
    s = Surf(); gl = Surf(); g = Surf()
    for z in (-245, -80, 80, 245): s = s + part(rb((7, 236, 7), 0.8, 1, (60, 118, z)), DARK)
    for z in (-245, 245): s = s + part(rb((7, 236, 7), 0.8, 1, (-60, 118, z)), DARK)
    s = s + part(rb((170, 9, 530), 2.5, 1, (-6, 243, 0)), DARK) + part(rb((160, 1.5, 510), 0.4, 1, (-6, 238.4, 0)), WHITE); s = s + part(rb((36, 5, 300), 1.5, 1, (34, 46, -60)), WOOD)
    for z in (-180, 60): s = s + part(rb((30, 43, 5), 0.8, 1, (34, 21.5, z)), DARK)
    def pane(c, U, V, a, b): q = Surf([np.asarray(c) + U * i * a / 2 + V * j * b / 2 for i, j in ((-1, -1), (1, -1), (1, 1), (-1, 1))], np.tile(np.cross(U, V), (4, 1)), [(0, 1, 2), (0, 2, 3)], np.zeros((4, 2))); return q + q.flipped()
    for z, w in ((-162, 158), (0, 153), (162, 158)): gl = gl + pane((60, 122, z), Z, Y, w, 206)
    s = s + part(rb((126, 200, 12), 1.5, 1, (0, 118, 252)), DARK); g = g + board((0, 118, 252), 112, 168, 'poster0', -1, 13) + board((0, 118, 252), 112, 168, 'poster1', 1, 13); g.c[:, 3] = 0.3; o = {'Parts': s, 'Glass': gl, 'Signs': g}
    p = sign_post(['bus'], 250); return merge(o, place(p, (-85, 0, -300)))


def billboard(name):
    """Щит 6 x 3 м на ноге, 4,6 м до низа."""
    s = part(geo.revolve([(26, 0), (26, 30), (17, 34), (17, 480)], 12, 'y', smooth=50), STEEL) + part(rb((640, 340, 26), 3, 1, (0, 640, 0)), DARK); g = board((0, 640, 0), 604, 302, name, -1, 27) + board((0, 640, 0), 604, 302, name, 1, 27); g.c[:, 3] = 0.4; s = s + part(rb((600, 4, 5), 0.5, 1, (0, 465, -40)), STEEL)
    for x in (-200, 0, 200): s = s + part(rb((40, 8, 14), 1, 1, (x, 470, -46)), DARK)
    return {'Parts': s, 'Signs': g}


def bench():
    s = Surf()
    for z in (-70, 70): s = s + part(rb((42, 6, 6), 1, 1, (0, 40, z)), DARK) + part(rb((6, 40, 6), 1, 1, (-14, 20, z)), DARK) + part(rb((6, 84, 6), 1, 1, (18, 42, z)), DARK)
    for x, y in ((-14, 45), (-2, 45), (10, 45), (22, 60), (22, 74)): s = s + part(rb((9, 3.5, 178) if y < 50 else (3.5, 9, 178), 0.8, 1, (x, y, 0)), WOOD)
    return {'Parts': s}


def bin_():
    return {'Parts': part(geo.revolve([(17, 6), (19, 8), (20, 78), (16, 82), (15, 70)], 12, 'y', smooth=40), DARK) + part(geo.revolve([(6, 0), (6, 8)], 8, 'y'), STEEL)}


def bollard(): return {'Parts': part(geo.revolve([(7, 0), (7, 78), (5.5, 84), (0.1, 85)], 8, 'y', smooth=50), DARK)}


def kiosk():
    s = part(rb((240, 250, 330), 5, 1, (0, 127, 0)), GREEN) + part(rb((290, 14, 380), 3, 1, (0, 262, 0)), DARK) + part(rb((6, 120, 250), 1, 1, (-119, 150, 0)), ((0.02, 0.024, 0.026), 0.06, 0.0)) + part(rb((34, 4, 260), 1, 1, (-134, 88, 0)), STEEL); g = board((0, 150, -166), 110, 165, 'poster2', -1, 2) + board((0, 150, 166), 110, 165, 'poster1', 1, 2); g.c[:, 3] = 0.4; return {'Parts': s, 'Signs': g}


PAINTS = [(0.55, 0.56, 0.57), (0.03, 0.03, 0.033), (0.24, 0.25, 0.27), (0.62, 0.62, 0.60), (0.03, 0.07, 0.17), (0.22, 0.02, 0.02), (0.12, 0.13, 0.12), (0.30, 0.25, 0.18)]
_far = {}


def far_car(whole, color):
    """Машина дальше 200 м: семь сечений по габаритам исходной модели, около ста треугольников."""
    P = np.concatenate([(q.p[q.t][:, None] * w[None, :, :, None]).sum(2).reshape(-1, 3) for w in [np.array([(a, b, 1 - a - b) for a in np.linspace(0, 1, 9) for b in np.linspace(0, 1, 9) if a + b <= 1.0001])] for q in whole.parts[0].values()]); z0, z1 = P[:, 2].min(), P[:, 2].max(); Zs = z0 + (z1 - z0) * np.array([0.0, 0.06, 0.25, 0.42, 0.62, 0.82, 0.97, 1.0]); R = []
    for z in Zs:
        q = P[abs(P[:, 2] - z) < 14]; top = q[:, 1].max(); w = np.percentile(abs(q[:, 0]), 97); cab = top > 112; belt = 88.0 if cab else top - 6; up = q[q[:, 1] > top - 9]; R.append((w * 0.94, w, belt, max(abs(up[:, 0]).max() * 0.96, w * 0.55), top, cab))
    s = Surf(); body = np.asarray(color); dark = np.array([0.02, 0.022, 0.025]); rings = [np.array([(-a, 16, z), (-b, 58, z), (-b, belt, z), (-r, top, z), (r, top, z), (b, belt, z), (b, 58, z), (a, 16, z)]) for (a, b, belt, r, top, _), z in zip(R, Zs)]
    def quad(v, c, rough):
        n = np.cross(v[1] - v[0], v[2] - v[0]); m = np.mean(v, 0) - [0, 60, np.clip(np.mean(v, 0)[2], z0 + 90, z1 - 90)]; n = n if np.dot(n, m) > 0 else -n; n = n / max(np.linalg.norm(n), 1e-6); t = [(0, 1, 2), (0, 2, 3)] if np.dot(np.cross(v[1] - v[0], v[2] - v[0]), n) > 0 else [(0, 2, 1), (0, 3, 2)]; q = Surf(v, np.tile(n, (4, 1)), t, np.zeros((4, 2))); q.c[:] = (*c, rough); return q
    for i in range(len(Zs) - 1):
        a, b = rings[i], rings[i + 1]; cab = R[i][5] or R[i + 1][5]
        for k in range(7): glass = cab and (k in (2, 4) or (k == 3 and R[i][5] != R[i + 1][5])); wheel = k in (0, 6) and i in (1, 5); s = s + quad([a[k], a[k + 1], b[k + 1], b[k]], dark if glass or wheel else body * (0.7 if k in (0, 6) else 1.0), 0.07 if glass else 0.7 if wheel else 0.16)
    for r in (rings[0], rings[-1]): s = s + quad([r[0], r[7], r[6], r[1]], body * 0.7, 0.2) + quad([r[1], r[6], r[4], r[3]], body, 0.2)
    return {'Parts': s}


def parked(kind, color, lod):
    """Стоящая машина: дальний уровень модели трафика, всё в материале Parts."""
    if lod == 2 and (kind, 1) not in _far: parked(kind, color, 1)
    if lod == 2: return far_car(_far[kind, 1], color)
    if (kind, lod) not in _far:
        s = cars.TRAFFIC[kind]; b, m = car_build.build(s, 2 + lod, (620, 300)[lod]); w = build_cars.wheels_of(s, 2); car_build.fix_orientation(m); build_cars.shade([m], [w], 24); whole = Model('x')
        for p in (m, w):
            for k, q in p.parts[0].items(): whole.add(k, q)
        _far[kind, lod] = car_build.far_lod(whole, (1500, 460)[lod])
    out = Surf()
    for k, q in _far[kind, lod].parts[0].items():
        q = q.copy()
        if k == 'Paint': q.c[:, :3] = q.c[:, :1] * np.asarray(color); q.c[:, 3] = 0.16; q.uv[:] = (0, 0)
        elif k in ('Glass', 'GlassFar', 'Lens'): q.c[:] = (0.018, 0.022, 0.026, 0.06); q.uv[:] = (0, 0)
        elif k == 'Plate': q.c[:] = (0.6, 0.6, 0.6, 0.5); q.uv[:] = (0, 0)
        else: q.uv[:, 1] = 0
        out = out + q
    return {'Parts': out}


def place(d, p, yaw=0.0, scale=1.0):
    a = np.radians(yaw); R = np.array([[np.cos(a), 0, np.sin(a)], [0, 1, 0], [-np.sin(a), 0, np.cos(a)]]); out = {}
    for k, s in d.items(): q = s.copy(); q.p = q.p * scale @ R.T + np.asarray(p, float); q.n = q.n @ R.T; out[k] = q
    return out


def merge(a, b):
    for k, s in b.items(): a[k] = a[k] + s if k in a else s
    return a


def dressing(v):
    """Полусегмент обочины 75 м: фонари, деревья, машины, мебель. Варианты различаются породами, остановкой, щитом."""
    t0 = time.time(); m = Model(f'street_dress{v}'); r = np.random.default_rng(300 + v); H = HALF / 2; lods = [{}, {}, {}]; kinds = [('linden', 'maple'), ('birch', 'linden'), ('maple', 'maple'), ('birch', 'birch'), ('linden', 'linden'), ('maple', 'birch')][v]
    def put(f, p, yaw=0.0, far=True, scale=1.0):
        for l in (0, 1, 2):
            if l and not far: continue
            d = f(l) if callable(f) else f; merge(lods[l], place(d, p, yaw, scale))
    for z in (-H + 750, H - 750): put(lamp_post, (118, 14, z))                      # шаг 30 и 45 м - в среднем 37,5
    zs = np.arange(-H + 330, H - 100, 800 if v != 4 else 1100); stop = v == 1; bill = v == 4
    for i, z in enumerate(zs):
        if min(abs(z - (-H + 750)), abs(z - (H - 750))) < 150: z += 230
        if stop and -900 < z < 700: continue
        k = kinds[i % 2]; sd = 1000 * v + i; put(lambda l, k=k, sd=sd: {'Foliage': trees.tree(k, sd, l)}, (128 + r.uniform(-12, 12), 14, z + r.uniform(-60, 60)), r.uniform(0, 360))
    # машины в кармане: левый ряд смотрит по ходу движения
    z = -H + 300; names = list(cars.TRAFFIC)
    while z < H - 300:
        if not (stop and -1100 < z < 1100) and r.random() < 0.72: k = names[int(r.choice(len(names), p=[0.32, 0.34, 0.24, 0.10]))]; c = PAINTS[r.integers(0, len(PAINTS))]; put(lambda l, k=k, c=c: parked(k, c, l), (335 + r.uniform(-14, 14), 0, z), r.uniform(-1.5, 1.5) + (0 if r.random() < 0.9 else 180))
        z += r.uniform(600, 760)
    if stop: put(bus_stop(), (560, 14, 0)); put(bin_(), (520, 14, 330), far=False)
    if bill: put(lambda l: billboard_far('ad0' if v % 2 else 'ad1') if l == 2 else billboard('ad0' if v % 2 else 'ad1'), (640, 14, 600), 0)
    if v == 2: put(lambda l: billboard_far('ad2') if l == 2 else billboard('ad2'), (640, 14, -1200), 0); put(kiosk(), (840, 14, 900))
    if v == 5: put(lambda l: billboard_far('ad3') if l == 2 else billboard('ad3'), (640, 14, 300), 0)
    for i, z in enumerate(np.arange(-H + 500, H, 1250)):
        if stop and abs(z) < 500: continue
        put(bench(), (600, 14, z), far=False); put(bin_(), (600, 14, z + 130), far=False)
    if v in (0, 3): put(sign_post(['park']), (485, 14, -H + 500)); [put(bollard(), (480, 14, z), far=False) for z in np.arange(H - 1500, H - 200, 150)]
    if v in (2, 5): put(sign_post(['nostop']), (485, 14, 900))
    if v in (0, 2, 3): put(lambda l: {'Foliage': trees.hedge(1800, lod=l, seed=v)}, (520, 14, (-1) ** v * 900))
    for l in (0, 1, 2):
        for k, s in lods[l].items(): m.add(k, s, l)
    print(m.name, [m.tris(i) for i in (0, 1, 2)], round(time.time() - t0, 1), 'с', flush=True); return m


def road_detail(v):
    """Детали полотна: люки, решётки, знаки; варианты 1 - рамка с указателями, 2 - надземный переход."""
    m = Model(f'street_detail{v}'); r = np.random.default_rng(700 + v); g = Surf(); d = {}
    for i in range(4 + v % 2): g = g + lay((-525 + r.integers(0, 4) * 350 + r.uniform(-60, 60), 0, r.uniform(-HALF + 300, HALF - 300)), 33, f'manhole{r.integers(0, 3)}')
    for z in np.arange(-HALF + 1000, HALF, 2500): g = g + lay((R_BAR - 32, 0, z), 26, 'drain', square=True) + lay((L_BAR + 32, 0, z + 700), 26, 'drain', square=True)
    d['Signs'] = g
    if v == 0: merge(d, place(sign_post(['limit80']), (R_BAR + 90, 14, -3000)))
    if v == 3: merge(d, place(sign_post(['limit80', 'main']), (R_BAR + 90, 14, 1500)))
    if v == 1:
        s = Surf(); z = 2000.0; x0, x1 = L_BAR - 75, R_BAR + 75
        for x in (x0, x1): s = s + part(rb((30, 760, 30), 3, 1, (x, 380, z)), ZINC); s = s + part(rb((70, 40, 70), 3, 1, (x, 20, z)), CONC)
        for y in (620, 720):
            for dz in (-22, 22): s = s + part(rb((x1 - x0, 8, 8), 1, 1, ((x0 + x1) / 2, y, z + dz)), ZINC)
        for i, x in enumerate(np.linspace(x0 + 40, x1 - 40, 18)): s = s + tube([(x, 620, z - 22), (x + 48 * (1 if i % 2 else -1), 720, z - 22)], 2.2, 4, ZINC) + tube([(x, 620, z + 22), (x, 720, z + 22)], 2.0, 4, ZINC)
        q = board((-350, 670, z - 30), 520, 211, 'gantry0', -1, 6) + board((330, 670, z - 30), 520, 211, 'gantry2', -1, 6); q.c[:, 3] = 0.45; merge(d, {'Signs': q}); s = s + part(rb((526, 217, 4), 0.5, 1, (-350, 670, z - 29)), ZINC) + part(rb((526, 217, 4), 0.5, 1, (330, 670, z - 29)), ZINC); merge(d, {'Parts': s})
    if v == 2:
        s = Surf(); z = -1500.0; x0, x1 = L_BAR - 640, R_BAR + 640; w = x1 - x0; cx = (x0 + x1) / 2; s = s + part(rb((w, 46, 330), 4, 1, (cx, 585, z)), CONC) + part(rb((w, 14, 420), 3, 1, (cx, 905, z)), ((0.10, 0.13, 0.16), 0.4, 0.4)); gl = Surf()
        for x in (L_BAR - 130, R_BAR + 130): s = s + part(rb((70, 565, 200), 8, 1, (x, 282, z)), CONC)
        for x in np.linspace(x0 + 20, x1 - 20, 22):
            for sg in (-1, 1): s = s + part(rb((9, 292, 9), 1, 1, (x, 754, z + sg * 160)), ZINC)
        for sg in (-1, 1):
            s = s + part(rb((w, 8, 8), 1, 1, (cx, 716, z + sg * 160)), ZINC); q = Surf([[x0, 610, z + sg * 158], [x1, 610, z + sg * 158], [x1, 712, z + sg * 158], [x0, 712, z + sg * 158]], np.tile([0, 0, float(sg)], (4, 1)), [(0, 1, 2), (0, 2, 3)], np.zeros((4, 2))); gl = gl + q + q.flipped()
        for sg, x in ((-1, x0 + 60), (1, x1 - 60)):  # лестницы вдоль тротуара
            for i in range(36): s = s + part(_box((230, 16, 32), (x, 560 - i * 15.4, z + 190 + i * 30)), CONC)
            s = s + part(rb((230, 14, 330), 1, 1, (x, 596, z)), CONC)
        q = board((-60, 660, z - 172), 700, 90, 'stripe', -1, 6) if False else Surf(); n = board((75, 660, z - 172), 520, 80, 'street1', -1, 6); n.c[:, 3] = 0.4; merge(d, {'Parts': s, 'Glass': gl, 'Signs': n})
        for x in (L_BAR - 130, R_BAR + 130): q = board((x, 90, z - 101), 70, 170, 'stripe', -1, 2); q.c[:, 3] = 0.5; merge(d, {'Signs': q})
    for k, s in d.items(): m.add(k, s)
    return m


def skyline():
    """Силуэт далёкого центра: плоские башни в дымке, движется вместе с игроком."""
    m = Model('street_skyline'); r = np.random.default_rng(4); s = Surf()
    for row, (z, h0, h1, tone) in enumerate(((0, 2500, 9000, 0.0), (9000, 5000, 15000, 0.5), (20000, 8000, 24000, 1.0))):
        x = -70000.0
        while x < 70000:
            w = r.uniform(1600, 4600); c = np.exp(-(x / 26000) ** 2); h = r.uniform(h0, h1) * (0.35 + 0.9 * c)
            if abs(x) > 1400 or row > 0:
                q = Surf([[x, -200, z], [x + w, -200, z], [x + w, h, z], [x, h, z]], np.tile([0, 0, -1.0], (4, 1)), [(0, 2, 1), (0, 3, 2)], [(x / 380, 0), ((x + w) / 380, 0), ((x + w) / 380, h / 340), (x / 380, h / 340)]); q.c[:, 0] = tone; q.c[:, 1] = [0, 0, h / 24000, h / 24000]; q.c[:, 2] = r.random(); s = s + q
                if r.random() < 0.3: k = w * 0.4; q = Surf([[x + k / 2, h, z + 5], [x + k * 1.5, h, z + 5], [x + k * 1.5, h * 1.16, z + 5], [x + k / 2, h * 1.16, z + 5]], np.tile([0, 0, -1.0], (4, 1)), [(0, 2, 1), (0, 3, 2)], [(0, 0), (k / 380, 0), (k / 380, h * 0.16 / 340), (0, h * 0.16 / 340)]); q.c[:, 0] = tone; q.c[:, 1] = h / 24000; q.c[:, 2] = r.random(); s = s + q
            x += w + r.uniform(-300, 1800)
    m.add('Skyline', s); return m


def job(a):
    SIGNS.update(json.load(open(os.path.join(OUT, 'signs.json')))); m = globals()[a[0]](*a[1:]); m.write_glb(os.path.join(OUT, m.name + '.glb')); lo, hi = m.bounds(); n = len(m.parts)
    if a[0] != 'dressing': print(m.name, [round(float(v), 1) for v in hi - lo], [m.tris(i) for i in range(n)], flush=True)
    return dict(Source=f'build/{m.name}.glb', Asset=f'Game/Street/{m.name}', Kind='model', Bounds=[round(float(v), 2) for v in hi - lo], Lods=n, LodSizes=[1.0, 1.2, 0.42][:n])


if __name__ == '__main__':
    J = [('dressing', v) for v in range(6)] + [('road', v) for v in range(3)] + [('road_detail', v) for v in range(4)] + [('side',), ('guard_right',), ('guard_left',), ('skyline',)]
    if len(sys.argv) > 1: J = [j for j in J if j[0] in sys.argv[1:]]
    with ProcessPoolExecutor(4) as ex: res = list(ex.map(job, J))
    man = os.path.join(OUT, '..', 'manifest.json'); data = json.load(open(man)); names = {e['Asset'] for e in res}; data = [x for x in data if x['Asset'] not in names] + res; open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n')
