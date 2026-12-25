#!/usr/bin/env python3
"""Каменный горбатый мост с тремя арками на месте прежней плиты: клинчатый камень над пролётами, быки с волнорезами, низкие перила с тумбами.

Габариты прежние: 18 м в длину, 4 м в ширину, проход 3,2 м, настил у концов на 3,53 м над низом модели. Горб — та же кривая, что в Deck.Height.
Краски из Nature_Atlas. Запуск: python -I Tools/assets/build_bridge.py (нужен bpy)."""
import bpy, math, os, random
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = ROOT + "/Assets/Kingdom/Realms/FBX/"
HALF, PLANKS, RISE, SIDE, WAY, LOW = 9.0, 3.53, 0.95, 1.90, 1.62, 1.5
WALL, PALE, DARK, GREY = (0, 3), (3, 3), (1, 3), (2, 1)
GREY2 = (3, 1)
CELL = 1.6                                       # метров кладки в клетке атласа, ряд 0,2 м
ARCHES = [(-5.45, 1.62, 3.42), (0.0, 2.75, 4.02), (5.45, 1.62, 3.42)]   # середина, половина пролёта, верх свода
SPRING = 2.72                                    # пята свода: чуть ниже воды


def deck(y): t = max(-1.0, min(1.0, y / HALF)); return PLANKS + RISE * (1 - t * t) ** 2


def vault(y):
    """Низ кладки над этой точкой: свод в пролёте, дно в быке."""
    for c, half, top in ARCHES:
        if abs(y - c) < half: return SPRING + (top - SPRING) * math.sqrt(max(0.0, 1 - ((y - c) / half) ** 2)) ** 1.0
    return LOW


class Mesh:
    def __init__(self): self.v, self.f, self.uv = [], [], []

    def face(self, pts, uv):
        n = len(self.v); self.v += pts; self.f.append(tuple(range(n, n + len(pts)))); self.uv += uv

    def tile(self, cell, u, v): return ((cell[0] + min(.975, max(.025, u))) / 4, 1 - (cell[1] + 1 - min(.975, max(.025, v))) / 4)

    def quad(self, pts, cell, w, h, seed=0.0):
        """Плоский кусок w на h метров: a b c d — снизу слева против часовой снаружи."""
        u0, v0 = (seed * .37) % max(.001, 1 - min(1, w / CELL)), math.floor((seed * 5.1) % 8) / 8
        v0 = min(v0, max(0, 1 - h / CELL))
        U, V = min(1, w / CELL), min(1, h / CELL)
        self.face(pts, [self.tile(cell, u0, v0), self.tile(cell, u0 + U, v0), self.tile(cell, u0 + U, v0 + V), self.tile(cell, u0, v0 + V)])

    def box(self, x0, x1, y0, y1, z0, z1, cell, seed=0.0, skip="", rise=None):
        """rise — высота настила под концами: камень на горбе наклонён вместе с ним."""
        a, b = (rise(y0), rise(y1)) if rise else (0, 0)
        p = lambda x, y, z: (x, y, z + (a if y == y0 else b))
        w, d, h = x1 - x0, y1 - y0, z1 - z0
        if "w" not in skip: self.quad([p(x0, y1, z0), p(x0, y0, z0), p(x0, y0, z1), p(x0, y1, z1)], cell, d, h, seed)
        if "e" not in skip: self.quad([p(x1, y0, z0), p(x1, y1, z0), p(x1, y1, z1), p(x1, y0, z1)], cell, d, h, seed + 1)
        if "s" not in skip: self.quad([p(x0, y0, z0), p(x1, y0, z0), p(x1, y0, z1), p(x0, y0, z1)], cell, w, h, seed + 2)
        if "n" not in skip: self.quad([p(x1, y1, z0), p(x0, y1, z0), p(x0, y1, z1), p(x1, y1, z1)], cell, w, h, seed + 3)
        if "t" not in skip: self.quad([p(x0, y0, z1), p(x1, y0, z1), p(x1, y1, z1), p(x0, y1, z1)], cell, w, d, seed + 4)
        if "b" not in skip: self.quad([p(x0, y1, z0), p(x1, y1, z0), p(x1, y0, z0), p(x0, y0, z0)], cell, w, d, seed + 5)

    def save(self, name, lod):
        me = bpy.data.meshes.new("Body"); me.from_pydata(self.v, [], self.f); uv = me.uv_layers.new(name="UVMap")
        for i, c in enumerate(self.uv): uv.data[i].uv = c
        me.materials.append(bpy.data.materials.get("Veyrholm_Nature") or bpy.data.materials.new("Veyrholm_Nature"))
        me.validate(); me.update()
        o = bpy.data.objects.new("Body", me); root = bpy.data.objects.new(name, None)
        for x in (root, o): bpy.context.scene.collection.objects.link(x)
        o.parent = root
        path = f"{OUT}{name}_LOD{lod}.fbx"
        bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                                 bake_anim=False, mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)
        me.calc_loop_triangles(); print("==", os.path.basename(path), "треугольников", len(me.loop_triangles))


def clip(poly, z, keep_above):
    out = []
    for i, a in enumerate(poly):
        b = poly[(i + 1) % len(poly)]; ina, inb = (a[1] >= z) == keep_above or a[1] == z, (b[1] >= z) == keep_above or b[1] == z
        if ina: out.append(a)
        if ina != inb: k = (z - a[1]) / (b[1] - a[1]); out.append((a[0] + (b[0] - a[0]) * k, z))
    return out


def build(lod):
    bpy.ops.wm.read_factory_settings(use_empty=True); m, rng = Mesh(), random.Random(7)
    # Щёки моста: столбцы по пролётам, ряды кладки сквозные на всю длину.
    cuts = {-HALF, HALF}
    for c, half, top in ARCHES:
        n = (10 if half > 2 else 8) if lod == 0 else (6 if half > 2 else 4)
        cuts |= {round(c - half * math.cos(math.pi * i / n), 4) for i in range(n + 1)}
    line = sorted(cuts); full = [line[0]]
    for y in line[1:]:
        gap = y - full[-1]; n = max(1, math.ceil(gap / (1.1 if lod == 0 else 2.4))); full += [full[-1] + gap * (i + 1) / n for i in range(n)]
    for i in range(len(full) - 1):
        y0, y1 = full[i], full[i + 1]; mid = (y0 + y1) / 2; e = 1e-4
        inside = vault(mid) > LOW + .01; lo0, lo1 = (vault(y0 + e), vault(y1 - e)) if inside else (LOW, LOW)
        top0, top1 = deck(y0) - .02, deck(y1) - .02; column = [(y0, lo0), (y1, lo1), (y1, top1), (y0, top0)]
        z = LOW
        while z < max(top0, top1):
            band = clip(clip(column, z, True), z + CELL * .875, False)
            if len(band) > 2 and max(b[1] for b in band) - min(b[1] for b in band) > .004:
                shift = (i * .29) % max(.01, 1 - (y1 - y0) / CELL)
                uv = [m.tile(WALL, shift + (y - y0) / CELL, (h - z) / CELL + .0) for y, h in band]
                m.face([(SIDE, y, h) for y, h in band], uv)
                m.face([(-SIDE, y, h) for y, h in reversed(band)], uv[::-1])
            z += CELL * .875
        if inside:   # испод свода и вертикальные щёки быка под пятой
            for k in range(2 if lod == 0 else 1):
                n = 2 if lod == 0 else 1; x0, x1 = -SIDE + 2 * SIDE * k / n, -SIDE + 2 * SIDE * (k + 1) / n
                m.quad([(x0, y1, lo1), (x1, y1, lo1), (x1, y0, lo0), (x0, y0, lo0)], WALL, x1 - x0, abs(math.hypot(y1 - y0, lo1 - lo0)), i + k)
    for c, half, top in ARCHES:
        for s in (-1, 1):
            y = c + s * half
            pts = [(-SIDE, y, LOW), (SIDE, y, LOW), (SIDE, y, SPRING), (-SIDE, y, SPRING)]
            m.quad(pts if s > 0 else [pts[1], pts[0], pts[3], pts[2]], WALL, 1.5, SPRING - LOW, s)
    # Клинчатый камень: выступает из стены, соседние чуть разной длины и тона, замковый крупнее.
    for c, half, top in ARCHES:
        n = (15 if half > 2 else 9) if lod == 0 else (7 if half > 2 else 5)
        for k in range(n):
            a0, a1 = math.pi * k / n, math.pi * (k + 1) / n; key = k == n // 2
            deep = (.46 if key else .30 + .07 * (k % 2)) * (1 if half > 2 else .8)
            ring = lambda a, r: (c - math.cos(a) * (half + r), SPRING + math.sin(a) * (top - SPRING + r))
            p = [ring(a0, 0), ring(a1, 0), ring(a1, deep), ring(a0, deep)]
            limit = [min(q[1], deck(q[0]) + .02) for q in p]; p = [(q[0], z) for q, z in zip(p, limit)]
            cell = PALE if key or k % 3 == 1 else GREY2 if k % 3 == 0 else GREY; out = .08 if key else .05
            for s in (-1, 1):
                x, back = s * (SIDE + out), s * SIDE
                order = p if s > 0 else p[::-1]
                m.quad([(x, y, z) for y, z in order], cell, .5, .4, k + c)
                if lod == 0:
                    for i in range(4):
                        a, b = p[i], p[(i + 1) % 4]; side = [(x, a[0], a[1]), (back, a[0], a[1]), (back, b[0], b[1]), (x, b[0], b[1])]
                        m.quad(side if s > 0 else side[::-1], cell, .3, .06, k + i)
    # Быки: волнорез клином против течения с обеих сторон, с каменной крышкой.
    for y in (-(ARCHES[1][1] + (ARCHES[2][0] - ARCHES[2][1])) / 2, (ARCHES[1][1] + (ARCHES[2][0] - ARCHES[2][1])) / 2):
        w = .62
        for s in (-1, 1):
            base = [(s * SIDE, y - w), (s * (SIDE + .85), y), (s * SIDE, y + w)]; top = 3.42; tip = (s * SIDE, y, top + .62)
            for a, b in ((base[0], base[1]), (base[1], base[2])):
                q = [(*a, LOW), (*b, LOW), (*b, top), (*a, top)]; r = [(*a, top), (*b, top), tip]
                if s < 0: q, r = q[::-1], r[::-1]
                m.quad(q, WALL, 1.05, CELL * .95, y + s)
                m.face(r, [m.tile(PALE, .1, .1), m.tile(PALE, .7, .1), m.tile(PALE, .4, .6)])
    # Настил: крупный булыжник по горбу.
    n = 16 if lod == 0 else 8
    for i in range(n):
        y0, y1 = -HALF + 2 * HALF * i / n, -HALF + 2 * HALF * (i + 1) / n
        for k in range(3 if lod == 0 else 1):
            q = 3 if lod == 0 else 1; x0, x1 = -WAY + 2 * WAY * k / q, -WAY + 2 * WAY * (k + 1) / q
            m.quad([(x0, y0, deck(y0)), (x1, y0, deck(y0)), (x1, y1, deck(y1)), (x0, y1, deck(y1))], WALL if (i + k) % 5 else GREY, x1 - x0, y1 - y0, i * 1.7 + k)
    # Перила: низкая стенка, сверху отдельные плиты с щелями.
    n = 20 if lod == 0 else 8; step = 2 * HALF / n
    for s in (-1, 1):
        x0, x1 = sorted((s * WAY, s * SIDE))
        for i in range(n):
            y0, y1 = -HALF + step * i, -HALF + step * (i + 1)
            m.box(x0, x1, y0, y1, -.02, .60, WALL, i * 2.3 + s, skip="snbt", rise=deck)
            wide, lift, gap = (.05 + rng.uniform(0, .03), rng.uniform(0, .035), .018) if lod == 0 else (.06, .02, 0)
            m.box(x0 - wide, x1 + wide, y0 + gap, y1 - gap, .60, .74 + lift, (PALE, GREY, GREY2, PALE)[rng.randrange(4)], i * 1.3 + s, skip="b" if lod == 0 else "bsn", rise=deck)
        # Тумбы у въездов и над быками.
        for y in (-HALF + .26, -3.42, 3.42, HALF - .26):
            r = .27; c = s * (WAY + r); z = deck(y); tall = 1.12 if abs(y) > 5 else .95
            m.box(c - r, c + r, y - r, y + r, z - .1, z + tall, WALL, y, skip="bt")
            m.box(c - r - .06, c + r + .06, y - r - .06, y + r + .06, z + tall, z + tall + .13, PALE, y, skip="" if lod == 0 else "b")
            a = [(c - r, y - r), (c + r, y - r), (c + r, y + r), (c - r, y + r)]; tip = (c, y, z + tall + .40)
            for i in range(4): m.face([(*a[i], z + tall + .13), (*a[(i + 1) % 4], z + tall + .13), tip], [m.tile(PALE, .2, .2), m.tile(PALE, .6, .2), m.tile(PALE, .4, .5)])
    # Выступающие из кладки камни: стена не ровная плита.
    if lod == 0:
        for s in (-1, 1):
            for _ in range(26):
                y, z = rng.uniform(-8.6, 8.6), 0; low = max(vault(y - .3), vault(y + .3), 2.7); high = deck(y) - .15
                if low > LOW + .01 and low + .5 > high: continue
                z = rng.uniform(low + .35 if low > 2.71 else low, high) ; w, h = rng.uniform(.18, .34), rng.uniform(.10, .15)
                if any(abs(y - c) < half + .6 and z < top + .5 for c, half, top in ARCHES): continue
                x0, x1 = sorted((s * SIDE, s * (SIDE + rng.uniform(.025, .05))))
                m.box(x0, x1, y - w, y + w, z - h, z + h, (GREY, PALE, GREY2)[rng.randrange(3)], y, skip="w" if s > 0 else "e")
    m.save("KD_Bridge_Arch", lod)


for lod in (0, 1): build(lod)
