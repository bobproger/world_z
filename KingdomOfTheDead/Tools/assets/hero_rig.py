"""Общее для моделей и движений на скелете героя: сам скелет, гранёные сетки, предметы в руках, поза по каналам и запись клипов.

Подключают build_villagers.py и build_rider.py. Первые три довода у них одинаковые: <репозиторий> <распакованные архивы> <выходная папка>.
"""
import json, math, os, sys
import bpy, bmesh
from mathutils import Matrix, Quaternion, Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
REPO, UNPACKED, OUT = args[:3]
os.makedirs(OUT, exist_ok=True)
METRE = 0.976 / 1.8   # метр игры в единицах скелета

# Столбцы палитры Villagers_Palette.png; строка — житель.
SKIN, HAIR, TUNIC, TRIM, TROUSERS, BOOTS, BELT, LINEN, EXTRA, DARK, METAL, WOOD, STRAW, WATER, LEAF, LIPS = range(16)
ROWS = 16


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

    def rod(self, a, b, r, cell, n=6, cap=True, r1=None):
        a, b = Vector(a), Vector(b)
        d = (b - a).normalized()
        u = d.orthogonal().normalized()
        v = d.cross(u)
        one = {'x': 1}
        self.loft([(p, [p + (u * math.cos(2 * math.pi * i / n) + v * math.sin(2 * math.pi * i / n)) * q for i in range(n)], [one] * n) for p, q in ((a, r), (b, r if r1 is None else r1))], cell,
                  min(a.z, b.z) - r, max(a.z, b.z) + r, cap, cap)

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


# ---------------------------------------------------------------- инструменты и ноша
class Prop(Shape):
    """Жёсткий предмет в метрах: начало в точке хвата, рукоять вдоль Z, лезвие к +X."""

    def box(self, size, at, cell, rot=0.0, taper=1.0, bright=0.0):
        m = Matrix.Translation(Vector(at)) @ Matrix.Rotation(rot, 4, 'Y')
        x, y, z = [v / 2 for v in size]
        self.hull([m @ Vector((a * x * (taper if c > 0 else 1), b * y * (taper if c > 0 else 1), c * z)) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)], cell, {'x': 1}, bright)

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
    knee=(0,), splay=(0.22,),                       # куда смотрят колени: 0 — вперёд, 1 — вверх; насколько в стороны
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
        pole = spin @ (AHEAD * (1 - k) + UP * k + LEFT * sign * c['splay'][0])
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


def M(f, l, u):
    """Метры игры → единицы скелета."""
    return tuple(v * METRE for v in (f, l, u))


def foot(side, f, l, u=0.039):
    """Смещение стопы, при котором носок оказывается в точке (f, l, u), м."""
    v = joint[side + '_Toes'] - ORIGIN
    return tuple(a * METRE - b for a, b in zip((f, l, u), (v.dot(AHEAD), v.dot(LEFT), v.dot(UP))))


def feet(rf, lf, ry=0, ly=0, rh=0, lh=0):
    return dict(rf=foot('Right', *rf), lf=foot('Left', *lf), ry=(ry,), ly=(ly,), rh=(rh,), lh=(lh,))


def bake(name, length, keys, grab=0.0, place=None, root=None):
    """keys: [(секунда, {канал: значение}, удар?)] → действие с ключами на каждом кадре. place переставляет всего человека целиком.
    root(t) — где в это время его ведёт игра, м (вперёд, вверх): тогда позы заданы в мире, и опоры стоят на месте, пока тело движется."""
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
        if root is not None:
            f_, u_ = root(t)
            for k in ('hips', 'r', 'l', 'rf', 'lf'):
                c[k] = (c[k][0] - f_ * METRE, c[k][1], c[k][2] - u_ * METRE)
        world = pose(c, grab)
        if place is not None:
            world = {n: place @ m for n, m in world.items()}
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


def prepare():
    """Один раз перед записью клипов: порядок костей, поза покоя, место рукояти в ладонях."""
    order()
    for b in rig.data.bones:
        REST[b.name] = pure(WORLD @ b.matrix_local)
    hands()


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


def export_clips(made, path):
    """Все движения одним файлом: Unity видит их как отдельные записи «Armature|Chop»."""
    for o in list(scene.objects):
        if o is not rig:
            bpy.data.objects.remove(o)
    for a in list(bpy.data.actions):
        if a not in made:
            bpy.data.actions.remove(a)
    rig.animation_data.action = made[0]
    scene.frame_start, scene.frame_end = 0, int(max(a.frame_range[1] for a in made))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                             primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.3, path_mode='STRIP')
    print('OK', path)
