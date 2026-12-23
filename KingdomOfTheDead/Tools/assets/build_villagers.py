"""Жители: 12 разных людей на скелете героя, инструменты, ноша и рабочие движения.

В комплекте моделей жителей нет, поэтому они собраны здесь: гранёные формы под стиль героя и зомби, одна палитра на всех.
Скелет — тот же, что у героя (67 костей, UserHero_Compatibility.glb), поэтому подходят все его клипы.
Выход моделей — Villagers.fbx и Villagers_Palette.png.
Выход движений — Villagers_Work.fbx: одна запись на движение, контакт ровно на середине.
Запуск: python build_villagers.py <репозиторий> <распакованные архивы> <выходная папка> [что: model,clips,people,strips] [папка для контрольных кадров]
"""
import json, math, os, sys
import bpy, bmesh
from mathutils import Matrix, Quaternion, Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
REPO, UNPACKED, OUT = args[:3]
WHAT = (args[3] if len(args) > 3 else 'model,clips').split(',')
PREVIEW = args[4] if len(args) > 4 else None
os.makedirs(OUT, exist_ok=True)
METRE = 0.976 / 1.8   # метр игры в единицах скелета

# ---------------------------------------------------------------- палитра: строка на жителя, столбец на материал
SKIN, HAIR, TUNIC, TRIM, TROUSERS, BOOTS, BELT, LINEN, EXTRA, DARK, METAL, WOOD, STRAW, WATER, LEAF, LIPS = range(16)
FIXED = {BOOTS: '5b3d28', DARK: '1d1715', METAL: '8d929a', WOOD: '8a5f38', STRAW: 'c9a45c', WATER: '4f8fa8', LEAF: '6f8f3e'}
FAIR, TAN, PALE, RUDDY = 'e0a982', 'c98d63', 'ecc0a0', 'd8936c'

# Номер совпадает с VillagerDef.Id. sex, кожа, волосы, причёска, борода, туника, кайма, штаны, рукава, дополнение, его цвет.
PEOPLE = {
    1: dict(sex='f', skin=PALE, hair='b5793a', style='braid', tunic='4f6b78', trim='c9b48a', legs='6b5a48', linen='d8cbb0', extra='apron', cloth='d3c6aa'),
    2: dict(sex='m', skin=FAIR, hair='8a5a30', style='short', beard='short', tunic='6a4a34', trim='a98a5a', legs='4a4238', linen='cbbd9f', extra='strap', cloth='4b3322'),
    3: dict(sex='f', skin=FAIR, hair='d6b06a', style='scarf', tunic='7a4438', trim='c7a267', legs='5a4a3c', linen='e0d4ba', extra='none', cloth='b9a98a'),
    4: dict(sex='m', skin=RUDDY, hair='a04e28', style='bald', beard='long', tunic='56603f', trim='9c8a58', legs='3f3a34', linen='b7a888', extra='fur', cloth='7b6a55'),
    5: dict(sex='f', skin=TAN, hair='3b2a20', style='bun', tunic='6e3b46', trim='c9b48a', legs='4b4038', linen='d9ccb2', extra='apron', cloth='8f7f66'),
    6: dict(sex='m', skin=FAIR, hair='c7a15c', style='long', beard='none', tunic='466071', trim='b59c6c', legs='54483a', linen='d3c7ae', extra='none', cloth='5a4632'),
    7: dict(sex='m', skin=TAN, hair='4a3526', style='cap', beard='short', tunic='7b6038', trim='4d3b26', legs='45423c', linen='beb092', extra='cloak', cloth='4a5a48'),
    8: dict(sex='f', skin=PALE, hair='8c3f22', style='loose', tunic='50693f', trim='c4b083', legs='5b4b3b', linen='dfd3b9', extra='strap', cloth='5a3d28'),
    9: dict(sex='m', skin=FAIR, hair='2f2620', style='short', beard='none', tunic='7a3a2e', trim='b08f58', legs='4c4136', linen='cfc2a6', extra='strap', cloth='3d2b1d'),
    10: dict(sex='m', skin=TAN, hair='2a2320', style='bald', beard='short', tunic='54504a', trim='7d6a4a', legs='36322e', linen='8f8371', extra='leather', cloth='5c3f29'),
    11: dict(sex='f', skin=FAIR, hair='9a9088', style='scarf', tunic='4a4f63', trim='a89a7c', legs='514639', linen='cfc4ae', extra='cloak', cloth='6b4a3a'),
    12: dict(sex='m', skin=RUDDY, hair='8f8a84', style='cap', beard='long', tunic='5e5140', trim='8c7a55', legs='423b33', linen='bcae92', extra='fur', cloth='6a5f52'),
}
ROWS = 16


def rgb(h):
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


def palette(path):
    """Клетка 16×16: снизу темнее, сверху светлее — мягкая тень внутри одной краски."""
    cell = 16
    img = bpy.data.images.new('Villagers_Palette', 16 * cell, ROWS * cell, alpha=False)
    px = [0.0] * (16 * cell * ROWS * cell * 4)
    for row in range(ROWS):
        p = PEOPLE.get(row, PEOPLE[1])
        colors = dict(FIXED)
        colors.update({SKIN: p['skin'], HAIR: p['hair'], TUNIC: p['tunic'], TRIM: p['trim'], TROUSERS: p['legs'], BELT: '4a2f1e',
                       LINEN: p['linen'], EXTRA: p['cloth'], LIPS: 'a4564a'})
        for col in range(16):
            r, g, b = rgb(colors[col])
            for y in range(cell):
                k = 0.72 + 0.40 * y / (cell - 1)
                for x in range(cell):
                    i = ((row * cell + y) * 16 * cell + col * cell + x) * 4
                    px[i:i + 4] = [min(1, r * k), min(1, g * k), min(1, b * k * (1.03 - 0.03 * k)), 1]
    img.colorspace_settings.name = 'sRGB'
    img.pixels = px
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    return img


# ---------------------------------------------------------------- скелет
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 30
bpy.ops.import_scene.gltf(filepath=f'{REPO}/Hero/UserHero_Compatibility.glb', bone_heuristic='BLENDER', guess_original_bind_pose=True)
rig = [o for o in scene.objects if o.type == 'ARMATURE'][0]
for o in list(scene.objects):
    if o is not rig:
        bpy.data.objects.remove(o)
bpy.context.view_layer.update()
WORLD = rig.matrix_world.copy()
bone = {b.name: b for b in rig.data.bones}
joint = {b.name: WORLD @ b.head_local for b in rig.data.bones}

# Оси человека: вперёд, влево, вверх. Модель пишется в них, а как повёрнут исходник, неважно.
UP = Vector((0, 0, 1))
LEFT = joint['Left_UpperLeg'] - joint['Right_UpperLeg']
LEFT.z = 0
LEFT.normalize()
AHEAD = LEFT.cross(UP).normalized()
ORIGIN = (joint['Left_UpperLeg'] + joint['Right_UpperLeg']) * 0.5
ORIGIN = Vector((ORIGIN.x, ORIGIN.y, 0)) - AHEAD * 0.017


def P(f, l, u):
    return ORIGIN + AHEAD * f + LEFT * l + UP * u


def mix(a, b, t):
    return a + (b - a) * t


def clamp(x):
    return max(0.0, min(1.0, x))


def smooth(a, b, x):
    t = clamp((x - a) / (b - a))
    return t * t * (3 - 2 * t)


# ---------------------------------------------------------------- сборка сетки
class Shape:
    """Гранёная сетка с весами костей. Каждая грань красится одной клеткой палитры, оттенок — по высоте детали."""

    def __init__(self, name, row):
        self.name, self.row = name, row
        self.verts, self.weights, self.faces = [], [], []

    def vert(self, p, w):
        total = sum(w.values())
        self.verts.append(Vector(p))
        self.weights.append({k: v / total for k, v in w.items() if v > 1e-3})
        return len(self.verts) - 1

    def face(self, ids, cell, centre, low, high, bright=0.0):
        pts = [self.verts[i] for i in ids]
        n = Vector((0, 0, 0))
        for i in range(len(pts)):
            n += pts[i].cross(pts[(i + 1) % len(pts)])
        middle = sum(pts, Vector()) / len(pts)
        if n.dot(middle - centre) < 0:
            ids = list(reversed(ids))
        self.faces.append((ids, cell, low, high, bright))

    def loft(self, rings, cell, low, high, cap0=False, cap1=False, cells=None, bright=0.0):
        """rings: [(центр, [точки], [веса на точку])]."""
        rows = [[self.vert(p, w) for p, w in zip(pts, ws)] for _, pts, ws in rings]
        n = len(rows[0])
        for k in range(len(rows) - 1):
            centre = (rings[k][0] + rings[k + 1][0]) * 0.5
            for i in range(n):
                j = (i + 1) % n
                self.face([rows[k][i], rows[k][j], rows[k + 1][j], rows[k + 1][i]], cells[k] if cells else cell, centre, low, high, bright)
        inside = rings[len(rings) // 2][0] if len(rings) > 2 else (rings[0][0] + rings[-1][0]) * 0.5
        if cap0:
            self.face(rows[0], cells[0] if cells else cell, inside, low, high, bright)
        if cap1:
            self.face(rows[-1], cells[-1] if cells else cell, inside, low, high, bright)

    def hull(self, points, cell, w, bright=0.0):
        """Выпуклая гранёная глыба по точкам: волосы, борода, пряжки, кочаны."""
        bm = bmesh.new()
        for p in points:
            bm.verts.new(p)
        out = bmesh.ops.convex_hull(bm, input=bm.verts)
        bmesh.ops.delete(bm, geom=[g for g in out['geom_interior'] + out['geom_unused'] if isinstance(g, bmesh.types.BMVert)], context='VERTS')
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4), verts=bm.verts, edges=bm.edges)
        centre = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
        low, high = min(v.co.z for v in bm.verts), max(v.co.z for v in bm.verts)
        ids = {v: self.vert(v.co, w(v.co) if callable(w) else w) for v in bm.verts}
        for f in bm.faces:
            self.face([ids[v] for v in f.verts], cell, centre, low, high, bright)
        bm.free()

    def quad(self, pts, cell, w, behind, bright=0.0):
        ids = [self.vert(p, w) for p in pts]
        zs = [p.z for p in pts]
        self.face(ids, cell, behind, min(zs), max(zs), bright)

    def build(self, material):
        me = bpy.data.meshes.new(self.name)
        inverse = WORLD.inverted()
        me.from_pydata([inverse @ v for v in self.verts], [], [f[0] for f in self.faces])
        uv = me.uv_layers.new(name='UVMap')
        for poly, (ids, cell, low, high, bright) in zip(me.polygons, self.faces):
            poly.use_smooth = False
            for li, vi in zip(poly.loop_indices, ids):
                shade = clamp((self.verts[vi].z - low) / max(1e-4, high - low) + bright)
                uv.data[li].uv = ((cell + 0.5) / 16, (self.row + 0.08 + 0.84 * shade) / ROWS)
        me.materials.append(material)
        o = bpy.data.objects.new(self.name, me)
        scene.collection.objects.link(o)
        groups = {}
        for i, w in enumerate(self.weights):
            for name, value in w.items():
                if name not in groups:
                    groups[name] = o.vertex_groups.new(name=name)
                groups[name].add([i], value, 'REPLACE')
        o.parent = rig
        o.modifiers.new('Armature', 'ARMATURE').object = rig
        return o


def ring(centre, a, b, ra, rb, n, w, power=0.8, phase=0.5, wobble=None):
    pts = []
    for i in range(n):
        t = 2 * math.pi * (i + phase) / n
        c, s = math.cos(t), math.sin(t)
        k = 1 + (wobble[i % len(wobble)] if wobble else 0)
        pts.append(centre + a * (math.copysign(abs(c) ** power, c) * ra * k) + b * (math.copysign(abs(s) ** power, s) * rb * k))
    return centre, pts, [w(p) if callable(w) else w for p in pts]


def spine(p):
    """Веса туловища по высоте: без складок и разрывов при наклоне."""
    u = p.z
    stops = [(0.500, 'Hips'), (0.575, 'Spine'), (0.660, 'Chest'), (0.740, 'UpperChest')]
    if u <= stops[0][0]:
        return {'Hips': 1}
    for (a, one), (b, two) in zip(stops, stops[1:]):
        if u <= b:
            t = (u - a) / (b - a)
            return {one: 1 - t, two: t}
    l = (p - ORIGIN).dot(LEFT)
    side = clamp((abs(l) - 0.05) / 0.06) * 0.6
    return {'UpperChest': 1 - side, ('Left' if l > 0 else 'Right') + '_Shoulder': side}


def skirt(top, bottom, lower=0.0):
    """Подол идёт за ногами: ниже пояса часть веса переходит на бёдра, у длинной юбки — и на голени."""
    def w(p):
        l = (p - ORIGIN).dot(LEFT)
        down = clamp((top - p.z) / (top - bottom))
        legs = 0.80 * smooth(0, 1, down)
        left = smooth(-0.055, 0.055, l)
        shin = lower * smooth(0.32, 0.12, p.z)
        out = {'Hips': 1 - legs}
        for side, share in (('Left', left), ('Right', 1 - left)):
            out[side + '_UpperLeg'] = legs * share * (1 - shin)
            out[side + '_LowerLeg'] = legs * share * shin
        return out
    return w


HEADW = {'Head': 1}


def limb(s, points, cell, low, high, n=6, cap0=False, cap1=False, cells=None, power=0.9):
    """points: [(место, радиус поперёк, радиус вдоль взгляда, веса)] — рука или нога вдоль ломаной."""
    rings = []
    for i, (p, ra, rb, w) in enumerate(points):
        a = points[max(0, i - 1)][0]
        b = points[min(len(points) - 1, i + 1)][0]
        d = (b - a).normalized()
        side = d.cross(AHEAD).normalized()
        front = side.cross(d).normalized()
        rings.append(ring(p, side, front, ra, rb, n, w, power))
    s.loft(rings, cell, low, high, cap0, cap1, cells)


def body(s, p):
    woman = p['sex'] == 'f'
    # ---- туловище
    if woman:
        shape = [(0.530, 0.024, 0.058, 0.074), (0.600, 0.026, 0.056, 0.074), (0.665, 0.032, 0.066, 0.084), (0.710, 0.030, 0.064, 0.088),
                 (0.755, 0.020, 0.052, 0.090), (0.785, 0.014, 0.040, 0.060), (0.806, 0.012, 0.032, 0.036)]
    else:
        shape = [(0.530, 0.024, 0.064, 0.082), (0.600, 0.026, 0.066, 0.086), (0.670, 0.028, 0.072, 0.098), (0.720, 0.024, 0.068, 0.106),
                 (0.760, 0.018, 0.056, 0.104), (0.790, 0.013, 0.042, 0.066), (0.810, 0.012, 0.034, 0.038)]
    s.loft([ring(P(f, 0, u), AHEAD, LEFT, ra, rb, 10, spine) for u, f, ra, rb in shape], TUNIC, 0.44, 0.80, cap1=True,
           cells=[TUNIC] * (len(shape) - 2) + [TRIM])
    # ---- подол туники или юбка
    if woman:
        w = skirt(0.54, 0.30, 0.85)
        long = [(0.545, 0.024, 0.062, 0.079), (0.500, 0.021, 0.080, 0.103), (0.420, 0.021, 0.092, 0.115), (0.280, 0.022, 0.102, 0.124), (0.105, 0.020, 0.116, 0.138)]
        s.loft([ring(P(f, 0, u), AHEAD, LEFT, ra, rb, 12, w) for u, f, ra, rb in long], TUNIC, 0.05, 0.62)
        s.loft([ring(P(0.020, 0, 0.128), AHEAD, LEFT, 0.115, 0.137, 12, w), ring(P(0.020, 0, 0.100), AHEAD, LEFT, 0.119, 0.141, 12, w)], TRIM, 0.05, 0.14)
        _, pts, ws = ring(P(0.020, 0, 0.122), AHEAD, LEFT, 0.110, 0.132, 12, w)
        s.face([s.vert(q, v) for q, v in zip(pts, ws)], DARK, P(0.020, 0, 0.5), 0.0, 0.6)
    else:
        w = skirt(0.54, 0.36)
        wave = [0.05, -0.03, 0.04, -0.05, 0.03, -0.02]
        hem = ring(P(0.022, 0, 0.372), AHEAD, LEFT, 0.102, 0.128, 12, w, wobble=wave)
        hem = (hem[0], [q + UP * (0.018 if i % 2 else -0.012) for i, q in enumerate(hem[1])], hem[2])
        inner = ring(P(0.022, 0, 0.440), AHEAD, LEFT, 0.080, 0.106, 12, w)
        s.loft([ring(P(0.024, 0, 0.545), AHEAD, LEFT, 0.068, 0.086, 12, w), ring(P(0.021, 0, 0.505), AHEAD, LEFT, 0.084, 0.108, 12, w), ring(P(0.021, 0, 0.440), AHEAD, LEFT, 0.094, 0.120, 12, w), hem], TUNIC, 0.30, 0.62)
        s.loft([hem, inner], DARK, 0.0, 0.6)
    # ---- пояс с пряжкой
    a, b = (0.063, 0.080) if woman else (0.070, 0.089)
    s.loft([ring(P(0.024, 0, 0.523), AHEAD, LEFT, a, b, 10, spine), ring(P(0.024, 0, 0.556), AHEAD, LEFT, a, b, 10, spine)], BELT, 0.50, 0.56)
    f = 0.024 + a * 0.97
    s.hull([P(f + d, l, u) for d in (0, 0.007) for l in (-0.013, 0.013) for u in (0.525, 0.554)], METAL, spine)
    # ---- шея
    s.loft([ring(P(0.012, 0, 0.795), AHEAD, LEFT, 0.028, 0.029, 6, {'UpperChest': 0.6, 'Neck': 0.4}),
            ring(P(0.020, 0, 0.862), AHEAD, LEFT, 0.026, 0.027, 6, {'Neck': 0.4, 'Head': 0.6})], SKIN, 0.74, 0.92)
    for side in ('Left', 'Right'):
        arm(s, side, woman)
        leg(s, side, woman)
    head(s, p, woman)


def arm(s, side, woman):
    a, b, c = joint[side + '_UpperArm'], joint[side + '_LowerArm'], joint[side + '_Hand']
    up, low, sh = side + '_UpperArm', side + '_LowerArm', side + '_Shoulder'
    k = 0.88 if woman else 1.0
    inner = a - (b - a).normalized() * 0.020 + (P(0, 0, 0) - P(0, 0.018 if side == 'Left' else -0.018, 0))
    limb(s, [(inner, 0.034 * k, 0.040 * k, {sh: 0.7, up: 0.3}), (mix(a, b, 0.16), 0.040 * k, 0.043 * k, {sh: 0.25, up: 0.75}), (mix(a, b, 0.62), 0.037 * k, 0.038 * k, {up: 1}),
             (mix(a, b, 0.80), 0.041 * k, 0.042 * k, {up: 1})], TUNIC, 0.58, 0.80, cap0=True, cap1=True)
    limb(s, [(mix(a, b, 0.76), 0.040 * k, 0.041 * k, {up: 1}), (mix(a, b, 0.83), 0.043 * k, 0.044 * k, {up: 1})], TRIM, 0.60, 0.72)
    limb(s, [(mix(a, b, 0.72), 0.030 * k, 0.031 * k, {up: 1}), (b, 0.029 * k, 0.031 * k, {up: 0.5, low: 0.5}), (mix(b, c, 0.45), 0.029 * k, 0.029 * k, {low: 1}), (mix(b, c, 0.70), 0.026 * k, 0.026 * k, {low: 1})],
         LINEN, 0.48, 0.70, cap1=True)
    limb(s, [(mix(b, c, 0.62), 0.028 * k, 0.028 * k, {low: 1}), (mix(b, c, 0.98), 0.022 * k, 0.024 * k, {low: 0.8, side + '_Hand': 0.2})], BELT, 0.46, 0.58, cap0=True, cap1=True)
    hand(s, side, k)


def hand(s, side, k):
    wrist, knuckle = joint[side + '_Hand'], joint[side + '_MiddleProximal']
    spread = (joint[side + '_IndexProximal'] - joint[side + '_PinkyProximal']).normalized()
    along = (knuckle - wrist).normalized()
    normal = along.cross(spread).normalized()
    mid = (joint[side + '_IndexProximal'] + joint[side + '_PinkyProximal']) * 0.5
    h = {side + '_Hand': 1}

    def box(at, wide, thick, w):
        return at, [at + spread * (x * wide) + normal * (y * thick) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [w] * 4

    s.loft([box(wrist - along * 0.004, 0.015 * k, 0.012 * k, {side + '_Hand': 0.6, side + '_LowerArm': 0.4}), box(mix(wrist, mid, 0.45), 0.022 * k, 0.013 * k, h),
            box(mid, 0.0245 * k, 0.0115 * k, h)], SKIN, 0.38, 0.52, cap0=True, cap1=True)
    chain = [side + '_Middle' + n for n in ('Proximal', 'Intermediate', 'Distal', 'DistalEnd')]
    shift = mid - joint[chain[0]]
    s.loft([box(joint[chain[0]] + shift, 0.0235 * k, 0.0100 * k, {side + '_Hand': 0.5, chain[0]: 0.5}), box(joint[chain[1]] + shift, 0.0225 * k, 0.0092 * k, {chain[0]: 0.5, chain[1]: 0.5}),
            box(joint[chain[2]] + shift, 0.0205 * k, 0.0082 * k, {chain[1]: 0.5, chain[2]: 0.5}), box(joint[chain[3]] + shift, 0.0165 * k, 0.0066 * k, {chain[2]: 1})], SKIN, 0.36, 0.50, cap1=True)
    t = [side + '_Thumb' + n for n in ('Proximal', 'Intermediate', 'Distal', 'DistalEnd')]
    limb(s, [(mix(joint[t[0]], wrist, 0.35), 0.012 * k, 0.011 * k, h), (joint[t[1]], 0.0100 * k, 0.0100 * k, {t[0]: 0.5, t[1]: 0.5}), (joint[t[2]], 0.0085 * k, 0.0085 * k, {t[1]: 0.5, t[2]: 0.5}),
             (joint[t[3]], 0.0060 * k, 0.0060 * k, {t[2]: 1})], SKIN, 0.40, 0.52, n=4, cap0=True, cap1=True)


def leg(s, side, woman):
    a, b, c = joint[side + '_UpperLeg'], joint[side + '_LowerLeg'], joint[side + '_Foot']
    up, low, foot, toes = side + '_UpperLeg', side + '_LowerLeg', side + '_Foot', side + '_Toes'
    k = 0.86 if woman else 1.0
    if not woman:
        limb(s, [(a + UP * 0.012, 0.048 * k, 0.058 * k, {'Hips': 0.5, up: 0.5}), (mix(a, b, 0.40), 0.048 * k, 0.053 * k, {up: 1}), (mix(a, b, 0.82), 0.041 * k, 0.045 * k, {up: 0.9, low: 0.1}),
                 (mix(b, c, 0.02), 0.039 * k, 0.044 * k, {up: 0.45, low: 0.55}), (mix(b, c, 0.34), 0.038 * k, 0.042 * k, {low: 1})], TROUSERS, 0.10, 0.52, n=7)
    cuff = [] if woman else [(mix(b, c, 0.26), 0.046 * k, 0.050 * k, {low: 1}), (mix(b, c, 0.38), 0.047 * k, 0.051 * k, {low: 1}), (mix(b, c, 0.42), 0.040 * k, 0.045 * k, {low: 1})]
    limb(s, cuff + [(mix(b, c, 0.72), 0.034 * k, 0.040 * k, {low: 1}), (mix(b, c, 0.97), 0.035 * k, 0.041 * k, {low: 0.5, foot: 0.5})], BOOTS, 0.02, 0.22, n=7, cap0=True)
    d = joint[toes] - c
    d.z = 0
    d.normalize()
    across = UP.cross(d)
    base = Vector((c.x, c.y, 0))
    rings = []
    for f, half, top, w in ((-0.042, 0.022, 0.044, {foot: 1}), (-0.026, 0.031, 0.066, {foot: 1}), (0.020, 0.034, 0.074, {foot: 0.85, low: 0.15}), (0.062, 0.036, 0.050, {foot: 1}),
                            (0.098, 0.037, 0.038, {foot: 0.5, toes: 0.5}), (0.128, 0.029, 0.029, {toes: 1}), (0.139, 0.017, 0.016, {toes: 1})):
        at = base + d * f
        half *= k
        rings.append((at + UP * top * 0.5, [at - across * half, at + across * half, at + across * half + UP * top * 0.55, at + across * half * 0.55 + UP * top, at - across * half * 0.55 + UP * top, at - across * half + UP * top * 0.55], [w] * 6))
    s.loft(rings, BOOTS, -0.03, 0.12, cap0=True, cap1=True)


def head(s, p, woman):
    k = 0.96 if woman else 1.0
    jaw = 0.92 if woman else 1.05
    shape = [(0.836, 0.036, 0.018, 0.016 * jaw), (0.848, 0.047, 0.026, 0.022 * jaw), (0.870, 0.036, 0.044, 0.035 * jaw), (0.894, 0.029, 0.050, 0.042), (0.917, 0.027, 0.049, 0.043),
             (0.936, 0.028, 0.052, 0.044), (0.960, 0.021, 0.050, 0.042), (0.980, 0.012, 0.034, 0.030)]
    base = 0.846

    def H(f, l, u):
        """Точка головы: у женщин голова чуть меньше, подбородок на том же месте."""
        return P(0.02 + (f - 0.02) * k, l * k, base + (u - base) * k)

    s.loft([ring(H(f, 0, u), AHEAD, LEFT, ra * k, rb * k, 10, HEADW, power=0.78) for u, f, ra, rb in shape], SKIN, 0.80, 0.98, cap0=True, cap1=True)
    inside = H(0.02, 0, 0.91)
    front = 0.0765
    # ---- лицо: глаза, брови, нос, рот
    for side in (-1, 1):
        l = 0.0175 * side
        s.quad([H(front + 0.0015, l - 0.0065, 0.9125), H(front + 0.0015, l + 0.0065, 0.9125), H(front + 0.0015, l + 0.0055, 0.9205), H(front + 0.0015, l - 0.0055, 0.9205)], DARK, HEADW, inside)
        s.hull([H(front + d, l + x * 0.0095, u + side * x * 0.0008) for d in (-0.004, 0.0045) for x in (-1, 1) for u in (0.9285, 0.9335 if woman else 0.9350)], HAIR, HEADW)
        s.hull([H(0.020 + f, side * (0.041 + d), u) for f, u in ((-0.006, 0.897), (0.008, 0.900), (0.010, 0.918), (-0.008, 0.921)) for d in (0, 0.0075)], SKIN, HEADW)
    n = 0.75 if woman else 1.0
    s.hull([H(front - 0.004, -0.0045, 0.924), H(front - 0.004, 0.0045, 0.924), H(front - 0.004, -0.0095 * n, 0.891), H(front - 0.004, 0.0095 * n, 0.891), H(front + 0.017 * n, -0.0035, 0.8935), H(front + 0.017 * n, 0.0035, 0.8935),
            H(front + 0.006 * n, 0, 0.917)], SKIN, HEADW, bright=0.25)
    if p.get('beard', 'none') == 'none':
        s.quad([H(front + 0.0006, -0.010, 0.8745), H(front + 0.0006, 0.010, 0.8745), H(front + 0.0016, 0.007, 0.8795), H(front + 0.0016, -0.007, 0.8795)], LIPS if woman else DARK, HEADW, inside, bright=0.0 if woman else 0.6)
    beard(s, p.get('beard', 'none'), H)
    hair(s, p['style'], H)


def both(points):
    return [(f, l * side, u) for f, l, u in points for side in (-1, 1)]


def beard(s, kind, H):
    if kind == 'none':
        return
    drop = 0.0 if kind == 'short' else 0.055
    s.hull([H(*q) for q in both([(0.022, 0.045, 0.902), (0.040, 0.0445, 0.880), (0.016, 0.040, 0.862), (0.076, 0.024, 0.880), (0.0835, 0.014, 0.872), (0.085, 0.015, 0.856), (0.074, 0.013, 0.836 - drop),
                                (0.040, 0.026, 0.838 - drop * 0.5)])], HAIR, HEADW)
    if drop:
        s.hull([H(*q) for q in both([(0.080, 0.013, 0.852), (0.050, 0.020, 0.840), (0.068, 0.009, 0.752), (0.056, 0.009, 0.756)])], HAIR, lambda q: {'Head': 1})
    # усы
    s.hull([H(*q) for q in both([(0.080, 0.004, 0.8865), (0.0865, 0.003, 0.8815), (0.079, 0.021, 0.8735), (0.074, 0.019, 0.8800), (0.0855, 0.012, 0.8755)])], HAIR, HEADW, bright=0.2)


def hair(s, style, H):
    cap = both([(0.077, 0.022, 0.957), (0.066, 0.043, 0.949), (0.020, 0.0525, 0.934), (-0.030, 0.040, 0.945), (0.052, 0.026, 0.996), (-0.004, 0.028, 1.001), (-0.032, 0.018, 0.978)])
    nape = both([(0.012, 0.0505, 0.943), (-0.030, 0.038, 0.950), (-0.036, 0.030, 0.905), (0.004, 0.0475, 0.893), (-0.018, 0.026, 0.862), (0.004, 0.036, 0.866)])
    if style in ('short', 'long', 'bun', 'braid', 'loose'):
        s.hull([H(*q) for q in cap], HAIR, HEADW)
        s.hull([H(*q) for q in nape], HAIR, HEADW)
    if style == 'short':
        s.hull([H(*q) for q in ((0.074, -0.030, 0.962), (0.083, -0.008, 0.949), (0.070, 0.026, 0.958), (0.070, -0.006, 0.990), (0.040, 0.010, 1.004), (0.030, -0.030, 0.998))], HAIR, HEADW, bright=0.15)
        s.hull([H(*q) for q in ((-0.010, 0.030, 0.990), (-0.044, 0.010, 0.972), (-0.020, -0.030, 0.988), (0.010, 0.000, 1.010), (-0.036, -0.012, 0.945))], HAIR, HEADW, bright=0.1)
    if style == 'long':
        for side in (-1, 1):
            s.hull([H(f, l * side, u) for f, l, u in ((0.060, 0.044, 0.955), (0.010, 0.054, 0.945), (0.040, 0.049, 0.880), (0.000, 0.052, 0.850), (-0.022, 0.034, 0.835), (0.030, 0.040, 0.850), (-0.030, 0.030, 0.930))], HAIR, HEADW)
        s.hull([H(*q) for q in both([(-0.020, 0.040, 0.930), (-0.042, 0.024, 0.900), (-0.034, 0.026, 0.815), (-0.014, 0.034, 0.825)])], HAIR, HEADW)
    if style == 'bun':
        s.hull([H(-0.052 + 0.024 * math.cos(a) * math.cos(b), 0.026 * math.sin(a) * math.cos(b), 0.968 + 0.024 * math.sin(b)) for a in [i * math.pi / 3 for i in range(6)] for b in (-0.9, 0.0, 0.9)], HAIR, HEADW, bright=0.1)
        s.hull([H(*q) for q in both([(-0.030, 0.012, 0.955), (-0.036, 0.014, 0.980)])] + [H(-0.044, 0, 0.950), H(-0.044, 0, 0.985)], TRIM, HEADW)
    if style == 'braid':
        at = [(-0.040, 0.016, 0.872, 0.019), (-0.046, 0.030, 0.836, 0.018), (-0.040, 0.044, 0.800, 0.017), (-0.036, 0.052, 0.764, 0.015), (-0.034, 0.056, 0.732, 0.012)]
        for i, (f, l, u, r) in enumerate(at):
            t = i / (len(at) - 1)
            s.hull([H(f + x * r, l + y * r, u + z * 0.022) for x, y, z in ((1, 0, 0.2), (-1, 0, 0.2), (0, 1, 0.2), (0, -1, 0.2), (0, 0, 1), (0, 0, -1))], HAIR, {'Head': 1 - t, 'UpperChest': t + 1e-3}, bright=0.1 * (i % 2))
        s.hull([H(-0.034 + x * 0.010, 0.057 + y * 0.010, u) for x, y in ((1, 1), (-1, 1), (1, -1), (-1, -1)) for u in (0.712, 0.722)], TRIM, {'UpperChest': 1})
    if style == 'loose':
        for side in (-1, 1):
            s.hull([H(f, l * side, u) for f, l, u in ((0.064, 0.042, 0.955), (0.012, 0.055, 0.945), (0.046, 0.049, 0.880), (0.006, 0.055, 0.830), (0.038, 0.047, 0.800), (0.000, 0.045, 0.790), (-0.028, 0.030, 0.930))], HAIR, HEADW)
        s.hull([H(*q) for q in both([(-0.018, 0.044, 0.935), (-0.046, 0.024, 0.905), (-0.052, 0.028, 0.780), (-0.030, 0.044, 0.770), (-0.044, 0.010, 0.745)])], HAIR, lambda q: {'Head': 0.65, 'UpperChest': 0.35})
    if style == 'cap':
        s.hull([H(*q) for q in nape], HAIR, HEADW)
        s.loft([ring(H(0.022, 0, 0.940), AHEAD, LEFT, 0.0610, 0.0545, 10, HEADW), ring(H(0.018, 0, 0.966), AHEAD, LEFT, 0.0620, 0.0550, 10, HEADW)], TRIM, 0.92, 0.98, cap0=True)
        s.loft([ring(H(0.018, 0, 0.964), AHEAD, LEFT, 0.0570, 0.0505, 10, HEADW), ring(H(0.008, 0, 0.992), AHEAD, LEFT, 0.0480, 0.0420, 10, HEADW), ring(H(-0.010, 0, 1.014), AHEAD, LEFT, 0.0240, 0.0220, 10, HEADW)],
               EXTRA, 0.93, 1.02, cap1=True)
    if style == 'scarf':
        s.hull([H(*q) for q in both([(0.075, 0.018, 0.958), (0.064, 0.044, 0.950), (0.020, 0.0555, 0.936), (-0.034, 0.042, 0.945), (0.050, 0.028, 0.999), (-0.004, 0.030, 1.005), (-0.040, 0.020, 0.978)])], EXTRA, HEADW)
        for side in (-1, 1):
            s.hull([H(f, l * side, u) for f, l, u in ((0.062, 0.044, 0.953), (0.014, 0.056, 0.945), (0.040, 0.051, 0.890), (0.052, 0.034, 0.842), (0.012, 0.052, 0.850), (-0.030, 0.034, 0.930))], EXTRA, HEADW)
        s.hull([H(*q) for q in both([(-0.020, 0.046, 0.940), (-0.046, 0.026, 0.915), (-0.036, 0.034, 0.830), (0.000, 0.046, 0.840)])], EXTRA, HEADW)
        s.hull([H(*q) for q in both([(0.060, 0.026, 0.846), (0.050, 0.020, 0.822), (-0.030, 0.040, 0.832), (-0.028, 0.034, 0.812), (0.010, 0.050, 0.836)])], EXTRA, {'Head': 0.5, 'Neck': 0.5})


# Перёд одежды сверху вниз: высота, центр, радиус вперёд, радиус вбок. По нему ложится передник.
DRESS = [(0.560, 0.024, 0.0665, 0.083), (0.500, 0.021, 0.080, 0.103), (0.420, 0.021, 0.092, 0.115), (0.280, 0.022, 0.102, 0.124), (0.105, 0.020, 0.116, 0.138)]
TUNIC_FRONT = [(0.720, 0.024, 0.068, 0.106), (0.670, 0.028, 0.072, 0.098), (0.600, 0.026, 0.068, 0.088), (0.560, 0.024, 0.074, 0.093), (0.505, 0.021, 0.084, 0.108), (0.440, 0.021, 0.094, 0.120), (0.372, 0.024, 0.108, 0.134), (0.300, 0.024, 0.112, 0.138)]


def extra(s, p):
    woman = p['sex'] == 'f'
    kind = p['extra']
    if kind in ('apron', 'leather'):
        # Передник: нагрудник и полотнище, которое идёт за ногами. Лежит чуть поверх одежды и повторяет её изгиб.
        w = skirt(0.54, 0.26, 0.5)
        rows = [(0.700, 0.050, spine), (0.600, 0.058, spine), (0.548, 0.064, spine), (0.505, 0.070, w), (0.440, 0.078, w), (0.372, 0.082, w), (0.225 if woman else 0.300, 0.086, w)]
        if woman:
            rows = rows[2:]
        under = DRESS if woman else TUNIC_FRONT

        def front(u, l):
            for (a, fa, ra, wa), (b, fb, rb, wb) in zip(under, under[1:]):
                if b <= u <= a:
                    t = (a - u) / (a - b)
                    f, r, half = fa + (fb - fa) * t, ra + (rb - ra) * t, wa + (wb - wa) * t
                    return f + r * (1 - min(1, abs(l) / half) ** 2.5) ** 0.4 + 0.011
            return under[-1][1] + under[-1][2] + 0.011
        prev = None
        behind = P(0, 0, 0.45)
        for u, half, weight in rows:
            line = [P(front(u, l), l, u) for l in (-half, -half * 0.5, half * 0.5, half)]
            ids = [s.vert(q, weight(q)) for q in line]
            if prev:
                for i in range(3):
                    s.face([prev[i], prev[i + 1], ids[i + 1], ids[i]], EXTRA, behind, 0.18, 0.70, 0.1)
            prev = ids
        s.loft([ring(P(0.024, 0, 0.546), AHEAD, LEFT, 0.0665 if woman else 0.074, 0.083 if woman else 0.093, 10, spine), ring(P(0.024, 0, 0.560), AHEAD, LEFT, 0.0665 if woman else 0.074, 0.083 if woman else 0.093, 10, spine)], EXTRA, 0.50, 0.58, bright=0.2)
        if not woman:
            for side in (-1, 1):
                a, b = P(0.092, 0.044 * side, 0.700), P(0.030, 0.050 * side, 0.796)
                off = LEFT * 0.007
                s.quad([a - off, a + off, b + off, b - off], EXTRA, {'UpperChest': 1}, P(0, 0, 0.70))
    if kind == 'strap':
        # Ремень через плечо и сумка у бедра.
        n = 14
        rows = []
        for i in range(n):
            t = 2 * math.pi * i / n
            f, l = math.cos(t), math.sin(t)
            u = 0.655 - l * 0.105
            ra, rb = (0.071, 0.092) if woman else (0.078, 0.108)
            pt = P(0.028 + math.copysign(abs(f) ** 0.8, f) * ra, math.copysign(abs(l) ** 0.8, l) * rb * (0.92 if l < 0 else 1), u)
            rows.append((pt, UP * 0.011 + LEFT * 0.004))
        for i in range(n):
            (a, da), (b, db) = rows[i], rows[(i + 1) % n]
            s.quad([a - da, b - db, b + db, a + da], EXTRA, {'Chest': 0.5, 'UpperChest': 0.5}, P(0.024, 0, 0.66), bright=0.2)
        s.hull([P(f, -(0.088 if woman else 0.098) - d, u) for f in (0.000, 0.052) for d in (0, 0.024) for u in (0.455, 0.520)] + [P(0.026, -0.125 if not woman else -0.115, 0.516)], EXTRA, {'Hips': 1})
    if kind == 'fur':
        # Меховая безрукавка нараспашку: наплечье и спина, край рваный.
        zig = [0.06, -0.04, 0.07, -0.05]
        rows = []
        for u, f, ra, rb in ((0.500, 0.022, 0.082, 0.104), (0.600, 0.025, 0.076, 0.098), (0.680, 0.026, 0.082, 0.110), (0.740, 0.022, 0.074, 0.122), (0.782, 0.014, 0.056, 0.088), (0.812, 0.012, 0.044, 0.050)):
            rows.append(ring(P(f, 0, u), AHEAD, LEFT, ra, rb, 12, spine, wobble=zig if u in (0.500, 0.740) else None))
        ids = [[s.vert(q, w) for q, w in zip(r[1], r[2])] for r in rows]
        for k in range(len(rows) - 1):
            for i in range(12):
                if i in (11, 0) and k < 4:      # спереди открыто
                    continue
                j = (i + 1) % 12
                s.face([ids[k][i], ids[k][j], ids[k + 1][j], ids[k + 1][i]], EXTRA, rows[k][0], 0.42, 0.82, 0.12 if (i + k) % 2 else -0.05)
    if kind == 'cloak':
        # Шарф и короткая накидка на спине.
        s.loft([ring(P(0.016, 0, 0.775), AHEAD, LEFT, 0.062, 0.080, 9, {'UpperChest': 1}), ring(P(0.018, 0, 0.800), AHEAD, LEFT, 0.058, 0.064, 9, {'UpperChest': 1}), ring(P(0.018, 0, 0.836), AHEAD, LEFT, 0.044, 0.046, 9, {'UpperChest': 0.5, 'Neck': 0.5})],
               EXTRA, 0.74, 0.85, cap0=True)
        w = skirt(0.54, 0.30)
        prev = None
        for u, f, half in ((0.790, -0.036, 0.070), (0.700, -0.066, 0.108), (0.560, -0.072, 0.106), (0.420, -0.088, 0.116), (0.300, -0.104, 0.124)):
            line = [P(f + 0.030, half, u), P(f, half * 0.55, u), P(f - 0.006, 0, u), P(f, -half * 0.55, u), P(f + 0.030, -half, u)]
            if u == 0.300:
                line = [q + UP * d for q, d in zip(line, (0.016, -0.014, 0.010, -0.018, 0.012))]
            weights = [spine(q) if u > 0.52 else w(q) for q in line]
            ids = [s.vert(q, v) for q, v in zip(line, weights)]
            back = [s.vert(q + AHEAD * 0.008, v) for q, v in zip(line, weights)]
            if prev:
                for i in range(4):
                    s.face([prev[i], prev[i + 1], ids[i + 1], ids[i]], EXTRA, P(0.06, 0, 0.55), 0.26, 0.80, 0.06 * (i % 2))
                    s.face([lining[i], lining[i + 1], back[i + 1], back[i]], DARK, P(-0.4, 0, 0.55), 0.0, 0.9)
            lining = back
            prev = ids


# ---------------------------------------------------------------- инструменты и ноша
class Prop(Shape):
    """Жёсткий предмет в метрах: начало в точке хвата, рукоять вдоль Z, лезвие к +X."""

    def box(self, size, at, cell, rot=0.0, taper=1.0, bright=0.0):
        m = Matrix.Translation(Vector(at)) @ Matrix.Rotation(rot, 4, 'Y')
        x, y, z = [v / 2 for v in size]
        self.hull([m @ Vector((a * x * (taper if c > 0 else 1), b * y * (taper if c > 0 else 1), c * z)) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)], cell, {'x': 1}, bright)

    def rod(self, a, b, r, cell, n=6, cap=True, r1=None):
        a, b = Vector(a), Vector(b)
        d = (b - a).normalized()
        u = d.orthogonal().normalized()
        v = d.cross(u)
        one = {'x': 1}
        self.loft([(p, [p + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * q for i in range(n)], [one] * n) for p, q in ((a, r), (b, r if r1 is None else r1))], cell,
                  min(a.z, b.z) - r, max(a.z, b.z) + r, cap, cap)

    def finish(self, material, owner, matrix):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.verts, [], [f[0] for f in self.faces])
        uv = me.uv_layers.new(name='UVMap')
        for poly, (ids, cell, low, high, bright) in zip(me.polygons, self.faces):
            poly.use_smooth = False
            for li, vi in zip(poly.loop_indices, ids):
                shade = clamp((self.verts[vi].z - low) / max(1e-4, high - low) + bright)
                uv.data[li].uv = ((cell + 0.5) / 16, (self.row + 0.08 + 0.84 * shade) / ROWS)
        me.materials.append(material)
        o = bpy.data.objects.new(self.name, me)
        scene.collection.objects.link(o)
        o.parent, o.parent_type, o.parent_bone = rig, 'BONE', owner
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.matrix_basis = matrix
        return o


def grip():
    """Где в правой ладони лежит рукоять: по мечу героя, как в hero_convert.py."""
    hand_bone = bone['Right_Hand']
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=f'{REPO}/Hero/Sword.glb')
    sword = [x for x in scene.objects if x not in before and x.type == 'MESH'][0]
    basis = Matrix.Translation((0, -hand_bone.length, 0)) @ Matrix(json.load(open(f'{UNPACKED}/Hero__Knight_Four_Separate_Attacks_FBX/Sockets/Regular_Sword.json')))
    pts = [basis @ v.co for v in sword.data.vertices]
    for x in [x for x in scene.objects if x not in before]:
        bpy.data.objects.remove(x)
    centre = sum(pts, Vector()) / len(pts)
    tip = max(pts, key=lambda p: (p - centre).length)
    blade = (tip - centre).normalized()
    edge = Vector((0, 1, 0))
    edge = (edge - blade * edge.dot(blade)).normalized()
    side = blade.cross(edge)
    finger = hand_bone.matrix_local.inverted() @ bone['Right_MiddleProximal'].matrix_local.translation - Vector((0, hand_bone.length, 0))
    return centre + blade * (finger - centre).dot(blade), edge, side, blade


def at_bone(owner, world):
    """Матрица предмета, стоящего в позе покоя в мировом месте world."""
    b = bone[owner]
    tail = WORLD @ b.matrix_local @ Matrix.Translation((0, b.length, 0))
    return tail.inverted() @ world


def person(f, l, u, scale=METRE):
    """Оси человека для ноши: X вперёд, Y влево, Z вверх, метры."""
    m = Matrix((AHEAD, LEFT, UP)).transposed().to_4x4()
    return Matrix.Translation(P(f, l, u)) @ m @ Matrix.Scale(scale, 4)


def tools(material):
    at, edge, side, blade = grip()
    inhand = Matrix.Translation(at) @ Matrix((edge, side, blade)).transposed().to_4x4() @ Matrix.Scale(METRE, 4)

    t = Prop('Tool_Axe', 1)
    t.rod((0, 0, -0.20), (0, 0, 0.52), 0.017, WOOD)
    t.box((0.10, 0.045, 0.10), (0.015, 0, 0.46), METAL)
    t.hull([(x, y, z) for x, y, z in ((0.05, 0.018, 0.50), (0.05, -0.018, 0.50), (0.05, 0.018, 0.42), (0.05, -0.018, 0.42), (0.17, 0, 0.545), (0.185, 0, 0.46), (0.17, 0, 0.375))], METAL, {'x': 1}, 0.25)
    t.finish(material, 'Right_Hand', inhand)

    t = Prop('Tool_Hammer', 1)
    t.rod((0, 0, -0.12), (0, 0, 0.27), 0.015, WOOD)
    t.box((0.17, 0.065, 0.065), (0.01, 0, 0.27), METAL)
    t.box((0.035, 0.078, 0.078), (0.085, 0, 0.27), METAL, bright=0.2)
    t.finish(material, 'Right_Hand', inhand)

    t = Prop('Tool_Hoe', 1)
    t.rod((0, 0, -0.45), (0, 0, 0.80), 0.016, WOOD)
    t.box((0.07, 0.04, 0.05), (0.02, 0, 0.79), METAL)
    t.hull([(0.05, 0.03, 0.80), (0.05, -0.03, 0.80), (0.05, 0.03, 0.775), (0.05, -0.03, 0.775), (0.20, 0.075, 0.745), (0.20, -0.075, 0.745), (0.20, 0.075, 0.735), (0.20, -0.075, 0.735)], METAL, {'x': 1}, 0.2)
    t.finish(material, 'Right_Hand', inhand)

    t = Prop('Tool_Blade', 1)
    t.rod((0, 0, -0.085), (0, 0, 0.055), 0.016, BELT)
    t.box((0.035, 0.035, 0.03), (0, 0, -0.095), METAL)
    t.box((0.12, 0.035, 0.022), (0.005, 0, 0.062), METAL)
    t.hull([(x, y, z) for z, k in ((0.07, 1.0), (0.44, 0.86)) for x, y in ((0.030 * k, 0), (-0.024 * k, 0), (0.004, 0.0075), (0.004, -0.0075))] + [(0.004, 0, 0.56)], METAL, {'x': 1}, 0.3)
    t.finish(material, 'Right_Hand', inhand)

    # Круглый щит на левом предплечье, лицом наружу.
    a, b = joint['Left_LowerArm'], joint['Left_Hand']
    along = (b - a).normalized()
    out = (LEFT - along * LEFT.dot(along)).normalized()
    place = Matrix.Translation(mix(a, b, 0.72) + out * 0.036) @ Matrix((along.cross(out).normalized() * -1, along, out)).transposed().to_4x4()
    if place.to_3x3().determinant() < 0:
        place = Matrix.Translation(mix(a, b, 0.72) + out * 0.036) @ Matrix((along.cross(out).normalized(), along, out)).transposed().to_4x4()
    t = Prop('Tool_Shield', 1)
    n = 10
    one = {'x': 1}

    def disc(z, r):
        c = Vector((0, 0, z))
        return c, [Vector((math.cos(2 * math.pi * i / n) * r, math.sin(2 * math.pi * i / n) * r, z)) for i in range(n)], [one] * n
    t.loft([disc(-0.012, 0.285), disc(0.028, 0.285)], METAL, -0.10, 0.06, cap0=True)
    t.loft([disc(0.027, 0.262), disc(0.050, 0.10)], WOOD, -0.03, 0.08)
    t.loft([disc(0.046, 0.085), disc(0.085, 0.045)], METAL, 0.0, 0.10, cap1=True)
    t.finish(material, 'Left_LowerArm', at_bone('Left_LowerArm', place @ Matrix.Scale(METRE, 4)))

    def bucket(s, x, y, z, water, r=0.145, h=0.25):
        low, top = (Vector((x, y, z)), Vector((x, y, z + h)))
        m = 9

        def loop(c, q, u=None):
            return Vector((c.x, c.y, c.z if u is None else u)), [Vector((c.x + math.cos(2 * math.pi * i / m) * q, c.y + math.sin(2 * math.pi * i / m) * q, c.z if u is None else u)) for i in range(m)], [one] * m
        s.loft([loop(low, r * 0.80), loop(top, r)], WOOD, z - 0.05, z + h, cap0=True)
        s.loft([loop(low, r * 0.86, z + h * 0.16), loop(low, r * 0.88, z + h * 0.28)], METAL, z, z + h)
        s.loft([loop(low, r * 0.99, z + h * 0.74), loop(low, r * 1.01, z + h * 0.86)], METAL, z, z + h)
        level = z + h * (0.86 if water else 0.12)
        centre, pts, ws = loop(low, r * (0.94 if water else 0.80), level)
        ids = [s.vert(q, one) for q in pts]
        s.face(ids, WATER if water else DARK, centre - Vector((0, 0, 1)), level - 0.2, level + 0.02, 0)

    # Ведро висит в левой руке: пустое по дороге к воде и полное обратно.
    hold = mix(joint['Left_Hand'], joint['Left_MiddleIntermediate'], 0.85)
    m = Matrix((AHEAD, LEFT, UP)).transposed().to_4x4()
    for name, full in (('Tool_Bucket', False), ('Load_Water', True)):
        t = Prop(name, 1)
        bucket(t, 0, 0, -0.42, full, 0.13, 0.23)
        for side_ in (-1, 1):
            t.rod((0, 0.125 * side_, -0.21), (0, 0.045 * side_, -0.02), 0.008, METAL, n=4)
        t.rod((0, -0.05, -0.015), (0, 0.05, -0.015), 0.012, WOOD, n=5)
        t.finish(material, 'Left_Hand', at_bone('Left_Hand', Matrix.Translation(hold) @ m @ Matrix.Scale(METRE, 4)))

    # ---- ноша перед грудью: держит руки позы «поднял ящик»
    t = Prop('Load_Wood', 1)
    for i, (x, z, r, shift) in enumerate(((0.00, 0.00, 0.062, 0.02), (0.125, 0.01, 0.058, -0.03), (0.060, 0.105, 0.060, 0.03), (-0.050, 0.110, 0.050, -0.02), (0.165, 0.115, 0.048, 0.01))):
        t.rod((x, -0.30 + shift, z), (x, 0.30 + shift, z), r, WOOD, n=6, cap=False)
        for end in (-0.30, 0.30):
            c = Vector((x, end + shift, z))
            ids = [t.vert(c + Vector((math.cos(2 * math.pi * k / 6 + 0.4) * r * 0.98, 0, math.sin(2 * math.pi * k / 6 + 0.4) * r * 0.98)), one) for k in range(6)]
            t.face(ids, STRAW, c - Vector((0, math.copysign(1, end), 0)), z - 0.1, z + 0.1, 0.1)
    t.finish(material, 'UpperChest', at_bone('UpperChest', person(0.165, 0, 0.560)))

    t = Prop('Load_Food', 1)
    n = 8

    def oval(z, a, b):
        c = Vector((0.09, 0, z))
        return c, [c + Vector((math.cos(2 * math.pi * (i + 0.5) / n) * a, math.sin(2 * math.pi * (i + 0.5) / n) * b, 0)) for i in range(n)], [one] * n
    t.loft([oval(-0.06, 0.12, 0.19), oval(0.10, 0.155, 0.235)], STRAW, -0.12, 0.12, cap0=True)
    t.loft([oval(0.08, 0.165, 0.245), oval(0.115, 0.165, 0.245)], WOOD, 0.0, 0.14)
    for x, y, z, r, cell in ((0.03, -0.12, 0.13, 0.075, LEAF), (0.13, -0.03, 0.14, 0.085, LEAF), (0.05, 0.11, 0.13, 0.080, LEAF), (0.17, 0.12, 0.12, 0.060, TRIM), (0.16, -0.15, 0.12, 0.055, LIPS)):
        t.hull([Vector((x, y, z)) + Vector((math.cos(a) * math.cos(b), math.sin(a) * math.cos(b), math.sin(b))) * r for a in [k * math.pi / 3 for k in range(6)] for b in (-0.7, 0.2, 1.1)], cell, one)
    t.finish(material, 'UpperChest', at_bone('UpperChest', person(0.165, 0, 0.560)))


# ---------------------------------------------------------------- сборка
def model():
    image = palette(f'{OUT}/Villagers_Palette.png')
    material = bpy.data.materials.new('Villagers')
    material.use_nodes = True
    tex = material.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = image
    shader = material.node_tree.nodes['Principled BSDF']
    material.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
    shader.inputs['Roughness'].default_value = 0.95
    for number, p in PEOPLE.items():
        s = Shape(f'Villager_{number:02d}', number)
        body(s, p)
        extra(s, p)
        o = s.build(material)
        o.data.update()
        print(o.name, 'треугольников', sum(len(f.vertices) - 2 for f in o.data.polygons), 'рост', round(max((WORLD @ v.co).z for v in o.data.vertices), 3))
    tools(material)
    bpy.context.view_layer.update()
    for o in scene.objects:
        if o.type == 'MESH' and not o.name.startswith('Villager_'):
            print(o.name, 'треугольников', sum(len(f.vertices) - 2 for f in o.data.polygons))
    export(f'{OUT}/Villagers.fbx', {'ARMATURE', 'MESH'}, False)


def export(path, types, bake):
    bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types=types, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                             primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=bake, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)
    print('OK', path)


# ---------------------------------------------------------------- рабочие движения
FPS = 30
ORDER = []


def order():
    """Кости от корня к концам."""
    def walk(b):
        ORDER.append(b.name)
        for c in b.children:
            walk(c)
    for b in rig.data.bones:
        if b.parent is None:
            walk(b)


def pure(m):
    """Без масштаба: только место и поворот."""
    loc, rot, _ = m.decompose()
    return Matrix.Translation(loc) @ rot.to_matrix().to_4x4()


REST = {}


def frame_of(at, blade, edge):
    """Система рукояти: Z вдоль неё, X — куда смотрят пальцы (и лезвие)."""
    z = blade.normalized()
    x = (edge - z * edge.dot(z)).normalized()
    return Matrix.Translation(at) @ Matrix((x, z.cross(x), z)).transposed().to_4x4()


def D(v):
    """Направление в осях человека."""
    return AHEAD * v[0] + LEFT * v[1] + UP * v[2]


def turn(axis, degrees):
    return Quaternion(axis, math.radians(degrees))


GRIP = {}


def hands():
    at, edge, side, blade = grip()
    b = bone['Right_Hand']
    right = Matrix.Translation(Vector((0, b.length, 0)) + at) @ Matrix((edge, side, blade)).transposed().to_4x4()
    GRIP['Right'] = right
    world = REST['Right_Hand'] @ right

    def mirror(v):
        return v - LEFT * (2 * v.dot(LEFT))
    place = mirror(world.translation - ORIGIN) + ORIGIN
    GRIP['Left'] = REST['Left_Hand'].inverted() @ frame_of(place, mirror(world.to_3x3() @ Vector((0, 0, 1))), mirror(world.to_3x3() @ Vector((1, 0, 0))))


def pchip(keys, t):
    """Монотонная кубическая кривая: между ключами не проскакивает мимо. Ключ с hit резко останавливает движение."""
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    i = max(k for k in range(len(keys) - 1) if keys[k][0] <= t)
    size = len(keys[0][1])
    out = []
    for c in range(size):
        def slope(a):
            return (keys[a + 1][1][c] - keys[a][1][c]) / (keys[a + 1][0] - keys[a][0])

        def tangent(k, incoming):
            if keys[k][2]:
                return slope(k - 1) * 1.9 if incoming else 0.0
            if k == 0 or k == len(keys) - 1:
                return 0.0
            a, b = slope(k - 1), slope(k)
            return 0.0 if a * b <= 0 else 2 * a * b / (a + b)
        h = keys[i + 1][0] - keys[i][0]
        x = (t - keys[i][0]) / h
        m0, m1 = tangent(i, False), tangent(i + 1, True)
        a, b = keys[i][1][c], keys[i + 1][1][c]
        out.append(a * (2 * x ** 3 - 3 * x ** 2 + 1) + h * m0 * (x ** 3 - 2 * x ** 2 + x) + b * (3 * x ** 2 - 2 * x ** 3) + h * m1 * (x ** 3 - x ** 2))
    return out


# Каналы позы и их значения стоя. Длины в единицах скелета (1,8 м = 0,976), углы в градусах.
STAND = dict(
    hips=(0, 0, 0), hrot=(0, 0, 0),                 # смещение таза; поворот, наклон вперёд, крен
    torso=(0, 2, 0), look=(0, 4),                   # поворот, наклон вперёд, крен; взгляд: вбок, вниз
    r=(0.045, -0.165, 0.455), rb=(1, 0, 0.1), re=(0.1, 0.1, -1),       # правая ладонь: место, вдоль большого пальца, вдоль пальцев
    l=(0.045, 0.165, 0.455), lb=(1, 0, 0.1), le=(0.1, -0.1, -1),
    rpole=(-0.7, -0.6, -0.5), lpole=(-0.7, 0.6, -0.5),
    rf=(0, 0, 0), lf=(0, 0, 0), ry=(0,), ly=(0,), rh=(0,), lh=(0,),     # смещения стоп, их разворот и подъём пятки
    knee=(0,),                                      # куда смотрят колени: 0 — вперёд, 1 — вверх
    fist=(1, 1), hold=(0,))                         # сжатие правой и левой кисти; левая ладонь на рукояти: 0 — нет, 1 — держит


def minimal(a, b):
    return a.normalized().rotation_difference(b.normalized())


def pose(c, grab=0.0):
    """Поза по каналам. Возвращает мировые матрицы костей. grab — место левой ладони на рукояти, м от правой."""
    delta, place = {}, {}

    def head_of(name):
        parent = bone[name].parent
        if parent is None:
            return joint[name] + D(c['hips'])
        return place[parent.name] + delta[parent.name] @ (joint[name] - joint[parent.name])

    def put(name, q):
        place[name] = head_of(name)
        delta[name] = q
    yaw, pitch, roll = c['hrot']
    base = turn(UP, yaw) @ turn(LEFT, pitch) @ turn(AHEAD, roll)
    put('Hips', base)
    twist, bend, side = c['torso']
    full = turn(UP, twist) @ turn(LEFT, bend) @ turn(AHEAD, side)
    for i, name in enumerate(('Spine', 'Chest', 'UpperChest')):
        put(name, base.slerp(full, (i + 1) / 3))
    look = turn(UP, c['look'][0]) @ turn(LEFT, c['look'][1])
    put('Neck', full.slerp(look, 0.45))
    put('Head', look)
    chest = delta['UpperChest']

    tool = frame_of(P(*c['r']), D(c['rb']), D(c['re']))
    wrist = {}
    wrist['Right'] = tool @ GRIP['Right'].inverted()
    free = frame_of(P(*c['l']), D(c['lb']), D(c['le'])) @ GRIP['Left'].inverted()
    if c['hold'][0] > 0:
        held = tool @ Matrix.Translation((0, 0, grab * METRE)) @ GRIP['Left'].inverted()
        k = min(1, c['hold'][0])
        wrist['Left'] = Matrix.Translation(free.translation.lerp(held.translation, k)) @ free.to_quaternion().slerp(held.to_quaternion(), k).to_matrix().to_4x4()
    else:
        wrist['Left'] = free
    for side, sign in (('Right', -1), ('Left', 1)):
        sh, up, low, hand_ = side + '_Shoulder', side + '_UpperArm', side + '_LowerArm', side + '_Hand'
        target = wrist[side].translation
        # Ключица поднимается и выходит вперёд вслед за рукой.
        at = place['UpperChest'] + chest @ (joint[sh] - joint['UpperChest'])
        arm_rest = at + chest @ (joint[up] - joint[sh])
        d = target - arm_rest
        lift = clamp((d.dot(UP) + 0.05) / 0.30) * 22
        ahead = clamp((d.dot(chest @ AHEAD) - 0.08) / 0.22) * 14
        put(sh, turn(chest @ AHEAD, sign * lift) @ turn(UP, -sign * ahead) @ chest)
        shoulder = head_of(up)
        a, b = (joint[low] - joint[up]).length, (joint[hand_] - joint[low]).length
        d = target - shoulder
        reach = min(d.length, (a + b) * 0.998)
        if d.length > (a + b) * 1.02:
            REACH.append(round(d.length / (a + b), 2))
        aim = d.normalized()
        pole = D(c['rpole' if side == 'Right' else 'lpole'])
        pole = (pole - aim * pole.dot(aim)).normalized()
        x = (a * a - b * b + reach * reach) / (2 * reach)
        elbow = shoulder + aim * x + pole * math.sqrt(max(0, a * a - x * x))
        put(up, minimal(delta[sh] @ (joint[low] - joint[up]), elbow - shoulder) @ delta[sh])
        put(low, minimal(delta[up] @ (joint[hand_] - joint[low]), target - elbow) @ delta[up])
        turned = wrist[side].to_quaternion() @ REST[hand_].to_quaternion().inverted()
        put(hand_, turned)
        fingers(side, c['fist'][0 if side == 'Right' else 1], delta, place, put)
    for side, sign in (('Right', -1), ('Left', 1)):
        s_ = 'r' if side == 'Right' else 'l'
        up, low, foot = side + '_UpperLeg', side + '_LowerLeg', side + '_Foot'
        step = c[s_ + 'f']
        heel = c[s_ + 'h'][0]
        spin = turn(UP, c[s_ + 'y'][0])
        sole = spin @ turn(LEFT, heel)
        # Подъём пятки: стопа поворачивается вокруг носка.
        toe = joint[side + '_Toes']
        ankle = toe + D(step) + sole @ (joint[foot] - toe) + (spin @ (toe - joint[foot]) - (toe - joint[foot])) * 0
        hip = head_of(up)
        a, b = (joint[low] - joint[up]).length, (joint[foot] - joint[low]).length
        d = ankle - hip
        reach = min(d.length, (a + b) * 0.999)
        aim = d.normalized()
        k = c['knee'][0]
        pole = spin @ (AHEAD * (1 - k) + UP * k + LEFT * sign * 0.22)
        pole = (pole - aim * pole.dot(aim)).normalized()
        x = (a * a - b * b + reach * reach) / (2 * reach)
        knee = hip + aim * x + pole * math.sqrt(max(0, a * a - x * x))
        put(up, minimal(base @ (joint[low] - joint[up]), knee - hip) @ base)
        put(low, minimal(delta[up] @ (joint[foot] - joint[low]), ankle - knee) @ delta[up])
        put(foot, sole)
        put(side + '_Toes', spin)
    out = {}
    for name in ORDER:
        if name not in delta:
            parent = bone[name].parent
            put(name, delta[parent.name] if parent else Quaternion())
        out[name] = Matrix.Translation(place[name]) @ (delta[name] @ REST[name].to_quaternion()).to_matrix().to_4x4()
    return out


REACH = []


def fingers(side, fist, delta, place, put):
    hand_ = side + '_Hand'
    spread = (joint[side + '_IndexProximal'] - joint[side + '_PinkyProximal']).normalized()
    along = (joint[side + '_MiddleProximal'] - joint[hand_]).normalized()
    palm = (REST[hand_] @ GRIP[side]).translation - joint[side + '_MiddleProximal']
    axis = spread if spread.cross(along).dot(palm) > 0 else -spread
    for finger in ('Index', 'Middle', 'Ring', 'Pinky'):
        angle = 0
        for part, bend in (('Proximal', 62), ('Intermediate', 74), ('Distal', 40)):
            name = f'{side}_{finger}{part}'
            if name not in bone:
                continue
            angle += bend * (0.18 + 0.82 * fist)
            put(name, delta[hand_] @ turn(axis, angle))
    angle = 0
    for part, bend in (('Proximal', 12), ('Intermediate', 26), ('Distal', 30)):
        name = f'{side}_Thumb{part}'
        if name not in bone:
            continue
        angle += bend * fist
        put(name, delta[hand_] @ turn(axis, angle))


def bake(name, length, keys, grab=0.0):
    """keys: [(секунда, {канал: значение}, удар?)] → действие с ключами на каждом кадре."""
    tracks = {}
    for channel, still in STAND.items():
        own = [(k[0], k[1][channel], len(k) > 2 and k[2]) for k in keys if channel in k[1]]
        tracks[channel] = own or [(0.0, still, False)]
    action = bpy.data.actions.new(name)
    rig.animation_data_create()
    rig.animation_data.action = action
    frames = int(round(length * FPS))
    last = {}
    REACH.clear()
    for f in range(frames + 1):
        t = f / FPS
        c = {k: (pchip(v, t) if len(v) > 1 else v[0][1]) for k, v in tracks.items()}
        world = pose(c, grab)
        for n in ORDER:
            b = bone[n]
            pb = rig.pose.bones[n]
            if b.parent:
                local = (REST[b.parent.name].inverted() @ REST[n]).inverted() @ world[b.parent.name].inverted() @ world[n]
            else:
                local = REST[n].inverted() @ world[n]
            q = local.to_quaternion()
            if n in last and last[n].dot(q) < 0:
                q.negate()
            last[n] = q
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = q
            pb.keyframe_insert('rotation_quaternion', frame=f)
            if b.parent is None:
                pb.location = local.translation
                pb.keyframe_insert('location', frame=f)
    action.use_fake_user = True
    if name == 'Carry':
        w = pose({k: v[0][1] for k, v in tracks.items()}, grab)
        middle = (w['Right_Hand'].translation + w['Left_Hand'].translation) * 0.5
        away = P(0.165, 0, 0.560) - middle
        print('НОША от середины между кистями, м игры: вперёд', round(away.dot(AHEAD) / METRE, 3), 'вверх', round(away.dot(UP) / METRE, 3))
    print(name, f'{length} с, кадров {frames}', 'рука не достаёт: ' + str(max(REACH)) if REACH else '')
    return action


def clips():
    order()
    for b in rig.data.bones:
        REST[b.name] = pure(WORLD @ b.matrix_local)
    hands()
    made = []
    stance = dict(rf=(-0.075, -0.020, 0), lf=(0.085, 0.010, 0), ry=(-22,), ly=(8,), rh=(10,), hold=(1,))
    # ---- рубит ствол перед собой: замах справа из-за плеча, лезвие идёт справа налево; контакт ровно на середине
    ready = dict(r=(0.150, -0.085, 0.545), rb=(0.42, 0.42, 0.80), re=(0.60, 0.45, -0.55), hips=(0, 0, -0.020), hrot=(-4, 4, 0), torso=(-6, 10, 0), look=(0, 6), **stance)
    back = dict(r=(-0.010, -0.195, 0.715), rb=(-0.62, -0.30, 0.72), re=(-0.50, -0.55, -0.66), hips=(-0.020, -0.020, -0.018), hrot=(-22, 0, 0), torso=(-52, 2, 4), look=(-4, 6))
    side = dict(r=(0.085, -0.225, 0.610), rb=(0.10, -0.96, 0.25), re=(0.96, 0.10, 0.05), hips=(0, -0.005, -0.030), hrot=(-8, 6, 0), torso=(-26, 10, 4), look=(-2, 8))
    hit = dict(r=(0.180, -0.070, 0.500), rb=(0.90, 0.36, -0.10), re=(-0.33, 0.93, 0.02), hips=(0.020, 0.012, -0.038), hrot=(10, 8, 0), torso=(14, 18, -3), look=(0, 10))
    pull = dict(r=(0.130, -0.110, 0.520), rb=(0.82, 0.10, 0.15), re=(0.10, 0.96, -0.1), hips=(-0.004, 0, -0.026), hrot=(0, 5, 0), torso=(-2, 12, 0), look=(0, 7))
    made.append(bake('Chop', 2.0, [(0, ready), (0.62, back), (0.72, back), (0.89, side), (1.0, hit, True), (1.14, hit), (1.42, pull), (2.0, ready)], grab=-0.13))
    # ---- молоток: правая бьёт сверху вниз и вперёд, левая придерживает доску
    left = dict(l=(0.235, 0.050, 0.545), lb=(0.1, 0.35, 0.93), le=(0.92, -0.36, 0.05), rf=(-0.050, -0.012, 0), lf=(0.055, 0.008, 0), ry=(-14,), ly=(4,))
    raised = dict(r=(0.085, -0.175, 0.760), rb=(-0.38, 0.02, 0.92), re=(0.92, 0.10, 0.38), hips=(0, 0, -0.012), hrot=(-6, 3, 0), torso=(-18, 6, 0), look=(4, 14), **left)
    blow = dict(r=(0.225, -0.060, 0.570), rb=(0.72, 0.16, 0.42), re=(0.44, 0.10, -0.86), hips=(0.010, 0, -0.022), hrot=(2, 5, 0), torso=(8, 14, 0), look=(4, 18), **left)
    bounce = dict(r=(0.205, -0.075, 0.610), rb=(0.55, 0.12, 0.66), re=(0.66, 0.10, -0.60), torso=(4, 12, 0), hips=(0.008, 0, -0.020), **left)
    made.append(bake('Hammer', 1.2, [(0, bounce), (0.36, raised), (0.42, raised), (0.60, blow, True), (0.70, blow), (0.86, bounce), (1.2, bounce)]))
    # ---- мотыга: поднять, вонзить перед собой, протянуть на себя
    field = dict(rf=(-0.060, -0.015, 0), lf=(0.075, 0.012, 0), ry=(-18,), ly=(6,), rh=(6,), hold=(1,))
    up = dict(r=(0.150, -0.085, 0.700), rb=(0.62, 0.10, 0.70), re=(0.70, 0.05, -0.62), hips=(0, 0, -0.010), hrot=(-5, 2, 0), torso=(-14, 4, 0), look=(0, 14), **field)
    top = dict(r=(0.125, -0.095, 0.760), rb=(0.36, 0.08, 0.92), re=(0.92, 0.04, -0.36), hips=(-0.006, 0, -0.006), hrot=(-7, 0, 0), torso=(-18, -1, 0), look=(0, 14))
    dig = dict(r=(0.205, -0.055, 0.425), rb=(0.42, 0.10, -0.90), re=(-0.90, 0.02, -0.42), hips=(-0.022, 0, -0.062), hrot=(0, 16, 0), torso=(2, 40, 0), look=(0, 34))
    drag = dict(r=(0.120, -0.080, 0.440), rb=(0.46, 0.12, -0.86), re=(-0.86, 0.02, -0.46), hips=(-0.036, 0, -0.050), hrot=(-4, 13, 0), torso=(-6, 32, 0), look=(0, 32))
    low = dict(r=(0.130, -0.085, 0.520), rb=(0.86, 0.14, -0.40), re=(-0.40, 0.02, -0.90), hips=(-0.016, 0, -0.030), torso=(-8, 18, 0), look=(0, 24))
    made.append(bake('Dig', 2.25, [(0, up), (0.62, top), (0.72, top), (1.125, dig, True), (1.20, dig), (1.62, drag), (1.90, low), (2.25, up)], grab=-0.30))
    # ---- черпает ведром в левой руке: присел, наклонился, зачерпнул, поднял
    bank = dict(rf=(-0.060, -0.010, 0), lf=(0.080, 0.014, 0), ry=(-16,), ly=(6,))
    hang = dict(l=(0.070, 0.175, 0.420), lb=(1, 0, 0), le=(0.05, -0.05, -1), torso=(0, 5, 0), look=(4, 16), fist=(0.4, 1), **bank)
    dip = dict(l=(0.235, 0.105, 0.262), lb=(1, -0.1, -0.1), le=(-0.10, -0.05, -1), r=(0.120, -0.115, 0.300), rb=(0.2, 0.95, 0.1), re=(0.80, -0.15, -0.58), hips=(-0.045, -0.006, -0.135), hrot=(0, 22, 0), torso=(-10, 50, 0), look=(4, 42), rh=(26,), fist=(0.2, 1))
    scoop = dict(l=(0.215, 0.115, 0.290), lb=(1, -0.1, 0.35), le=(0.30, -0.05, -0.95), r=(0.120, -0.115, 0.305), rb=(0.2, 0.95, 0.1), re=(0.80, -0.15, -0.58), hips=(-0.042, -0.006, -0.120), hrot=(0, 20, 0), torso=(-8, 44, 0), look=(4, 40), rh=(24,), fist=(0.2, 1))
    made.append(bake('Draw', 2.0, [(0, dict(STAND, **hang)), (0.90, dip), (1.0, dip), (1.30, scoop), (2.0, dict(STAND, **hang))]))
    # ---- взять с земли, положить, нести
    palms = dict(rb=(0.86, -0.46, 0.05), re=(0.44, 0.84, -0.10), lb=(0.86, 0.46, 0.05), le=(0.44, -0.84, -0.10), fist=(0.45, 0.45))
    carry = dict(r=(0.180, -0.115, 0.520), l=(0.180, 0.115, 0.520), rpole=(-0.55, -0.55, -0.65), lpole=(-0.55, 0.55, -0.65), hips=(-0.006, 0, -0.006), hrot=(0, 0, 0), torso=(0, -4, 0), look=(0, 6), rf=(0, 0, 0), lf=(0, 0, 0), rh=(0,), lh=(0,), **palms)
    down = dict(rb=(0.96, -0.10, -0.10), re=(0.08, 0.36, -0.93), lb=(0.96, 0.10, -0.10), le=(0.08, -0.36, -0.93), fist=(0.25, 0.25))
    grab = dict(r=(0.225, -0.135, 0.105), l=(0.225, 0.135, 0.105), hips=(-0.070, 0, -0.262), hrot=(0, 34, 0), torso=(0, 70, 0), look=(0, 44), rf=(-0.050, 0, 0), lf=(0.040, 0, 0), rh=(34,), lh=(6,), rpole=(-0.55, -0.55, -0.65), lpole=(-0.55, 0.55, -0.65), **down)
    rise = dict(r=(0.225, -0.125, 0.330), l=(0.225, 0.125, 0.330), hips=(-0.055, 0, -0.140), hrot=(0, 18, 0), torso=(0, 32, 0), look=(0, 26), rh=(20,), lh=(2,), rb=(0.92, -0.32, 0.0), re=(0.30, 0.70, -0.60), lb=(0.92, 0.32, 0.0), le=(0.30, -0.70, -0.60))
    stand = dict(STAND, rpole=(-0.55, -0.55, -0.65), lpole=(-0.55, 0.55, -0.65), fist=(0.5, 0.5))
    made.append(bake('Take', 1.4, [(0, stand), (0.62, grab), (0.72, grab), (1.05, rise), (1.4, carry)]))
    made.append(bake('Put', 1.4, [(0, carry), (0.35, rise), (0.68, grab), (0.78, grab), (1.4, stand)]))
    breath = dict(carry, torso=(0, -2.5, 0), r=(0.180, -0.115, 0.524), l=(0.180, 0.115, 0.524))
    made.append(bake('Carry', 2.0, [(0, carry), (1.0, breath), (2.0, carry)]))
    # ---- сидит, обхватив колени: прячется, отдыхает в хижине, ранен
    sit = dict(hips=(-0.105, 0, -0.448), hrot=(0, -14, 0), torso=(0, 24, 0), look=(0, 30), rf=(0.165, 0.040, 0), lf=(0.145, -0.040, 0), ry=(-4,), ly=(4,), rh=(0,), lh=(0,), knee=(1,),
               r=(0.128, 0.020, 0.185), rb=(0.10, 0.10, 0.98), re=(0.20, 0.97, -0.10), l=(0.112, -0.012, 0.170), lb=(0.10, -0.10, 0.98), le=(0.20, -0.97, -0.10), rpole=(-0.2, -0.95, -0.35), lpole=(-0.2, 0.95, -0.35), fist=(0.35, 0.35))
    inhale = dict(sit, torso=(0, 21, 0), look=(0, 27), r=(0.126, 0.020, 0.188), l=(0.110, -0.012, 0.173))
    crouch = dict(hips=(-0.070, 0, -0.280), hrot=(0, 20, 0), torso=(0, 44, 0), look=(0, 34), r=(0.110, -0.150, 0.240), rb=(0.6, 0.6, 0.1), re=(0.4, -0.1, -0.9), l=(0.110, 0.150, 0.240), lb=(0.6, -0.6, 0.1), le=(0.4, 0.1, -0.9), rh=(26,), lh=(20,), rf=(0.040, 0.020, 0), lf=(0.030, -0.020, 0), knee=(0.25,))
    made.append(bake('Fall', 1.2, [(0, stand), (0.55, crouch), (1.0, sit), (1.2, sit)]))
    made.append(bake('Sit', 3.0, [(0, sit), (1.5, inhale), (3.0, sit)]))
    return made


def light(samples=16, size=(1500, 1040)):
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
    scene.collection.objects.link(sun)
    sun.data.energy = 3.6
    sun.data.angle = 0.02
    sun.rotation_euler = (math.radians(48), math.radians(12), math.radians(60))
    world = bpy.data.worlds.new('W')
    scene.world = world
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (0.42, 0.47, 0.52, 1)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y = size


def camera(at, target, lens=50, ortho=None):
    cam = scene.camera or bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam'))
    if cam.name not in scene.collection.objects:
        scene.collection.objects.link(cam)
    scene.camera = cam
    cam.location = at
    cam.rotation_euler = (Vector(target) - Vector(at)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.lens = lens
    if ortho:
        cam.data.type = 'ORTHO'
        cam.data.ortho_scale = ortho


def export_clips(made):
    """Все движения одним файлом: Unity видит их как отдельные записи «Armature|Chop»."""
    for o in list(scene.objects):
        if o is not rig:
            bpy.data.objects.remove(o)
    for a in list(bpy.data.actions):
        if a not in made:
            bpy.data.actions.remove(a)
    rig.animation_data.action = made[0]
    scene.frame_start, scene.frame_end = 0, int(max(a.frame_range[1] for a in made))
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/Villagers_Work.fbx', use_selection=False, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                             primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.3, path_mode='STRIP')
    print('OK', f'{OUT}/Villagers_Work.fbx')


HOLD = (0.0, 0.075)
# Кто и с чем показан на контрольных кадрах движения.
SHOW = {'Chop': (2, ['Tool_Axe']), 'Hammer': (10, ['Tool_Hammer']), 'Dig': (5, ['Tool_Hoe']), 'Draw': (8, ['Tool_Bucket']), 'Take': (4, []), 'Put': (4, ['Load_Wood']), 'Carry': (1, ['Load_Food']), 'Fall': (6, []), 'Sit': (3, [])}


def strips(made):
    """Лента кадров каждого движения: сбоку-спереди и спереди."""
    light(8, (260, 300))
    ground = bpy.data.meshes.new('Ground')
    ground.from_pydata([P(-3, -3, 0), P(3, -3, 0), P(3, 3, 0), P(-3, 3, 0)], [], [(0, 1, 2, 3)])
    scene.collection.objects.link(bpy.data.objects.new('Ground', ground))
    for a in made:
        rig.animation_data.action = a
        who, props = SHOW[a.name]
        for o in scene.objects:
            if o.type == 'MESH' and o.name != 'Ground':
                o.hide_render = not (o.name == f'Villager_{who:02d}' or o.name in props)
        n = 8
        for i in range(n):
            f = a.frame_range[1] * i / n if a.name in ('Chop', 'Hammer', 'Dig', 'Draw') else a.frame_range[1] * i / (n - 1)
            scene.frame_set(int(round(f)))
            for name in props:
                if name.startswith('Load_'):
                    o = scene.objects[name]
                    o.parent = None
                    middle = sum((WORLD @ rig.pose.bones[x].head for x in ('Right_Hand', 'Left_Hand')), Vector()) * 0.5
                    o.matrix_world = person(0, 0, 0) @ Matrix.Identity(4)
                    o.matrix_world.translation = middle + AHEAD * HOLD[0] * METRE + UP * HOLD[1] * METRE
            for view, at in (('side', P(1.1, -2.6, 0.95)), ('front', P(2.7, 0.9, 0.95))):
                camera(at, P(0.07, 0, 0.47), ortho=1.25)
                scene.render.filepath = f'{PREVIEW}/strip/{a.name}_{view}_{i}.png'
                bpy.ops.render.render(write_still=True)


if 'model' in WHAT:
    model()
    if PREVIEW and 'people' in WHAT:
        os.makedirs(PREVIEW, exist_ok=True)
        light()
        # Все двенадцать в ряд: копии сеток без скелета, в позе покоя.
        bodies = [o for o in scene.objects if o.name.startswith('Villager_')]
        props = [o for o in scene.objects if o.type == 'MESH' and o not in bodies]
        for o in props:
            o.hide_render = True
        for turn, name in ((0, 'front'), (150, 'back')):
            made = []
            for i, o in enumerate(bodies):
                o.hide_render = True
                c = bpy.data.objects.new('c', o.data)
                scene.collection.objects.link(c)
                spot = LEFT * ((i % 6) - 2.5) * -0.52 + UP * (0 if i >= 6 else 1.12)
                c.matrix_world = Matrix.Translation(ORIGIN + spot) @ Matrix.Rotation(math.radians(turn - 18), 4, 'Z') @ Matrix.Translation(-ORIGIN) @ WORLD
                made.append(c)
            camera(ORIGIN + AHEAD * 6 + UP * 1.25, ORIGIN + UP * 1.06, ortho=3.3)
            scene.render.filepath = f'{PREVIEW}/people_{name}.png'
            bpy.ops.render.render(write_still=True)
            for c in made:
                bpy.data.objects.remove(c)

if 'clips' in WHAT:
    made = clips()
    if PREVIEW and 'strips' in WHAT:
        strips(made)
    export_clips(made)
