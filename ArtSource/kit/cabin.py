"""Салон героя: панель, приборы, руль, дефлекторы, экран, консоль, сиденья, двери, стойки и потолок из внутренней стороны кузова.

Руль слева, водитель на x = -37. Материалы: Cabin (UV - развёртка под зернистость кожи, цвет и шероховатость в вершинах),
Parts (как у кузова), Cluster / Screen (экраны), Mirror (зеркало).
"""
import numpy as np
from shapely.geometry import Polygon, box
import geo
from geo import Surf, Model
from car_build import part, CHROME, GLOSS, TRIM, FRONT, SIDE, X, Y, Z

DRIVER_X = -37.0; EYE = (-37.0, 113.0, -10.0); WHEEL_C = np.array([-37.0, 81.5, 33.0]); WHEEL_TILT = 24.0
CLUSTER_C = np.array([-37.0, 94.6, 58.5]); CLUSTER_W, CLUSTER_H = 33.0, 14.0; CLUSTER_TILT = 20.0
SOFT = ((0.082, 0.082, 0.088), 0.66); SOFT2 = ((0.21, 0.155, 0.112), 0.6); HEAD = ((0.46, 0.44, 0.41), 0.9); SEAT = ((0.17, 0.122, 0.088), 0.55); STITCH = ((0.42, 0.09, 0.05), 0.6)


def rot_x(deg):
    a = np.radians(deg); return np.array([[1, 0, 0], [0, np.cos(a), np.sin(a)], [0, -np.sin(a), np.cos(a)]])


def boxuv(s, k=1 / 24.0):
    """Кубическая развёртка: 24 см на повтор текстуры."""
    s = s.copy(); a = np.abs(s.n).argmax(1); s.uv = np.where((a == 0)[:, None], s.p[:, [2, 1]], np.where((a == 1)[:, None], s.p[:, [0, 2]], s.p[:, [0, 1]])) * k; return s


def soft(s, m): return boxuv(s).painted(m[0], m[1])


def reveal(s, depth):
    """Двусторонняя лента от края панели внутрь до обивки."""
    f = geo.flange(s, s.boundary(), 'n', depth); return f + f.flipped()


def shell_inside(b, level):
    """Обивка: внутренняя сторона кузова, поэтому проёмы окон совпадают точно."""
    out = Surf(); src = b.half.parts[0]
    for name in ('Paint', 'Parts'):
        s = src[name] if name in src else Surf(); seam = src['Paint'].select(src['Paint'].c[src['Paint'].t[:, 0], 3] < 0.5)  # канавки между панелями
        s = s.select(s.c[s.t[:, 0], 3] > 0.5) if name == 'Paint' else s + seam.painted((0, 0, 0))
        c = s.p[s.t].mean(1); n = s.n[s.t].mean(1); keep = (c[:, 2] > -178) & (c[:, 2] < 112) & (c[:, 1] > 87) & (c[:, 1] < 146) & (n[:, 1] > -0.4) & (c[:, 0] < 97)
        if name == 'Parts': keep &= (s.c[s.t[:, 0], 1] < 0.02) & (c[:, 1] > 96)
        # ниже ветрового стекла и на крышке багажника обивки нет
        roof = b.form.c['deck'](c[:, 2]); keep &= (c[:, 1] > roof + 1.2) | (n[:, 0] > 0.6)
        s = s.select(keep); out = out + s.offset(-2.6 if name == 'Paint' else -2.2).flipped()
        # откосы: между кузовом и обивкой по краям проёмов не должно быть щели на улицу
        if name == 'Paint' and len(s.t): out = out + reveal(s, 2.6)
    out.c[:] = 1
    return out


def dash(level):
    """Верх панели, накладка, нижняя часть - вытянутые поперёк профили со скруглением к дверям."""
    hw = 70.0; m = Model('d'); r = 3 if level == 0 else 1
    def sweep(pts, x0, x1, ends=0.0, n=13, fillet=1.6):
        pf = np.asarray(geo.poly(pts, fillet, seg=r).exterior.coords)[:-1]; xs = np.linspace(x0, x1, n if level == 0 else 4); g = []
        for x in xs:
            t = abs(x) / hw; q = pf.copy(); q[:, 0] += ends * t ** 3; g.append(np.c_[np.full(len(q), x), q[:, 1], q[:, 0]])
        s = Surf()
        for a, c in zip(g[:-1], g[1:]): s = s + geo.strip(a, c)
        cen = np.asarray(pts).mean(0); out = s.p[:, [2, 1]] - cen
        s = s if np.einsum('ij,ij->i', s.n[:, [2, 1]], out).mean() > 0 else s.flipped(); return s.recompute_normals(42)
    m.add('Cabin', soft(sweep([(99, 88), (99, 91.5), (84, 95.5), (64, 96.0), (57.5, 92.5), (57, 88.5), (66, 84), (90, 82)], -hw, hw, -10), SOFT))
    m.add('Cabin', soft(sweep([(58.0, 88.6), (57.0, 87.5), (57.5, 78.5), (60, 77.5), (70, 78), (70, 88)], -hw, hw, -9), SOFT2))
    m.add('Cabin', soft(sweep([(60, 78), (57, 75), (62, 58), (74, 48), (92, 48), (92, 78)], -hw, hw, -8), SOFT))
    m.add('Parts', part(sweep([(56.7, 78.6), (56.3, 78.2), (56.5, 77.4), (59, 77.2), (59, 78.6)], -hw + 1, hw - 1, -9, fillet=0.2), CHROME))
    return m


def vent(c, w, h, tilt=8):
    m = Model('v'); R = rot_x(-tilt); hole = geo.poly(geo.rounded_rect(-w / 2, -h / 2, w / 2, h / 2, 1.4).exterior.coords[:-1]) if False else geo.rounded_rect(-w / 2, -h / 2, w / 2, h / 2, 1.4)
    frame = geo.rounded_rect(-w / 2 - 0.6, -h / 2 - 0.6, w / 2 + 0.6, h / 2 + 0.6, 1.8).difference(hole)
    B = (R @ -X, R @ Y); W = R @ -Z
    fr = geo.extrude(frame, (X, Y), 1.0, (0, 0, 0), 30).transformed(np.stack([B[0], B[1], W], 1), c); m.add('Parts', part(fr, CHROME))
    back = geo.extrude(hole, (X, Y), 0.2, (0, 0, -1.6), 30, caps=(True, True)).transformed(np.stack([B[0], B[1], W], 1), c); m.add('Parts', part(back, TRIM))
    for i in range(4):
        y = -h / 2 + h * (i + 0.5) / 4; sl = geo.rbox((w - 0.5, 0.35, 1.8), 0.1, 1).transformed(rot_x(18), (0, y, -0.8)).transformed(np.stack([B[0], B[1], W], 1), c); m.add('Parts', part(sl, GLOSS))
    kn = geo.rbox((1.2, 2.2, 1.0), 0.3, 1, (0, 0, 0.3)).transformed(np.stack([B[0], B[1], W], 1), c); m.add('Parts', part(kn, CHROME))
    return m


def seat(x, z, level, rear=False):
    r = 3 if level == 0 else 1; m = Model('s'); fy = 27.0
    def cushion(size, rad, R, c, col): m.add('Cabin', soft(geo.rbox(size, rad, r).transformed(R, c), col))
    if rear:
        cushion((64, 15, 52), 6, rot_x(4), (x, fy + 18, z), SEAT); cushion((62, 58, 14), 6, rot_x(20), (x, fy + 46, z - 30), SEAT); cushion((26, 14, 9), 4, rot_x(16), (x, fy + 76, z - 42), SEAT); return m
    cushion((34, 13, 50), 5.5, rot_x(5), (x, fy + 21, z), SEAT)
    for sg in (-1, 1): cushion((12, 17, 48), 5.5, rot_x(5), (x + sg * 21, fy + 22, z), SOFT2)
    B = rot_x(16); o = np.array([x, fy + 24, z - 25]); cushion((32, 58, 12), 5.5, B, o + B @ [0, 30, 0], SEAT)
    for sg in (-1, 1): cushion((12, 50, 18), 5.5, B, o + B @ [sg * 20, 26, 3], SOFT2)
    cushion((27, 17, 10), 4.5, B, o + B @ [0, 66, 2], SEAT)
    for sg in (-1, 1): m.add('Parts', part(geo.tube([o + B @ [sg * 6, 56, 0], o + B @ [sg * 6, 64, 0]], 0.6, 6), CHROME))
    m.add('Parts', part(geo.rbox((44, 10, 46), 2, 1, (x, fy + 8, z)), TRIM)); return m


def plane(c, U, V, w, h):
    """Прямоугольник лицом к водителю (против U x V): U - вправо, V - вверх для сидящего за рулём."""
    U, V = np.asarray(U, float), np.asarray(V, float); W = -np.cross(U, V); q = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    return Surf([np.asarray(c) + U * a + V * b for a, b in q], np.tile(W, (4, 1)), [[0, 2, 1], [0, 3, 2]], [(0, 1), (1, 1), (1, 0), (0, 0)])


def cluster_frame():
    """Оси плоскости приборов при взгляде водителя: вправо, вверх, к водителю."""
    R = rot_x(-CLUSTER_TILT); return R @ X, R @ Y, R @ -Z


def cabin(b, level=0):
    m = Model('cabin')
    ins = shell_inside(b, level); c = ins.p[:, 1]; ins = boxuv(ins); up = c > 97
    ins.c[:, :3] = np.where(up[:, None], HEAD[0], SOFT[0]); ins.c[:, 3] = 0.88
    m.add('Cabin', ins); m.add('Cabin', ins.mirrored())
    def take(o):
        for k, s in o.parts[0].items(): m.add(k, s)
    take(dash(level))
    m.add('Cabin', soft(geo.rbox((150, 3, 262), 1, 1, (0, 25, -34)), ((0.02, 0.02, 0.021), 0.95)))
    for sg in (-1, 1):  # двери
        m.add('Cabin', soft(geo.rbox((5, 58, 224), 2, 1, (sg * 77.0, 60, -34)), SOFT)); m.add('Cabin', soft(geo.rbox((7, 7, 74), 3, 2, (sg * 73.5, 72, 2)), SOFT2)); m.add('Cabin', soft(geo.rbox((4, 5, 196), 2, 2, (sg * 73.5, 90.5, -34)), SOFT2))
        m.add('Parts', part(geo.rbox((1.2, 1.6, 15), 0.5, 1, (sg * 75.4, 84, 24)), CHROME))
    take(seat(-37, -8, level)); take(seat(37, -8, level)); take(seat(-33, -92, level, True)); take(seat(33, -92, level, True))
    m.add('Cabin', soft(geo.rbox((112, 4, 30), 1.5, 1, (0, 95.5, -138)), SOFT))
    m.add('Cabin', soft(geo.rbox((150, 52, 3), 1, 1, (0, 52, 86)), SOFT)); m.add('Cabin', soft(geo.rbox((150, 3, 22), 1, 1, (0, 77, 94)), SOFT)); m.add('Cabin', soft(geo.rbox((150, 14, 3), 1, 1, (0, 83, 103)), SOFT))
    m.add('Cabin', soft(geo.rbox((20, 26, 96), 4, 2, (0, 43, 12)), SOFT)); m.add('Cabin', soft(geo.rbox((17, 9, 34), 3.5, 2, (0, 60, -28)), SOFT2)); m.add('Parts', part(geo.rbox((14, 1.0, 34), 0.4, 1, (0, 56.2, 14)), GLOSS))
    if level == 0:
        U, V, W = cluster_frame(); hood = []
        # козырёк приборов
        arc = [(-19, -6.5), (-18.4, 5.0), (-14.5, 9.6), (0, 10.8), (14.5, 9.6), (18.4, 5.0), (19, -6.5)]; outer = geo.poly(arc + [(19, -9), (-19, -9)], 3); inner = geo.poly([(-17, -7), (-16.6, 4.4), (-13.4, 7.9), (0, 8.8), (13.4, 7.9), (16.6, 4.4), (17, -7)], 2.5)
        M = np.stack([U, V, W], 1); hd = geo.extrude(outer.difference(inner), (X, Y), 11, (0, 0, -2.0), 35).transformed(M, CLUSTER_C); m.add('Cabin', soft(hd, SOFT))
        m.add('Cabin', soft(geo.extrude(outer, (X, Y), 8, (0, 0, -8.6), 35).transformed(M, CLUSTER_C), SOFT)); m.add('Cluster', plane(CLUSTER_C, U, V, CLUSTER_W, CLUSTER_H))
        # экран мультимедиа повёрнут к водителю
        a = np.radians(8); RY = np.array([[np.cos(a), 0, -np.sin(a)], [0, 1, 0], [np.sin(a), 0, np.cos(a)]]); T = RY @ rot_x(-10); sc = np.array([1.0, 99.0, 54.5])
        m.add('Parts', part(geo.rbox((28, 16.4, 1.2), 0.5, 2).transformed(T, sc), GLOSS)); m.add('Screen', plane(sc + T @ [0, 0, -0.65], T @ X, T @ Y, 26.6, 14.96))
        for x, w in ((-62, 12), (-11, 10), (11, 10), (62, 12)): take(vent(np.array([x, 83.3, 56.6 - 9 * (abs(x) / 74) ** 3]), w, 6.2))
        # клавиши климата и селектор
        for i in range(7): m.add('Parts', part(geo.rbox((2.6, 1.7, 0.8), 0.3, 1, (-10.5 + i * 3.5, 73.2, 57.2)), GLOSS))
        for sg in (-1, 1): m.add('Parts', part(geo.revolve([(0, 1.9), (1.7, 1.9), (2.0, 1.5), (2.1, 0)], 20, 'z', smooth=30).transformed(np.diag([1, 1, -1.0]), (sg * 15.5, 73.2, 57.2)), CHROME))
        m.add('Parts', part(geo.tube([(0, 56, 20), (0, 62, 19), (0, 66, 17.5)], [1.0, 0.9, 1.4], 10), CHROME)); m.add('Cabin', soft(geo.rbox((4.4, 7, 6), 2, 3, (0, 68.5, 16.8)), SOFT2))
        # прострочка по кромке панели
        xs = np.linspace(-64, 64, 24); m.add('Parts', part(geo.tube([(x, 91.4, 57.2 - 10 * (abs(x) / 74) ** 3) for x in xs], 0.16, 4, caps=False), (STITCH[0], STITCH[1], 0.0)))
        # подрулевые рычаги, кожух колонки
        R = rot_x(-WHEEL_TILT); wM = np.stack([R @ X, R @ Y, R @ -Z], 1)
        m.add('Cabin', soft(geo.rbox((9, 9, 24), 3, 2).transformed(R, WHEEL_C + R @ [0, -1, 15]), SOFT))
        for sg in (-1, 1): m.add('Parts', part(geo.tube([WHEEL_C + R @ [sg * 3, 0.5, 7], WHEEL_C + R @ [sg * 13, 2.0, 6.2], WHEEL_C + R @ [sg * 17, 2.6, 6.0]], [0.7, 0.8, 1.0], 8), TRIM))
        # салонное зеркало и козырьки
        t = rot_x(6); m.add('Parts', part(geo.rbox((25, 6.6, 2.4), 1.1, 2).transformed(t, (0, 126.0, 44)), TRIM)); m.add('Mirror', plane(np.array([0, 126.0, 42.75]), t @ X, t @ Y, 23.4, 5.4)); m.add('Parts', part(geo.tube([(0, 127, 45), (0, 131, 47)], 0.8, 6), TRIM))
        for sg in (-1, 1): m.add('Cabin', soft(geo.rbox((40, 1.8, 16), 0.8, 2).transformed(rot_x(-16), (sg * 36, 131.0, 34)), HEAD))
        for k, x in enumerate((-46, -36, -26)): m.add('Parts', part(geo.rbox((6.5, 10 if k else 8, 1.2), 0.4, 1).transformed(rot_x(28), (x, 38, 74)), CHROME))
    return m


def steering_wheel():
    """Начало координат - центр обода, ось вращения Z (к водителю -Z)."""
    m = Model('steering'); a = np.linspace(0, 2 * np.pi, 49)[:-1]; R = 18.2; y = R * np.sin(a); y = np.where(y < -15.2, -15.2 + (y + 15.2) * 0.25, y)
    m.add('Cabin', soft(geo.tube(np.c_[R * np.cos(a), y, 0 * a], 1.55, 12, closed=True), SOFT))
    for sg in (-1, 1):
        sp = geo.poly([(sg * 5, 2.6), (sg * 17.2, 3.4), (sg * 17.2, -1.2), (sg * 5, -3.4)], 0.8); m.add('Cabin', soft(geo.extrude(sp, (X, Y), 2.2, (0, 0, 2.4), 30), SOFT)); m.add('Parts', part(geo.rbox((6.6, 3.4, 0.8), 0.4, 2, (sg * 10.6, 0.5, 0.0)), GLOSS))
        for i in range(2): m.add('Parts', part(geo.rbox((2.2, 1.0, 0.5), 0.2, 1, (sg * (9.2 + 2.8 * i), 0.6, -0.5)), CHROME))
    sp = geo.poly([(-3.4, -4), (3.4, -4), (2.6, -15.6), (-2.6, -15.6)], 0.6); m.add('Parts', part(geo.extrude(sp, (X, Y), 1.8, (0, 0, 2.2), 30), CHROME))
    m.add('Cabin', soft(geo.rbox((13.5, 11.5, 5.5), 2.6, 3, (0, -0.4, 1.2)), SOFT2))
    e = geo.extrude(Polygon([(-2.2, 0.9), (0, -1.4), (2.2, 0.9), (1.1, 0.9), (0, -0.25), (-1.1, 0.9)]), (X, Y), 0.5, (0, 0, -1.75), 20); m.add('Parts', part(e, CHROME)); return m


def needle(length=5.0):
    """Стрелка: ось вращения в начале координат, при нулевом повороте смотрит вверх (+Y), лицом к -Z."""
    m = Model('needle'); q = np.array([(-0.17, -1.0), (0.17, -1.0), (0.07, length), (-0.07, length)]); s = Surf(np.c_[q, np.full(4, -0.35)], np.tile([0, 0, -1.0], (4, 1)), [[0, 1, 2], [0, 2, 3]])
    m.add('Parts', part(s, ((0.9, 0.09, 0.03), 0.6, 0.0), 'tail')); m.add('Parts', part(geo.revolve([(0, 0.55), (0.75, 0.5), (0.85, 0.2), (0.85, 0)], 16, 'z', smooth=30).transformed(np.diag([1, 1, -1.0])), TRIM)); return m
