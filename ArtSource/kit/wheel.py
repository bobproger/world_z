"""Колесо: шина с канавками протектора, литой диск со спицами, тормозной диск и суппорт. Ось колеса - X, лицевая сторона +X."""
import numpy as np
from shapely.geometry import Point, Polygon
from shapely import affinity
from shapely.ops import unary_union
import geo
from geo import Surf

ALLOY = ((0.62, 0.63, 0.65), 0.28, (1.0, 0.0)); ALLOY_DARK = ((0.10, 0.105, 0.115), 0.35, (0.9, 0.0)); STEEL = ((0.42, 0.41, 0.40), 0.38, (1.0, 0.0))
RUBBER = ((0.028, 0.028, 0.030), 0.82, (0.0, 0.0)); CALIPER = ((0.24, 0.014, 0.012), 0.35, (0.0, 0.0)); BLACK = ((0.02, 0.02, 0.022), 0.75, (0.0, 0.0))


def mat(surf, m): return surf.painted(m[0], m[1], m[2])


def tyre(radius, width, rim, seg=48, grooves=True):
    """Профиль: плечи, боковина с выпуклостью, четыре окружные канавки. UV: u по окружности, v поперёк профиля."""
    w = width / 2
    pts = [(rim - 0.2, -w * 0.80), (rim + 0.9, -w * 0.90), (rim + 1.4, -w * 0.955), ((rim + radius) / 2 + 0.6, -w * 1.0), (radius - 2.6, -w * 0.965), (radius - 1.0, -w * 0.86), (radius - 0.35, -w * 0.76)]
    if grooves:
        for c in (-0.52, -0.18, 0.18, 0.52):
            pts += [(radius - 0.12 * abs(c) / 0.52, w * c - 0.62), (radius - 0.85, w * c - 0.42), (radius - 0.85, w * c + 0.42), (radius - 0.12 * abs(c) / 0.52, w * c + 0.62)]
    else:
        pts += [(radius, -w * 0.4), (radius, w * 0.4)]
    pts += [(r, -x) for r, x in pts[:7][::-1]]
    s = geo.revolve(pts, seg, 'x', smooth=32)
    a = np.arctan2(s.p[:, 2], s.p[:, 1]) / (2 * np.pi) + 0.5; prof = np.array(pts); dist = np.r_[0, np.cumsum(np.linalg.norm(np.diff(prof, axis=0), axis=1))]
    r = np.hypot(s.p[:, 1], s.p[:, 2]); key = np.abs(prof[None, :, 0] - r[:, None]) + np.abs(prof[None, :, 1] - s.p[:, :1]); s.uv = np.stack([a, dist[key.argmin(1)] / dist[-1]], 1)
    return s


def _dish(r, rim, dish): return -dish * np.cos(np.clip(r / rim, 0, 1) * np.pi / 2) ** 1.5


def _plate(poly, rim, dish, top, depth, bevel, step=3.0):
    """Фигура в плоскости колеса, изогнутая по профилю _dish, с фаской и боковинами. Плоскость (y, z), высота по x."""
    s = Surf(); poly = poly.segmentize(step)
    for g in geo._polygons(poly):
        inner = g.buffer(-bevel, join_style=2, mitre_limit=2.0)
        for q in geo._polygons(inner):
            q = q.segmentize(step); xy, t = geo._triangulate(q); c = geo._c2(xy[t[:, 1]] - xy[t[:, 0]], xy[t[:, 2]] - xy[t[:, 0]]); t = np.where((c < 0)[:, None], t[:, ::-1], t)
            h = top + _dish(np.hypot(*xy.T), rim, dish); s = s + Surf(np.c_[h, xy], np.tile([1.0, 0, 0], (len(xy), 1)), t).recompute_normals(35)
        rings = [np.asarray(g.exterior.coords)[:-1]] + [np.asarray(r.coords)[:-1] for r in g.interiors]
        for i, r in enumerate(rings):
            e = np.roll(r, -1, 0) - np.roll(r, 1, 0); e /= np.maximum(np.linalg.norm(e, axis=1, keepdims=True), 1e-9)
            nrm = np.c_[e[:, 1], -e[:, 0]]; area = 0.5 * np.sum(r[:, 0] * np.roll(r[:, 1], -1) - np.roll(r[:, 0], -1) * r[:, 1])
            if area < 0: nrm = -nrm
            if i: nrm = -nrm   # у отверстия «внутрь металла» - наружу от контура
            a = r - nrm * bevel; h0 = top + _dish(np.hypot(*a.T), rim, dish); h1 = top - bevel * 0.8 + _dish(np.hypot(*r.T), rim, dish)
            if (area < 0) != bool(i): a, r, h0, h1 = a[::-1], r[::-1], h0[::-1], h1[::-1]
            s = s + geo.strip(np.c_[h1, r], np.c_[h0, a]).recompute_normals(40) + geo.strip(np.c_[h1 - depth, r], np.c_[h1, r]).recompute_normals(40)
    # нормали лицом наружу: у полос направление могло перевернуться
    return s


def spokes(rim, hub, n, w0, w1, split=0.0, twist=0.0):
    out = []
    for k in range(n):
        a = 2 * np.pi * k / n
        if split:
            for sg in (-1, 1):
                out.append(affinity.rotate(Polygon([(hub * 0.6, sg * w0 * 0.1), (hub * 0.6, sg * w0), (rim, sg * (split + w1)), (rim, sg * (split - w1))]), np.degrees(a), origin=(0, 0)))
            out.append(affinity.rotate(Polygon([(0, -w0), (hub * 1.45, -w0 * 1.25), (hub * 1.45, w0 * 1.25), (0, w0)]), np.degrees(a), origin=(0, 0)))
        else:
            out.append(affinity.rotate(Polygon([(0, -w0), (rim, -w1 + twist), (rim, w1 + twist), (0, w0)]), np.degrees(a), origin=(0, 0)))
    return unary_union(out + [Point(0, 0).buffer(hub, 12)])


def wheel(radius=32, width=23.5, rim=23.5, level=0, style='split'):
    """Возвращает (шина, металл и тормоза). level 0 - герой, 1 - трафик вблизи, 2 - трафик вдали."""
    seg = (56, 24, 12)[level]; w = width / 2
    t = tyre(radius, width, rim, seg, grooves=level == 0)
    if level == 2:
        disc = geo.revolve([(0, w * 0.70), (rim * 0.35, w * 0.55), (rim, w * 0.82)], seg, 'x')
        return t.painted(*(RUBBER if level else RUBBER[:2])), mat(disc, ((0.30, 0.305, 0.315), 0.4, (0.8, 0.0)))
    m = Surf(); outer = w * 0.86
    # обод: наружная закраина, полка, внутренняя бочка
    lip = [(rim + 0.35, outer - 1.1), (rim + 0.55, outer - 0.2), (rim + 0.2, outer), (rim - 0.6, outer - 0.15), (rim - 1.1, outer - 1.2), (rim - 1.7, outer - 3.5), (rim - 2.1, outer - 8), (rim - 1.9, -w * 0.8)]
    m = m + mat(geo.revolve(lip, seg, 'x', smooth=38), ALLOY if level == 0 else ALLOY_DARK)
    if style == 'split':
        shape = spokes(rim - 1.2, 6.2, 5, 3.0, 1.35, split=4.6)
    elif style == 'multi':
        shape = spokes(rim - 1.2, 6.0, 10, 1.5, 1.25)
    else:
        shape = spokes(rim - 1.2, 7.0, 7, 3.4, 2.4)
    if level == 0:
        for k in range(5):
            shape = shape.difference(Point(4.1 * np.cos(2 * np.pi * (k + 0.5) / 5), 4.1 * np.sin(2 * np.pi * (k + 0.5) / 5)).buffer(0.75, 3))
        shape = shape.buffer(0.7, quad_segs=2).buffer(-1.4, quad_segs=2).buffer(0.7, quad_segs=2)
    m = m + mat(_plate(shape.simplify((0.05, 0.4)[level]), rim, (3.6, 3.0)[level], outer - 0.9, (2.6, 1.6)[level], (0.45, 0.3)[level], (3.2, 9.0)[level]), ALLOY)
    if level == 0:
        cap = geo.revolve([(0, outer - 3.0), (1.6, outer - 3.05), (2.4, outer - 3.3), (2.7, outer - 4.3)], 20, 'x', smooth=50); m = m + mat(cap, ALLOY_DARK)
        for k in range(5):
            a = 2 * np.pi * (k + 0.5) / 5; b = geo.revolve([(0, 0.9), (0.55, 0.9), (0.62, 0.2), (0.62, -0.5)], 6, 'x', smooth=20).moved((outer - 4.9, 4.1 * np.cos(a), 4.1 * np.sin(a))); m = m + mat(b, STEEL)
    disc_x = outer - 8.6
    prof = [(5.5, disc_x), (8.0, disc_x), (8.2, disc_x - 1.6), (17.4, disc_x - 1.6), (17.6, disc_x - 2.9), (6.0, disc_x - 2.9)]
    m = m + mat(geo.revolve(prof if level == 0 else prof[2:5], seg, 'x', smooth=25), STEEL)
    return t.painted(*(RUBBER if level else RUBBER[:2])), m


def caliper(radius_disc=17.5, x=0.0):
    """Суппорт стоит неподвижно относительно кузова, поэтому отдельная деталь."""
    a = np.radians(np.linspace(62, 118, 7)); o = np.c_[np.cos(a) * 19.4, np.sin(a) * 19.4]; i = np.c_[np.cos(a) * 12.4, np.sin(a) * 12.4][::-1]
    p = Polygon(np.r_[o, i]).buffer(-0.8).buffer(0.8, quad_segs=2)
    return mat(geo.extrude(affinity.rotate(p, 90, origin=(0, 0)), ((0, 1, 0), (0, 0, 1)), 6.0, (x, 0, 0), 30), CALIPER)
