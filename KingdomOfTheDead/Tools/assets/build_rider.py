"""Езда верхом: посадка, движения героя в седле и сбруя коня.

Конь из комплекта приехал без седла, а посадочных движений человека в комплекте нет, поэтому они сделаны здесь на скелете героя.
Сам конь не меняется: сбруя лежит отдельным файлом и в игре крепится к его костям.
Выход движений — Hero_Ride.fbx. Начало координат у езды и ударов — RiderSocket коня, у посадки — земля сбоку от коня, лицом к нему.
Выход сбруи — Horse_Tack.fbx в осях модели коня, краски из палитры жителей. Кость для каждой детали названа в SteedActor.Straps.
Запуск: python build_rider.py <репозиторий> <распакованные архивы> <выходная папка> [что: clips,tack,strips] [папка для контрольных кадров]
"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hero_rig import *

WHAT = (args[3] if len(args) > 3 else 'clips,tack').split(',')
PREVIEW = args[4] if len(args) > 4 else None
SEAT = 1.285            # высота RiderSocket над землёй в покое, м
HIP = 0.918             # высота тазобедренных суставов стоящего героя, м
SIDE = 0.66             # от середины коня до места, с которого садятся, м
FORWARD = Vector((0, -1, 0))   # куда смотрит конь в Blender


def M(f, l, u):
    """Метры игры → единицы скелета."""
    return tuple(v * METRE for v in (f, l, u))


def seat(f, l, u):
    """Смещение таза, при котором тазобедренные суставы оказываются в точке (f, l, u) от гнезда всадника."""
    return M(f, l, u - HIP)


def foot(side, f, l, u):
    """Смещение стопы, при котором носок оказывается в точке (f, l, u), м."""
    v = joint[side + '_Toes'] - ORIGIN
    return tuple(a * METRE - b for a, b in zip((f, l, u), (v.dot(AHEAD), v.dot(LEFT), v.dot(UP))))


def around(c, yaw, at):
    """Поза, повёрнутая на yaw градусов и перенесённая в точку at, м."""
    q = turn(Vector((0, 0, 1)), yaw)
    shift = Vector(M(*at))
    out = dict(STAND, **c)

    def spot(v):
        return tuple(q @ Vector(v) + shift)

    def way(v):
        return tuple(q @ Vector(v))
    out['hips'] = tuple(q @ Vector(out['hips']) + shift)
    for k in ('r', 'l'):
        out[k] = spot(out[k])
    for k in ('rb', 're', 'lb', 'le', 'rpole', 'lpole'):
        out[k] = way(out[k])
    a, b, r = out['hrot']
    out['hrot'] = (a + yaw, b, r)
    a, b, r = out['torso']
    out['torso'] = (a + yaw, b, r)
    a, b = out['look']
    out['look'] = (a + yaw, b)
    for k, side in (('rf', 'Right'), ('lf', 'Left')):
        v = joint[side + '_Toes'] - ORIGIN
        rest = Vector((v.dot(AHEAD), v.dot(LEFT), v.dot(UP)))
        out[k] = tuple(q @ (rest + Vector(out[k])) + shift - rest)
    out['ry'], out['ly'] = (out['ry'][0] + yaw,), (out['ly'][0] + yaw,)
    return out


def mirrored(c):
    """Та же поза, отражённая слева направо."""
    flip = lambda v: (v[0], -v[1], v[2])
    out = dict(c)
    for a, b in (('r', 'l'), ('rb', 'lb'), ('re', 'le'), ('rpole', 'lpole'), ('rf', 'lf')):
        for x, y in ((a, b), (b, a)):
            if y in c:
                out[x] = flip(c[y])
    for a, b in (('ry', 'ly'),):
        for x, y in ((a, b), (b, a)):
            if y in c:
                out[x] = (-c[y][0],)
    for x, y in (('rh', 'lh'), ('lh', 'rh')):
        if y in c:
            out[x] = c[y]
    if 'hips' in c:
        out['hips'] = flip(c['hips'])
    for k in ('hrot', 'torso'):
        if k in c:
            out[k] = (-c[k][0], c[k][1], -c[k][2])
    if 'look' in c:
        out['look'] = (-c['look'][0], c['look'][1])
    if 'fist' in c:
        out['fist'] = (c['fist'][1], c['fist'][0])
    return out


# ---------------------------------------------------------------- конь: гнездо всадника по его же клипам
def horse():
    """Ставит коня гнездом в начало координат человека. Возвращает скелет и общий родитель."""
    before = set(scene.objects)
    actions = set(bpy.data.actions)
    fps = scene.render.fps
    bpy.ops.import_scene.fbx(filepath=f'{UNPACKED}/Mounts__Horse_FBX_Unity/RidingHorse.fbx')
    scene.render.fps = fps
    new = [o for o in scene.objects if o not in before]
    steed = next(o for o in new if o.type == 'ARMATURE')
    hold = bpy.data.objects.new('HorseHold', None)
    scene.collection.objects.link(hold)
    for o in new:
        if o.parent is None:
            o.parent = hold
    clips = {a.name.split('|')[-1].split('.')[0]: a for a in bpy.data.actions if a not in actions}
    steed.animation_data.action = None
    for b in steed.pose.bones:
        b.matrix_basis.identity()
    bpy.context.view_layer.update()
    socket = steed.matrix_world @ steed.data.bones['RiderSocket'].head_local
    aim = FORWARD.rotation_difference(AHEAD).to_matrix().to_4x4()
    hold.matrix_world = Matrix.Translation(ORIGIN) @ aim @ Matrix.Scale(METRE, 4) @ Matrix.Translation(-socket)
    bpy.context.view_layer.update()
    return steed, hold, clips


def play(obj, action):
    obj.animation_data_create()
    obj.animation_data.action = action
    if action is not None and hasattr(obj.animation_data, 'action_slot') and action.slots:
        obj.animation_data.action_slot = action.slots[0]


def sway(steed, clip, n=12):
    """Как ходит гнездо всадника в клипе коня: [(вперёд, влево, вверх, м; наклон, °)] на n равных долей."""
    play(steed, clip)
    f0, f1 = clip.frame_range
    out = []
    for i in range(n):
        f = f0 + (f1 - f0) * i / n
        scene.frame_set(int(f), subframe=f - int(f))
        m = steed.matrix_world @ steed.pose.bones['RiderSocket'].matrix
        d = (m.translation - ORIGIN) / METRE
        up = m.col[1].to_3d().normalized()
        out.append((d.dot(AHEAD), d.dot(LEFT), d.dot(UP), math.degrees(math.atan2(up.dot(AHEAD), up.dot(UP)))))
    play(steed, None)
    return out


# ---------------------------------------------------------------- позы
LEGS = dict(rf=None, lf=None, ry=(-14,), ly=(14,), rh=(-6,), lh=(-6,), knee=(0.10,), splay=(0.55,))


def saddle(hip=(-0.02, 0, 0.165), step=(0.105, 0.385, -0.575), **more):
    """Сидит в седле: стопы в стременах, левая рука держит повод, меч в правой поднят к плечу."""
    f, l, u = step
    c = dict(LEGS, rf=foot('Right', f, -l, u), lf=foot('Left', f, l, u), hips=seat(*hip), hrot=(0, -4, 0), torso=(0, 3, 0), look=(0, 4),
             r=M(0.13, -0.30, 0.235), rb=(0.16, -0.10, 1.0), re=(1.0, 0.16, -0.16), rpole=(-0.75, -0.55, -0.35),
             l=M(0.335, 0.045, 0.300), lb=(0.30, -0.10, 0.95), le=(0.92, -0.34, -0.30), lpole=(-0.55, 0.75, -0.40), fist=(1, 1))
    c.update(more)
    return c


def clips():
    prepare()
    steed, hold, own = horse()
    walk, gallop = sway(steed, own['Walk']), sway(steed, own['Gallop'])
    for o in [hold] + list(hold.children_recursive):
        bpy.data.objects.remove(o)
    made = []
    # ---- стоит: дыхание
    sit = saddle()
    inhale = saddle(torso=(0, 1.5, 0), look=(0, 3), r=M(0.13, -0.30, 0.241), l=M(0.335, 0.045, 0.305))
    made.append(bake('Ride', 3.3, [(0, sit), (1.65, inhale), (3.3, sit)]))

    def loop(name, length, track, make):
        n = len(track)
        mean = [sum(t[k] for t in track) / n for k in range(4)]
        keys = [(length * i / n, make([track[i % n][k] - mean[k] for k in range(4)], i / n)) for i in range(n + 1)]
        # Крайние ключи петли должны идти с той же скоростью, поэтому дорожка пишется с запасом и обрезается.
        made.append(bake(name, length, keys))
    # ---- шаг: таз гасит качание, плечи почти неподвижны
    loop('Ride_Walk', 35 / 30, walk, lambda d, t: saddle(hip=(-0.02 - 0.35 * d[0], -0.55 * d[1], 0.165 - 0.45 * d[2]), hrot=(0, -4 - 0.6 * d[3], 0), torso=(0, 5 - 0.5 * d[3], 0), look=(0, 5),
                                                         l=M(0.345 - 0.4 * d[0], 0.045, 0.300 - 0.3 * d[2])))
    # ---- галоп: привстал в стременах, корпус вперёд
    loop('Ride_Gallop', 18 / 30, gallop, lambda d, t: saddle(hip=(-0.055 - 0.55 * d[0], -0.5 * d[1], 0.205 - 0.75 * d[2]), step=(0.075, 0.385, -0.560), hrot=(0, 16 - 0.7 * d[3], 0), torso=(0, 33 - 0.6 * d[3], 0), look=(0, 9),
                                                             r=M(0.115, -0.335, 0.290 - 0.5 * d[2]), rb=(-0.38, -0.22, 0.92), re=(0.90, 0.20, 0.40), l=M(0.425 - 0.4 * d[0], 0.045, 0.315 - 0.5 * d[2]), lb=(0.35, -0.10, 0.92), le=(0.90, -0.30, -0.34)))
    # ---- удары с седла: контакт ровно на середине
    ready = saddle(torso=(-8, 4, 0), look=(-6, 6))
    raised = saddle(hip=(-0.02, 0, 0.185), torso=(-34, -4, 6), look=(-28, 10), r=M(-0.10, -0.40, 0.98), rb=(-0.55, -0.20, 0.80), re=(-0.75, -0.35, -0.55))
    down = saddle(hip=(-0.01, -0.02, 0.165), torso=(-22, 16, 16), look=(-34, 26), r=M(0.24, -0.50, 0.38), rb=(0.42, -0.80, -0.42), re=(-0.55, 0.15, -0.82))
    after = saddle(hip=(-0.02, -0.02, 0.165), torso=(-40, 10, 14), look=(-30, 16), r=M(-0.12, -0.50, 0.22), rb=(-0.66, -0.55, -0.50), re=(-0.62, 0.05, 0.78))
    made.append(bake('Ride_Slash_Right', 1.0, [(0, ready), (0.30, raised), (0.36, raised), (0.50, down, True), (0.62, after), (0.72, after), (1.0, ready)]))
    aside = dict(l=M(0.16, 0.27, 0.24), lb=(0.45, 0.10, 0.88), le=(0.80, -0.45, -0.38))
    over = saddle(hip=(-0.02, 0, 0.185), torso=(-24, -2, 4), look=(10, 10), r=M(0.05, -0.30, 0.98), rb=(-0.40, 0.05, 0.92), re=(-0.80, 0.45, -0.38), **aside)
    cross = saddle(hip=(-0.01, 0.02, 0.165), torso=(30, 18, -16), look=(36, 26), r=M(0.36, 0.16, 0.46), rb=(0.42, 0.80, -0.42), re=(-0.50, 0.55, 0.66), **aside)
    past = saddle(hip=(-0.02, 0.02, 0.165), torso=(38, 12, -14), look=(30, 16), r=M(0.24, 0.30, 0.42), rb=(-0.20, 0.88, -0.42), re=(-0.85, 0.05, 0.52), **aside)
    made.append(bake('Ride_Slash_Left', 1.0, [(0, ready), (0.30, over), (0.36, over), (0.50, cross, True), (0.62, past), (0.72, past), (1.0, ready)]))
    # ---- посадка слева: взялся, встал в стремя, перенёс ногу, сел
    g = -SEAT
    free = dict(fist=(1, 1), torso=(0, 3, 0), look=(0, 6))
    stand = around(free, -90, (0, SIDE, g))
    hands = dict(l=M(0.30, 0.10, 0.13), lb=(0.25, 0.95, 0.10), le=(0.10, -0.25, -0.95), r=M(-0.17, 0.14, 0.12), rb=(-0.90, 0.35, 0.25), re=(0.05, -0.70, -0.70), rpole=(-0.70, 0.45, -0.55), lpole=(0.55, 0.65, -0.55))
    reach = dict(stand, hips=seat(0.02, 0.60, g + HIP - 0.03), torso=(-90, 14, 0), look=(-90, 10), lf=foot('Left', 0.10, 0.44, -0.56), ly=(-55,), lh=(0,), rf=foot('Right', -0.02, 0.62, g + 0.04), ry=(-85,), rh=(18,), splay=(0.10,), knee=(0.35,), **hands)
    rise = dict(reach, hips=seat(0.02, 0.40, 0.02), hrot=(-70, 10, 0), torso=(-72, 24, 0), look=(-60, 18), lf=foot('Left', 0.10, 0.385, -0.575), ly=(-20,), rf=foot('Right', -0.10, 0.62, -0.80), ry=(-80,), rh=(35,))
    swing = dict(rise, hips=seat(0.02, 0.20, 0.30), hrot=(-38, 34, 0), torso=(-34, 48, 0), look=(-14, 24), ly=(4,), rf=foot('Right', -0.62, 0.02, 0.22), ry=(-40,), rh=(40,), knee=(0.10,), splay=(0.9,))
    across = dict(swing, hips=seat(0.00, 0.03, 0.31), hrot=(-10, 20, 0), torso=(-8, 34, 0), look=(0, 16), ly=(14,), rf=foot('Right', -0.24, -0.46, -0.06), ry=(-24,), rh=(10,), r=M(0.05, -0.20, 0.20), rb=(0.70, -0.30, 0.55), re=(0.50, -0.20, -0.80), rpole=(-0.75, -0.55, -0.35), l=M(0.33, 0.06, 0.20), lb=(0.30, 0.30, 0.85), le=(0.80, -0.45, -0.45), lpole=(-0.55, 0.75, -0.40))
    keys = [(0, stand), (0.34, reach), (0.62, rise), (0.92, swing), (1.16, across), (1.44, saddle(torso=(0, 8, 0))), (1.6, sit)]
    for name, side, own_keys in (('Mount_Left', 1, keys), ('Mount_Right', -1, [(k[0], mirrored(dict(STAND, **k[1]))) + tuple(k[2:]) for k in keys[:-1]] + [keys[-1]])):
        # Из осей коня в оси того, кто стоит сбоку лицом к нему: начало координат на земле у его ног.
        spot = ORIGIN + (LEFT * SIDE * side + UP * g) * METRE
        turned = Matrix.Translation(ORIGIN) @ Matrix.Rotation(math.radians(90 * side), 4, 'Z') @ Matrix.Translation(-spot)
        made.append(bake(name, 1.6, own_keys, place=turned))
    return made


# ---------------------------------------------------------------- сбруя
def H(f, l, u):
    """Точка в осях модели коня, м: вперёд, влево, вверх от земли под ним."""
    return Vector((l, -f, u))


class Tack(Shape):
    """Деталь сбруи в осях модели коня. Каждая висит на одной кости: в игре она крепится к ней целиком."""

    def strip(self, points, across, cell, behind, thick=0.007, bright=0.0):
        """Ремень по точкам; across — половина ширины в каждой точке, behind — точка внутри коня: от неё ремень смотрит наружу."""
        one = {'x': 1}
        rows = []
        for i, p in enumerate(points):
            side = across(i) if callable(across) else across
            out = (p - behind(p)).normalized() * thick
            rows.append([self.vert(v, one) for v in (p - side, p + side, p + side - out * 2, p - side - out * 2)])
        zs = [p.z for p in points]
        low, high = min(zs) - 0.1, max(zs) + 0.05
        for a, b in zip(rows, rows[1:]):
            middle = sum((self.verts[i] for i in a + b), Vector()) / 8
            for i in (0, 1, 3):
                j = (i + 1) % 4
                self.face([a[i], a[j], b[j], b[i]], cell, middle, low, high, bright)

    def place(self, material, steed, owner):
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
        o['bone'] = owner
        if steed is not None:
            # В контрольных кадрах деталь едет вместе с костью.
            b = steed.data.bones[owner]
            o.parent, o.parent_type, o.parent_bone = steed, 'BONE', owner
            o.matrix_parent_inverse = Matrix.Identity(4)
            o.matrix_basis = (b.matrix_local @ Matrix.Translation((0, b.length, 0))).inverted()
        return o


def tack(steed, hold):
    """Чепрак, седло со стременами, подпруга и уздечка по форме самого коня."""
    from mathutils.bvhtree import BVHTree
    skin = next(o for o in hold.children_recursive if o.type == 'MESH')
    points = [Vector(v.co) for v in skin.data.vertices]
    tree = BVHTree.FromPolygons(points, [tuple(p.vertices) for p in skin.data.polygons])
    material = bpy.data.materials.new('Tack')
    material.use_nodes = True
    tex = material.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = bpy.data.images.load(f'{REPO}/KingdomOfTheDead/Assets/Kingdom/Characters/Villagers/Textures/Villagers_Palette.png')
    material.node_tree.links.new(tex.outputs['Color'], material.node_tree.nodes['Principled BSDF'].inputs['Base Color'])
    material.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.9
    one = {'x': 1}
    made = []
    core = 1.02

    def body(f, angle, off):
        """Точка на шкуре в сечении f: угол от верха, + влево; отступ наружу."""
        a = math.radians(angle)
        d = Vector((math.sin(a), 0, math.cos(a)))
        hit = tree.ray_cast(H(f, 0, core), d)[0]
        return hit + d * off

    def inside(p):
        return Vector((0, p.y, core))
    # ---- чепрак: ткань с каймой
    s = Tack('Tack_Saddle', 5)
    fs, angles = [-0.30, -0.268, -0.18, -0.07, 0.04, 0.14, 0.213, 0.245], [-79, -73, -60, -44, -24, 0, 24, 44, 60, 73, 79]
    grid = [[s.vert(body(f, a, 0.016 + 0.004 * (abs(a) > 70)), one) for a in angles] for f in fs]
    under = [[s.vert(body(f, a, 0.002), one) for a in angles] for f in fs]
    for i in range(len(fs) - 1):
        for j in range(len(angles) - 1):
            edge = i in (0, len(fs) - 2) or j in (0, len(angles) - 2)
            s.face([grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]], TRIM if edge else TUNIC, H((fs[i] + fs[i + 1]) / 2, 0, core), 0.95, 1.32, 0.05)
    for i in range(len(fs) - 1):
        for j in (0, len(angles) - 1):
            s.face([grid[i][j], grid[i + 1][j], under[i + 1][j], under[i][j]], TRIM, H(0, 0, core + 0.3), 0.95, 1.32)
    for j in range(len(angles) - 1):
        for i, back in ((0, 1), (len(fs) - 1, -1)):
            s.face([grid[i][j], grid[i][j + 1], under[i][j + 1], under[i][j]], TRIM, H(0, 0, core), 0.95, 1.32)
    # ---- седло: лука впереди, спинка сзади, ложбина посередине
    profile = [(-0.300, 0.070, 0.120), (-0.268, 0.118, 0.135), (-0.225, 0.108, 0.150), (-0.13, 0.062, 0.150), (-0.01, 0.050, 0.135), (0.08, 0.070, 0.112), (0.140, 0.118, 0.080), (0.180, 0.122, 0.058), (0.200, 0.075, 0.050)]
    back = lambda f: body(f, 0, 0).z
    rows = []
    for f, rise, half in profile:
        top = back(f) + rise
        line = [(half * 1.10, back(f) - 0.055), (half * 0.95, top - 0.045), (half * 0.55, top - 0.008), (0, top), (-half * 0.55, top - 0.008), (-half * 0.95, top - 0.045), (-half * 1.10, back(f) - 0.055)]
        rows.append([s.vert(H(f, l, u), one) for l, u in line])
    for a, b, (f0, _, _), (f1, _, _) in zip(rows, rows[1:], profile, profile[1:]):
        for j in range(6):
            s.face([a[j], a[j + 1], b[j + 1], b[j]], BELT if j in (0, 5) else BOOTS, H((f0 + f1) / 2, 0, 1.2), 1.20, 1.44, 0.05)
    for r, f in ((rows[0], 1), (rows[-1], -1)):
        s.face(r, BELT, H(f * 0.0, 0, 1.3), 1.20, 1.46)
    # Крылья седла по бокам и подпруга вокруг живота.
    for side in (-1, 1):
        flap = [[s.vert(body(f, a * side, 0.030), one) for a in (30, 48, 64, 78 if f < 0.12 else 72)] for f in (-0.11, 0.00, 0.12, 0.19)]
        for a, b in zip(flap, flap[1:]):
            for j in range(3):
                s.face([a[j], a[j + 1], b[j + 1], b[j]], BOOTS, H(0.04, 0, core), 0.95, 1.36)
    girth = [body(0.075, a, 0.014) for a in range(74, 287, 12)]
    s.strip(girth, H(0.036, 0, 0), BELT, inside)
    # Стремена: ремень и железная дуга с подножкой.
    for side in (-1, 1):
        top, low = H(0.03, 0.205 * side, 1.225), H(0.085, 0.365 * side, 0.835)
        s.strip([top, mix(top, low, 0.5) + H(0, 0.014 * side, 0), low], H(0.018, 0, 0), BELT, inside)
        for f in (-0.052, 0.052):
            s.rod(low + H(0, 0, -0.005), H(0.09 + f, 0.375 * side, 0.690), 0.009, METAL, 4)
        x, y, z = 0.052, 0.045, 0.010
        s.hull([H(0.09 + a * x, 0.375 * side + b * y, 0.683 + c * z) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)], METAL, one)
    made.append(s.place(material, steed, 'Torso2'))

    # ---- уздечка: нащёчные ремни, переносье, налобник, затылок
    poll, nose = H(0.815, 0, 1.685), H(1.115, 0, 1.415)
    axis = (nose - poll).normalized()
    up = Vector((1, 0, 0)).cross(axis).normalized()
    if up.z < 0:
        up = -up

    def head(at, angle, off):
        """at — м вдоль головы от затылка к носу; угол от середины щеки: + ко лбу, левая сторона."""
        a = math.radians(angle)
        d = Vector((math.cos(a), 0, 0)) + up * math.sin(a)
        p = poll + axis * at
        hit = tree.ray_cast(p, d)[0]
        return hit + d * off
    middle = lambda p: poll + axis * (p - poll).dot(axis)
    b = Tack('Tack_Bridle', 5)
    wide = axis * 0.014
    b.strip([head(0.275, a, 0.010) for a in range(-90, 271, 30)], wide, BELT, middle)
    b.strip([head(0.105, a, 0.010) for a in range(-12, 193, 24)], wide, BELT, middle)
    b.strip([head(0.040, a, 0.012) for a in range(-12, 193, 24)], wide, BELT, middle)
    for side in (0, 180):
        cheek = [head(at, (6 if side == 0 else 174), 0.010) for at in (0.04, 0.105, 0.19, 0.275, 0.315)]
        b.strip(cheek, up * 0.012, BELT, middle)
    made.append(b.place(material, steed, 'Head'))
    # Кольца удил: от них в игре тянется повод к левой руке.
    for name, angle in (('Tack_Bit_L', 6), ('Tack_Bit_R', 174)):
        centre = head(0.325, angle, 0.012)
        r = Tack(name, 5)
        d = (centre - middle(centre)).normalized()
        u = axis
        v = d.cross(u).normalized()
        ringed = [centre + (u * math.cos(k * math.pi / 3) + v * math.sin(k * math.pi / 3)) * 0.026 for k in range(7)]
        r.strip(ringed, d * 0.006, METAL, lambda p, c=centre: c, 0.006)
        made.append(r.place(material, steed, 'Head'))
        made[-1]['centre'] = tuple(centre)
    for o in made:
        print(o.name, 'треугольников', sum(len(p.vertices) - 2 for p in o.data.polygons))
    # Повод рисует игра: ремень тянется от колец удил вдоль шеи к руке всадника или лежит на передней луке, когда конь без всадника.
    points = [(name.replace('Tack', 'Rein'), 'Head', Vector(o['centre'])) for name, o in (('Tack_Bit_L', made[-2]), ('Tack_Bit_R', made[-1]))]
    points += [('Rein_Neck_L', 'Neck2', H(0.60, 0.175, 1.54)), ('Rein_Neck_R', 'Neck2', H(0.60, -0.175, 1.54)), ('Rein_Rest', 'Torso2', H(0.165, 0, back(0.165) + 0.135))]
    for name, owner, at in points:
        o = bpy.data.objects.new(name, None)
        o.location = at
        o['bone'] = owner
        scene.collection.objects.link(o)
        made.append(o)
    return made


# ---------------------------------------------------------------- сборка
if 'clips' in WHAT:
    made = clips()
    export_clips(made, f'{OUT}/Hero_Ride.fbx')


def dress():
    """Одевает скелет: рыцарь, меч и щит, как в hero_convert.py. Только для контрольных кадров."""
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=f'{REPO}/Hero/UserHero_Compatibility.glb', bone_heuristic='BLENDER', guess_original_bind_pose=True)
    new = [o for o in scene.objects if o not in before]
    other = next(o for o in new if o.type == 'ARMATURE')
    body = next(o for o in new if o.type == 'MESH' and o.find_armature() is other)
    body.parent = rig
    for m in body.modifiers:
        if m.type == 'ARMATURE':
            m.object = rig
    for o in new:
        if o is not body:
            bpy.data.objects.remove(o)

    def attach(glb, owner, basis):
        old = set(scene.objects)
        bpy.ops.import_scene.gltf(filepath=glb)
        o = [x for x in scene.objects if x not in old and x.type == 'MESH'][0]
        o.parent, o.parent_type, o.parent_bone = rig, 'BONE', owner
        o.matrix_parent_inverse = Matrix.Identity(4)
        o.matrix_basis = basis
    attach(f'{REPO}/Hero/Sword.glb', 'Right_Hand', Matrix.Translation((0, -bone['Right_Hand'].length, 0)) @ Matrix(json.load(open(f'{UNPACKED}/Hero__Knight_Four_Separate_Attacks_FBX/Sockets/Regular_Sword.json'))))
    attach(f'{REPO}/Hero/Shield.glb', 'Left_Hand', Matrix(json.load(open(f'{UNPACKED}/Hero__Knight_Shield_Hit_Reactions_FBX/Shield_Socket_Blender.json'))['matrix_basis']))


def strips(made):
    """Лента кадров каждого движения вместе с конём."""
    dress()
    light(6, (330, 330))
    scene.render.threads_mode, scene.render.threads = 'FIXED', 3
    steed, hold, own = horse()
    home = hold.matrix_world.copy()
    with_horse = {'Ride': 'Idle', 'Ride_Walk': 'Walk', 'Ride_Gallop': 'Gallop'}
    os.makedirs(f'{PREVIEW}/strip', exist_ok=True)
    only = args[5].split(',') if len(args) > 5 else None
    for a in made:
        if only and a.name not in only:
            continue
        play(rig, a)
        ride = own[with_horse.get(a.name, 'Idle')]
        play(steed, ride)
        side = 1 if a.name == 'Mount_Left' else -1 if a.name == 'Mount_Right' else 0
        hold.matrix_world = home
        if side:
            spot = ORIGIN + (LEFT * SIDE * side + UP * -SEAT) * METRE
            hold.matrix_world = Matrix.Translation(ORIGIN) @ Matrix.Rotation(math.radians(90 * side), 4, 'Z') @ Matrix.Translation(-spot) @ home
        rest = hold.matrix_world.copy()
        n = 8
        for i in range(n):
            t = i / (n - 1) if a.name.startswith(('Mount', 'Ride_Slash')) else i / n
            f0, f1 = ride.frame_range
            f = a.frame_range[1] * t
            # Скелет коня ставится на свою фазу, человек — на свою: кадры у них разные, поэтому позу коня запоминаем отдельно.
            scene.frame_set(int(f0 + (f1 - f0) * (t if a.name in with_horse else 0)))
            keep = {b.name: b.matrix_basis.copy() for b in steed.pose.bones}
            at = (steed.matrix_world @ steed.pose.bones['RiderSocket'].matrix).translation.copy()
            play(steed, None)
            scene.frame_set(int(f), subframe=f - int(f))
            for b in steed.pose.bones:
                b.matrix_basis = keep[b.name]
            # В игре всадник следует за гнездом, поэтому здесь, наоборот, сдвигается конь.
            if a.name in with_horse:
                hold.matrix_world = Matrix.Translation(ORIGIN - at) @ rest
            bpy.context.view_layer.update()
            turned = Matrix.Rotation(math.radians(90 * side), 3, 'Z') if side else Matrix.Identity(3)
            middle = ORIGIN + (turned @ (UP * -0.15 * METRE)) + (Vector() if not side else (hold.matrix_world @ home.inverted() @ ORIGIN) - ORIGIN)
            for view, d in (('side', LEFT * 3 + UP * 0.1), ('front', AHEAD * 2.6 + LEFT * -1.4 + UP * 0.7)):
                camera(middle + turned @ d, middle, ortho=1.6)
                scene.render.filepath = f'{PREVIEW}/strip/{a.name}_{view}_{i}.png'
                bpy.ops.render.render(write_still=True)
            play(steed, ride)
        hold.matrix_world = home


if 'strips' in WHAT:
    strips(made)

if 'tack' in WHAT:
    # Отдельной сценой: сбруя лежит там же, где она на стоящем коне, началом координат под ним, как у самой модели коня.
    for o in list(scene.objects):
        bpy.data.objects.remove(o)
    steed, hold, own = horse()
    pieces = tack(None, hold)
    for o in list(scene.objects):
        if o not in pieces:
            bpy.data.objects.remove(o)
    export(f'{OUT}/Horse_Tack.fbx', {'MESH', 'EMPTY'}, False)
    for o in pieces:
        print(o.name, 'на кости', o['bone'])
