"""Звери Вейрхольма: олень, кабан, заяц и курица — свои сетки, скелеты и движения, одна общая палитра.

Гранёные формы в стиле героя и построек. Размеры в метрах игры, морда смотрит на −Y (в Unity — вперёд после доворота по костям Tail1 и Head).
Ноги ставятся обратной кинематикой: копыто в опоре едет назад ровно со скоростью шага, поэтому в игре не скользит.
Длина шага каждого движения печатается в конце и записана в Core/World/Wildlife.cs (BeastDef.WalkStride, RunStride).
Запуск: python build_animals.py <выходная папка>
"""
import math, os, sys
import bpy, bmesh
from mathutils import Matrix, Quaternion, Vector

OUT = (sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:])[0]
os.makedirs(OUT, exist_ok=True)
FPS = 30
AHEAD, SIDE, UP = Vector((0, -1, 0)), Vector((1, 0, 0)), Vector((0, 0, 1))   # SIDE — вправо от зверя, если смотреть сзади: левый борт отрицательный

# ---------------------------------------------------------------- палитра: строка на зверя
COAT, BELLY, DARK, HOOF, NOSE, EYE, HORN, EAR, MANE, PATCH, LEG, COMB, BEAK, WING, TAIL, WHITE = range(16)
ROWS = 4
PAINT = {
    'Deer': {COAT: '8a6443', BELLY: 'cdb796', DARK: '5f3d24', HOOF: '2e2621', NOSE: '2a201c', EYE: '16110f', HORN: 'cdb58a', EAR: 'c79a74', MANE: '6d4c33', PATCH: 'eadcc0', LEG: '77563b', WHITE: 'f0e6d2'},
    'Boar': {COAT: '55443a', BELLY: '6b574a', DARK: '2f2622', HOOF: '211b18', NOSE: '9b7566', EYE: '120e0c', HORN: 'e9dfc6', EAR: '43352d', MANE: '2b2220', PATCH: '6d5a4c', LEG: '3a2f29', WHITE: 'e9dfc6'},
    'Hare': {COAT: 'a88a63', BELLY: 'e9dcc4', DARK: '6b563e', HOOF: '8d7353', NOSE: '7d5148', EYE: '17110d', HORN: 'c0a27a', EAR: 'd8a996', MANE: '8c7150', PATCH: 'f2e9d8', LEG: '9a7d59', WHITE: 'f6efe2'},
    'Hen': {COAT: 'b0622e', BELLY: 'd08a4a', DARK: '4a2a1b', HOOF: 'd9a441', NOSE: 'd9a441', EYE: '140f0c', HORN: 'd9a441', EAR: 'f0e2c8', MANE: 'd59a4c', PATCH: '8a4524', LEG: 'd9a441', COMB: 'c4322a', BEAK: 'e0b050', WING: '8f4a24', TAIL: '2d3d36', WHITE: 'f1e8d6'},
}
NAMES = list(PAINT)


def clamp(x, a=0.0, b=1.0):
    return max(a, min(b, x))


def smooth(a, b, x):
    t = clamp((x - a) / (b - a))
    return t * t * (3 - 2 * t)


def palette(path):
    cell = 16
    img = bpy.data.images.new('Animals_Palette', 16 * cell, ROWS * cell, alpha=False)
    px = [1.0] * (16 * cell * ROWS * cell * 4)
    for row, name in enumerate(NAMES):
        for col in range(16):
            h = PAINT[name].get(col, '808080')
            r, g, b = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
            for y in range(cell):
                k = 0.70 + 0.42 * y / (cell - 1)
                for x in range(cell):
                    i = ((row * cell + y) * 16 * cell + col * cell + x) * 4
                    px[i:i + 3] = [min(1, r * k), min(1, g * k), min(1, b * k)]
    img.pixels = px
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()


# ---------------------------------------------------------------- сетка
class Mesh:
    def __init__(self, name):
        self.name, self.row = name, NAMES.index(name)
        self.verts, self.weights, self.faces = [], [], []

    def vert(self, p, w):
        total = sum(w.values())
        self.verts.append(Vector(p))
        self.weights.append({k: v / total for k, v in w.items() if v > 1e-3})
        return len(self.verts) - 1

    def face(self, ids, cell, centre, low, high):
        pts = [self.verts[i] for i in ids]
        n = Vector()
        for i in range(len(pts)):
            n += pts[i].cross(pts[(i + 1) % len(pts)])
        if n.dot(sum(pts, Vector()) / len(pts) - centre) < 0:
            ids = list(reversed(ids))
        self.faces.append((ids, cell, low, high))

    def loft(self, rings, cells, low, high, cap0=True, cap1=True):
        """rings: [(центр, [точки], веса)]. cells — краска: число, список по кольцам или функция(кольцо, сектор)."""
        rows = [[self.vert(p, w) for p in pts] for _, pts, w in rings]
        n = len(rows[0])
        paint = cells if callable(cells) else (lambda k, i: cells[k]) if isinstance(cells, list) else (lambda k, i: cells)
        for k in range(len(rows) - 1):
            centre = (rings[k][0] + rings[k + 1][0]) * 0.5
            for i in range(n):
                j = (i + 1) % n
                self.face([rows[k][i], rows[k][j], rows[k + 1][j], rows[k + 1][i]], paint(k, i), centre, low, high)
        middle = sum((r[0] for r in rings), Vector()) / len(rings)
        if cap0:
            self.face(rows[0], paint(0, 0), middle, low, high)
        if cap1:
            self.face(rows[-1], paint(len(rows) - 2, 0), middle, low, high)

    def hull(self, points, cell, w):
        bm = bmesh.new()
        for p in points:
            bm.verts.new(p)
        out = bmesh.ops.convex_hull(bm, input=bm.verts)
        bmesh.ops.delete(bm, geom=list({g for g in out['geom_interior'] + out['geom_unused'] if isinstance(g, bmesh.types.BMVert)}), context='VERTS')
        centre = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
        low, high = min(v.co.z for v in bm.verts), max(v.co.z for v in bm.verts)
        ids = {v: self.vert(v.co, w) for v in bm.verts}
        for f in bm.faces:
            self.face([ids[v] for v in f.verts], cell, centre, low, high)
        bm.free()

    def build(self, material, rig):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.verts, [], [f[0] for f in self.faces])
        uv = me.uv_layers.new(name='UVMap')
        for poly, (ids, cell, low, high) in zip(me.polygons, self.faces):
            poly.use_smooth = False
            for li, vi in zip(poly.loop_indices, ids):
                shade = clamp((self.verts[vi].z - low) / max(1e-4, high - low))
                uv.data[li].uv = ((cell + 0.5) / 16, (self.row + 0.08 + 0.84 * shade) / ROWS)
        me.materials.append(material)
        o = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(o)
        groups = {}
        for i, w in enumerate(self.weights):
            for name, value in w.items():
                if name not in groups:
                    groups[name] = o.vertex_groups.new(name=name)
                groups[name].add([i], value, 'REPLACE')
        o.parent = rig
        o.modifiers.new('Armature', 'ARMATURE').object = rig
        me.calc_loop_triangles()
        print(f'  {self.name}: {len(me.loop_triangles)} треугольников, {len(rig.data.bones)} костей')
        return o


def at(f, s, u):
    return AHEAD * f + SIDE * s + UP * u


def oval(centre, along, wide, tall, n=8, flat=0.85, phase=0.5, up=True):
    """Кольцо поперёк направления along: wide — вбок, tall — вверх, а у ног и рогов (up=False) — вперёд."""
    along = along.normalized()
    side = SIDE - along * SIDE.dot(along)
    side.normalize()
    top = along.cross(side).normalized()
    if top.dot(UP if up else AHEAD) < 0:
        top = -top
    pts = []
    for i in range(n):
        t = 2 * math.pi * (i + phase) / n
        c, s = math.cos(t), math.sin(t)
        pts.append(centre + side * (math.copysign(abs(c) ** flat, c) * wide) + top * (math.copysign(abs(s) ** flat, s) * tall))
    return pts


def tube(m, points, cells, n=8, flat=0.85, cap0=True, cap1=True, low=None, high=None):
    """points: [(место, полуширина, полувысота, веса)]."""
    rings = []
    whole = points[-1][0] - points[0][0]
    up = abs(whole.dot(AHEAD)) > abs(whole.z)
    for i, (p, a, b, w) in enumerate(points):
        d = points[min(len(points) - 1, i + 1)][0] - points[max(0, i - 1)][0]
        rings.append((p, oval(p, d, a, b, n, flat, 0.5, up), w))
    zs = [q.z for r in rings for q in r[1]]
    m.loft(rings, cells, min(zs) if low is None else low, max(zs) if high is None else high, cap0, cap1)


# ---------------------------------------------------------------- скелет и поза
class Rig:
    """Кости в метрах; поза задаётся мировыми поворотами вокруг суставов, как у героя."""

    def __init__(self, name, bones):
        self.name = name
        data = bpy.data.armatures.new('Rig')
        self.object = bpy.data.objects.new(name + '_Rig', data)
        bpy.context.scene.collection.objects.link(self.object)
        bpy.context.view_layer.objects.active = self.object
        bpy.ops.object.mode_set(mode='EDIT')
        for n, parent, head, tail in bones:
            b = data.edit_bones.new(n)
            b.head, b.tail = head, tail
            b.roll = 0
            if parent:
                b.parent = data.edit_bones[parent]
        bpy.ops.object.mode_set(mode='OBJECT')
        self.order = [b[0] for b in bones]
        self.parent = {b[0]: b[1] for b in bones}
        self.joint = {b[0]: Vector(b[2]) for b in bones}
        self.tail = {b[0]: Vector(b[3]) for b in bones}
        self.rest = {b.name: b.matrix_local.copy() for b in data.bones}
        for p in self.object.pose.bones:
            p.rotation_mode = 'QUATERNION'

    def clip(self, name, length, pose):
        """pose(t) → (сдвиг корня, {кость: поворот относительно родителя в мировых осях}, {кость: готовый мировой поворот})."""
        action = bpy.data.actions.new(name)
        self.object.animation_data_create()
        self.object.animation_data.action = action
        last = {}
        frames = int(round(length * FPS))
        for f in range(frames + 1):
            shift, turn, fixed = pose(f / FPS)
            world, place = {}, {}
            for n in self.order:
                p = self.parent[n]
                if p is None:
                    world[n], place[n] = turn.get(n, Quaternion()), self.joint[n] + shift
                else:
                    world[n] = fixed(n, place, world) if callable(fixed) and fixed(n, place, world) is not None else world[p] @ turn.get(n, Quaternion())
                    place[n] = place[p] + world[p] @ (self.joint[n] - self.joint[p])
                m = Matrix.Translation(place[n]) @ world[n].to_matrix().to_4x4() @ Matrix.Translation(-self.joint[n]) @ self.rest[n]
                bone = self.object.pose.bones[n]
                if p is None:
                    local = self.rest[n].inverted() @ m
                else:
                    pm = Matrix.Translation(place[p]) @ world[p].to_matrix().to_4x4() @ Matrix.Translation(-self.joint[p]) @ self.rest[p]
                    local = (self.rest[p].inverted() @ self.rest[n]).inverted() @ pm.inverted() @ m
                q = local.to_quaternion()
                if n in last and last[n].dot(q) < 0:
                    q.negate()
                last[n] = q
                bone.rotation_quaternion = q
                bone.keyframe_insert('rotation_quaternion', frame=f)
                bone.location = local.translation
                if p is None or n in ('Hips', 'Body'):
                    bone.keyframe_insert('location', frame=f)
        action.use_fake_user = True


def pitch(d):
    """Поворот вокруг поперечной оси: плюс — нос вниз."""
    return Quaternion(SIDE, math.radians(d))


def yaw(d):
    return Quaternion(UP, math.radians(d))


def roll(d):
    return Quaternion(AHEAD, math.radians(d))


def angle(v):
    """Угол направления в плоскости хода: 0 — вниз, плюс — вперёд."""
    return math.atan2(v.dot(AHEAD), -v.z)


class Leg:
    """Нога из трёх звеньев: бедро, голень и плюсна. bend: куда смотрит средний сустав, 1 — вперёд, −1 — назад."""

    def __init__(self, rig, names, bend):
        self.names, self.bend = names, bend
        self.points = [rig.joint[n] for n in names] + [rig.tail[names[2]]]
        self.l = [(b - a).length for a, b in zip(self.points, self.points[1:])]
        self.a = [angle(b - a) for a, b in zip(self.points, self.points[1:])]
        self.foot = self.points[3]

    def solve(self, hip, toe, shank):
        """hip, toe — мировые места, shank — угол плюсны. Возвращает мировые повороты трёх звеньев."""
        d3 = AHEAD * math.sin(shank) - UP * math.cos(shank)
        ankle = toe - d3 * self.l[2]
        v = ankle - hip
        f, u = v.dot(AHEAD), v.z
        dist = clamp(math.hypot(f, u), abs(self.l[0] - self.l[1]) + 0.002, self.l[0] + self.l[1] - 0.002)
        base = math.atan2(f, -u)
        k = math.acos(clamp((self.l[0] ** 2 + dist ** 2 - self.l[1] ** 2) / (2 * self.l[0] * dist), -1, 1))
        a1 = base + k * self.bend
        knee = Vector((math.sin(a1), -math.cos(a1))) * self.l[0]
        end = Vector((math.sin(base), -math.cos(base))) * dist
        a2 = math.atan2(end.x - knee.x, -(end.y - knee.y))
        return [Quaternion(SIDE, -(a - r)) for a, r in zip((a1, a2, shank), self.a)]


def stepping(phase, stance, stride, lift):
    """Место копыта за круг: (вперёд, вверх, доля переноса). Опора — ровно назад."""
    phase %= 1.0
    if phase < stance:
        return stride * stance * (0.5 - phase / stance), 0.0, 0.0
    t = (phase - stance) / (1 - stance)
    s = t * t * (3 - 2 * t)
    return stride * stance * (s - 0.5), math.sin(math.pi * t) * lift, t


# ---------------------------------------------------------------- четвероногие
class Beast:
    def __init__(self, name, g):
        self.g = g
        bones = [('Root', None, at(0, 0, 0), at(0.2, 0, 0)), ('Hips', 'Root', at(*g['hips']), at(*g['spine'])), ('Spine', 'Hips', at(*g['spine']), at(*g['chest'])),
                 ('Chest', 'Spine', at(*g['chest']), at(*g['neck'])), ('Neck', 'Chest', at(*g['neck']), at(*g['head'])), ('Head', 'Neck', at(*g['head']), at(*g['nose'])),
                 ('Tail1', 'Hips', at(*g['tail'][0]), at(*g['tail'][1]))]
        for s, tag in ((-1, 'L'), (1, 'R')):
            f, l, u = g['ear'][0]
            f2, l2, u2 = g['ear'][1]
            bones.append(('Ear_' + tag, 'Head', at(f, l * s, u), at(f2, l2 * s, u2)))
        for key, owner in (('F', 'Chest'), ('B', 'Hips')):
            pts = g[key]
            for s, tag in ((-1, 'L'), (1, 'R')):
                p = [at(f, l * s, u) for f, l, u in pts]
                bones += [(f'{key}{tag}_Upper', owner, p[0], p[1]), (f'{key}{tag}_Lower', f'{key}{tag}_Upper', p[1], p[2]), (f'{key}{tag}_Foot', f'{key}{tag}_Lower', p[2], p[3])]
        self.rig = Rig(name, bones)
        self.legs = {k: Leg(self.rig, [f'{k}_Upper', f'{k}_Lower', f'{k}_Foot'], g['bend'][k[0]]) for k in ('FL', 'FR', 'BL', 'BR')}

    def gait(self, length, stride, stance, lift, offsets, trunk, fold=(55, 60)):
        """offsets — сдвиг фазы каждой ноги, trunk(φ) → (сдвиг тела вверх, повороты костей)."""
        def pose(t):
            phi = t / length
            bob, turn = trunk(phi)
            targets = {}
            for k, leg in self.legs.items():
                f, u, air = stepping(phi + offsets[k], stance, stride, lift)
                bend = math.sin(math.pi * air) if air > 0 else 0.0
                swing = f / max(0.2, leg.l[0] + leg.l[1] + leg.l[2])
                # Плюсна в опоре уходит за телом, в переносе складывается назад.
                shank = leg.a[2] - swing * 0.35 - math.radians(fold[0] if k[0] == 'F' else fold[1]) * bend
                targets[k] = (leg.foot + AHEAD * f + UP * u, shank)
            return Vector((0, 0, bob)), turn, self.plant(targets)
        return pose

    def plant(self, targets):
        """Ноги ставятся на места targets, остальное идёт за родителем."""
        solved = {}

        def fixed(n, place, world):
            if n[:2] not in targets or n[2:3] != '_':
                return None
            key, part = n[:2], ('Upper', 'Lower', 'Foot').index(n[3:])
            if part == 0:
                p = self.rig.parent[n]
                hip = place[p] + world[p] @ (self.rig.joint[n] - self.rig.joint[p])
                toe, shank = targets[key]
                solved[key] = self.legs[key].solve(hip, toe, shank)
            return solved[key][part]
        return fixed

    def stand(self, moves=None):
        t = {k: (leg.foot + ((moves or {}).get(k, (Vector(), 0))[0]), leg.a[2] + math.radians((moves or {}).get(k, (Vector(), 0))[1])) for k, leg in self.legs.items()}
        return self.plant(t)


def eyes(m, f, s, u, r, lean=0.0):
    for q in (-1, 1):
        c = at(f, s * q, u)
        m.hull([c + AHEAD * (r * a) + UP * (r * b) + SIDE * (q * r * 0.5 * d) for a, b, d in ((1.1, 0, 0), (-1.1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1.2), (0, 0, -1.5))], EYE, {'Head': 1})


def legs(m, g, cells, widths, wide=None):
    """Нога от туловища до копыта: widths — полуширины по суставам и копыту."""
    for key, owner in (('F', 'Chest'), ('B', 'Hips')):
        p = g[key]
        for s, tag in ((-1, 'L'), (1, 'R')):
            q = [at(f, l * s, u) for f, l, u in p]
            U, L, F = f'{key}{tag}_Upper', f'{key}{tag}_Lower', f'{key}{tag}_Foot'
            a, b, c, d, e = widths[key]
            pts = [(q[0] + UP * a * 0.35, a * 0.72, a * 1.35, {U: 0.65, owner: 0.35}), (q[0].lerp(q[1], 0.55), b * 0.95, b * 1.45, {U: 1}), (q[1], b * 0.78, b * 0.95, {U: 0.5, L: 0.5}),
                   (q[1].lerp(q[2], 0.55), c, c * 1.15, {L: 1}), (q[2], c * 0.98, c * 1.2, {L: 0.5, F: 0.5}), (q[2].lerp(q[3], 0.72), d, d * 1.05, {F: 1})]
            rings = []
            for i, (c0, ra, rb, w) in enumerate(pts):
                way = pts[min(len(pts) - 1, i + 1)][0] - pts[max(0, i - 1)][0]
                rings.append((c0, oval(c0, way, ra, rb, 6, 0.95, 0.0, False), w))
            m.loft(rings, [cells[0], cells[0], cells[1], cells[1], cells[1]], q[3].z, q[0].z + a, True, False)
            top, hoof = rings[-1], q[3]
            m.loft([(top[0], [v + (v - top[0]) * 0.08 for v in top[1]], {F: 1}), (hoof + AHEAD * e * 0.25, [hoof + AHEAD * (e * 0.25 + (v - top[0]).dot(AHEAD) / d * e * 1.15) + SIDE * ((v - top[0]).x / d * e) for v in top[1]], {F: 1})], HOOF,
                   0, top[0].z, False, True)


def deer():
    g = dict(hips=(-0.52, 0, 1.06), spine=(-0.18, 0, 1.08), chest=(0.22, 0, 1.06), neck=(0.52, 0, 1.16), head=(0.80, 0, 1.62), nose=(1.12, 0, 1.52), tail=((-0.74, 0, 1.12), (-0.86, 0, 0.98)),
             ear=((0.76, 0.07, 1.70), (0.70, 0.23, 1.78)),
             F=[(0.40, 0.13, 0.92), (0.32, 0.135, 0.68), (0.38, 0.135, 0.38), (0.39, 0.135, 0.0)], B=[(-0.50, 0.12, 0.98), (-0.40, 0.14, 0.68), (-0.64, 0.135, 0.46), (-0.58, 0.135, 0.0)], bend={'F': -1, 'B': 1})
    b = Beast('Deer', g)
    m = Mesh('Deer')

    def coat(k, i):
        # Кольцо из восьми секторов: низ светлый, верх спины темнее.
        return BELLY if i in (5, 6) and 1 <= k <= 4 else DARK if i in (1, 2) and k in (2, 3) else COAT
    tube(m, [(at(-0.76, 0, 1.06), 0.07, 0.10, {'Hips': 1}), (at(-0.68, 0, 1.03), 0.155, 0.19, {'Hips': 1}), (at(-0.46, 0, 1.01), 0.185, 0.225, {'Hips': 1}), (at(-0.12, 0, 1.00), 0.18, 0.215, {'Hips': 0.4, 'Spine': 0.6}),
             (at(0.18, 0, 0.98), 0.185, 0.245, {'Spine': 0.5, 'Chest': 0.5}), (at(0.42, 0, 1.00), 0.165, 0.245, {'Chest': 1}), (at(0.58, 0, 1.08), 0.11, 0.18, {'Chest': 0.7, 'Neck': 0.3})], coat, 8)
    tube(m, [(at(0.46, 0, 1.08), 0.115, 0.21, {'Chest': 0.8, 'Neck': 0.2}), (at(0.62, 0, 1.26), 0.092, 0.145, {'Neck': 0.8, 'Chest': 0.2}), (at(0.72, 0, 1.45), 0.075, 0.115, {'Neck': 1}), (at(0.79, 0, 1.62), 0.07, 0.10, {'Neck': 0.4, 'Head': 0.6})],
         lambda k, i: PATCH if i in (1, 2) else MANE if i in (5, 6) else COAT, 8)
    H = {'Head': 1}
    tube(m, [(at(0.69, 0, 1.655), 0.05, 0.055, H), (at(0.77, 0, 1.655), 0.082, 0.092, H), (at(0.88, 0, 1.63), 0.074, 0.082, H), (at(1.00, 0, 1.575), 0.050, 0.058, H), (at(1.10, 0, 1.535), 0.043, 0.047, H), (at(1.135, 0, 1.522), 0.030, 0.032, H)],
         [COAT, COAT, COAT, PATCH, NOSE], 8)
    eyes(m, 0.88, 0.072, 1.665, 0.020)
    for s, tag in ((-1, 'L'), (1, 'R')):
        E = {'Ear_' + tag: 1}
        a, c = at(0.77, 0.055 * s, 1.70), at(0.72, 0.245 * s, 1.80)
        mid = a.lerp(c, 0.5)
        m.hull([a + UP * 0.03, a - UP * 0.03, a + AHEAD * 0.02, mid + UP * 0.055, mid - UP * 0.05, mid - AHEAD * 0.03, c], EAR, E)
        # Рога: ствол дугой назад и вверх, три отростка вперёд.
        p = [at(0.79, 0.045 * s, 1.73), at(0.70, 0.13 * s, 1.90), at(0.62, 0.24 * s, 2.07), at(0.64, 0.32 * s, 2.25), at(0.74, 0.33 * s, 2.40)]
        r = [0.022, 0.019, 0.016, 0.012, 0.004]
        tube(m, [(q, w, w, H) for q, w in zip(p, r)], HORN, 5, 1.0, False, True, 1.7, 2.4)
        for q, tip, w in ((p[0].lerp(p[1], 0.35), at(0.95, 0.10 * s, 1.88), 0.014), (p[1].lerp(p[2], 0.7), at(0.84, 0.27 * s, 2.13), 0.013), (p[3], at(0.52, 0.42 * s, 2.38), 0.011)):
            tube(m, [(q, w, w, H), (q.lerp(tip, 0.55) - UP * 0.015, w * 0.8, w * 0.8, H), (tip, 0.003, 0.003, H)], HORN, 4, 1.0, False, True, 1.7, 2.4)
    T = {'Tail1': 1}
    m.hull([at(-0.73, 0.045, 1.13), at(-0.73, -0.045, 1.13), at(-0.70, 0, 1.17), at(-0.86, 0.04, 1.02), at(-0.86, -0.04, 1.02), at(-0.88, 0, 0.95), at(-0.80, 0, 1.0)], WHITE, T)
    legs(m, g, (COAT, LEG), {'F': (0.085, 0.052, 0.033, 0.024, 0.036), 'B': (0.115, 0.075, 0.036, 0.026, 0.037)})

    def breath(t, n=1.0):
        return math.sin(2 * math.pi * t) * n
    L = 2.6
    b.rig.clip('Idle', L, lambda t: (Vector((0, 0, 0.004 * breath(t / L))), {'Neck': pitch(1.5 * breath(t / L)) @ yaw(5 * math.sin(2 * math.pi * t / L + 1)), 'Head': yaw(4 * breath(t / L)), 'Ear_L': yaw(16 * max(0, math.sin(4 * math.pi * t / L))), 'Ear_R': yaw(-14 * max(0, math.sin(4 * math.pi * t / L + 2))),
                                                                       'Tail1': yaw(14 * math.sin(8 * math.pi * t / L) * smooth(0.5, 0.7, t / L) * smooth(1.0, 0.8, t / L))}, b.stand()))

    def graze(t):
        d = smooth(0, 0.9, t) * smooth(4.4, 3.5, t)
        nib = math.sin(t * 9) * d
        return Vector((0, 0, -0.03 * d)), {'Chest': pitch(9 * d), 'Neck': pitch(84 * d + 2.2 * nib), 'Head': pitch(-8 * d + 5 * nib), 'Tail1': yaw(10 * math.sin(t * 7)), 'Ear_L': yaw(12 * math.sin(t * 2.3)), 'Ear_R': yaw(-12 * math.sin(t * 2.9))}, b.stand({'FL': (AHEAD * 0.10 * d, 3 * d)})
    b.rig.clip('Graze', 4.4, graze)
    W = 1.0
    b.rig.clip('Walk', W, b.gait(W, 1.30, 0.62, 0.11, {'BL': 0.0, 'FL': 0.75, 'BR': 0.5, 'FR': 0.25}, lambda p: (0.012 * math.cos(4 * math.pi * p) - 0.012, {
        'Hips': roll(2.0 * math.sin(2 * math.pi * p)), 'Chest': roll(-2.0 * math.sin(2 * math.pi * p)), 'Neck': pitch(6 + 4 * math.sin(4 * math.pi * p)), 'Head': pitch(-5 - 3 * math.sin(4 * math.pi * p)), 'Tail1': yaw(6 * math.sin(2 * math.pi * p))})))
    R = 0.5
    b.rig.clip('Run', R, b.gait(R, 4.6, 0.26, 0.26, {'BL': 0.0, 'BR': 0.92, 'FL': 0.46, 'FR': 0.36}, lambda p: (0.10 * math.sin(2 * math.pi * (p - 0.18)) + 0.02, {
        'Hips': pitch(9 * math.sin(2 * math.pi * (p + 0.30))), 'Spine': pitch(7 * math.sin(2 * math.pi * (p + 0.12))), 'Chest': pitch(-13 * math.sin(2 * math.pi * (p + 0.26))), 'Neck': pitch(20 + 9 * math.sin(2 * math.pi * (p + 0.55))), 'Head': pitch(-16 - 7 * math.sin(2 * math.pi * (p + 0.55))),
        'Tail1': pitch(-70), 'Ear_L': yaw(30), 'Ear_R': yaw(-30)}), (75, 70)))

    def butt(t):
        # Замах головой вниз, удар рогами вперёд-вверх на 0,45 с.
        wind = smooth(0, 0.32, t) * smooth(0.46, 0.36, t)
        hit = smooth(0.34, 0.45, t) * smooth(0.95, 0.55, t)
        return AHEAD * (-0.14 * wind + 0.34 * hit) + UP * (-0.07 * wind), {'Chest': pitch(8 * wind + 5 * hit), 'Neck': pitch(48 * wind + 62 * hit), 'Head': pitch(22 * wind + 12 * hit), 'Tail1': pitch(-40 * (wind + hit)), 'Ear_L': yaw(35 * hit), 'Ear_R': yaw(-35 * hit)}, b.stand({'FL': (AHEAD * 0.22 * hit, 6 * hit), 'FR': (AHEAD * 0.12 * hit, 0)})
    b.rig.clip('Attack', 0.95, butt)
    b.rig.clip('Death', 1.2, fall(b, 1.2, 0.86))
    return m, b, dict(Walk=(1.30, W), Run=(4.6, R))


def fall(b, length, height, side=1):
    """Подламываются передние, тело валится на бок, ноги вытягиваются, шея ложится."""
    def pose(t):
        kneel = smooth(0, 0.35, t) * smooth(0.95, 0.5, t)
        over = smooth(0.22, 0.78, t)
        over -= 0.05 * math.sin(math.pi * clamp((t - 0.78) / 0.3))
        q = roll(88 * over * side)
        turn = {'Root': q, 'Chest': pitch(14 * kneel), 'Neck': pitch(30 * kneel + 26 * over) @ yaw(-8 * over * side), 'Head': pitch(14 * over), 'Tail1': pitch(10 * over), 'Ear_L': yaw(20 * over), 'Ear_R': yaw(-20 * over)}
        for k in ('FL', 'FR', 'BL', 'BR'):
            low = 1 if (k[1] == 'R') == (side > 0) else -1
            turn[k + '_Upper'] = pitch((-26 if k[0] == 'F' else 22) * over * (1.0 if low > 0 else 0.6) + (24 * kneel if k[0] == 'F' else 0)) @ roll(-8 * over * low)
            turn[k + '_Lower'] = pitch((34 if k[0] == 'F' else -26) * over + (-40 * kneel if k[0] == 'F' else 0))
            turn[k + '_Foot'] = pitch((26 if k[0] == 'F' else 14) * over + (50 * kneel if k[0] == 'F' else 0))
        # Лежит на земле боком: корень поднимает полутолщину тела.
        lift = b.g['half'] * over if 'half' in b.g else 0.17 * over
        return UP * lift + SIDE * (-height * 0.55 * over * side), turn, None
    return pose


def boar():
    g = dict(hips=(-0.44, 0, 0.66), spine=(-0.16, 0, 0.70), chest=(0.16, 0, 0.70), neck=(0.42, 0, 0.68), head=(0.56, 0, 0.62), nose=(0.98, 0, 0.44), tail=((-0.68, 0, 0.70), (-0.76, 0, 0.52)),
             ear=((0.60, 0.10, 0.76), (0.56, 0.17, 0.90)), half=0.20,
             F=[(0.30, 0.15, 0.50), (0.24, 0.155, 0.34), (0.29, 0.155, 0.17), (0.30, 0.155, 0.0)], B=[(-0.42, 0.13, 0.54), (-0.33, 0.15, 0.36), (-0.50, 0.145, 0.22), (-0.45, 0.145, 0.0)], bend={'F': -1, 'B': 1})
    b = Beast('Boar', g)
    m = Mesh('Boar')
    tube(m, [(at(-0.71, 0, 0.62), 0.08, 0.10, {'Hips': 1}), (at(-0.62, 0, 0.60), 0.17, 0.19, {'Hips': 1}), (at(-0.38, 0, 0.60), 0.215, 0.235, {'Hips': 1}), (at(-0.08, 0, 0.61), 0.235, 0.265, {'Hips': 0.4, 'Spine': 0.6}),
             (at(0.20, 0, 0.64), 0.24, 0.31, {'Spine': 0.4, 'Chest': 0.6}), (at(0.40, 0, 0.64), 0.205, 0.285, {'Chest': 1}), (at(0.56, 0, 0.62), 0.155, 0.215, {'Chest': 0.4, 'Neck': 0.6})],
         lambda k, i: BELLY if i in (5, 6) and k < 5 else MANE if i in (1, 2) else COAT, 8)
    H = {'Head': 1}
    tube(m, [(at(0.48, 0, 0.63), 0.150, 0.205, {'Neck': 0.7, 'Head': 0.3}), (at(0.62, 0, 0.60), 0.140, 0.175, H), (at(0.76, 0, 0.535), 0.098, 0.120, H), (at(0.90, 0, 0.475), 0.068, 0.078, H), (at(1.00, 0, 0.440), 0.060, 0.064, H), (at(1.025, 0, 0.432), 0.054, 0.058, H)],
         [COAT, COAT, PATCH, DARK, NOSE], 8)
    eyes(m, 0.73, 0.100, 0.605, 0.017)
    for s, tag in ((-1, 'L'), (1, 'R')):
        E = {'Ear_' + tag: 1}
        a, c = at(0.60, 0.085 * s, 0.75), at(0.57, 0.185 * s, 0.92)
        m.hull([a + AHEAD * 0.05, a - AHEAD * 0.05, a + SIDE * 0.035 * s, a.lerp(c, 0.5) - AHEAD * 0.045, a.lerp(c, 0.5) + AHEAD * 0.035, c], EAR, E)
        p = [at(0.88, 0.055 * s, 0.44), at(0.92, 0.105 * s, 0.45), at(0.93, 0.120 * s, 0.52), at(0.90, 0.112 * s, 0.585)]
        tube(m, [(q, w, w, H) for q, w in zip(p, (0.017, 0.016, 0.012, 0.003))], HORN, 5, 1.0, False, True, 0.4, 0.6)
    # Щетина гребнем от лба до поясницы.
    crest = [(0.58, 0.80, 'Head'), (0.42, 0.93, 'Neck'), (0.24, 0.985, 'Chest'), (0.04, 0.955, 'Spine'), (-0.16, 0.90, 'Spine'), (-0.34, 0.86, 'Hips')]
    for i, (f, u, owner) in enumerate(crest):
        h = (0.07, 0.11, 0.12, 0.10, 0.08, 0.05)[i]
        m.hull([at(f + 0.10, 0.022, u - 0.09), at(f + 0.10, -0.022, u - 0.09), at(f - 0.10, 0.022, u - 0.10), at(f - 0.10, -0.022, u - 0.10), at(f - 0.11, 0, u + h * 0.55), at(f + 0.03, 0, u + h * 0.30)], MANE, {owner: 1})
    T = {'Tail1': 1}
    tube(m, [(at(-0.69, 0, 0.69), 0.018, 0.018, T), (at(-0.745, 0, 0.62), 0.012, 0.012, T), (at(-0.75, 0, 0.53), 0.010, 0.010, T), (at(-0.76, 0, 0.46), 0.022, 0.022, T), (at(-0.76, 0, 0.42), 0.004, 0.004, T)], [COAT, COAT, MANE, MANE], 4, 1.0)
    legs(m, g, (COAT, LEG), {'F': (0.105, 0.070, 0.043, 0.034, 0.045), 'B': (0.130, 0.085, 0.044, 0.035, 0.045)})
    L = 2.2
    b.rig.clip('Idle', L, lambda t: (UP * (0.005 * math.sin(2 * math.pi * t / L)), {'Neck': pitch(3 * math.sin(2 * math.pi * t / L)), 'Head': yaw(5 * math.sin(2 * math.pi * t / L + 1)), 'Tail1': yaw(28 * math.sin(6 * math.pi * t / L)), 'Ear_L': yaw(14 * max(0, math.sin(4 * math.pi * t / L))), 'Ear_R': yaw(-14 * max(0, math.sin(4 * math.pi * t / L + 1.4)))}, b.stand()))

    def root_(t):
        d = smooth(0, 0.7, t) * smooth(4.0, 3.3, t)
        dig = math.sin(t * 6.5) * d
        return UP * (-0.05 * d), {'Chest': pitch(9 * d), 'Neck': pitch(16 * d + 3 * dig), 'Head': pitch(10 * d + 9 * dig) @ yaw(7 * math.sin(t * 2.1) * d), 'Tail1': yaw(26 * math.sin(t * 9))}, b.stand({'FL': (AHEAD * 0.05 * d, 0)})
    b.rig.clip('Graze', 4.0, root_)
    W = 0.8
    b.rig.clip('Walk', W, b.gait(W, 0.84, 0.60, 0.07, {'BL': 0.0, 'FL': 0.75, 'BR': 0.5, 'FR': 0.25}, lambda p: (0.008 * math.cos(4 * math.pi * p) - 0.012, {
        'Hips': roll(2.4 * math.sin(2 * math.pi * p)), 'Chest': roll(-2.4 * math.sin(2 * math.pi * p)), 'Neck': pitch(5 + 3 * math.sin(4 * math.pi * p)), 'Head': pitch(2), 'Tail1': yaw(16 * math.sin(4 * math.pi * p))})))
    R = 0.4
    b.rig.clip('Run', R, b.gait(R, 2.9, 0.28, 0.14, {'BL': 0.0, 'BR': 0.90, 'FL': 0.48, 'FR': 0.38}, lambda p: (0.055 * math.sin(2 * math.pi * (p - 0.18)), {
        'Hips': pitch(8 * math.sin(2 * math.pi * (p + 0.30))), 'Spine': pitch(6 * math.sin(2 * math.pi * (p + 0.12))), 'Chest': pitch(-11 * math.sin(2 * math.pi * (p + 0.26))), 'Neck': pitch(10 + 6 * math.sin(2 * math.pi * (p + 0.55))), 'Head': pitch(4), 'Tail1': pitch(-95),
        'Ear_L': yaw(35), 'Ear_R': yaw(-35)}), (60, 60)))

    def gore(t):
        wind = smooth(0, 0.26, t) * smooth(0.40, 0.30, t)
        hit = smooth(0.28, 0.40, t) * smooth(0.9, 0.5, t)
        return AHEAD * (-0.12 * wind + 0.30 * hit) + UP * (-0.06 * wind + 0.02 * hit), {'Chest': pitch(9 * wind - 5 * hit), 'Neck': pitch(20 * wind - 20 * hit), 'Head': pitch(18 * wind - 26 * hit) @ yaw(16 * hit), 'Tail1': pitch(-80 * (wind + hit)), 'Ear_L': yaw(30 * hit), 'Ear_R': yaw(-30 * hit)}, b.stand({'FL': (AHEAD * 0.16 * hit, 4 * hit), 'FR': (AHEAD * 0.08 * hit, 0)})
    b.rig.clip('Attack', 0.9, gore)
    b.rig.clip('Death', 1.2, fall(b, 1.2, 0.60))
    return m, b, dict(Walk=(0.84, W), Run=(2.9, R))


def hare():
    k = 1.35   # крупнее настоящего: иначе в траве на телефоне его не видно
    def z(*v):
        return tuple(x * k for x in v)
    g = dict(hips=z(-0.11, 0, 0.17), spine=z(-0.04, 0, 0.19), chest=z(0.07, 0, 0.17), neck=z(0.12, 0, 0.19), head=z(0.16, 0, 0.25), nose=z(0.27, 0, 0.225), tail=(z(-0.20, 0, 0.13), z(-0.25, 0, 0.15)),
             ear=(z(0.15, 0.022, 0.29), z(0.10, 0.045, 0.45)), half=0.075 * k,
             F=[z(0.095, 0.045, 0.12), z(0.075, 0.047, 0.075), z(0.095, 0.047, 0.03), z(0.125, 0.047, 0.0)], B=[z(-0.115, 0.055, 0.13), z(-0.03, 0.068, 0.085), z(-0.15, 0.066, 0.03), z(-0.035, 0.066, 0.0)], bend={'F': -1, 'B': 1})
    b = Beast('Hare', g)
    m = Mesh('Hare')
    B, H = {'Hips': 1}, {'Head': 1}

    def p(f, s, u):
        return at(f * k, s * k, u * k)
    tube(m, [(p(-0.215, 0, 0.115), 0.030 * k, 0.035 * k, B), (p(-0.18, 0, 0.125), 0.065 * k, 0.075 * k, B), (p(-0.10, 0, 0.135), 0.080 * k, 0.095 * k, B), (p(0.0, 0, 0.140), 0.070 * k, 0.085 * k, {'Hips': 0.4, 'Spine': 0.6}),
             (p(0.09, 0, 0.145), 0.055 * k, 0.070 * k, {'Chest': 1}), (p(0.145, 0, 0.175), 0.036 * k, 0.050 * k, {'Chest': 0.4, 'Neck': 0.6})], lambda r, i: BELLY if i in (5, 6) else MANE if i in (1, 2) else COAT, 8)
    tube(m, [(p(0.115, 0, 0.255), 0.026 * k, 0.030 * k, H), (p(0.155, 0, 0.255), 0.044 * k, 0.047 * k, H), (p(0.205, 0, 0.243), 0.040 * k, 0.041 * k, H), (p(0.25, 0, 0.228), 0.025 * k, 0.026 * k, H), (p(0.268, 0, 0.224), 0.011 * k, 0.012 * k, H)], [COAT, COAT, BELLY, NOSE], 8)
    eyes(m, 0.20 * k, 0.038 * k, 0.262 * k, 0.011 * k)
    for s, tag in ((-1, 'L'), (1, 'R')):
        E = {'Ear_' + tag: 1}
        tube(m, [(p(0.150, 0.020 * s, 0.285), 0.010 * k, 0.012 * k, E), (p(0.135, 0.030 * s, 0.345), 0.019 * k, 0.010 * k, E), (p(0.115, 0.040 * s, 0.405), 0.017 * k, 0.008 * k, E), (p(0.095, 0.046 * s, 0.455), 0.004 * k, 0.003 * k, E)], [EAR, EAR, DARK], 6, 0.9)
        # Мощное бедро поверх боков.
        m.hull([p(-0.16, 0.05 * s, 0.17), p(-0.09, 0.055 * s, 0.185), p(-0.03, 0.072 * s, 0.13), p(-0.03, 0.080 * s, 0.075), p(-0.12, 0.084 * s, 0.06), p(-0.18, 0.070 * s, 0.08), p(-0.10, 0.092 * s, 0.12)], COAT, {('BL' if s < 0 else 'BR') + '_Upper': 0.8, 'Hips': 0.2})
    for key, (r0, r1) in (('F', (0.017, 0.011)), ('B', (0.024, 0.014))):
        for s, tag in ((-1, 'L'), (1, 'R')):
            q = [at(f, l * s, u) for f, l, u in g[key]]
            U, L_, F = f'{key}{tag}_Upper', f'{key}{tag}_Lower', f'{key}{tag}_Foot'
            tube(m, [(q[0], r0 * 1.5 * k, r0 * 1.6 * k, {U: 1}), (q[1], r0 * k, r0 * k, {U: 0.5, L_: 0.5}), (q[2] + UP * 0.004, r1 * k, r1 * k, {L_: 0.5, F: 0.5})], LEG, 5, 1.0)
            tube(m, [(q[2] + UP * 0.008 * k, r1 * 1.05 * k, r1 * 0.95 * k, {F: 1}), (q[2].lerp(q[3], 0.6) + UP * 0.010 * k, r1 * 1.15 * k, r1 * 0.8 * k, {F: 1}), (q[3] + UP * 0.008 * k, r1 * 0.8 * k, r1 * 0.55 * k, {F: 1})], HOOF, 5, 1.0)
    m.hull([p(-0.205, 0, 0.165), p(-0.215, 0.025, 0.14), p(-0.215, -0.025, 0.14), p(-0.255, 0.012, 0.165), p(-0.255, -0.012, 0.165), p(-0.245, 0, 0.125), p(-0.235, 0, 0.18)], WHITE, {'Tail1': 1})
    L = 2.4
    b.rig.clip('Idle', L, lambda t: (UP * (0.002 * math.sin(4 * math.pi * t / L)), {'Head': pitch(2.5 * math.sin(16 * math.pi * t / L)) @ yaw(8 * math.sin(2 * math.pi * t / L)), 'Ear_L': yaw(12 * math.sin(2 * math.pi * t / L)), 'Ear_R': pitch(-16 * max(0, math.sin(4 * math.pi * t / L)))}, b.stand()))

    def nibble(t):
        d = smooth(0, 0.5, t) * smooth(3.4, 2.9, t)
        return Vector(), {'Chest': pitch(12 * d), 'Neck': pitch(26 * d), 'Head': pitch(8 * d + 5 * d * math.sin(t * 17)), 'Ear_L': pitch(-26 * d + 5 * math.sin(t * 5)), 'Ear_R': pitch(-22 * d)}, b.stand()
    b.rig.clip('Graze', 3.4, nibble)

    def hop(length, stride, up, wave):
        return b.gait(length, stride, 0.34, 0.045 * k, {'BL': 0.0, 'BR': 0.0, 'FL': 0.52, 'FR': 0.46}, lambda q: (up * max(0.0, math.sin(2 * math.pi * (q - 0.24))) - 0.006, {
            'Hips': pitch(wave * math.sin(2 * math.pi * (q + 0.28))), 'Spine': pitch(wave * 0.8 * math.sin(2 * math.pi * (q + 0.05))), 'Chest': pitch(-wave * 1.3 * math.sin(2 * math.pi * (q + 0.24))), 'Neck': pitch(6), 'Head': pitch(4 * math.sin(2 * math.pi * q)),
            'Ear_L': pitch(-38 - 12 * math.sin(2 * math.pi * q)), 'Ear_R': pitch(-40 - 12 * math.sin(2 * math.pi * q))}), (35, 25))
    W, R = 0.5, 0.3
    b.rig.clip('Walk', W, hop(W, 0.42, 0.05, 9))
    b.rig.clip('Run', R, hop(R, 1.5, 0.13, 20))
    b.rig.clip('Death', 0.8, lambda t: fall(b, 1.2, 0.18)(t * 1.5))
    return m, b, dict(Walk=(0.42, W), Run=(1.5, R))


# ---------------------------------------------------------------- курица
def hen():
    k = 1.25
    def p(f, s, u):
        return at(f * k, s * k, u * k)
    bones = [('Root', None, p(0, 0, 0), p(0.1, 0, 0)), ('Body', 'Root', p(-0.02, 0, 0.22), p(0.09, 0, 0.26)), ('Neck', 'Body', p(0.09, 0, 0.27), p(0.13, 0, 0.37)), ('Head', 'Neck', p(0.13, 0, 0.38), p(0.19, 0, 0.38)), ('Tail1', 'Body', p(-0.13, 0, 0.27), p(-0.24, 0, 0.38))]
    for s, tag in ((-1, 'L'), (1, 'R')):
        bones += [('Wing_' + tag, 'Body', p(0.05, 0.075 * s, 0.27), p(-0.12, 0.085 * s, 0.22)), (f'B{tag}_Upper', 'Body', p(0.0, 0.045 * s, 0.18), p(0.045, 0.048 * s, 0.125)), (f'B{tag}_Lower', f'B{tag}_Upper', p(0.045, 0.048 * s, 0.125), p(-0.01, 0.048 * s, 0.045)),
                  (f'B{tag}_Foot', f'B{tag}_Lower', p(-0.01, 0.048 * s, 0.045), p(0.015, 0.048 * s, 0.0))]
    rig = Rig('Hen', bones)
    b = Beast.__new__(Beast)
    b.rig, b.g = rig, dict(half=0.085 * k)
    b.legs = {q: Leg(rig, [f'{q}_Upper', f'{q}_Lower', f'{q}_Foot'], 1) for q in ('BL', 'BR')}
    m = Mesh('Hen')
    B, N, H, T = {'Body': 1}, {'Neck': 1}, {'Head': 1}, {'Tail1': 1}
    tube(m, [(p(-0.165, 0, 0.275), 0.028 * k, 0.030 * k, B), (p(-0.12, 0, 0.245), 0.070 * k, 0.068 * k, B), (p(-0.03, 0, 0.215), 0.090 * k, 0.090 * k, B), (p(0.06, 0, 0.225), 0.080 * k, 0.085 * k, B), (p(0.115, 0, 0.265), 0.050 * k, 0.058 * k, {'Body': 0.7, 'Neck': 0.3}), (p(0.125, 0, 0.33), 0.034 * k, 0.040 * k, N), (p(0.13, 0, 0.375), 0.028 * k, 0.030 * k, {'Neck': 0.4, 'Head': 0.6})],
         lambda r, i: BELLY if i in (5, 6) and r < 4 else MANE if r >= 4 else COAT, 8)
    tube(m, [(p(0.095, 0, 0.395), 0.018 * k, 0.020 * k, H), (p(0.13, 0, 0.400), 0.030 * k, 0.032 * k, H), (p(0.165, 0, 0.392), 0.020 * k, 0.021 * k, H)], [MANE, MANE], 7)
    m.hull([p(0.160, 0.013, 0.395), p(0.160, -0.013, 0.395), p(0.160, 0, 0.408), p(0.160, 0, 0.380), p(0.205, 0, 0.383)], BEAK, H)
    for f, u, r in ((0.155, 0.436, 0.013), (0.130, 0.446, 0.017), (0.105, 0.436, 0.014)):
        m.hull([p(f + r, 0, u - 0.012), p(f - r, 0, u - 0.012), p(f, 0.008, u - 0.014), p(f, -0.008, u - 0.014), p(f - 0.002, 0, u + r)], COMB, H)
    m.hull([p(0.170, 0.008, 0.378), p(0.170, -0.008, 0.378), p(0.160, 0, 0.375), p(0.172, 0, 0.345), p(0.180, 0, 0.360)], COMB, H)
    eyes(m, 0.147 * k, 0.026 * k, 0.405 * k, 0.007 * k)
    for s, tag in ((-1, 'L'), (1, 'R')):
        W_ = {'Wing_' + tag: 1}
        m.hull([p(0.07, 0.078 * s, 0.275), p(0.075, 0.084 * s, 0.225), p(0.0, 0.102 * s, 0.270), p(-0.01, 0.104 * s, 0.195), p(-0.10, 0.088 * s, 0.255), p(-0.145, 0.070 * s, 0.225), p(-0.09, 0.090 * s, 0.195), p(0.0, 0.080 * s, 0.24)], WING, W_)
        q = [p(0.0, 0.045 * s, 0.18), p(0.045, 0.048 * s, 0.125), p(-0.01, 0.048 * s, 0.045), p(0.015, 0.048 * s, 0.0)]
        U, L_, F = f'B{tag}_Upper', f'B{tag}_Lower', f'B{tag}_Foot'
        tube(m, [(q[0], 0.036 * k, 0.042 * k, {U: 0.7, 'Body': 0.3}), (q[1], 0.018 * k, 0.020 * k, {U: 0.5, L_: 0.5})], COAT, 6, 1.0)
        tube(m, [(q[1], 0.010 * k, 0.010 * k, {L_: 1}), (q[2], 0.008 * k, 0.008 * k, {L_: 0.5, F: 0.5}), (q[3] + UP * 0.006, 0.008 * k, 0.008 * k, {F: 1})], LEG, 4, 1.0)
        for df, ds in ((0.060, 0.0), (0.045, 0.035), (0.045, -0.035), (-0.030, 0.0)):
            c = q[3] + UP * 0.004
            m.hull([c + SIDE * 0.006, c - SIDE * 0.006, c + UP * 0.007, c + (AHEAD * df + SIDE * ds) * k], LEG, {F: 1})
    for i, (ds, u, f) in enumerate(((0.0, 0.42, -0.25), (0.035, 0.395, -0.265), (-0.035, 0.395, -0.265), (0.06, 0.355, -0.255), (-0.06, 0.355, -0.255))):
        base = p(-0.135, ds * 0.4, 0.275)
        tip = p(f, ds, u)
        mid = base.lerp(tip, 0.6)
        m.hull([base + SIDE * 0.016, base - SIDE * 0.016, base - UP * 0.03, mid + SIDE * 0.022 + AHEAD * 0.01, mid - SIDE * 0.022 + AHEAD * 0.01, mid - AHEAD * 0.035 * k, tip], TAIL if i < 3 else PATCH, T)

    def stand():
        return b.plant({q: (leg.foot, leg.a[2]) for q, leg in b.legs.items()})
    L = 2.2

    def look(t):
        # Голова поворачивается рывками, как у птиц.
        turns = [0, 26, 26, -18, 0]
        x = t / L * 4
        i = min(3, int(x))
        a = turns[i] + (turns[i + 1] - turns[i]) * smooth(0.72, 0.95, x - i)
        return UP * (0.003 * math.sin(2 * math.pi * t / L)), {'Head': yaw(a), 'Tail1': pitch(3 * math.sin(4 * math.pi * t / L))}, stand()
    rig.clip('Idle', L, look)

    def peck(t):
        d = smooth(0, 0.35, t) * smooth(3.0, 2.6, t)
        x = (t * 2.2) % 1
        tap = d * (smooth(0.1, 0.32, x) * smooth(0.62, 0.36, x))
        return UP * (-0.012 * d), {'Body': pitch(26 * d + 8 * tap), 'Neck': pitch(48 * d + 26 * tap), 'Head': pitch(4 * d + 6 * tap), 'Tail1': pitch(-6 * d)}, stand()
    rig.clip('Graze', 3.0, peck)

    def pace(length, stride, lean, flap, bob):
        def trunk(q):
            nod = math.sin(4 * math.pi * q)
            beat = math.sin(4 * math.pi * q)
            return bob * abs(math.sin(2 * math.pi * q)), {'Body': pitch(lean) @ roll(5 * math.sin(2 * math.pi * q)), 'Neck': pitch(-lean * 0.4 + 11 * nod), 'Head': pitch(-lean * 0.4 - 9 * nod), 'Tail1': pitch(-4 * nod),
                    'Wing_L': roll(-flap * (0.6 + 0.4 * beat)) if flap else Quaternion(), 'Wing_R': roll(flap * (0.6 + 0.4 * beat)) if flap else Quaternion()}
        return b.gait(length, stride, 0.5, 0.05 * k, {'BL': 0.0, 'BR': 0.5}, trunk, (0, 65))
    W, R = 0.6, 0.3
    rig.clip('Walk', W, pace(W, 0.26, 4, 0, 0.004))
    rig.clip('Run', R, pace(R, 0.66, 20, 75, 0.012))

    def drop(t):
        o = smooth(0.05, 0.5, t)
        kick = math.sin(t * 26) * smooth(0.9, 0.3, t) * o
        turn = {'Root': roll(86 * o), 'Neck': pitch(38 * o), 'Head': pitch(20 * o), 'Wing_L': roll(-(70 * o + 26 * kick)), 'Wing_R': roll(12 * o)}
        for q in ('BL', 'BR'):
            turn[q + '_Upper'] = pitch(30 * o + 12 * kick)
            turn[q + '_Lower'] = pitch(-46 * o)
            turn[q + '_Foot'] = pitch(30 * o)
        return UP * (0.085 * k * o) + SIDE * (-0.13 * k * o), turn, None
    rig.clip('Death', 0.9, drop)
    return m, b, dict(Walk=(0.26, W), Run=(0.66, R))


def main():
    print('Звери')
    notes = []
    for make in (deer, boar, hare, hen):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.context.scene.render.fps = FPS
        if make is deer:
            palette(f'{OUT}/Animals_Palette.png')
        material = bpy.data.materials.new('Animals')
        mesh, beast, gaits = make()
        mesh.build(material, beast.rig.object)
        name = mesh.name
        for a in list(bpy.data.actions):
            a.name = a.name.split('.')[0]
        bpy.ops.export_scene.fbx(filepath=f'{OUT}/{name}.fbx', use_selection=False, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                                 primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                                 bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.2, mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)
        bpy.ops.wm.save_as_mainfile(filepath=f'{OUT}/{name}.blend')
        notes.append(f"  {name}: " + ', '.join(f'{c} {s:.2f} м за {t:.2f} с = {s / t:.2f} м/с' for c, (s, t) in gaits.items()))
    print('Длина шага:\n' + '\n'.join(notes))


main()
