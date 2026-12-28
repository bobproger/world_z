"""Сборка автомобиля: форма из autoform, проёмы и зазоры резкой по контурам, оптика, решётки, стёкла, салон-заглушка, LOD.

Материалы на выходе:
  Paint  - краска, в цвете вершин r = AO;
  Parts  - детали: rgb вершин - базовый цвет, a - шероховатость, uv.x - металличность, uv.y - номер лампы / 8;
  Glass  - стёкла; Lens - прозрачные рассеиватели фар; Plate - номерной знак.
"""
from __future__ import annotations
import numpy as np, trimesh
from shapely.geometry import Polygon, Point, box
from shapely.ops import unary_union
from shapely import affinity
import geo, autoform, wheel
from geo import Surf, Model

X, Y, Z = np.eye(3)
SIDE, FRONT, TOP = (Z, Y), (X, Y), (X, Z)
LAMP = dict(none=0, head=1, brake=2, left=3, right=4, reverse=5, drl=6, tail=7)

TRIM = ((0.018, 0.018, 0.020), 0.62, 0.0); GLOSS = ((0.010, 0.010, 0.011), 0.12, 0.0); CHROME = ((0.70, 0.71, 0.73), 0.16, 1.0)
HOUSING = ((0.16, 0.165, 0.175), 0.22, 0.9); GAP = ((0.006, 0.006, 0.006), 0.9, 0.0); LINER = ((0.012, 0.012, 0.013), 0.92, 0.0)
LIGHT_W = ((0.80, 0.82, 0.86), 0.25, 0.0); RED = ((0.30, 0.008, 0.008), 0.18, 0.0); RED_GLOW = ((0.45, 0.02, 0.015), 0.3, 0.0); SMOKED = ((0.16, 0.012, 0.010), 0.15, 0.0); AMBER = ((0.55, 0.20, 0.02), 0.3, 0.0)


def part(s, m, lamp='none'): return s.painted(m[0], m[1], (m[2], LAMP[lamp] / 8.0))


def sym(points): return [(x, y) for x, y in points] + [(-x, y) for x, y in points[::-1] if x > 0]


class Builder:
    def __init__(self, spec, level=0, target=9000, cell=2.0):
        """level: 0 - герой (зазоры, оптика, интерьер), 1 - трафик вблизи, 2 - средний план, 3 - дальний."""
        self.s, self.level = spec, level; self.form = autoform.CarForm(spec)
        ext = spec['length'] / 2 + 14
        v, n, t = autoform.mesh_half(self.form, cell, target, ((-3 * cell, 5, -ext), (spec['width'] / 2 + 12, spec.get('box_top', 200), ext)))
        body = Surf(v, n, t); _, body = body.cut(box(-50, -900, 0, 900), TOP)
        body.n[np.abs(body.p[:, 0]) < 1e-3, 0] = 0
        self.body, self.half, self.full = body, Model('half'), Model('full')

    # --- операции
    def add(self, m, s): self.half.add(m, s); return s

    def hole(self, poly, basis, facing, depth=0.0, rim=None, rim_mat=TRIM, direction='n', near=None, min_dot=0.02):
        """Вырезает контур, возвращает вырезанный кусок; по кромке проёма - стенка глубиной depth."""
        piece, rest = self.body.cut(poly, basis, facing, min_dot); self.body = rest
        if near is not None and len(piece.t):  # лучом через контур могла попасть дальняя часть кузова
            bad = near(piece.p[piece.t].mean(1)) == False
            if bad.any(): self.body = (self.body + piece.select(bad)).weld(); piece = piece.select(~bad)
        if depth > 0 and len(piece.t):
            wall = geo.flange(piece, piece.boundary(), direction, depth)
            on_axis = (np.abs(wall.p[wall.t][:, :, 0]) < 0.02).all(1)
            wall = wall.select(~on_axis).flipped()
            self.add(*(('Paint', wall) if rim == 'Paint' else ('Parts', part(wall, rim_mat))))
        return piece

    def gap(self, outlines, basis, facing, w=0.27, depth=1.1, near=None, min_dot=0.02):
        """Зазор между панелями: узкая канавка с окрашенными стенками и тёмным дном."""
        if self.level > 1: return
        w = w if self.level == 0 else 0.45
        ring = unary_union([geo.poly(o, 2.2).exterior.buffer(w, quad_segs=1) for o in outlines])
        piece = self.hole(ring, basis, facing, near=near, min_dot=min_dot)
        if not len(piece.t): return
        if self.level == 0:
            wall = geo.flange(piece, piece.boundary(), 'n', depth); keep = ~(np.abs(wall.p[wall.t][:, :, 0]) < 0.02).all(1)
            w2 = wall.select(keep).flipped(); self.add('Paint', w2.painted(a=0.0))
        self.add('Paint', piece.offset(-depth if self.level == 0 else 0.0).painted(a=0.0))  # альфа 0 - метка зазора: материал гасит его, когда канавка тоньше пикселя

    def height(self, x, z, top=200.0):
        """Высота верхней поверхности кузова в точке плана."""
        y = np.arange(top, 20, -0.25); d = self.form(np.c_[np.full(len(y), x), y, np.full(len(y), z)]); k = np.argmax(d < 0); return y[k] + 0.25 * d[k] / max(d[k - 1] - d[k], 1e-6)

    def yaw_basis(self, deg, front=True):
        a = np.radians(deg); s = 1 if front else -1
        return (np.array([np.cos(a), 0, -np.sin(a) * s]), Y), np.array([np.sin(a), 0, np.cos(a) * s])

    # --- детали
    def arches(self):
        s = self.s
        for zc in (s['axle_front'], s['axle_rear']):
            R = s['arch_radius']; c = Point(zc, s['wheel_radius'] + 1.0).buffer(R, 16 if self.level < 2 else 6); mouth = unary_union([c, box(zc - R, -20, zc + R, s['wheel_radius'] + 1.0)])
            piece, self.body = self.body.cut(mouth, SIDE, X)
            inner = 58.0
            _, self.body = self.body.cut(box(inner - 4, zc - R, 200, zc + R), TOP, -Y, 0.55)
            edge = [L for L in piece.boundary()]
            if self.level < 3:
                wall = geo.flange(piece, edge, -X, 3.2 if self.level == 0 else 4.0).flipped(); up = wall.p[wall.t][:, :, 1].min(1) > self.body.p[:, 1].min() + 2.5
                self.add('Paint', wall.select(up))
            # подкрылок: свод и внутренняя стенка
            a = np.linspace(-0.12, np.pi + 0.12, 21 if self.level == 0 else 11 if self.level < 3 else 7); arc = np.c_[np.zeros(len(a)), s['wheel_radius'] + 1 + np.sin(a) * (R + 0.6), zc + np.cos(a) * (R + 0.6)]
            outer_x = piece.p[:, 0].max() - 2.0 if len(piece.t) else 85
            lin = geo.strip(arc + X * inner, arc + X * outer_x, closed=False)
            toward = np.array([0, s['wheel_radius'], zc]) - lin.p; toward[:, 0] = 0
            if (np.einsum('ij,ij->i', lin.n, toward).mean() < 0): lin = lin.flipped()
            self.add('Parts', part(lin, LINER))
            wallp = Polygon(np.c_[arc[:, 2], arc[:, 1]]); xy, t = geo._triangulate(wallp)
            self.add('Parts', part(Surf(np.c_[np.full(len(xy), inner), xy[:, 1], xy[:, 0]], np.tile(X, (len(xy), 1)), t), LINER))

    def glazing(self):
        s = self.s
        def pane(poly, basis, facing, r, sink, rubber=0.9, near=None):
            if self.level < 2:
                outer = geo.poly(poly, r); inner = outer.buffer(-rubber)
                frame = self.hole(outer, basis, facing, 0.9 if self.level == 0 else 0, rim_mat=TRIM, near=near)
                glass, fr = frame.cut(inner, basis, facing)
                self.add('Parts', part(fr.offset(-0.35), GLOSS)); self.add('Glass', glass.offset(-sink))
            else:
                self.add('Glass', self.hole(geo.poly(poly, r, seg=2), basis, facing, near=near))
        pane(sym(s['windshield']), FRONT, Z + 0.35 * Y, 5, 0.45, 2.2, near=lambda c: c[:, 2] > s.get('screen_limit', 0))
        if s.get('backlight'): pane(sym(s['backlight']), FRONT, -Z + 0.35 * Y, 5, 0.45, 2.0, near=lambda c: c[:, 2] > s.get('back_limit', -190))
        if s.get('window_trim') and self.level < 2:
            trim = self.hole(geo.poly(s['window_trim'], 4), SIDE, X, near=lambda c: c[:, 0] < self.form.c['green_plan'](c[:, 2]) + 1.2)
            for w in s['windows']:
                g, trim = trim.cut(geo.poly(w, 3), SIDE, X); self.add('Glass', g.offset(-0.55))
                if self.level == 0: self.add('Parts', part(geo.flange(g, g.boundary(), 'n', 0.9).flipped(), TRIM))
            self.add('Parts', part(trim.offset(-0.12), GLOSS))
        else:
            for w in s['windows']: self.add('Glass', self.hole(geo.poly(w, 3, seg=2), SIDE, X, near=lambda c: c[:, 0] < self.form.c['green_plan'](c[:, 2]) + 2.5))

    def lamps(self):
        s = self.s; h = s['headlight']; basis, face = self.yaw_basis(h['yaw']); lv = self.level
        # контур задан относительно опорной точки на углу кузова, иначе развёрнутая проекция уезжает вдоль борта
        poly = [(u + np.dot([h['ref'][0], 0, h['ref'][1]], basis[0]), v) for u, v in h['poly']]; P = geo.poly(poly, 2.0)
        if lv <= 1:
            lens = self.hole(P, basis, face, 0, near=lambda c: c[:, 2] > s['length'] / 2 - 75)
            if len(lens.t):
                back = -(face * 0.9 + X * 0.1); depth = 9.0 if lv == 0 else 3.0
                well = geo.flange(lens, lens.boundary(), back, depth).flipped(); self.add('Parts', part(well, HOUSING if lv == 0 else TRIM))
                floor = lens.moved(back * depth); self.add('Parts', part(floor, HOUSING if lv == 0 else LAMP_FAR))
                self.lamp_inside(lens, basis, face, poly, lv)
                
                if lv == 0: self.add('Lens', lens.offset(0.05))
        else:
            self.add('Parts', part(self.hole(P.simplify(1), basis, face, near=lambda c: c[:, 2] > s['length'] / 2 - 75), LIGHT_W, 'head'))
        t = s['taillight']; basis, face = self.yaw_basis(t['yaw'], False); near = lambda c: c[:, 2] < 60 - s['length'] / 2
        P = geo.poly([(u + np.dot([t['ref'][0], 0, t['ref'][1]], basis[0]), v) for u, v in t['poly']], 1.6)
        lens = self.hole(P, basis, face, 0, near=near)
        if len(lens.t):
            if lv <= 1:
                rim = geo.flange(lens, lens.boundary(), 'n', 1.2).flipped(); self.add('Parts', part(rim.select(~(np.abs(rim.p[rim.t][:, :, 0]) < 0.05).all(1)), GAP))
                strip_in, rest = lens.cut(P.buffer(-1.15), basis, face); drl, field = strip_in.cut(P.buffer(-2.7), basis, face); drl, field = field, drl
                self.add('Parts', part(rest.offset(-0.5), GLOSS)); self.add('Parts', part(drl.offset(-0.25), RED_GLOW, 'tail'))
                ux = field.p[field.t].mean(1) @ basis[0]; lo, hi = np.min(ux), np.max(ux); cut_r = lo + (hi - lo) * 0.62
                inner, outer = field.cut(box(-500, -500, cut_r, 500), basis, face)
                self.add('Parts', part(inner.offset(-0.7), RED, 'brake')); self.add('Parts', part(outer.offset(-0.7), AMBER if s.get('amber', True) else SMOKED, 'right'))
            else:
                self.add('Parts', part(lens, RED, 'brake'))
        if s.get('tail_bar'):
            bar = self.hole(geo.poly(s['tail_bar'], 0.8), FRONT, -Z, 0.8 if lv == 0 else 0, rim_mat=GAP); self.add('Parts', part(bar.offset(-0.3), RED_GLOW, 'tail'))
        if s.get('high_stop') and lv < 3:
            z, w = s['high_stop']; self.add('Parts', part(geo.rbox((w / 2, 1.0, 1.6), 0.3, 1, (w / 4, self.height(0, z) - 2.2, z)), RED, 'brake'))

    def lamp_inside(self, lens, basis, face, poly, lv):
        """Отражатель с двумя линзованными модулями и световод ходовых огней."""
        U, V = basis; W = face; uv = np.stack([lens.p @ U, lens.p @ V], 1); w = lens.p @ W
        from scipy.interpolate import griddata
        def surf_w(u, v):
            r = griddata(uv, w, (u, v), method='nearest'); return float(r)
        P = geo.poly(poly, 2.0); u0, v0, u1, v1 = P.bounds; n = 3 if lv == 0 else 2
        c = P.centroid
        for i in range(n):
            u = u0 + (u1 - u0) * ((i + 0.85) / (n + 0.9) if n > 1 else 0.45); line = P.intersection(box(u - 0.1, v0, u + 0.1, v1)); vb = line.bounds; v = (vb[1] + vb[3]) / 2 - 0.4; r = min((vb[3] - vb[1]) * 0.36, 3.4)
            seg = 20 if lv == 0 else 10; d = 0.5 * surf_w(u, v) + 0.5 * min(surf_w(u + a, v + b) for a, b in ((r, 0), (-r, 0), (0, r), (0, -r))) - 3.2 if lv == 0 else surf_w(u, v) - 1.9
            pr = [(r * 1.28, 1.6), (r * 1.18, 1.9), (r * 1.02, 0.4), (r * 0.98, -1.2)]; ringm = geo.revolve(pr, seg, 'z', smooth=40)
            M = np.stack([U, V, W], 1); O = U * u + V * v + W * d
            self.add('Parts', part(ringm.transformed(M, O), CHROME))
            a = np.linspace(0, np.pi / 2, 5); dome = geo.revolve([(r * 0.98 * np.cos(q) , r * 0.42 * np.sin(q) - 0.4) for q in a[::-1]][::-1], seg, 'z', smooth=60)
            self.add('Parts', part(dome.transformed(M, O), LIGHT_W, 'head'))
        # световод вдоль нижней кромки
        k = 1.0 if lv == 0 else 1.5; ring = P.buffer(-0.9); lower = ring.difference(P.buffer(-2.1)); cut = affinity.translate(P, 0, 1.6); lower = lower.difference(cut.buffer(-0.9))
        dr, _ = lens.cut(lower if lower.geom_type == 'Polygon' else max(geo._polygons(lower), key=lambda g: g.area), basis, face); self.add('Parts', part(dr.offset(-1.0), LIGHT_W, 'drl'))

    def grille(self, poly, bars, depth, tilt=0.0, facing=Z, frame=None):
        P = geo.poly(sym(poly) if min(p[0] for p in poly) == 0 else poly, 3.0)
        if self.level >= 2:
            self.add('Parts', part(self.hole(P.simplify(1.5), FRONT, facing), GRILLE_FAR)); return
        piece = self.hole(P, FRONT, facing, depth, rim_mat=TRIM, direction=-facing)
        if not len(piece.t): return
        self.add('Parts', part(piece.moved(-facing * depth), GAP))
        x0, y0, x1, y1 = P.bounds; x0 = max(x0, 0)
        from scipy.interpolate import griddata
        for i in range(bars):
            y = y0 + (y1 - y0) * (i + 0.5) / bars; row = P.intersection(box(-300, y - 0.05, 300, y + 0.05)).bounds; a, b = max(row[0], 0), row[2]
            xs = np.linspace(a, b, 7 if self.level == 0 else 3); q = np.abs(piece.p[:, 1:2] - y) * 2 + np.abs(piece.p[:, :1] - xs[None]); zz = piece.p[q.argmin(0), 2]
            zz = np.polyval(np.polyfit(xs, zz, 2), xs) if len(xs) > 3 else zz
            sg = np.sign(facing[2]); hgt = 0.55 if self.level == 0 else 0.8
            prof = [(hgt, -0.7), (0.15, -0.2), (-hgt, -0.9), (-hgt * 0.6, -2.4), (hgt * 0.7, -2.4)]
            lines = [np.c_[xs, np.full(len(xs), y + dy), zz + sg * dz] for dy, dz in prof]; bar = Surf()
            for k in range(len(prof) - (0 if self.level == 0 else 2)):
                f = geo.strip(lines[k], lines[(k + 1) % len(prof)], closed=False); cen = np.mean([l.mean(0) for l in lines], 0); out = f.p.mean(0) - cen
                bar = bar + (f if f.n.mean(0) @ out > 0 else f.flipped())
            self.add('Parts', part(bar, GLOSS))
        if frame and self.level == 0:
            loop = [L for L in piece.boundary()][0]; pts = piece.p[loop] + piece.n[loop] * 0.15; on = pts[:, 0] > 0.05
            k = np.argmax(~on) if (~on).any() else 0; pts = np.roll(pts, -k, 0); on = pts[:, 0] > 0.05; pts = pts[on]
            pts = np.vstack([[0, pts[0, 1], pts[0, 2]], pts, [0, pts[-1, 1], pts[-1, 2]]]) if P.bounds[0] < 0 else pts
            self.add('Parts', part(geo.tube(pts, 0.42, 5, caps=False), CHROME))

    def panels(self):
        s = self.s
        self.gap(s['doors'], SIDE, X, min_dot=0.3)
        if s.get('hood'): self.gap([sym(s['hood'])], TOP, Y, near=lambda c: c[:, 1] > s.get('hood_min_y', 66), min_dot=0.2)
        if s.get('trunk'): self.gap([sym(s['trunk'])], TOP, Y, near=lambda c: c[:, 1] > s.get('trunk_min_y', 90), min_dot=0.5)
        if s.get('trunk_rear'): self.gap([sym(s['trunk_rear'])], FRONT, -Z, min_dot=0.2)
        if s.get('fuel') and self.level == 0: self.gap([s['fuel']], SIDE, X, w=0.18, min_dot=0.5)

    def trim(self):
        s = self.s; lv = self.level
        low, self.body = self.body.cut(box(-400, -50, 400, s['sill_y']), SIDE, X * 0.9 - Y * 0.0)
        self.add('Parts', part(low, TRIM))
        under, self.body = self.body.cut(box(-20, -400, 120, 400), TOP, -Y, 0.6); self.add('Parts', part(under, LINER))
        if s.get('diffuser'):
            d = self.hole(geo.poly(sym(s['diffuser']), 3), FRONT, -Z, 1.2 if lv == 0 else 0, rim_mat=TRIM); self.add('Parts', part(d.offset(-0.6), TRIM))
            if lv == 0:
                z = s['curves']['rear'][2][1]
                for x in (12, 28): self.add('Parts', part(geo.rbox((1.0, 9, 13), 0.3, 1, (x, 26, z + 2)), TRIM))
        lip, self.body = self.body.cut(box(-120, -50, 120, s['sill_y'] - 3), FRONT, Z); self.add('Parts', part(lip, TRIM))

    def small(self):
        s = self.s; lv = self.level
        def hit(y, z, side=True):
            """Точка на поверхности кузова по высоте и продольной координате."""
            p = np.array([[95.0, y, z]]); p = np.array([[self.form.side(np.array([y]), np.array([z]))[0], y, z]]); p = self.form.project(p, 6); return p[0], self.form.normal(p)[0]
        if lv <= 1:
            for z, y in s['handles']:
                p, n = hit(y, z); up = np.cross(Z, n); up /= np.linalg.norm(up); f = np.cross(n, up); M = np.stack([n, up, f], 1)
                h = geo.rbox((2.2, 2.6, 21), 0.9, 2 if lv == 0 else 1); self.add('Paint', h.transformed(M, p + n * 0.9))
                if lv == 0: self.add('Parts', part(geo.rbox((0.3, 3.6, 15), 0.1, 1).transformed(M, p + n * 0.05), GAP))
        mz, my = s['mirror']
        if lv <= 2:
            def shell(q):
                a = np.abs((q - [0, 0, 0]) / [10.6, 6.9, 6.6]); d = ((a ** 2.6).sum(-1)) ** (1 / 2.6) - 1; return np.maximum(d * 6.5, -(q[..., 2] + 4.4))
            mesh = _implicit(shell, 13.5, 0.9 if lv == 0 else 1.6, (900, 240, 90)[lv]); base, _ = hit(my - 5, mz - 6); cx = base[0] + 5.0; off = np.array([cx + 3.0, my + 7.5, mz - 8])
            self.add('Paint', mesh.moved(off)); th = np.linspace(0, 2 * np.pi, (40, 20, 12)[lv], endpoint=False); q = 2 / 2.6
            rim = Polygon(np.c_[np.sign(np.cos(th)) * np.abs(np.cos(th)) ** q * 9.4, np.sign(np.sin(th)) * np.abs(np.sin(th)) ** q * 5.7]); xy, tt = geo._triangulate(rim); xy = np.asarray(xy)
            glass = Surf(np.c_[xy, np.full(len(xy), -4.65)], np.tile(-Z, (len(xy), 1)), tt); gn = np.cross(glass.p[glass.t[:, 1]] - glass.p[glass.t[:, 0]], glass.p[glass.t[:, 2]] - glass.p[glass.t[:, 0]])[:, 2] > 0; glass.t[gn] = glass.t[gn][:, ::-1]
            if lv == 0: glass.uv = np.c_[0.82 + glass.p[:, 0] / 18.8 * 0.36, 0.5 - glass.p[:, 1] / 11.4 * 0.94]; self.add('Mirror', glass.moved(off))  # живое зеркало героя: правая и левая часть общей картинки
            else: self.add('Parts', part(glass.moved(off), ((0.55, 0.6, 0.66), 0.05, 1.0)))
            if lv < 2:
                arm = geo.tube([(base[0] - 5, my - 1.0, mz - 5), (cx - 3.5, my + 0.6, mz - 5.5), (cx + 1, my + 2.5, mz - 6.5)], [2.6, 2.0, 1.7], 8 if lv == 0 else 5); self.add('Parts', part(arm, GLOSS))
                sig = geo.rbox((8, 1.0, 1.5), 0.4, 1, (4.5, 1.2, 5.6)); self.add('Parts', part(sig.moved(off), AMBER, 'right'))
        if s.get('exhaust') and lv <= 1:
            x, y = s['exhaust']; z = self.form.c['rear'](np.array([y]))[0]
            ring = geo.revolve([(4.6, -1.2), (4.9, -0.9), (4.9, 9), (4.2, 9), (4.2, -0.9)], 20 if lv == 0 else 8, 'z', closed=True, smooth=40); self.add('Parts', part(ring.transformed(np.diag([1.35, 0.85, 1]), (x, y, z - 1.0)), CHROME))
            self.add('Parts', part(geo.revolve([(0, -4.0), (4.3, -4.0)][::-1], 12, 'z').transformed(np.diag([1.35, 0.85, 1]), (x, y, z + 6)), GAP))
        for which, sgn in (('plate_front', 1), ('plate_rear', -1)):
            if s.get(which) and lv <= 1:
                y = s[which][0]; w = s.get('plate_w', 52); c = self.form.c['front' if sgn > 0 else 'rear']; z = c(np.array([y]))[0]; a = np.arctan(c.slope(np.array([y]), 3.0)[0]) * 0.8
                self.plate(y, z + sgn * 0.9, sgn, a, w)
        if lv == 0:
            # эмблема - вымышленный знак «наконечник» и плавник антенны
            y = 71.5; z = self.form.c['front'](np.array([y]))[0] - 0.4
            e = geo.extrude(Polygon([(-4.2, 1.6), (0, -2.6), (4.2, 1.6), (2.2, 1.6), (0, -0.5), (-2.2, 1.6)]), FRONT, 0.7, (0, y, z + 0.3), 20); self.add('Parts', part(e.cut(box(0, -90, 90, 900), FRONT)[0], CHROME))
            if s.get('fin'):
                fz = s['fin']; ry = self.height(0, fz); f = geo.extrude(Polygon([(-8, -0.8), (9, -0.8), (-1, 2.9), (-6.5, 3.6)]).buffer(-0.4).buffer(0.4), (Z, Y), 1.2, (0.6, ry, fz), 50); self.add('Paint', f.cut(box(0, -90, 90, 900), FRONT)[0])
            for i, (x0, l) in enumerate(((6, 46),)):
                pass

    def plate(self, y, z, sgn, tilt, w):
        """Номерной знак 52 x 11.2 см: рамка и лист с UV под текстуру."""
        ct, st = np.cos(tilt), np.sin(tilt); h = 11.2
        U = -X * sgn; V = Y * ct + Z * st; W = Z * sgn * ct - Y * st * sgn
        c = np.array([0, y, z]); q = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
        p = np.array([c + U * a + V * b + W * 0.8 for a, b in q]); s = Surf(p, np.tile(W, (4, 1)), [[0, 1, 2], [0, 2, 3]], [(0, 1), (1, 1), (1, 0), (0, 0)])
        self.full.add('Plate', s)
        fr = geo.rbox((w + 1.6, h + 1.6, 1.4), 0.4, 1).transformed(np.stack([U, V, W], 1), c); self.full.add('Parts', part(fr, TRIM))

    def cabin(self):
        """Простой салон, видимый сквозь стёкла: пол, сиденья, панель, руль."""
        s = self.s; lv = self.level; cb = s.get('cabin', {}); dash_z = cb.get('dash', 60); fy = cb.get('floor', 30); belt = s['green']['belt_y']
        dark = ((0.030, 0.030, 0.033), 0.75, 0.0); seat = ((0.055, 0.052, 0.050), 0.7, 0.0); hw = s['width'] / 2 - 14
        rows = cb.get('rows', (4, -72)); r = 2 if lv == 0 else 1
        self.add('Parts', part(geo.rbox((hw, 3, dash_z - cb.get('rear', -150)), 0.5, 1, (hw / 2, fy, (dash_z + cb.get('rear', -150)) / 2)), dark))
        self.add('Parts', part(geo.rbox((hw, 34, 34), 5, r, (hw / 2, belt - 17, dash_z + 14)), dark))
        self.add('Parts', part(geo.rbox((2, belt - fy - 4, dash_z - cb.get('rear', -150)), 0.5, 1, (hw, (fy + belt) / 2 - 3, (dash_z + cb.get('rear', -150)) / 2)), dark))
        if cb.get('back_shelf', True): self.add('Parts', part(geo.rbox((hw, 4, 34), 1, 1, (hw / 2, belt - 1, cb.get('rear', -150) + 17)), dark))
        for i, z in enumerate(rows):
            self.add('Parts', part(geo.rbox((50, 14, 50), 5, r, (37, fy + 20, z)), seat)); a = np.radians(14 if i == 0 else 18); R = np.array([[1, 0, 0], [0, np.cos(a), np.sin(a)], [0, -np.sin(a), np.cos(a)]])
            self.add('Parts', part(geo.rbox((48, 58, 13), 5, r).transformed(R, (37, fy + (50 if i == 0 else 45), z - 30)), seat)); self.add('Parts', part(geo.rbox((25, 15, 9), 4, r).transformed(R, (37, fy + (87 if i == 0 else 80), z - 40)), seat))

    def underbody(self):
        """Днище между колёсными нишами: под машиной и сквозь спицы не должно быть видно другой стороны."""
        s = self.s; zf, zr, R = s['axle_front'], s['axle_rear'], s['arch_radius']; ends = [(zr - R - 14, zr - R + 4), (zr - R, zr + R), (zr + R - 4, zf - R + 4), (zf - R, zf + R), (zf + R - 4, zf + R + 12)]
        y0 = self.body.p[:, 1].min() + 1.5; h = 49 - y0; yc = (y0 + 49) / 2
        for i, (a, b) in enumerate(ends):
            w = 57.5 if i in (1, 3) else s['width'] / 2 - 14
            self.add('Parts', part(geo.rbox((w, h, b - a), 0.5, 1, (w / 2, yc, (a + b) / 2)) if self.level < 2 else geo.rbox((w, h, b - a), 0.0, 1, (w / 2, yc, (a + b) / 2)), LINER))

    def lining(self):
        """Обивка крыши и стоек: внутренняя сторона наружных панелей выше поясной линии."""
        s = self.body; belt = self.s['green']['belt_y']; c = s.p[s.t].mean(1); n = s.n[s.t].mean(1)
        keep = (c[:, 1] > belt + 1) & (n[:, 1] > -0.4) & (c[:, 1] > self.form.c['deck'](c[:, 2]) + 1.2); q = s.select(keep)
        if len(q.t): self.add('Parts', q.offset(-2.2).flipped().painted((0.26, 0.255, 0.245), 0.9))

    def finish(self):
        if self.level == 1 and self.s.get('cabin') is not None: self.lining()
        self.underbody(); self.add('Paint', self.body)
        m = Model('car')
        for k, d in self.half.parts.items():
            for name, sf in d.items():
                mir = sf.mirrored()
                if name == 'Parts':  # правый поворотник на левой стороне становится левым
                    lamp = np.round(mir.uv[:, 1] * 8); mir.uv[lamp == LAMP['right'], 1] = LAMP['left'] / 8
                if name == 'Mirror': mir.uv[:, 0] = 1 - mir.uv[:, 0]
                m.add(name, sf); m.add(name, mir)
        for name, sf in self.full.parts.get(0, {}).items(): m.add(name, sf)
        self.model = m
        for name in m.parts[0]: m.parts[0][name] = m.parts[0][name].weld()
        return m


LAMP_FAR = ((0.20, 0.21, 0.23), 0.25, 0.7)
GRILLE_FAR = ((0.015, 0.015, 0.016), 0.5, 0.0)


def fix_orientation(model, extra=(), rays=48, ratio=1.3, seed=5):
    """Выворачивает связные куски, у которых изнанка видна лучше лица. Возвращает число исправленных треугольников.

    Для каждой грани считается доля свободных направлений с обеих сторон; решение принимается по куску целиком."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    allp, allt, o = [], [], 0
    for m in (model, *extra):
        for n, s in m.parts[0].items():
            if n in ('Glass', 'Lens'): continue
            allp.append(s.p); allt.append(s.t + o); o += len(s.p)
    ray = trimesh.ray.ray_pyembree.RayMeshIntersector(trimesh.Trimesh(np.concatenate(allp), np.concatenate(allt), process=False)); rng = np.random.default_rng(seed)
    d = rng.normal(size=(rays, 3)); d /= np.linalg.norm(d, axis=1, keepdims=True); fixed = 0
    for name, s in model.parts[0].items():
        if name in ('Glass', 'Lens', 'Cluster', 'Screen', 'Mirror', 'Plate') or not len(s.t): continue
        c = s.p[s.t].mean(1); g = np.cross(s.p[s.t[:, 1]] - s.p[s.t[:, 0]], s.p[s.t[:, 2]] - s.p[s.t[:, 0]]); area = np.linalg.norm(g, axis=1); g /= np.maximum(area, 1e-12)[:, None]; n = s.n[s.t].mean(1); g[np.einsum('ij,ij->i', g, n) < 0] *= -1
        key = np.unique(np.round(np.c_[s.p, s.n * 5], 1), axis=0, return_inverse=True)[1].reshape(-1); t = key[s.t]; k = key.max() + 1
        lab = connected_components(coo_matrix((np.ones(len(t) * 2), (np.r_[t[:, 0], t[:, 1]], np.r_[t[:, 1], t[:, 2]])), (k, k)))[1][t[:, 0]]; free = np.zeros((2, len(t)))
        for q in d:
            side = np.sign(g @ q); hit = ray.intersects_first(c + g * side[:, None] * 0.12, np.tile(q, (len(c), 1))) >= 0; free[0] += (side > 0) & ~hit; free[1] += (side < 0) & ~hit
        front, back = (np.bincount(lab, free[i] * area) for i in (0, 1)); bad = back > front * ratio + 1e-3 * np.bincount(lab, area); flip = bad[lab]
        if flip.any():
            v = np.unique(s.t[flip]); own = np.zeros(len(s.p), bool); own[v] = True; shared = np.zeros(len(s.p), bool); shared[np.unique(s.t[~flip])] = True; assert not (own & shared).any()
            s.n[v] *= -1; s.t[flip] = s.t[flip][:, ::-1]; fixed += int(flip.sum())
    return fixed


def far_lod(model, tris, share=dict(Paint=0.55, Glass=0.12)):
    """Дальний LOD: краска, стекло и остальное упрощаются по отдельности, поэтому окна держат контур, а нормали и цвет
    переносятся с исходной поверхности - блики остаются гладкими и на грубой сетке."""
    import fast_simplification
    from scipy.spatial import cKDTree
    parts = model.parts[0]; groups = [[n] for n in share if n in parts]; rest = [n for n in parts if n not in share]; groups += [rest] if rest else []; left = 1 - sum(share.get(g[0], 0) for g in groups if g[0] in share); out = Model('far')
    for g in groups:
        P, N, T, M, C, U, o = [], [], [], [], [], [], 0
        for i, n in enumerate(g): q = parts[n]; P.append(q.p); N.append(q.n); T.append(q.t + o); M.append(np.full(len(q.t), i)); C.append(q.c); U.append(q.uv); o += len(q.p)
        P, N, T, M, C, U = map(np.concatenate, (P, N, T, M, C, U)); mesh = trimesh.Trimesh(P, T, process=False); smp, fi = trimesh.sample.sample_surface(mesh, 24000, seed=1); w = trimesh.triangles.points_to_barycentric(mesh.triangles[fi], smp); w = np.nan_to_num(np.clip(w, 0, 1), nan=1 / 3); sn = (N[T[fi]] * w[..., None]).sum(1); sc = (C[T[fi]] * w[..., None]).sum(1)
        p, inv = np.unique(np.round(P, 2), axis=0, return_inverse=True); t = inv.reshape(-1)[T]; t = t[(t[:, 0] != t[:, 1]) & (t[:, 1] != t[:, 2]) & (t[:, 0] != t[:, 2])]; goal = int(tris * (share[g[0]] if g[0] in share else left))
        v, t = fast_simplification.simplify(p.astype(np.float32), t.astype(np.int64), target_count=goal, agg=7) if len(t) > goal else (p, t); v = v.astype(float); tree = cKDTree(smp); V = v[t]; mid = V.mean(1, keepdims=True); face = np.cross(V[:, 1] - V[:, 0], V[:, 2] - V[:, 0]); ok = np.linalg.norm(face, axis=1) > 1e-3; V, mid, face = V[ok], mid[ok], face[ok]
        if not len(V): continue
        face /= np.linalg.norm(face, axis=1, keepdims=True); near = tree.query((V * 0.85 + mid * 0.15).reshape(-1, 3), k=6)[1]; f3 = np.repeat(face, 3, 0); d = np.einsum('ijk,ik->ij', sn[near], f3); pick = near[np.arange(len(near)), np.argmax(d - 0.02 * np.arange(6), 1)]; n = sn[pick]; bad = np.einsum('ij,ij->i', n, f3) < 0.25; n[bad] = f3[bad]; n /= np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-6); src = tree.query(mid[:, 0])[1]
        for i, name in enumerate(g):
            k = M[fi[src]] == i
            if k.any(): kk = np.repeat(k, 3); out.add(name, Surf(V[k].reshape(-1, 3), n[kk], np.arange(k.sum() * 3).reshape(-1, 3), np.repeat(U[T[fi[src[k]], 0]], 3, 0), sc[pick[kk]]))
    return out


def _implicit(f, ext, cell, target):
    from skimage.measure import marching_cubes
    import fast_simplification
    a = np.arange(-ext, ext + cell, cell); G = np.stack(np.meshgrid(a, a, a, indexing='ij'), -1); v, t, _, _ = marching_cubes(f(G).astype(np.float32), 0.0); v = v * cell - ext
    if len(t) > target: v, t = fast_simplification.simplify(v.astype(np.float32), t.astype(np.int64), target_count=target, agg=3)
    s = Surf(v.astype(float), np.zeros_like(v, float), t); g = np.stack([f(s.p + e) - f(s.p - e) for e in np.eye(3) * 0.2], -1); s.n = g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)
    gn = np.cross(s.p[t[:, 1]] - s.p[t[:, 0]], s.p[t[:, 2]] - s.p[t[:, 0]]); fl = np.einsum('ij,ij->i', gn, s.n[t].sum(1)) < 0; s.t[fl] = s.t[fl][:, [0, 2, 1]]
    return s.recompute_normals(38)


def bake_ao(models, extra=(), rays=96, reach=130.0, floor=True, seed=3):
    """AO лучами в вершины. models - что запекаем, extra - только заслоняют. Земля учитывается как плоскость y = 0."""
    allp, allt, o = [], [], 0
    for m in list(models) + list(extra):
        for name, s in m.parts[0].items():
            if name in ('Glass', 'Lens'): continue
            allp.append(s.p); allt.append(s.t + o); o += len(s.p)
    if floor:
        allp.append(np.array([[-900, 0, -900], [900, 0, -900], [900, 0, 900], [-900, 0, 900.0]])); allt.append(np.array([[0, 2, 1], [0, 3, 2]]) + o)
    ray = trimesh.ray.ray_pyembree.RayMeshIntersector(trimesh.Trimesh(np.concatenate(allp), np.concatenate(allt), process=False)); rng = np.random.default_rng(seed)
    u = rng.random((rays, 2)); r = np.sqrt(u[:, 0]); th = 2 * np.pi * u[:, 1]; loc = np.c_[r * np.cos(th), r * np.sin(th), np.sqrt(1 - u[:, 0])]
    for m in models:
        for name, s in m.parts[0].items():
            n = s.n; t = np.cross(n, np.where(np.abs(n[:, 1:2]) < 0.9, [[0, 1.0, 0]], [[1.0, 0, 0]])); t /= np.maximum(np.linalg.norm(t, axis=1, keepdims=True), 1e-9); b = np.cross(n, t)
            acc = np.zeros(len(n))
            for l in loc:
                d = t * l[0] + b * l[1] + n * l[2]; ids = np.zeros(len(n)); hit = ray.intersects_first(s.p + n * 0.35, d) >= 0
                if hit.any():
                    loc_h, ri, _ = ray.intersects_location((s.p + n * 0.35)[hit], d[hit], multiple_hits=False); dist = np.full(hit.sum(), reach); dist[ri] = np.linalg.norm(loc_h - (s.p + n * 0.35)[hit][ri], axis=1); ids[np.nonzero(hit)[0]] = np.clip(1 - dist / reach, 0, 1) ** 0.5
                acc += ids
            yield m, name, np.clip(1 - acc / rays, 0, 1)


def build(spec, level=0, target=9000, cell=2.0, cabin=True):
    b = Builder(spec, level, target, cell)
    if spec.get('extras'): spec['extras'](b, geo, part)
    b.arches(); b.glazing(); b.lamps()
    if spec.get('grille'): b.grille(spec['grille'], spec.get('grille_bars', 6), 3.0, frame=True)
    if spec.get('intake'): b.grille(spec['intake'], spec.get('intake_bars', 4), 4.0)
    if spec.get('side_intake') and level < 2: b.grille(spec['side_intake'], 3, 2.5, facing=Z * 0.96 + X * 0.28)
    b.panels(); b.trim(); b.small()
    if cabin and level == 1 and spec.get('cabin') is not None: b.cabin()
    return b, b.finish()


PREVIEW = dict(Paint=((0.42, 0.03, 0.025), 0.05, 1.0), Glass=((0.012, 0.014, 0.016), 0.06, 1.0), Lens=((0.3, 0.32, 0.34), 0.05, 1.0), Plate=((0.8, 0.8, 0.8), 0.04, 0.3))


def preview_model(m, transparent=True):
    """Делит Parts по цвету на псевдоматериалы для просмотра."""
    out = Model('p'); mats = dict(PREVIEW)
    for name, s in m.parts[0].items():
        if name == 'Lens' and transparent: continue
        if name in ('Parts', 'Rubber'):
            key = np.round(np.c_[s.c[s.t[:, 0], :], s.uv[s.t[:, 0], :1]], 3); u, inv = np.unique(key, axis=0, return_inverse=True)
            for i, k in enumerate(u):
                nm = f'{name}{i}'; out.add(nm, s.select(inv.reshape(-1) == i)); metal = k[4] > 0.5; mats[nm] = (tuple(k[:3] * (0.25 if metal else 1)), tuple(k[:3] * 0.9) if metal else 0.04, float(np.clip(1.15 - k[3], 0.05, 1)))
        else: out.add(name, s)
    fix = {k: (v[0], v[1] if np.ndim(v[1]) else (v[1],) * 3, v[2]) for k, v in mats.items()}
    return out, fix
