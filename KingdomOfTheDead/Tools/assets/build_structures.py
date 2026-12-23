"""Недостающие в комплекте модели построек. Метры, перёд = -Y, опора в центре низа, UV в атласе Veyrholm_BuiltHeritage (4x4).

KD_Heart, KD_Foundation, KD_Camp_1…5, KD_Palisade, KD_Palisade_Gate, KD_Watchtower, KD_Farm, KD_Stable, KD_Porch, KD_Axe, KD_Pickaxe, KD_StoneAxe, KD_StonePickaxe, KD_Campfire, KD_FishTrap, KD_Meat.
Запуск: python build_structures.py <выходная папка> [папка для контрольных рендеров] [атлас.png] [имена через запятую]
"""
import math, os, random, sys
import bpy, bmesh
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
OUT = args[0]
PREVIEW = args[1] if len(args) > 1 else None
ATLAS = args[2] if len(args) > 2 else None
ONLY = args[3].split(',') if len(args) > 3 else None
os.makedirs(OUT, exist_ok=True)

# Ячейки атласа: (столбец, строка сверху)
LIGHTWOOD, PLANKS, STRAW, MOSS = (0, 0), (1, 0), (2, 0), (3, 0)
TILE_RED, TILE_CLAY, MASONRY, IRON = (0, 1), (1, 1), (2, 1), (3, 1)
PLASTER, STONE, SLATE_L, SLATE_D = (0, 2), (1, 2), (2, 2), (3, 2)
WOOD_RED, WOOD, WOOD_DARK, SAND = (0, 3), (1, 3), (2, 3), (3, 3)
rng = random.Random(7)


class Part:
    """Одна отдельная деталь (объект) со своей точкой опоры."""

    def __init__(self, name, pivot=(0, 0, 0), material='VH_BuiltHeritage'):
        self.name, self.pivot, self.material = name, Vector(pivot), material
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new('UVMap')

    def face(self, pts, cell, axis=None, tile=1.6):
        vs = [self.bm.verts.new(Vector(p)) for p in pts]
        f = self.bm.faces.new(vs)
        n = Vector(f.normal) if f.normal.length else (vs[1].co - vs[0].co).cross(vs[2].co - vs[1].co)
        n.normalize()
        # u вдоль длинной стороны детали (волокна дерева в атласе идут по горизонтали, кроме PLANKS)
        u = Vector(axis).normalized() if axis is not None else (vs[1].co - vs[0].co).normalized()
        u = (u - n * u.dot(n))
        u = u.normalized() if u.length > 1e-5 else (vs[1].co - vs[0].co).normalized()
        v = n.cross(u)
        if cell == PLANKS:
            u, v = v, u
        pu, pv = [p.co.dot(u) for p in vs], [p.co.dot(v) for p in vs]
        lu, lv = max(pu) - min(pu), max(pv) - min(pv)
        su, sv = min(0.92, lu / tile), min(0.92, lv / tile)
        ou, ov = rng.uniform(0.04, 0.96 - su), rng.uniform(0.04, 0.96 - sv)
        for loop, a, b in zip(f.loops, pu, pv):
            x = ou + (0 if lu < 1e-6 else (a - min(pu)) / lu * su)
            y = ov + (0 if lv < 1e-6 else (b - min(pv)) / lv * sv)
            loop[self.uv].uv = ((cell[0] + x) / 4, 1 - (cell[1] + 1 - y) / 4)
        return f

    def box(self, size, at, cell, rot=(0, 0, 0), taper=1.0, top=None, jitter=0.0, tile=1.6):
        sx, sy, sz = [s / 2 for s in size]
        m = Matrix.Translation(Vector(at)) @ Matrix.Rotation(rot[2], 4, 'Z') @ Matrix.Rotation(rot[1], 4, 'Y') @ Matrix.Rotation(rot[0], 4, 'X')
        j = lambda: rng.uniform(-jitter, jitter)
        c = [m @ Vector((x * (taper if z > 0 else 1) + j(), y * (taper if z > 0 else 1) + j(), z + j() * 0.5))
             for z in (-sz, sz) for x, y in ((-sx, -sy), (sx, -sy), (sx, sy), (-sx, sy))]
        long_axis = m.to_3x3() @ Vector([(1, 0, 0), (0, 1, 0), (0, 0, 1)][max(range(3), key=lambda i: size[i])])
        for q in ((0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (3, 2, 1, 0)):
            self.face([c[i] for i in q], cell, long_axis, tile)
        self.face([c[i] for i in (4, 5, 6, 7)], top or cell, long_axis, tile)
        return self

    def prism(self, sides, r0, r1, z0, z1, at, cell, cap=None, twist=0.0, tip=False, jitter=0.0, tile=1.6, lean=(0, 0)):
        ring = lambda r, z, lx, ly: [Vector((at[0] + lx + (r + rng.uniform(-jitter, jitter)) * math.cos(twist + 2 * math.pi * i / sides),
                                             at[1] + ly + (r + rng.uniform(-jitter, jitter)) * math.sin(twist + 2 * math.pi * i / sides), z)) for i in range(sides)]
        a = ring(r0, z0, 0, 0)
        if tip:
            apex = Vector((at[0] + lean[0], at[1] + lean[1], z1))
            for i in range(sides):
                self.face([a[i], a[(i + 1) % sides], apex], cell, (0, 0, 1), tile)
            return self
        b = ring(r1, z1, *lean)
        for i in range(sides):
            self.face([a[i], a[(i + 1) % sides], b[(i + 1) % sides], b[i]], cell, (0, 0, 1), tile)
        self.face(b, cap or cell, (1, 0, 0), tile)
        self.face(list(reversed(a)), cell, (1, 0, 0), tile)
        return self

    def beam(self, a, b, w, cell, h=None):
        a, b = Vector(a), Vector(b)
        d = b - a
        rot = d.to_track_quat('X', 'Z').to_matrix().to_4x4()
        m = Matrix.Translation((a + b) / 2) @ rot
        L, W, H = d.length / 2, w / 2, (h or w) / 2
        c = [m @ Vector((x, y, z)) for z in (-H, H) for x, y in ((-L, -W), (L, -W), (L, W), (-L, W))]
        for q in ((0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (3, 2, 1, 0), (4, 5, 6, 7)):
            self.face([c[i] for i in q], cell, d)
        return self

    def build(self, parent):
        self.bm.verts.ensure_lookup_table()
        bmesh.ops.translate(self.bm, verts=self.bm.verts, vec=-self.pivot)
        # Обход вершин в face() уже задаёт нормали наружу; автопересчёт для несшитых граней дал бы вывернутые.
        self.bm.normal_update()
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for p in me.polygons:
            p.use_smooth = False
        mat = bpy.data.materials.get(self.material) or bpy.data.materials.new(self.material)
        me.materials.append(mat)
        o = bpy.data.objects.new(self.name, me)
        o.location = self.pivot
        o.parent = parent
        bpy.context.scene.collection.objects.link(o)
        return o


def log(p, x, y, height, r, cell=WOOD, lean=(0, 0)):
    """Заострённое бревно частокола, уходящее в землю на 0.45 м (для неровного грунта)."""
    tw = rng.uniform(0, 1)
    p.prism(6, r * 1.06, r, -0.45, height - 0.38, (x, y), cell, twist=tw, jitter=0.008, lean=lean)
    p.prism(6, r, 0, height - 0.38, height, (x + lean[0], y + lean[1]), LIGHTWOOD, twist=tw, tip=True)


def heart():
    b = Part('KD_Heart_Body')
    b.prism(8, 1.5, 1.42, -0.5, 0.18, (0, 0), MASONRY, cap=STONE, twist=math.pi / 8, jitter=0.02)
    b.prism(8, 1.08, 1.0, 0.18, 0.42, (0, 0), MASONRY, cap=STONE, twist=math.pi / 8, jitter=0.015)
    b.prism(8, 0.5, 0.36, 0.42, 0.83, (0, 0), STONE, twist=math.pi / 8)
    b.prism(8, 0.44, 0.44, 0.78, 0.88, (0, 0), IRON, twist=math.pi / 8)
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        c, s = math.cos(a), math.sin(a)
        path = [(0.92, 0.3), (1.0, 1.05), (0.86, 1.75), (0.52, 2.3)]
        for (r0, z0), (r1, z1), w in zip(path, path[1:], (0.3, 0.25, 0.18)):
            b.beam((c * r0, s * r0, z0), (c * r1, s * r1, z1), w, WOOD_DARK, w)
        b.beam((c * 0.985, s * 0.985, 0.98), (c * 1.0, s * 1.0, 1.14), 0.36, IRON, 0.31)
        b.beam((c * 0.56, s * 0.56, 2.22), (c * 0.42, s * 0.42, 2.5), 0.12, IRON, 0.12)
        b.box((0.2, 0.2, 0.34), (c * 1.24, s * 1.24, 0.34), STONE, rot=(0, 0, a), taper=0.7, jitter=0.02)
    crystal = Part('KD_Heart_Crystal', pivot=(0, 0, 1.5), material='KD_HeartGlow')
    tw = 0.3
    ring = [Vector((0.34 * math.cos(tw + i * math.pi / 3), 0.34 * math.sin(tw + i * math.pi / 3), 1.42 + (0.05 if i % 2 else -0.05))) for i in range(6)]
    up = [Vector((v.x * 0.72, v.y * 0.72, 1.78)) for v in ring]
    for i in range(6):
        n = (i + 1) % 6
        crystal.face([ring[i], ring[n], up[n], up[i]], TILE_RED)
        crystal.face([up[i], up[n], (0, 0, 2.16)], TILE_CLAY)
        crystal.face([ring[n], ring[i], (0, 0, 0.94)], TILE_RED)
    return [b, crystal]


def foundation():
    b = Part('KD_Foundation_Body')
    w = 4.0
    for sx, sy, lx, ly in ((0, -1, w, 0.5), (0, 1, w, 0.5), (-1, 0, 0.5, w - 1.0), (1, 0, 0.5, w - 1.0)):
        b.box((lx, ly, 1.0), (sx * (w / 2 - 0.25), sy * (w / 2 - 0.25), -0.18), MASONRY, jitter=0.012)
    for i in range(8):
        b.box((w - 0.9, 0.36, 0.1), (rng.uniform(-0.02, 0.02), -1.33 + i * 0.38, 0.3 + rng.uniform(-0.008, 0.008)), WOOD if i % 3 else LIGHTWOOD)
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.box((0.62, 0.62, 0.36), (sx * 1.72, sy * 1.72, 0.26), STONE, taper=0.86, jitter=0.02)
    return [b]


def palisade():
    b = Part('KD_Palisade_Body')
    n = 10
    for i in range(n):
        x = -1.5 + 3.0 * (i + 0.5) / n
        log(b, x, rng.uniform(-0.02, 0.02), 2.35 + rng.uniform(-0.12, 0.16), 0.158, WOOD if i % 4 else WOOD_RED, (rng.uniform(-0.03, 0.03), rng.uniform(-0.03, 0.03)))
    for z in (0.62, 1.6):
        b.beam((-1.48, 0.2, z + 0.03), (1.48, 0.2, z - 0.02), 0.13, WOOD_DARK, 0.17)
        for x in (-1.1, -0.35, 0.45, 1.15):
            b.box((0.06, 0.42, 0.06), (x, 0.06, z), IRON)
    b.beam((-0.9, 1.0, -0.2), (-0.9, 0.18, 1.5), 0.14, WOOD_DARK)
    b.beam((0.9, 1.0, -0.2), (0.9, 0.18, 1.5), 0.14, WOOD_DARK)
    return [b]


def gate():
    b = Part('KD_Palisade_Gate_Body')
    for x in (-1.32, 1.32):
        b.prism(8, 0.22, 0.2, -0.5, 2.71, (x, 0), WOOD_DARK, cap=LIGHTWOOD, jitter=0.01)
        b.prism(8, 0.26, 0.26, 2.2, 2.34, (x, 0), IRON)
    b.beam((-1.6, 0, 2.62), (1.6, 0, 2.62), 0.24, WOOD, 0.26)
    b.beam((-1.6, 0.0, 2.9), (0, 0, 3.12), 0.2, WOOD_RED, 0.12)
    b.beam((0, 0.0, 3.12), (1.6, 0, 2.9), 0.2, WOOD_RED, 0.12)
    hinge = (-1.1, 0, 0)
    d = Part('KD_Palisade_Gate_Leaf', pivot=hinge)
    for i in range(6):
        d.box((0.355, 0.1, 2.28), (-0.92 + i * 0.367, 0, 1.24), WOOD if i % 2 else WOOD_RED, jitter=0.006)
    for z in (0.5, 1.95):
        d.box((2.16, 0.07, 0.17), (0, -0.08, z), WOOD_DARK)
        d.box((0.7, 0.03, 0.09), (-0.75, -0.125, z), IRON)
    d.beam((-0.95, -0.08, 0.55), (0.95, -0.08, 1.9), 0.07, WOOD_DARK, 0.16)
    d.box((0.09, 0.16, 0.24), (0.86, -0.1, 1.2), IRON)
    return [b, d]


def tower():
    b = Part('KD_Watchtower_Body')
    base, top, deck = 1.25, 0.98, 3.3
    for sx in (-1, 1):
        for sy in (-1, 1):
            b.beam((sx * base, sy * base, -0.5), (sx * top, sy * top, deck + 1.95), 0.24, WOOD_DARK)
            b.box((0.62, 0.62, 0.75), (sx * base, sy * base, -0.02), MASONRY, taper=0.82, top=STONE, jitter=0.015)
    for k in range(4):
        c, s = [(0, -1), (1, 0), (0, 1), (-1, 0)][k]
        p = lambda t, z, r: ((s * t * r + c * r) if c else t * r * 1.0, (c * t * r + s * r) if s else t * r * 1.0, z)
        lo, hi = base - 0.08, top + 0.06
        b.beam(p(-1, 0.5, lo), p(1, 2.95, hi), 0.12, WOOD)
        if k != 0:
            b.beam(p(1, 0.5, lo), p(-1, 2.95, hi), 0.12, WOOD)
        b.beam(p(-1.3, deck - 0.12, hi), p(1.3, deck - 0.12, hi), 0.18, WOOD)
        if k != 0:
            b.beam(p(-1.25, deck + 0.95, hi + 0.18), p(1.25, deck + 0.95, hi + 0.18), 0.12, WOOD)
            b.beam(p(-1.25, deck + 0.5, hi + 0.18), p(1.25, deck + 0.5, hi + 0.18), 0.09, WOOD_RED)
    for i in range(7):
        b.box((2.6, 0.34, 0.09), (0, -1.1 + i * 0.367, deck + 0.02), WOOD if i % 2 else LIGHTWOOD)
    for sx in (-0.26, 0.26):
        b.beam((sx, -1.85, -0.3), (sx, -1.22, deck + 0.75), 0.09, WOOD)
    for i in range(10):
        z = 0.15 + i * 0.35
        b.box((0.62, 0.07, 0.07), (0, -1.79 + 0.6 * z / 3.9, z), LIGHTWOOD)
    eave, z0, z1 = 1.55, deck + 1.9, deck + 2.95
    corners = [(-eave, -eave, z0), (eave, -eave, z0), (eave, eave, z0), (-eave, eave, z0)]
    for i in range(4):
        b.face([corners[i], corners[(i + 1) % 4], (0, 0, z1)], SLATE_D, Vector(corners[(i + 1) % 4]) - Vector(corners[i]), 2.4)
    b.face(list(reversed([(x, y, z - 0.07) for x, y, z in corners])), WOOD_DARK)
    for i in range(4):
        n = (i + 1) % 4
        b.face([tuple(Vector(corners[i]) - Vector((0, 0, 0.07))), tuple(Vector(corners[n]) - Vector((0, 0, 0.07))), corners[n], corners[i]], WOOD_DARK)
    b.prism(6, 0.05, 0.03, z1 - 0.1, z1 + 0.55, (0, 0), IRON)
    return [b]


def farm():
    """Огород за плетнём: проход насквозь, по бокам поднятые грядки в дощатых коробах, на каждой своя культура."""
    b = Part('KD_Farm_Body')
    # Утоптанный проход и земля между грядками.
    b.box((4.56, 3.56, 0.5), (0, 0, -0.21), WOOD_DARK, jitter=0.012, tile=3)
    for i in range(6):
        b.box((0.62 + rng.uniform(-0.06, 0.06), 0.4, 0.05), (rng.uniform(-0.05, 0.05), -1.5 + i * 0.6, 0.05), STONE, rot=(0, 0, rng.uniform(-0.2, 0.2)), taper=0.88, jitter=0.02, tile=1.2)
    beds = []
    for sx in (-1, 1):
        for i in range(4):
            x, y, w, d = sx * 1.32, -1.29 + i * 0.86, 1.56, 0.6
            beds.append((x, y, sx, i))
            b.box((w, d, 0.22), (x, y, 0.13), WOOD_RED, taper=0.93, jitter=0.015, tile=2.0)
            for sy in (-1, 1):
                b.box((w + 0.1, 0.055, 0.2), (x, y + sy * (d / 2 + 0.02), 0.1), WOOD if (i + sy) % 2 else LIGHTWOOD, jitter=0.006)
            for ex in (-1, 1):
                b.box((0.055, d + 0.06, 0.2), (x + ex * (w / 2 + 0.03), y, 0.1), WOOD, jitter=0.006)
                for sy in (-1, 1):
                    b.box((0.075, 0.075, 0.34), (x + ex * (w / 2 + 0.03), y + sy * (d / 2 + 0.02), 0.09), WOOD_DARK, jitter=0.005)
    # Плетень: колья и лозы, спереди и сзади калитки без створок.
    X, Y, GAP = 2.32, 1.82, 0.6
    runs = [((-X, -Y), (-GAP, -Y)), ((GAP, -Y), (X, -Y)), ((-X, Y), (-GAP, Y)), ((GAP, Y), (X, Y)), ((-X, -Y), (-X, Y)), ((X, -Y), (X, Y))]
    for (x0, y0), (x1, y1) in runs:
        n = max(3, round(math.hypot(x1 - x0, y1 - y0) / 0.42))
        dx, dy = (x1 - x0) / n, (y1 - y0) / n
        nx, ny = (-dy / math.hypot(dx, dy), dx / math.hypot(dx, dy))
        for k in range(n + 1):
            h = rng.uniform(0.92, 1.04)
            b.prism(5, 0.042, 0.032, -0.45, h, (x0 + dx * k, y0 + dy * k), WOOD, cap=LIGHTWOOD, twist=rng.uniform(0, 1), lean=(rng.uniform(-0.02, 0.02), rng.uniform(-0.02, 0.02)))
        for row in range(6):
            z = 0.16 + row * 0.13
            cell = (WOOD, LIGHTWOOD, WOOD_RED)[row % 3]
            for k in range(n):
                s0, s1 = (1 if (k + row) % 2 else -1), (-1 if (k + row) % 2 else 1)
                o = 0.05
                b.beam((x0 + dx * k + nx * o * s0, y0 + dy * k + ny * o * s0, z + rng.uniform(-0.012, 0.012)),
                       (x0 + dx * (k + 1) + nx * o * s1, y0 + dy * (k + 1) + ny * o * s1, z + rng.uniform(-0.012, 0.012)), 0.04, cell, 0.1)
    for sy in (-1, 1):
        for sx in (-1, 1):
            b.box((0.13, 0.13, 1.75), (sx * GAP, sy * Y, 0.42), WOOD_DARK, jitter=0.008)
            b.prism(5, 0.1, 0.0, 1.29, 1.42, (sx * GAP, sy * Y), LIGHTWOOD, tip=True)
    b.beam((-GAP - 0.18, -Y, 1.2), (GAP + 0.18, -Y, 1.22), 0.09, WOOD, 0.11)
    # Бочка с водой и лейка у калитки, пугало над задней грядкой.
    b.prism(10, 0.2, 0.2, 0.02, 0.5, (-0.93, 1.66), WOOD, cap=SLATE_D)
    for z in (0.12, 0.38):
        b.prism(10, 0.212, 0.212, z, z + 0.05, (-0.93, 1.66), IRON)
    sx, sy = 1.5, 1.29
    b.prism(5, 0.035, 0.03, 0.1, 1.72, (sx, sy), WOOD)
    b.beam((sx - 0.5, sy, 1.3), (sx + 0.5, sy, 1.34), 0.05, WOOD_DARK)
    b.box((0.4, 0.2, 0.5), (sx, sy, 1.12), WOOD_RED, taper=0.86, jitter=0.02)
    for q in (-1, 1):
        b.box((0.32, 0.13, 0.15), (sx + q * 0.34, sy, 1.32), WOOD_RED, jitter=0.015)
        b.prism(5, 0.05, 0.0, 1.3, 1.36, (sx + q * 0.55, sy), STRAW, tip=True, jitter=0.02)
    b.prism(8, 0.12, 0.13, 1.44, 1.7, (sx, sy), STRAW, jitter=0.01)
    b.prism(9, 0.27, 0.25, 1.67, 1.71, (sx, sy), WOOD_DARK)
    b.prism(8, 0.13, 0.0, 1.71, 1.93, (sx, sy), WOOD_DARK, tip=True, lean=(0.05, 0.02))

    crops = Part('KD_Farm_Crops', pivot=(0, 0, 0.22))

    def both(pts, cell):
        crops.face(pts, cell)
        crops.face(list(reversed(pts)), cell)

    def leaf(x, y, a, reach, rise, width, cell, z=0.23):
        out, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0)) * width
        foot, knee, tip = Vector((x, y, z)), Vector((x, y, z + rise * 0.75)) + out * reach * 0.5, Vector((x, y, z + rise)) + out * reach
        both([foot + side * 0.35, foot - side * 0.35, knee - side, knee + side], cell)
        both([knee + side, knee - side, tip], cell)

    for x, y, sx, i in beds:
        kind = (i + (0 if sx < 0 else 2)) % 4
        if kind == 0:      # капуста
            for k in range(4):
                cx, cy = x - 0.57 + k * 0.38, y + rng.uniform(-0.04, 0.04)
                crops.prism(7, 0.09, 0.03, 0.22, 0.4, (cx, cy), MOSS, twist=rng.uniform(0, 1), jitter=0.012, tile=3)
                for q in range(6):
                    leaf(cx, cy, q * math.pi / 3 + rng.uniform(-0.2, 0.2), 0.19, 0.13, 0.085, MOSS)
        elif kind == 1:    # пшеница
            for k in range(11):
                for r in (-0.17, 0.0, 0.17):
                    cx, cy, h = x - 0.68 + k * 0.136 + rng.uniform(-0.03, 0.03), y + r + rng.uniform(-0.03, 0.03), rng.uniform(0.62, 0.8)
                    a = rng.uniform(0, 3.14)
                    side = Vector((math.cos(a), math.sin(a), 0)) * 0.035
                    lean = Vector((rng.uniform(-0.06, 0.06), rng.uniform(-0.06, 0.06), 0))
                    foot, top = Vector((cx, cy, 0.22)), Vector((cx, cy, 0.22 + h)) + lean
                    both([foot - side * 0.4, foot + side * 0.4, top - Vector((0, 0, 0.2)) + side * 0.5, top - Vector((0, 0, 0.2)) - side * 0.5], STRAW)
                    both([top - Vector((0, 0, 0.22)) - side * 1.3, top - Vector((0, 0, 0.22)) + side * 1.3, top], STRAW)
        elif kind == 2:    # морковь и репа: низкая ботва
            for k in range(8):
                for r in (-0.13, 0.13):
                    cx, cy = x - 0.65 + k * 0.186, y + r
                    for q in range(3):
                        leaf(cx, cy, q * 2.1 + rng.uniform(0, 1), 0.11, 0.24, 0.035, MOSS)
        else:              # бобы на кольях
            for k in range(4):
                cx = x - 0.57 + k * 0.38
                crops.prism(4, 0.018, 0.014, 0.2, 1.12, (cx, y), LIGHTWOOD, lean=(rng.uniform(-0.03, 0.03), 0))
                for q in range(9):
                    leaf(cx, y, q * 2.4, 0.13, 0.06, 0.06, MOSS, 0.3 + q * 0.085)
    return [b, crops]


def stable():
    b = Part('KD_Stable_Body')
    w, d = 5.2, 3.4
    for x in (-w / 2 + 0.15, 0, w / 2 - 0.15):
        b.beam((x, -d / 2 + 0.15, -0.5), (x, -d / 2 + 0.15, 2.75), 0.22, WOOD_DARK)
        b.beam((x, d / 2 - 0.15, -0.5), (x, d / 2 - 0.15, 2.15), 0.22, WOOD_DARK)
        b.beam((x, -d / 2 - 0.05, 2.8), (x, d / 2 + 0.05, 2.18), 0.16, WOOD)
        b.box((0.42, 0.42, 0.5), (x, -d / 2 + 0.15, -0.05), STONE, taper=0.85)
    b.box((w - 0.1, 0.1, 2.0), (0, d / 2 - 0.12, 0.98), PLANKS, tile=2.0)
    for sx in (-1, 1):
        b.box((0.1, d - 0.4, 1.35), (sx * (w / 2 - 0.13), 0.05, 0.66), PLANKS, tile=2.0)
    b.box((0.08, d - 1.0, 1.2), (0, 0.2, 0.6), PLANKS, tile=2.0)
    e, zf, zb = 0.35, 3.02, 2.2
    x0, x1, yf, yb = -w / 2 - e, w / 2 + e, -d / 2 - 0.5, d / 2 + 0.4
    seg = 4
    for i in range(seg):
        a, c = x0 + (x1 - x0) * i / seg, x0 + (x1 - x0) * (i + 1) / seg
        ym, zm = (yf + yb) / 2, (zf + zb) / 2
        b.face([(a, yf, zf), (c, yf, zf), (c, ym, zm), (a, ym, zm)], TILE_CLAY, (1, 0, 0), 2.0)
        b.face([(a, ym, zm), (c, ym, zm), (c, yb, zb), (a, yb, zb)], TILE_RED, (1, 0, 0), 2.0)
    t = 0.1
    b.face([(x0, yb, zb - t), (x1, yb, zb - t), (x1, yf, zf - t), (x0, yf, zf - t)], WOOD_DARK, (1, 0, 0), 3)
    for q in (((x0, yf), (x1, yf)), ((x1, yf), (x1, yb)), ((x1, yb), (x0, yb)), ((x0, yb), (x0, yf))):
        z = lambda y: zf if y == yf else zb
        (ax, ay), (bx, by) = q
        b.face([(ax, ay, z(ay) - t), (bx, by, z(by) - t), (bx, by, z(by)), (ax, ay, z(ay))], WOOD_DARK)
    b.box((1.5, 0.5, 0.42), (-1.25, 1.1, 0.2), WOOD, jitter=0.01)
    b.box((1.3, 0.34, 0.12), (-1.25, 1.1, 0.42), STRAW, jitter=0.03)
    b.prism(9, 0.62, 0.42, 0, 0.55, (1.35, 0.7), STRAW, jitter=0.05)
    b.prism(9, 0.4, 0, 0.55, 0.86, (1.35, 0.7), STRAW, tip=True)
    return [b]


def porch():
    """Крыльцо хижины: начало координат у кромки порога, ступени идут вниз и вперёд. Нижние прячутся в землю, поэтому подходит к любому перепаду."""
    b = Part('KD_Porch_Body')
    rise, run = 0.18, 0.3
    steps = 10
    for i in range(steps):
        y, z = -run * i, -rise * (i + 1)
        b.box((1.46, run + 0.05, 0.08), (rng.uniform(-0.015, 0.015), y - run / 2 - 0.02, z - 0.04), WOOD if i % 2 else LIGHTWOOD, jitter=0.006)
        b.box((1.34, 0.05, rise), (0, y - 0.03, z + rise / 2 - 0.04), WOOD_DARK)
    for sx in (-1, 1):
        b.beam((sx * 0.7, 0.06, -0.3), (sx * 0.7, -run * steps - 0.04, -rise * steps - 0.36), 0.1, WOOD_DARK, 0.34)
        b.prism(8, 0.075, 0.065, -2.0, 0.92, (sx * 0.78, -run * 3.1), WOOD_RED, cap=LIGHTWOOD)
        b.beam((sx * 0.78, 0.02, 1.0), (sx * 0.78, -run * 3.1 - 0.1, 0.8), 0.07, WOOD, 0.09)
    return [b]


def tool(kind):
    b = Part(f'KD_{kind}_Body')
    b.beam((0, 0, -0.18), (0, 0, 0.62), 0.042, WOOD, 0.05)
    b.beam((0, 0, -0.12), (0, 0, 0.02), 0.052, WOOD_DARK, 0.06)
    if kind == 'Axe':
        pts = [(-0.05, 0.5), (0.05, 0.47), (0.2, 0.38), (0.235, 0.55), (0.2, 0.68), (0.05, 0.6), (-0.05, 0.59)]
        th = lambda x: 0.026 if x < 0.1 else 0.004
        front, back = [(x, -th(x), z) for x, z in pts], [(x, th(x), z) for x, z in pts]
        b.face(front, IRON)
        b.face(list(reversed(back)), IRON)
        for i in range(len(pts)):
            n = (i + 1) % len(pts)
            b.face([front[n], front[i], back[i], back[n]], SLATE_L)
    else:
        for s in (-1, 1):
            b.beam((0, 0, 0.57), (s * 0.17, 0, 0.55), 0.045, IRON, 0.055)
            b.beam((s * 0.16, 0, 0.552), (s * 0.33, 0, 0.47), 0.026, SLATE_L, 0.032)
        b.box((0.075, 0.07, 0.085), (0, 0, 0.57), IRON)
    return [b]


def stone_tool(kind):
    """Первые инструменты: колотый камень, привязанный к суковатой палке. Лезвие там же, где у железных, — удар у них общий."""
    b = Part(f'KD_Stone{kind}_Body')
    b.beam((0.004, 0, -0.18), (-0.006, 0, 0.24), 0.046, WOOD, 0.052)
    b.beam((-0.006, 0, 0.23), (0.002, 0, 0.66), 0.041, WOOD, 0.047)
    b.beam((0, 0, -0.10), (0, 0, 0.01), 0.056, STRAW, 0.062)
    if kind == 'Axe':
        pts = [(-0.095, 0.535), (-0.03, 0.488), (0.085, 0.452), (0.19, 0.418), (0.236, 0.55), (0.182, 0.664), (0.07, 0.642), (-0.05, 0.628)]
        half = [0.026, 0.04, 0.043, 0.010, 0.004, 0.010, 0.040, 0.034]
        front, back = [(x, -h, z) for (x, z), h in zip(pts, half)], [(x, h, z) for (x, z), h in zip(pts, half)]
        for side, sign in ((front, 1), (back, -1)):
            hub = (0.055, -0.052 * sign, 0.553)
            for i in range(len(side)):
                a, c = side[i], side[(i + 1) % len(side)]
                b.face([hub, a, c] if sign > 0 else [hub, c, a], SLATE_L if i in (3, 4) else STONE)
        for i in range(len(pts)):
            n = (i + 1) % len(pts)
            b.face([front[n], front[i], back[i], back[n]], SLATE_L)
    else:
        for s in (-1, 1):
            b.beam((0, 0, 0.575), (s * 0.175, 0, 0.552), 0.066, STONE, 0.078)
            b.beam((s * 0.16, 0, 0.556), (s * 0.262, 0, 0.508), 0.048, STONE, 0.056)
            b.beam((s * 0.25, 0, 0.516), (s * 0.333, 0, 0.468), 0.026, SLATE_L, 0.034)
    # верёвка крест-накрест
    for z, w in ((0.498, 0.026), (0.632, 0.024)):
        b.box((0.066, 0.072, w), (0, 0, z), STRAW)
    for s in (-1, 1):
        for y in (-0.052, 0.052):
            b.beam((-0.036 * s, y, 0.492), (0.036 * s, y, 0.64), 0.012, STRAW, 0.022)
    return [b]


def camp(level):
    """Военный лагерь: палатка, чучела, щиты для лучников, стойка с оружием. С уровнем вокруг встают ограда, жаровни, камень и стяги.

    Места снаряжения — те же, что в Core/Villagers/CampRules.cs: x вправо, z к фасаду. Здесь это (-x, -y).
    """
    b = Part('KD_Camp_Body')

    def at(x, z, h=0.0):
        return Vector((-x, -z, h))

    def sheet(pts, cell, inside=None, t=0.035, tile=1.6):
        """Полотнище с изнанкой: обход точек — против часовой, если смотреть снаружи."""
        q = [Vector(p) for p in pts]
        n = (q[1] - q[0]).cross(q[2] - q[1]).normalized()
        low = [p - n * t for p in q]
        b.face(q, cell, tile=tile)
        b.face(list(reversed(low)), inside or cell, tile=tile)
        for i in range(len(q)):
            j = (i + 1) % len(q)
            b.face([q[i], low[i], low[j], q[j]], cell, tile=tile)

    def cloth(x, z, w, h, top, cell, trim, tail=True):
        """Стяг на древке: полотнище с хвостом, крестовина и золотой шар."""
        b.prism(6, 0.045, 0.035, 0.0, top, at(x, z), WOOD_DARK)
        b.prism(6, 0.0, 0.06, top, top + 0.05, at(x, z), LIGHTWOOD)
        b.prism(6, 0.06, 0.0, top + 0.05, top + 0.15, at(x, z), LIGHTWOOD, tip=True)
        b.beam(at(x - w / 2 - 0.06, z + 0.05, top - 0.12), at(x + w / 2 + 0.06, z + 0.05, top - 0.12), 0.045, WOOD)
        hi, lo = top - 0.12, top - 0.12 - h
        y = z + 0.075
        pts = [at(x + w / 2, y, hi), at(x - w / 2, y, hi), at(x - w / 2, y, lo), at(x, y + 0.02, lo + (0.18 if tail else 0)), at(x + w / 2, y, lo)]
        for order in (pts, list(reversed(pts))):
            shift = Vector((0, -0.012 if order is pts else 0.012, 0))
            b.face([p + shift for p in reversed(order)], cell)
        b.box((w * 0.98, 0.07, 0.07), at(x, y, hi - 0.10), trim)
        b.box((w * 0.20, 0.07, h * 0.42), at(x, y, hi - h * 0.45), trim)
        b.box((w * 0.55, 0.074, 0.085), at(x, y, hi - h * 0.38), trim)

    royal = level >= 4
    canvas, stripe, flag = PLASTER, TILE_RED, TILE_RED
    # ---- земля: утоптанная площадка, дорожки у снарядов
    b.box((8.86, 7.46, 0.5), (0, 0, -0.21), SAND, jitter=0.012, tile=4)
    for x in (-3.4, -1.7, 0.0):
        b.prism(9, 0.92, 0.86, 0.02, 0.055, at(x, 1.6), STRAW, twist=rng.uniform(0, 1), jitter=0.06, tile=3)
    b.box((2.4, 1.3, 0.05), at(3.05, 3.1, 0.045), LIGHTWOOD, jitter=0.02, tile=3)

    # ---- палатка: конёк вдоль фасада, полы входа откинуты
    cx, cz, W, D = -1.3, -1.95, 5.2, 2.9
    x0, x1, z0, z1 = cx - W / 2, cx + W / 2, cz - D / 2, cz + D / 2
    ridge, eave = 2.95 + 0.12 * (level >= 3), 1.45
    out = 0.16
    sheet([at(x0 - out, z1 + out, eave - 0.12), at(x0 - out, cz, ridge), at(x1 + out, cz, ridge), at(x1 + out, z1 + out, eave - 0.12)], canvas, WOOD_DARK)
    sheet([at(x0 - out, z0 - out, eave - 0.12), at(x0 - out, cz, ridge), at(x1 + out, cz, ridge), at(x1 + out, z0 - out, eave - 0.12)][::-1], canvas, WOOD_DARK)
    n = 3 if level < 3 else 5
    for i in range(n):          # цветные полосы на скатах
        a = x0 - out + (W + 2 * out) * (i + 0.5) / n
        w = 0.34 if level < 3 else 0.30
        for s in (1, -1):
            far, up = cz + s * (D / 2 + out), Vector((0, 0, 0.022))
            q = [at(a - w / 2, far, eave - 0.12) + up, at(a - w / 2, cz, ridge) + up, at(a + w / 2, cz, ridge) + up, at(a + w / 2, far, eave - 0.12) + up]
            b.face(q if s > 0 else q[::-1], stripe, (0, 0, 1))
    for s in (1, -1):           # зубчатый край ската
        teeth = 13
        for i in range(teeth):
            a, c = x0 - out + (W + 2 * out) * i / teeth, x0 - out + (W + 2 * out) * (i + 1) / teeth
            y = cz + s * (D / 2 + out)
            q = [at(a, y, eave - 0.10), at(c, y, eave - 0.10), at((a + c) / 2, y, eave - 0.34)]
            b.face(q if s < 0 else q[::-1], stripe if i % 2 else canvas)
            b.face(q[::-1] if s < 0 else q, stripe if i % 2 else canvas)
    # стены: зад, бока до конька, перёд с проёмом
    sheet([at(x0, z0, 0), at(x1, z0, 0), at(x1, z0, eave), at(x0, z0, eave)], canvas, WOOD_DARK)
    for x, s in ((x0, -1), (x1, 1)):
        q = [at(x, z0, 0), at(x, z1, 0), at(x, z1, eave), at(x, cz, ridge - 0.06), at(x, z0, eave)]
        sheet(q if s > 0 else q[::-1], canvas, WOOD_DARK)
        b.box((0.03, 0.5, 0.5), at(x + s * 0.03, cz, 1.62), stripe, rot=(math.pi / 4, 0, 0))
    gap = 0.75
    for s in (-1, 1):
        a, c = (x0, cx - gap) if s < 0 else (cx + gap, x1)
        sheet([at(a, z1, 0), at(c, z1, 0), at(c, z1, eave), at(a, z1, eave)][::-1], canvas, WOOD_DARK)
        # откинутая пола у входа
        e = cx + s * gap
        q = [at(e, z1 + 0.02, eave), at(e, z1 + 0.02, 0.03), at(e + s * 0.62, z1 + 0.42, 0.03), at(e + s * 0.16, z1 + 0.10, eave)]
        b.face(q, stripe)
        b.face(q[::-1], canvas)
    b.box((1.5, 0.05, eave), at(cx, z1 - 0.5, eave / 2), WOOD_DARK)          # темнота внутри
    b.box((1.45, 0.45, 0.28), at(cx, z1 - 0.22, 0.17), WOOD_RED, jitter=0.02)     # сундук у входа
    b.box((1.5, 0.1, 0.09), at(cx, z1 + 0.02, eave - 0.02), WOOD)
    for x in (x0 - 0.05, x1 + 0.05):
        b.prism(6, 0.05, 0.045, 0, ridge + 0.32, at(x, cz), WOOD_DARK)
        b.prism(6, 0.075, 0.0, ridge + 0.32, ridge + 0.48, at(x, cz), LIGHTWOOD if not royal else SAND, tip=True)
        for s in (-1, 1):       # растяжки
            foot = at(x + (0.36 if x > cx else -0.36), cz + s * (D / 2 + 0.24), 0.02)
            b.beam(at(x, cz + s * 0.05, ridge - 0.05), foot, 0.022, STRAW)
            b.prism(5, 0.035, 0.0, -0.1, 0.24, foot, WOOD, tip=True)

    # ---- чучела для меча
    for i, x in enumerate((-3.4, -1.7, 0.0)):
        z = 1.6
        b.prism(6, 0.055, 0.05, -0.3, 1.62, at(x, z), WOOD_DARK)
        b.beam(at(x - 0.52, z, 1.24), at(x + 0.52, z, 1.27), 0.07, WOOD)
        b.prism(8, 0.17, 0.21, 0.72, 1.06, at(x, z), STRAW, jitter=0.012)
        b.prism(8, 0.21, 0.15, 1.06, 1.38, at(x, z), STRAW, jitter=0.012)
        for h in (0.80, 1.02, 1.26):
            b.prism(8, 0.216, 0.216, h, h + 0.045, at(x, z), WOOD_DARK)
        b.prism(8, 0.10, 0.125, 1.42, 1.58, at(x, z), STRAW, jitter=0.008)
        b.prism(8, 0.125, 0.07, 1.58, 1.72, at(x, z), STRAW, jitter=0.008)
        if level >= 2:          # шлем на чучеле
            b.prism(8, 0.142, 0.135, 1.60, 1.69, at(x, z), IRON)
            b.prism(8, 0.135, 0.0, 1.69, 1.86, at(x, z), IRON, tip=True)
        for s in (-1, 1):
            b.prism(6, 0.065, 0.055, 1.19, 1.33, at(x + s * 0.5, z), STRAW, jitter=0.01)

    # ---- щиты-мишени: соломенный круг на козлах
    def disc(centre, normal, r, thick, cell, face, sides=14):
        n = Vector(normal).normalized()
        u = n.cross(Vector((0, 0, 1))).normalized()
        v = u.cross(n)
        c = Vector(centre)
        front = [c + (u * math.cos(2 * math.pi * k / sides) + v * math.sin(2 * math.pi * k / sides)) * r + n * thick for k in range(sides)]
        back = [p - n * thick * 2 for p in front]
        turn = (front[1] - front[0]).cross(front[2] - front[1]).dot(n) > 0
        b.face(front if turn else front[::-1], face, tile=3)
        b.face(back[::-1] if turn else back, cell, tile=3)
        for k in range(sides):
            j = (k + 1) % sides
            q = [front[j], front[k], back[k], back[j]]
            b.face(q if turn else q[::-1], cell)
    for x in (2.4, 3.7):
        z, h = -2.9, 1.15
        for s in (-1, 1):
            b.beam(at(x + s * 0.46, z + 0.16, -0.05), at(x + s * 0.12, z - 0.06, 1.82), 0.075, WOOD_DARK)
        b.beam(at(x, z - 0.85, -0.05), at(x, z - 0.06, 1.72), 0.07, WOOD_DARK)
        b.beam(at(x - 0.42, z + 0.10, 0.56), at(x + 0.42, z + 0.10, 0.56), 0.07, WOOD)
        face = Vector((0, -1, 0.16))
        disc(at(x, z + 0.14, h), face, 0.52, 0.09, STRAW, STRAW)
        for r, cell, d in ((0.40, PLASTER, 0.104), (0.28, TILE_RED, 0.112), (0.15, PLASTER, 0.120), (0.07, TILE_RED, 0.128)):
            disc(at(x, z + 0.14, h), face, r, d, cell, cell, 12)
        for k in range(3):      # застрявшие стрелы
            p = at(x + rng.uniform(-0.25, 0.25), z + 0.26, h + rng.uniform(-0.22, 0.22))
            b.beam(p, p + Vector((rng.uniform(-0.06, 0.06), -0.42, rng.uniform(0.02, 0.10))), 0.018, LIGHTWOOD)

    # ---- стойка с мечами, копьями и щитами
    rx, r0, r1 = 1.35, 0.55, 2.25
    for z in (r0, r1):
        for s in (-1, 1):
            b.beam(at(rx + s * 0.26, z, -0.05), at(rx, z, 1.18), 0.07, WOOD_DARK)
    b.beam(at(rx, r0 - 0.12, 1.12), at(rx, r1 + 0.12, 1.12), 0.085, WOOD)
    b.beam(at(rx - 0.12, r0 - 0.05, 0.34), at(rx - 0.12, r1 + 0.05, 0.34), 0.07, WOOD)
    for i in range(5):
        z = r0 + 0.2 + i * 0.32
        if i % 2:               # копьё
            b.beam(at(rx - 0.20, z, 0.04), at(rx + 0.02, z, 2.02), 0.035, LIGHTWOOD)
            tip = at(rx + 0.03, z, 2.02)
            b.prism(4, 0.05, 0.0, 2.02, 2.26, (tip.x, tip.y), IRON, tip=True)
        else:                   # меч остриём вниз
            b.beam(at(rx - 0.18, z, 0.16), at(rx - 0.04, z, 1.06), 0.055, IRON, 0.018)
            b.beam(at(rx - 0.05, z - 0.12, 1.03), at(rx - 0.05, z + 0.12, 1.03), 0.035, WOOD_DARK)
            b.beam(at(rx - 0.04, z, 1.05), at(rx - 0.01, z, 1.26), 0.035, WOOD_DARK)
    for z in ((0.95, 1.85) if level < 3 else (0.75, 1.4, 2.05)):
        disc(at(rx + 0.22, z, 0.62), (-1, 0, 0.35), 0.29, 0.03, WOOD_RED, WOOD_RED if z < 1.5 else SLATE_D, 10)
        disc(at(rx + 0.22, z, 0.62), (-1, 0, 0.35), 0.09, 0.055, IRON, IRON, 8)

    # ---- бочка со стрелами и ящики у стрельбища
    b.prism(9, 0.21, 0.23, 0.0, 0.62, at(4.05, 1.3), WOOD, cap=WOOD_DARK)
    for h in (0.10, 0.44):
        b.prism(9, 0.236, 0.236, h, h + 0.05, at(4.05, 1.3), IRON)
    for k in range(9):
        a, r = rng.uniform(0, 6.28), rng.uniform(0.02, 0.14)
        p = at(4.05 + r * math.cos(a), 1.3 + r * math.sin(a), 0.5)
        q = p + Vector((rng.uniform(-0.08, 0.08), rng.uniform(-0.08, 0.08), 0.55))
        b.beam(p, q, 0.018, LIGHTWOOD)
        b.box((0.05, 0.02, 0.12), q, PLASTER if k % 2 else TILE_RED, rot=(0, 0, a))

    # ---- ограда по бокам и сзади: верёвка на кольях, потом тын, потом каменный цоколь
    X, Z = 4.36, 3.66
    runs = [((-X, 1.2), (-X, -Z)), ((-X, -Z), (X, -Z)), ((X, -Z), (X, 1.2))]
    for (xa, za), (xb, zb) in runs:
        L = math.hypot(xb - xa, zb - za)
        if level == 1:
            n = round(L / 1.2)
            for k in range(n + 1):
                x, z = xa + (xb - xa) * k / n, za + (zb - za) * k / n
                b.prism(5, 0.05, 0.04, -0.5, 0.95, at(x, z), WOOD, cap=LIGHTWOOD, twist=rng.uniform(0, 1))
                if k:
                    px, pz = xa + (xb - xa) * (k - 1) / n, za + (zb - za) * (k - 1) / n
                    for h in (0.42, 0.80):
                        m = at((x + px) / 2, (z + pz) / 2, h - 0.07)
                        b.beam(at(px, pz, h), m, 0.028, STRAW)
                        b.beam(m, at(x, z, h), 0.028, STRAW)
        else:
            n = round(L / 0.30)
            base = 0.45 if level >= 4 else 0.0
            for k in range(n + 1):
                x, z = xa + (xb - xa) * k / n, za + (zb - za) * k / n
                h = rng.uniform(1.02, 1.16) + base * 0.35
                b.prism(5, 0.085, 0.075, -0.5 if not base else base - 0.1, h, at(x, z), (WOOD, WOOD_DARK, WOOD_RED)[k % 3], twist=rng.uniform(0, 1))
                b.prism(5, 0.075, 0.0, h, h + 0.17, at(x, z), LIGHTWOOD, tip=True)
            for h in (0.52 + base * 0.5, 0.88 + base * 0.35):
                b.beam(at(xa, za, h), at(xb, zb, h), 0.05, WOOD_DARK)
            if base:
                blocks = round(L / 0.62)
                for k in range(blocks):
                    t = (k + 0.5) / blocks
                    x, z = xa + (xb - xa) * t, za + (zb - za) * t
                    w = L / blocks * 0.985
                    size = (w, 0.36, base + 0.5) if abs(za - zb) < 0.01 else (0.36, w, base + 0.5)
                    b.box(size, at(x, z, (base - 0.5) / 2 + rng.uniform(-0.015, 0.015)), MASONRY, jitter=0.012)
    # ---- столбы у входа и стяги
    for s in (-1, 1):
        if level >= 4:
            b.box((0.62, 0.62, 1.7), at(s * 4.08, 3.38, 0.6), MASONRY, taper=0.94, jitter=0.01)
            b.box((0.72, 0.72, 0.14), at(s * 4.08, 3.38, 1.5), STONE)
            if level >= 5:
                for q in (-1, 1):
                    for r in (-1, 1):
                        b.box((0.2, 0.2, 0.2), at(s * 4.08 + q * 0.24, 3.38 + r * 0.24, 1.66), STONE)
        top = 2.9 + 0.35 * (level >= 3) + 0.45 * (level >= 5)
        cloth(s * 4.08, 3.38, 0.72 if level < 3 else 0.82, 1.15 if level < 3 else 1.4, top, flag if s < 0 or level < 3 else SLATE_D, LIGHTWOOD if level < 3 else SAND)
    if level >= 3:              # жаровни
        for x, z in ((-4.0, 0.15), (1.75, -0.35)):
            for k in range(3):
                a = k * 2.094 + 0.4
                b.beam(at(x + 0.24 * math.cos(a), z + 0.24 * math.sin(a), 0), at(x + 0.13 * math.cos(a), z + 0.13 * math.sin(a), 0.72), 0.045, IRON)
            b.prism(8, 0.13, 0.27, 0.62, 0.86, at(x, z), IRON, cap=WOOD_DARK)
            for k in range(4):
                a = k * 1.571
                b.prism(4, 0.10, 0.0, 0.80, 1.16 + 0.05 * (k % 2), at(x + 0.09 * math.cos(a), z + 0.09 * math.sin(a)), TILE_CLAY if k % 2 else TILE_RED, tip=True)
    if level >= 4:              # доспех на стойке у палатки
        x, z = 1.0, -0.15
        b.prism(6, 0.05, 0.05, 0, 1.5, at(x, z), WOOD_DARK)
        b.prism(8, 0.17, 0.25, 0.75, 1.15, at(x, z), IRON)
        b.prism(8, 0.25, 0.13, 1.15, 1.36, at(x, z), IRON)
        b.prism(8, 0.13, 0.12, 1.46, 1.60, at(x, z), IRON)
        b.prism(8, 0.12, 0.0, 1.60, 1.78, at(x, z), IRON, tip=True)
        b.box((0.03, 0.26, 0.12), at(x, z, 1.80), TILE_RED)
    if level >= 5:              # стяг над палаткой
        b.prism(6, 0.05, 0.035, ridge - 0.2, ridge + 1.5, at(cx, cz), WOOD_DARK)
        b.prism(6, 0.07, 0.0, ridge + 1.5, ridge + 1.66, at(cx, cz), SAND, tip=True)
        q = [at(cx, cz, ridge + 1.42), at(cx, cz, ridge + 0.72), at(cx + 1.35, cz + 0.12, ridge + 0.98), at(cx + 0.95, cz + 0.05, ridge + 1.10), at(cx + 1.35, cz + 0.02, ridge + 1.34)]
        b.face(q, flag)
        b.face(q[::-1], flag)
    return [b]


def chunk(b, at, size, cell, bone=False, turn=0.0):
    """Кусок мяса: гранёный бочонок вдоль оси X; с костью — окорок."""
    x, y, z = at
    prev = None
    for s, r in ((-0.5, 0.45), (-0.28, 0.92), (0.12, 1.0), (0.5, 0.5)):
        ring = [Vector((x + s * size[0], y + size[1] / 2 * r * math.cos(k * math.pi / 3 + turn), z + size[2] / 2 * r * math.sin(k * math.pi / 3 + turn))) for k in range(6)]
        if prev:
            for k in range(6):
                n = (k + 1) % 6
                b.face([prev[k], prev[n], ring[n], ring[k]], cell)
        else:
            b.face(ring[::-1], cell)
        prev = ring
    b.face(prev, cell)
    if bone:
        b.beam((x + 0.42 * size[0], y, z), (x + 0.88 * size[0], y, z), 0.035, PLASTER)
        for s in (-1, 1):
            b.box((0.05, 0.045, 0.05), (x + 0.9 * size[0], y + s * 0.022, z), PLASTER)


def campfire():
    """Костёр: круг из камней, поленья шалашом, две рогатины и вертел. Мясо и угли — отдельные детали: их показывает игра."""
    b = Part('KD_Campfire_Body')
    b.prism(10, 0.56, 0.44, -0.06, 0.035, (0, 0), WOOD_DARK, cap=SLATE_D, jitter=0.02)
    for k in range(11):
        a = k * 2 * math.pi / 11 + rng.uniform(-0.05, 0.05)
        r, s = 0.56 + rng.uniform(-0.02, 0.03), rng.uniform(0.85, 1.15)
        b.box((0.20 * s, 0.27, 0.19 * s), (r * math.cos(a), r * math.sin(a), 0.055), (STONE, SLATE_L, STONE)[k % 3], rot=(rng.uniform(-0.12, 0.12), rng.uniform(-0.12, 0.12), a), taper=0.72, jitter=0.022)
    for k in range(6):
        a = k * math.pi / 3 + 0.2
        r = 0.34
        b.beam((r * math.cos(a), r * math.sin(a), 0.03), (0.05 * math.cos(a + 0.5), 0.05 * math.sin(a + 0.5), 0.36), 0.075, (WOOD_DARK, WOOD, WOOD_RED)[k % 3], 0.07)
    b.beam((-0.30, 0.10, 0.06), (0.30, -0.06, 0.07), 0.085, WOOD_DARK, 0.08)
    for s in (-1, 1):
        x = s * 0.70
        b.beam((x, 0, -0.35), (x, 0, 0.90), 0.055, WOOD, 0.055)
        for q in (-1, 1):
            b.beam((x, 0, 0.80), (x, q * 0.10, 0.99), 0.035, WOOD)
    b.beam((-0.82, 0, 0.92), (0.82, 0, 0.92), 0.028, WOOD_DARK, 0.028)
    b.beam((0.80, 0, 0.92), (0.80, 0, 0.80), 0.026, WOOD_DARK)
    # запасные поленья рядом
    for k, (y, z) in enumerate(((0.62, 0.05), (0.72, 0.05), (0.67, 0.13))):
        b.beam((-0.27, y, z), (0.24, y + 0.03, z), 0.085, (WOOD, WOOD_RED, WOOD_DARK)[k], 0.08)
    raw, done = Part('KD_Campfire_Raw', pivot=(0, 0, 0.92)), Part('KD_Campfire_Done', pivot=(0, 0, 0.92))
    for x, w in ((-0.36, 0.20), (-0.12, 0.23)):
        chunk(raw, (x, 0, 0.92), (w, 0.15, 0.14), TILE_RED, turn=0.3)
    for x, w in ((0.14, 0.22), (0.38, 0.19)):
        chunk(done, (x, 0, 0.92), (w, 0.14, 0.13), WOOD_DARK, turn=0.7)
        done.beam((x - 0.05, -0.066, 0.95), (x + 0.05, -0.070, 0.94), 0.016, WOOD_RED)
    coals = Part('KD_Campfire_Coals', material='KD_HeartGlow')
    for k in range(9):
        a, r = rng.uniform(0, 6.28), rng.uniform(0.02, 0.30)
        coals.box((0.09, 0.08, 0.05), (r * math.cos(a), r * math.sin(a), 0.055), TILE_CLAY if k % 2 else TILE_RED, rot=(0, 0, a), taper=0.6, jitter=0.012)
    return [b, raw, done, coals]


def fish(b, at, length, yaw, cell=SLATE_L, tilt=0.0):
    x, y, z = at
    m = Matrix.Translation(Vector(at)) @ Matrix.Rotation(yaw, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
    prof = ((-0.5, 0.02, 0.03), (-0.34, 0.085, 0.13), (-0.05, 0.10, 0.17), (0.28, 0.045, 0.07), (0.38, 0.02, 0.035))
    prev = None
    for s, w, h in prof:
        ring = [m @ Vector((s * length, w * length * cx, h * length * cz)) for cx, cz in ((0, -1), (1, 0), (0, 1), (-1, 0))]
        if prev:
            for k in range(4):
                n = (k + 1) % 4
                b.face([prev[k], prev[n], ring[n], ring[k]], cell if k in (1, 2) else PLASTER)
        prev = ring
    tail = [m @ Vector((0.36 * length, 0, 0)), m @ Vector((0.52 * length, 0, 0.11 * length)), m @ Vector((0.47 * length, 0, 0)), m @ Vector((0.52 * length, 0, -0.11 * length))]
    b.face(tail, cell)
    b.face(tail[::-1], cell)


def fishtrap():
    """Верша: мосток на сваях, рама с плетёной ловушкой, удочка и корзина. Рыба в корзине — отдельная деталь."""
    b = Part('KD_FishTrap_Body')
    for i in range(7):
        x = -0.96 + i * 0.32
        b.box((0.30, 1.05 + rng.uniform(-0.05, 0.05), 0.055), (x, 0.30 + rng.uniform(-0.02, 0.02), 0.16), (WOOD, LIGHTWOOD, WOOD_RED)[i % 3], jitter=0.008)
    for y in (-0.12, 0.72):
        b.beam((-1.08, y, 0.09), (1.08, y, 0.09), 0.09, WOOD_DARK, 0.09)
    for x in (-1.0, 1.0):
        for y in (-0.12, 0.72):
            b.prism(6, 0.07, 0.065, -1.4, 0.30, (x, y), WOOD_DARK, cap=LIGHTWOOD)
    # рама и плетёная верша, висит на верёвке над водой
    for x in (-0.86, 0.16):
        b.prism(6, 0.055, 0.045, -1.2, 1.62, (x, -0.55), WOOD, cap=LIGHTWOOD)
        b.beam((x, -0.14, 0.12), (x, -0.55, 0.80), 0.05, WOOD_DARK)
    b.beam((-1.0, -0.55, 1.55), (0.30, -0.55, 1.55), 0.065, WOOD_DARK)
    for x in (-0.62, -0.08):
        b.beam((x, -0.55, 1.55), (x, -0.55, 0.92), 0.018, STRAW)
    L, x0, zc, yc = 0.86, -0.78, 0.74, -0.55
    radii = (0.10, 0.17, 0.22, 0.23, 0.22)
    rings = [[Vector((x0 + L * i / 4, yc + r * math.cos(k * math.pi / 5), zc + r * math.sin(k * math.pi / 5))) for k in range(10)] for i, r in enumerate(radii)]
    for k in range(10):
        for i in range(4):
            b.beam(rings[i][k], rings[i + 1][k], 0.018, STRAW)
    for i in range(1, 5):
        for k in range(10):
            b.beam(rings[i][k], rings[i][(k + 1) % 10], 0.026, STRAW if i % 2 else LIGHTWOOD)
    # удочка в рогатке
    b.beam((0.72, 0.62, 0.16), (0.80, -1.30, 1.55), 0.030, LIGHTWOOD)
    b.beam((0.80, -1.30, 1.55), (0.81, -1.34, 0.30), 0.008, PLASTER)
    b.box((0.05, 0.05, 0.08), (0.81, -1.34, 0.30), TILE_RED)
    b.beam((0.73, 0.02, 0.10), (0.755, -0.02, 0.62), 0.045, WOOD_DARK)
    # корзина
    for k in range(3):
        b.prism(10, 0.235 + 0.02 * k, 0.25 + 0.02 * k, 0.19 + 0.095 * k, 0.28 + 0.095 * k, (-0.55, 0.36), STRAW if k % 2 else LIGHTWOOD, cap=WOOD_DARK)
    for k in range(10):
        a = k * math.pi / 5
        b.beam((-0.55 + 0.30 * math.cos(a), 0.36 + 0.30 * math.sin(a), 0.47), (-0.55 + 0.30 * math.cos(a + math.pi / 5), 0.36 + 0.30 * math.sin(a + math.pi / 5), 0.47), 0.045, STRAW, 0.07)
    catch = Part('KD_FishTrap_Catch')
    for x, y, z, yaw, tilt in ((-0.62, 0.32, 0.51, 0.4, 0.15), (-0.50, 0.42, 0.53, 2.2, -0.2), (-0.52, 0.30, 0.57, 1.3, 0.1), (0.10, 0.30, 0.225, 0.2, 0.0)):
        fish(catch, (x, y, z), 0.40, yaw, tilt=tilt)
    # Фасад смотрит на строителя, то есть на берег: рама с вершей — с другой стороны, над водой.
    for part in (b, catch):
        bmesh.ops.rotate(part.bm, verts=part.bm.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi, 3, 'Z'))
    return [b, catch]


def meat():
    """Добыча на земле: окорок и два куска на шкуре."""
    b = Part('KD_Meat_Body')
    b.prism(9, 0.33, 0.29, 0.0, 0.025, (0, 0), WOOD_RED, jitter=0.03)
    chunk(b, (-0.05, 0.05, 0.10), (0.30, 0.17, 0.15), TILE_RED, bone=True, turn=0.2)
    chunk(b, (0.02, -0.13, 0.075), (0.19, 0.13, 0.11), TILE_CLAY, turn=0.8)
    chunk(b, (-0.17, -0.10, 0.07), (0.16, 0.12, 0.10), TILE_RED, turn=0.5)
    return [b]


MODELS = {'KD_Heart': heart, 'KD_Foundation': foundation, 'KD_Palisade': palisade, 'KD_Palisade_Gate': gate, 'KD_Watchtower': tower,
          'KD_Farm': farm, 'KD_Stable': stable, 'KD_Porch': porch, 'KD_Axe': lambda: tool('Axe'), 'KD_Pickaxe': lambda: tool('Pickaxe'),
          'KD_StoneAxe': lambda: stone_tool('Axe'), 'KD_StonePickaxe': lambda: stone_tool('Pickaxe'), 'KD_Campfire': campfire, 'KD_FishTrap': fishtrap, 'KD_Meat': meat, **{f'KD_Camp_{n}': (lambda n=n: camp(n)) for n in range(1, 6)}}

for name, make in MODELS.items():
    if ONLY and name not in ONLY:
        continue
    rng.seed(name)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    objs = [p.build(root) for p in make()]
    bpy.context.view_layer.update()
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    dims = [round(max(p[i] for p in pts) - min(p[i] for p in pts), 2) for i in range(3)]
    print(f'{name:18s} tris={tris:4d} size={dims} zmin={min(p.z for p in pts):.2f} parts={[o.name for o in objs]}')
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx', use_selection=False, object_types={'EMPTY', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='-Z', axis_up='Y', bake_anim=False, mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False)
    if PREVIEW and ATLAS:
        sc = bpy.context.scene
        for mat in bpy.data.materials:
            mat.use_nodes = True
            nt = mat.node_tree
            bsdf = [n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'][0]
            if mat.name == 'KD_HeartGlow':
                bsdf.inputs['Base Color'].default_value = (.9, .16, .05, 1)
                bsdf.inputs['Emission Color'].default_value = (1, .25, .06, 1)
                bsdf.inputs['Emission Strength'].default_value = 2.2
            else:
                tex = nt.nodes.new('ShaderNodeTexImage')
                tex.image = bpy.data.images.load(ATLAS, check_existing=True)
                nt.links.new(tex.outputs[0], bsdf.inputs['Base Color'])
                bsdf.inputs['Roughness'].default_value = .9
            # как в игре: изнанка граней не рисуется, вывернутая грань сразу видна как дыра
            surf = [n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'][0]
            geo, hole, mix = nt.nodes.new('ShaderNodeNewGeometry'), nt.nodes.new('ShaderNodeBsdfTransparent'), nt.nodes.new('ShaderNodeMixShader')
            nt.links.new(geo.outputs['Backfacing'], mix.inputs[0])
            nt.links.new(bsdf.outputs[0], mix.inputs[1])
            nt.links.new(hole.outputs[0], mix.inputs[2])
            nt.links.new(mix.outputs[0], surf.inputs['Surface'])
        # крыльцо начинается у порога и спускается: земля под ним ниже
        bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, -0.8 if name == 'KD_Porch' else 0))
        g = bpy.data.materials.new('g')
        g.use_nodes = True
        g.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.09, .13, .06, 1)
        bpy.context.object.data.materials.append(g)
        sun = bpy.data.objects.new('s', bpy.data.lights.new('s', 'SUN'))
        sun.data.energy, sun.rotation_euler = 3.4, (.8, .25, .5)
        sc.collection.objects.link(sun)
        sc.world = bpy.data.worlds.new('w')
        sc.world.use_nodes = True
        sc.world.node_tree.nodes['Background'].inputs[0].default_value = (.3, .38, .46, 1)
        cam = bpy.data.objects.new('c', bpy.data.cameras.new('c'))
        sc.collection.objects.link(cam)
        sc.camera = cam
        r = max(dims) * (1.35 if max(dims) > 1 else 1.6)
        target = Vector((0, 0, (min(p.z for p in pts) + max(p.z for p in pts)) / 2 + (0 if max(dims) < 1 else .15)))
        cam.location = target + Vector((.62, -1.0, .42)) * r * 1.25
        cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.engine = 'CYCLES'
        sc.cycles.samples = 24
        sc.render.resolution_x = sc.render.resolution_y = 420
        sc.render.filepath = f'{PREVIEW}/{name}.png'
        bpy.ops.render.render(write_still=True)
