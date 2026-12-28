"""Геометрическое ядро ассетов: Catmull-Clark с острыми рёбрами, резка поверхности проекциями контуров, фланцы, экспорт GLB.

Система координат игры: сантиметры, X вправо, Y вверх, Z вперёд. Лицевые стороны - по нормали; обход треугольников
выставляется при экспорте.
"""
from __future__ import annotations
import json, struct
import numpy as np
import shapely


def _c2(a, b): return a[..., 0] * b[..., 1] - a[..., 1] * b[..., 0]


from shapely.geometry import Polygon, MultiPolygon, LineString
from shapely import affinity
import mapbox_earcut


# ------------------------------------------------------------ subdivision

def catmull_clark(v, q, crease=None, levels=2):
    """v: (n,3), q: (m,4), crease: {(a,b): острота}. Острота убывает на 1 за уровень (полуострые рёбра Пиксар)."""
    v = np.asarray(v, float); q = np.asarray(q, int)
    crease = {tuple(sorted(k)): float(s) for k, s in (crease or {}).items()}
    tags = np.arange(len(q))
    for _ in range(levels):
        n = len(v)
        e = np.concatenate([q[:, [0, 1]], q[:, [1, 2]], q[:, [2, 3]], q[:, [3, 0]]])
        e.sort(axis=1)
        ue, inv = np.unique(e, axis=0, return_inverse=True)
        inv = inv.reshape(-1)
        m, ne = len(q), len(ue)
        f = v[q].mean(1)
        cnt = np.bincount(inv, minlength=ne)
        fsum = np.zeros((ne, 3)); np.add.at(fsum, inv, np.tile(f, (4, 1)))
        mid = v[ue].mean(1)
        sharp = np.array([crease.get((a, b), 0.0) for a, b in ue])
        sharp[cnt == 1] = 1e9
        smooth = (mid * 2 + fsum) / 4
        w = np.clip(sharp, 0, 1)[:, None]
        ep = np.where(cnt[:, None] == 2, smooth, mid) * (1 - w) + mid * w
        # вершины
        val = np.bincount(ue.reshape(-1), minlength=n).astype(float)
        nf = np.bincount(q.reshape(-1), minlength=n).astype(float)
        fa = np.zeros((n, 3)); np.add.at(fa, q.reshape(-1), np.repeat(f, 4, axis=0)); fa /= np.maximum(nf, 1)[:, None]
        ea = np.zeros((n, 3)); np.add.at(ea, ue.reshape(-1), np.repeat(mid, 2, axis=0)); ea /= np.maximum(val, 1)[:, None]
        vs = (fa + 2 * ea + (val[:, None] - 3) * v) / np.maximum(val, 1)[:, None]
        sc = np.zeros(n); cs = np.zeros((n, 3)); ss = np.zeros(n)
        idx = np.nonzero(sharp > 0)[0]
        for k in (0, 1):
            np.add.at(sc, ue[idx, k], 1); np.add.at(cs, ue[idx, k], v[ue[idx, 1 - k]]); np.add.at(ss, ue[idx, k], np.minimum(sharp[idx], 1e6))
        vc = np.where((sc == 2)[:, None], (cs + 6 * v) / 8, v)
        vw = np.clip(np.where(sc > 0, ss / np.maximum(sc, 1), 0), 0, 1)[:, None] * (sc >= 2)[:, None]
        vn = vs * (1 - vw) + vc * vw
        eid = inv.reshape(4, m).T + n + m
        fid = np.arange(m) + n
        nv = np.concatenate([vn, f, ep])
        q = np.stack([np.stack([q[:, k], eid[:, k], fid, eid[:, k - 1]], 1) for k in range(4)], 1).reshape(-1, 4)
        tags = np.repeat(tags, 4)
        nc = {}
        for i in idx:
            s = sharp[i] - 1
            if s > 0 and sharp[i] < 1e8:
                x = i + n + m
                nc[tuple(sorted((int(ue[i, 0]), int(x))))] = s; nc[tuple(sorted((int(ue[i, 1]), int(x))))] = s
        crease = nc
        v = nv
    return v, q, tags


def vertex_normals(v, faces, angle_groups=None):
    """Нормали вершин, взвешенные площадью (weighted normals)."""
    f = np.asarray(faces)
    n = np.zeros_like(v)
    if f.shape[1] == 4:
        g = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, 3]] - v[f[:, 1]])
    else:
        g = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    for k in range(f.shape[1]):
        np.add.at(n, f[:, k], g)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


# ------------------------------------------------------------ поверхность

class Surf:
    """Треугольная поверхность с нормалями и материалом. Вершины могут дублироваться на острых рёбрах."""

    def __init__(self, p=None, n=None, t=None, uv=None, c=None):
        self.p = np.zeros((0, 3)) if p is None else np.asarray(p, float)
        self.n = np.zeros((0, 3)) if n is None else np.asarray(n, float)
        self.t = np.zeros((0, 3), int) if t is None else np.asarray(t, int)
        self.uv = np.zeros((len(self.p), 2)) if uv is None else np.asarray(uv, float)
        self.c = np.ones((len(self.p), 4)) if c is None else np.asarray(c, float)

    @staticmethod
    def from_quads(v, q, normals=None):
        n = vertex_normals(v, q) if normals is None else normals
        # короткая диагональ - меньше изломов бликов
        d1 = np.linalg.norm(v[q[:, 0]] - v[q[:, 2]], axis=1); d2 = np.linalg.norm(v[q[:, 1]] - v[q[:, 3]], axis=1)
        a = np.where((d1 <= d2)[:, None], q[:, [0, 1, 2]], q[:, [0, 1, 3]]); b = np.where((d1 <= d2)[:, None], q[:, [0, 2, 3]], q[:, [1, 2, 3]])
        return Surf(v, n, np.concatenate([a, b]))

    def copy(self): return Surf(self.p.copy(), self.n.copy(), self.t.copy(), self.uv.copy(), self.c.copy())

    def compact(self):
        used, inv = np.unique(self.t.reshape(-1), return_inverse=True)
        return Surf(self.p[used], self.n[used], inv.reshape(-1, 3), self.uv[used], self.c[used])

    def select(self, mask): return Surf(self.p, self.n, self.t[mask], self.uv, self.c).compact()

    def weld(self, eps=1e-4, neps=0.02):
        """Сливает совпадающие вершины с близкими нормалями."""
        if not len(self.p): return self
        key = np.round(np.concatenate([self.p / eps, self.n / neps, self.uv / 1e-5, self.c * 255], 1)).astype(np.int64)
        _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
        t = inv.reshape(-1)[self.t]
        t = t[(t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])]
        return Surf(self.p[first], self.n[first], t, self.uv[first], self.c[first])

    def __add__(self, o):
        if not len(o.t): return self
        if not len(self.t): return o
        return Surf(np.concatenate([self.p, o.p]), np.concatenate([self.n, o.n]), np.concatenate([self.t, o.t + len(self.p)]), np.concatenate([self.uv, o.uv]), np.concatenate([self.c, o.c]))

    def painted(self, rgb=None, a=None, uv=None):
        """Задаёт цвет вершин (rgb), альфу и постоянный UV - параметры материала деталей."""
        s = self.copy()
        if rgb is not None: s.c[:, :3] = rgb
        if a is not None: s.c[:, 3] = a
        if uv is not None: s.uv[:] = uv
        return s

    def moved(self, d): s = self.copy(); s.p = s.p + np.asarray(d, float); return s

    def offset(self, d): s = self.copy(); s.p = s.p + s.n * d; return s

    def flipped(self): s = self.copy(); s.n = -s.n; s.t = s.t[:, ::-1]; return s

    def mirrored(self):
        s = self.copy(); s.p = s.p * [-1, 1, 1]; s.n = s.n * [-1, 1, 1]; s.t = s.t[:, ::-1]; return s

    def transformed(self, m, t=(0, 0, 0)):
        m = np.asarray(m, float); s = self.copy(); s.p = s.p @ m.T + np.asarray(t, float)
        k = np.linalg.inv(m).T; s.n = s.n @ k.T; s.n /= np.maximum(np.linalg.norm(s.n, axis=1, keepdims=True), 1e-12)
        if np.linalg.det(m) < 0: s.t = s.t[:, ::-1]
        return s

    def recompute_normals(self, angle=40.0):
        """Нормали по геометрии с разрывом на рёбрах острее angle."""
        p, inv = np.unique(np.round(self.p, 4), axis=0, return_inverse=True); t = inv.reshape(-1)[self.t]
        g = np.cross(p[t[:, 1]] - p[t[:, 0]], p[t[:, 2]] - p[t[:, 0]])
        ok = np.linalg.norm(g, axis=1) > 1e-10
        t, g, src = t[ok], g[ok], self.t[ok]
        u = g / np.linalg.norm(g, axis=1, keepdims=True); c = np.cos(np.radians(angle))
        order = np.argsort(t.reshape(-1), kind='stable'); flat = t.reshape(-1)[order]; face = order // 3
        starts = np.searchsorted(flat, np.arange(len(p) + 1))
        nn = np.zeros((len(t), 3, 3))
        for vi in range(len(p)):
            a, b = starts[vi], starts[vi + 1]
            if a == b: continue
            fs = face[a:b]; w = (u[fs] @ u[fs].T) > c
            s = w.astype(float) @ g[fs]
            nn[fs, order[a:b] % 3] = s
        nn = nn.reshape(-1, 3); nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-12)
        return Surf(p[t.reshape(-1)], nn, np.arange(len(t) * 3).reshape(-1, 3), self.uv[src.reshape(-1)], self.c[src.reshape(-1)]).weld()

    # --- резка
    def cut(self, poly, basis, facing=None, min_dot=0.02):
        """Делит поверхность проекцией многоугольника. basis: (u, v) - оси проекции. facing: режутся только грани с нормалью вдоль facing.
        Возвращает (внутри, снаружи). Нормали интерполируются с исходной гладкой поверхности."""
        U, V = np.asarray(basis[0], float), np.asarray(basis[1], float)
        P = np.stack([self.p @ U, self.p @ V], 1)
        tri = P[self.t]
        elig = np.ones(len(self.t), bool)
        if facing is not None:
            elig = (self.n[self.t].mean(1) @ np.asarray(facing, float)) > min_dot
        x0, y0, x1, y1 = poly.bounds
        near = elig & (tri[..., 0].max(1) > x0) & (tri[..., 0].min(1) < x1) & (tri[..., 1].max(1) > y0) & (tri[..., 1].min(1) < y1)
        shapely.prepare(poly)
        ids = np.nonzero(near)[0]
        if not len(ids): return Surf(), self
        polys = shapely.polygons(tri[ids])
        inside = shapely.contains_properly(poly, polys); touch = shapely.intersects(poly, polys) & ~inside
        in_faces = ids[inside]; cut_faces = ids[touch]
        keep = np.ones(len(self.t), bool); keep[in_faces] = False; keep[cut_faces] = False
        out_s, in_s = self.select(keep), self.select(in_faces) if len(in_faces) else Surf()
        if len(cut_faces):
            pin, pout = [], []
            tp = shapely.polygons(tri[cut_faces])
            for fi, inter, diff in zip(cut_faces, shapely.intersection(tp, poly), shapely.difference(tp, poly)):
                a, b, c = tri[fi]
                det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
                if abs(det) < 1e-9:
                    pout.append((self.p[self.t[fi]], self.n[self.t[fi]], self.uv[self.t[fi]], self.c[self.t[fi]], np.array([[0, 1, 2]]))); continue
                for geom, dst in ((inter, pin), (diff, pout)):
                    for g in _polygons(geom):
                        if g.area < 1e-7: continue
                        r = _triangulate(g)
                        if r is None: continue
                        xy, tt = r
                        w1 = ((xy[:, 0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (xy[:, 1] - a[1])) / det
                        w2 = ((b[0] - a[0]) * (xy[:, 1] - a[1]) - (xy[:, 0] - a[0]) * (b[1] - a[1])) / det
                        W = np.stack([1 - w1 - w2, w1, w2], 1); T = self.t[fi]
                        nn = W @ self.n[T]; nn /= np.maximum(np.linalg.norm(nn, axis=1, keepdims=True), 1e-12)
                        s = _c2(xy[tt[:, 1]] - xy[tt[:, 0]], xy[tt[:, 2]] - xy[tt[:, 0]])
                        tt = np.where((s * det < 0)[:, None], tt[:, ::-1], tt)
                        dst.append((W @ self.p[T], nn, W @ self.uv[T], W @ self.c[T], tt))
            in_s, out_s = (in_s + _soup(pin)).weld(), (out_s + _soup(pout)).weld()
        return in_s, out_s

    def boundary(self):
        """Граничные рёбра как упорядоченные петли индексов."""
        key = np.round(self.p, 3); _, inv = np.unique(key, axis=0, return_inverse=True); inv = inv.reshape(-1)
        first = np.zeros(inv.max() + 1, int); first[inv[::-1]] = np.arange(len(inv))[::-1]
        t = inv[self.t]
        e = np.concatenate([t[:, [0, 1]], t[:, [1, 2]], t[:, [2, 0]]])
        code = e[:, 0] * (len(first) + 1) + e[:, 1]; rev = e[:, 1] * (len(first) + 1) + e[:, 0]
        b = e[~np.isin(code, rev)]
        nxt = {}
        for a, c in b: nxt.setdefault(a, []).append(c)
        loops = []
        while nxt:
            a = next(iter(nxt)); loop = [a]
            while True:
                lst = nxt.get(loop[-1])
                if not lst: break
                c = lst.pop()
                if not lst: del nxt[loop[-1]]
                if c == loop[0]: break
                loop.append(c)
            if len(loop) > 2: loops.append(first[np.array(loop)])
        return loops


def _polygons(g):
    if g.is_empty: return []
    if g.geom_type == 'Polygon': return [g]
    return [x for x in getattr(g, 'geoms', []) if x.geom_type == 'Polygon']


def _triangulate(g):
    rings = [np.asarray(g.exterior.coords)[:-1]] + [np.asarray(r.coords)[:-1] for r in g.interiors]
    xy = np.concatenate(rings)
    if len(xy) < 3: return None
    t = mapbox_earcut.triangulate_float64(xy, np.cumsum([len(r) for r in rings]).astype(np.uint32)).reshape(-1, 3).astype(int)
    return (xy, t) if len(t) else None


def _soup(parts):
    if not parts: return Surf()
    off = np.cumsum([0] + [len(p[0]) for p in parts])
    return Surf(np.concatenate([p[0] for p in parts]), np.concatenate([p[1] for p in parts]),
                np.concatenate([p[4] + o for p, o in zip(parts, off)]), np.concatenate([p[2] for p in parts]), np.concatenate([p[3] for p in parts]))


# ------------------------------------------------------------ построители

def poly(points, radius=0.0, closed=True, seg=4):
    """Многоугольник с одинаково скруглёнными углами."""
    p = Polygon(points)
    if radius > 0:
        p = p.buffer(-radius, join_style=2).buffer(radius, quad_segs=seg)
    return p


def rounded_rect(x0, y0, x1, y1, r, seg=4):
    return poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], min(r, (x1 - x0) * 0.499, (y1 - y0) * 0.499), seg=seg)


def flange(surf, loops, vec, depth, seg=1):
    """Загиб кромки внутрь: полоса от граничной петли. vec: направление либо 'n' (против нормали), либо функция(p, n)."""
    out = Surf()
    for L in loops:
        p, n = surf.p[L], surf.n[L]
        d = -n if isinstance(vec, str) else (vec(p, n) if callable(vec) else np.tile(np.asarray(vec, float), (len(L), 1)))
        d = d / np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
        out = out + strip(p, p + d * depth)
    return out


def strip(a, b, closed=True):
    """Лента между двумя полилиниями одинаковой длины; нормали гладкие вдоль ленты."""
    k = len(a); v = np.concatenate([a, b]); i = np.arange(k if closed else k - 1); j = (i + 1) % k
    q = np.stack([i, j, j + k, i + k], 1)
    ok = np.linalg.norm(a[i] - a[j], axis=1) > 1e-6
    return Surf.from_quads(v, q[ok])


def revolve(profile, seg, axis='x', closed=False, smooth=40.0):
    """Тело вращения. profile: (радиус, позиция вдоль оси)."""
    pr = np.asarray(profile, float); a = np.linspace(0, 2 * np.pi, seg, endpoint=False)
    k = len(pr)
    v = np.stack([np.repeat(pr[:, 1], seg), np.repeat(pr[:, 0], seg) * np.tile(np.cos(a), k), np.repeat(pr[:, 0], seg) * np.tile(np.sin(a), k)], 1)
    if axis == 'y': v = v[:, [1, 0, 2]] * [1, 1, -1]
    if axis == 'z': v = v[:, [1, 2, 0]]
    q = []
    for r in range(k if closed else k - 1):
        r2 = (r + 1) % k
        for s in range(seg):
            s2 = (s + 1) % seg
            q.append((r * seg + s, r2 * seg + s, r2 * seg + s2, r * seg + s2))
    s = Surf.from_quads(v, np.array(q))
    return s.recompute_normals(smooth)


def extrude(polygon, basis, depth, origin=(0, 0, 0), smooth=30.0, caps=(True, True)):
    """Призма из многоугольника. basis: (u, v); выдавливание вдоль u×v от 0 до depth."""
    U, V = np.asarray(basis[0], float), np.asarray(basis[1], float); W = np.cross(U, V); O = np.asarray(origin, float)
    s = Surf()
    for g in _polygons(polygon):
        xy, t = _triangulate(g)
        crosses = _c2(xy[t[:, 1]] - xy[t[:, 0]], xy[t[:, 2]] - xy[t[:, 0]]); t = np.where((crosses < 0)[:, None], t[:, ::-1], t)
        base = O + xy[:, :1] * U + xy[:, 1:] * V
        if caps[1]: s = s + Surf(base + W * depth, np.tile(W, (len(xy), 1)), t)
        if caps[0]: s = s + Surf(base, np.tile(-W, (len(xy), 1)), t[:, ::-1])
        for ring in [g.exterior] + list(g.interiors):
            r = np.asarray(ring.coords)[:-1]
            if ring is g.exterior and not ring.is_ccw or ring is not g.exterior and ring.is_ccw: r = r[::-1]
            b = O + r[:, :1] * U + r[:, 1:] * V
            s = s + strip(b, b + W * depth).recompute_normals(smooth)
    return s


def tube(path, radius, seg=8, closed=False, caps=True, up=(0, 1, 0)):
    """Трубка вдоль полилинии; radius - число или список."""
    P = np.asarray(path, float); k = len(P); R = np.broadcast_to(np.asarray(radius, float), (k,))
    d = np.gradient(P, axis=0) if not closed else (np.roll(P, -1, 0) - np.roll(P, 1, 0))
    d /= np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9)
    u = np.asarray(up, float); a = np.linspace(0, 2 * np.pi, seg, endpoint=False); v = []
    prev = None
    for i in range(k):
        s = np.cross(u, d[i]) if prev is None else prev - d[i] * (prev @ d[i])
        if np.linalg.norm(s) < 1e-3: s = np.cross([1, 0, 0], d[i])
        s /= np.linalg.norm(s); prev = s; w = np.cross(d[i], s)
        v.append(P[i] + R[i] * (np.cos(a)[:, None] * s + np.sin(a)[:, None] * w))
    v = np.concatenate(v); q = []
    for r in range(k if closed else k - 1):
        r2 = (r + 1) % k
        for s in range(seg): q.append((r * seg + s, r * seg + (s + 1) % seg, r2 * seg + (s + 1) % seg, r2 * seg + s))
    out = Surf.from_quads(v, np.array(q))
    if caps and not closed:
        for r, sg in ((0, -1), (k - 1, 1)):
            c = np.arange(seg) + r * seg; ring = v[c]; t = np.stack([np.zeros(seg - 2, int), np.arange(1, seg - 1), np.arange(2, seg)], 1)
            out = out + Surf(ring, np.tile(d[r] * sg, (seg, 1)), t if sg > 0 else t[:, ::-1])
    return out


def rbox(size, r=1.0, seg=2, center=(0, 0, 0)):
    """Параллелепипед со скруглёнными рёбрами."""
    s = np.asarray(size, float) / 2; r = min(r, s.min() * 0.98)
    n = 2 * (seg + 1); coords = np.concatenate([np.linspace(-1, 0, seg + 1), np.linspace(0, 1, seg + 1)])
    side = np.concatenate([-np.ones(seg + 1), np.ones(seg + 1)])
    out = Surf()
    for ax in range(3):
        for sg in (-1, 1):
            u, v = (ax + 1) % 3, (ax + 2) % 3
            A, B = np.meshgrid(np.arange(n), np.arange(n), indexing='ij'); A, B = A.reshape(-1), B.reshape(-1)
            d = np.zeros((len(A), 3)); d[:, ax] = sg; d[:, u] = coords[A]; d[:, v] = coords[B]
            d /= np.linalg.norm(d, axis=1, keepdims=True)
            c = np.zeros((len(A), 3)); c[:, ax] = sg * (s[ax] - r); c[:, u] = side[A] * (s[u] - r); c[:, v] = side[B] * (s[v] - r)
            q = [(i * n + j, (i + 1) * n + j, (i + 1) * n + j + 1, i * n + j + 1) for i in range(n - 1) for j in range(n - 1)]
            q = np.array(q)
            if sg < 0: q = q[:, ::-1]
            out = out + Surf.from_quads(c + d * r, q, d)
    out.p += np.asarray(center, float)
    return out.weld()


# ------------------------------------------------------------ экспорт GLB

class Model:
    """Набор поверхностей по материалам и LOD; пишет GLB (метры, Y вверх, -Z вперёд) для импорта во Flax."""

    def __init__(self, name): self.name, self.parts = name, {}

    def add(self, material, surf, lod=0, uv=None):
        if surf is None or not len(surf.t): return self
        if uv is not None: surf = surf.copy(); surf.uv = uv(surf.p, surf.n)
        d = self.parts.setdefault(lod, {})
        d[material] = d[material] + surf if material in d else surf
        return self

    def tris(self, lod=0): return sum(len(s.t) for s in self.parts.get(lod, {}).values())

    def bounds(self):
        a = np.concatenate([s.p for s in self.parts[0].values()]); return a.min(0), a.max(0)

    def save_npz(self, path):
        np.savez_compressed(path, **{f'{l}|{m}|{k}': getattr(s, k) for l, d in self.parts.items() for m, s in d.items() for k in ('p', 'n', 't', 'uv', 'c')})

    def write_glb(self, path):
        buf = bytearray(); views, accs, meshes, nodes = [], [], [], []
        mats = sorted({m for d in self.parts.values() for m in d})

        def acc(arr, ctype, kind, target, mm=False):
            while len(buf) % 4: buf.append(0)
            views.append(dict(buffer=0, byteOffset=len(buf), byteLength=arr.nbytes, target=target)); buf.extend(arr.tobytes())
            a = dict(bufferView=len(views) - 1, componentType=ctype, count=len(arr) if kind != 'SCALAR' else arr.size, type=kind)
            if mm: a['min'], a['max'] = arr.min(0).tolist(), arr.max(0).tolist()
            accs.append(a); return len(accs) - 1
        for lod in sorted(self.parts):
            prims = []
            for m, s in sorted(self.parts[lod].items()):
                s = s.weld()
                # левая система игры -> правая система glTF: отражаем Z и меняем обход
                p = (s.p * [0.01, 0.01, -0.01]).astype(np.float32); n = (s.n * [1, 1, -1]).astype(np.float32)
                t = orient(s)[:, [0, 1, 2]].astype(np.uint32)
                prims.append(dict(attributes=dict(POSITION=acc(p, 5126, 'VEC3', 34962, True), NORMAL=acc(n, 5126, 'VEC3', 34962),
                                                  TEXCOORD_0=acc(s.uv.astype(np.float32), 5126, 'VEC2', 34962),
                                                  COLOR_0=acc(np.clip(s.c, 0, 1).astype(np.float32), 5126, 'VEC4', 34962)),
                                  indices=acc(t.reshape(-1), 5125, 'SCALAR', 34963), material=mats.index(m)))
            meshes.append(dict(name=f'{self.name}_LOD{lod}', primitives=prims)); nodes.append(dict(name=f'{self.name}_LOD{lod}', mesh=len(meshes) - 1))
        g = dict(asset=dict(version='2.0', generator='shashki-artkit'), scene=0, scenes=[dict(nodes=list(range(len(nodes))))], nodes=nodes, meshes=meshes,
                 # разные цвета: Assimp сливает материалы с одинаковыми свойствами в один слот
                 materials=[dict(name=m, pbrMetallicRoughness=dict(baseColorFactor=[round((i + 1) / 32, 5), 0.5, 0.5, 1])) for i, m in enumerate(mats)],
                 buffers=[dict(byteLength=len(buf))], bufferViews=views, accessors=accs)
        j = json.dumps(g, separators=(',', ':')).encode(); j += b' ' * (-len(j) % 4)
        while len(buf) % 4: buf.append(0)
        with open(path, 'wb') as f:
            f.write(struct.pack('<4sII', b'glTF', 2, 12 + 8 + len(j) + 8 + len(buf)) + struct.pack('<I4s', len(j), b'JSON') + j + struct.pack('<I4s', len(buf), b'BIN\0') + bytes(buf))


def orient(s):
    """Обход треугольников против часовой стрелки при взгляде со стороны нормали (в отражённой по Z системе glTF)."""
    t = s.t.copy(); p = s.p * [1, 1, -1]; n = s.n * [1, 1, -1]
    g = np.cross(p[t[:, 1]] - p[t[:, 0]], p[t[:, 2]] - p[t[:, 0]])
    bad = np.einsum('ij,ij->i', g, n[t].sum(1)) < 0
    t[bad] = t[bad][:, [0, 2, 1]]
    return t
