"""Конь Sleipner в игре: рост под прежнее седло, его собственные ходы и прежние движения, перенесённые на его кости.

Модель — «Horse, Low» (Sleipner, https://3d.sleipner.ai/library/horse), лицензия Sleipner Free Library Licence v1.0.
Прежние движения (еда, прыжок, свечка, испуг, повороты и другие) сняты со старого скелета: из каждой позы берётся только
отличие от стойки, поэтому они начинаются и кончаются ровно в стойке нового коня, а копыта ставятся туда же, что и раньше.

  python -I build_steed.py <sleipner-horse-low.fbx> <папка Characters/Horse> <папка вывода>
"""
import math, os, sys
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

SRC, OLD, OUT = sys.argv[-3:]
OLD += '/'; OUT += '/'
SIZE, SHIFT = .77, .05                 # спина на высоте прежней, холка над тем же местом седла
SOCKET = Vector((0, -.06, 1.285))      # гнездо всадника там же, где у прежнего коня
FAST = bool(os.environ.get('MESH'))      # только тело и сбруя, без движений
SKIP = ('Rein.', 'Bag.', 'Stirrup.', 'PoleTarget')
LEGS = {'F': ('FrontUpperLeg', 'FrontLowerLeg', 'IKFrontLeg'), 'B': ('BackUpperLeg', 'BackLowerLeg', 'IKBackLeg')}
FIT = Matrix.Translation((0, SHIFT, 0)) @ Matrix.Scale(SIZE, 4)


def fresh(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path, automatic_bone_orientation=False, ignore_leaf_bones=False)
    return next(o for o in bpy.data.objects if o.type == 'ARMATURE')


def play(rig, action):
    if not rig.animation_data: rig.animation_data_create()
    rig.animation_data.action = action
    if getattr(action, 'slots', None): rig.animation_data.action_slot = action.slots[0]


def sample(rig, action, fit=None):
    """Позы по кадрам: у каждой кости поворот и место в мире, без масштаба."""
    play(rig, action); a, b = map(int, action.frame_range); out = []
    world = (fit or Matrix()) @ rig.matrix_world
    for f in range(a, b + 1):
        bpy.context.scene.frame_set(f); pose = {}
        for p in rig.pose.bones:
            m = world @ p.matrix; pose[p.name] = (m.to_quaternion().normalized(), m.to_translation())
        out.append(pose)
    return out


# ---------------------------------------------------------------- прежний конь: движения и тело

old = {}
for file in ('RidingHorse_Clips.fbx',) if FAST else ('RidingHorse_Clips.fbx', 'KD_Horse_Clips.fbx', 'KD_Horse_Gaits.fbx'):
    rig = fresh(OLD + file); fps = bpy.context.scene.render.fps
    for a in list(bpy.data.actions):
        name = a.name.split('|')[-1]
        if name in ('Attack_Headbutt', 'Attack_Kick', 'Death', 'Idle_HitReact_Left', 'Idle_HitReact_Right', 'Jump_toIdle'): continue
        if FAST and name != 'Idle': continue
        old[name] = (fps, sample(rig, a))
rig = fresh(OLD + 'KD_Horse_LOD0.fbx')
old_rest = {b.name: rig.matrix_world @ b.matrix_local for b in rig.data.bones}
def surface(objects):
    v, t = [], []
    for o in objects:
        n = len(v); v += [o.matrix_world @ x.co for x in o.data.vertices]; o.data.calc_loop_triangles(); t += [tuple(n + i for i in x.vertices) for x in o.data.loop_triangles]
    return BVHTree.FromPolygons(v, t)


skin_old = surface([o for o in bpy.data.objects if o.type == 'MESH'])
muzzle_old = min(((o.matrix_world @ v.co) for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices), key=lambda p: p.y - .25 * abs(1.4 - p.z))

# ---------------------------------------------------------------- новый конь

rig = fresh(SRC)
own = {a.name.split('|')[-1]: sample(rig, a, FIT) for a in list(bpy.data.actions) if a.name.startswith('Armature') and not (FAST and 'Idle' not in a.name)}
play(rig, next(a for a in bpy.data.actions if a.name.startswith('Armature')))
rig.animation_data_clear()
for p in rig.pose.bones: p.matrix_basis = Matrix()
bpy.context.view_layer.update()
world = FIT @ rig.matrix_world
for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    m = FIT @ o.matrix_world; o.parent = None
    if o.data.shape_keys: o.shape_key_clear()
    o.data.transform(m); o.matrix_world = Matrix(); o.data.update()
rig.data.transform(world); rig.matrix_world = Matrix()
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
bpy.context.view_layer.objects.active = rig; rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for b in list(rig.data.edit_bones):
    if b.name.startswith(SKIP): rig.data.edit_bones.remove(b)
socket = rig.data.edit_bones.new('RiderSocket'); socket.head = SOCKET; socket.tail = SOCKET + Vector((0, 0, .12)); socket.parent = rig.data.edit_bones['Torso2']
bpy.ops.object.mode_set(mode='OBJECT')
rig.name = rig.data.name = 'HorseRig'
order = [b.name for b in rig.data.bones]
parent = {b.name: b.parent.name if b.parent else None for b in rig.data.bones}
rest = {b.name: b.matrix_local.copy() for b in rig.data.bones}
local = {n: (rest[parent[n]].inverted() @ rest[n]) if parent[n] else rest[n] for n in order}
stand, was = own['Idle'][0], old['Idle'][1][0]
stand = {n: stand.get(n) for n in order}
q, p = stand['Torso2']
shift = q @ rest['Torso2'].to_quaternion().inverted()
stand['RiderSocket'] = (shift @ rest['RiderSocket'].to_quaternion(), p + shift @ (rest['RiderSocket'].translation - rest['Torso2'].translation))

body = next(o for o in bpy.data.objects if o.type == 'MESH' and 'tail' not in o.name.lower())
hair = next(o for o in bpy.data.objects if o.type == 'MESH' and 'tail' in o.name.lower())
muzzle_new = min((v.co.copy() for v in body.data.vertices), key=lambda p: p.y - .25 * abs(1.3 - p.z))


def between(a, b): return a.rotation_difference(b)


def hinge(R, P, u, l, t):
    """Две кости ноги от бедра P[u] до копыта P[t]: колено остаётся с той же стороны."""
    H, T = P[u], P[t]; ku = stand[u][0].inverted() @ (stand[l][1] - stand[u][1]); kl = stand[l][0].inverted() @ (stand[t][1] - stand[l][1]); a, b = ku.length, kl.length
    line = T - H; d = line.length
    if d > (a + b) * .999: line *= (a + b) * .999 / d; d = line.length; T = P[t] = H + line
    axis = line / d; guess = R[u] @ ku; side = guess - axis * guess.dot(axis)
    if side.length < 1e-4: side = Vector((0, -1, 0)) - axis * Vector((0, -1, 0)).dot(axis)
    x = (a * a - b * b + d * d) / (2 * d); knee = H + axis * x + side.normalized() * math.sqrt(max(0, a * a - x * x))
    R[u] = between(R[u] @ ku, knee - H) @ R[u]; P[l] = knee; R[l] = between(R[l] @ kl, T - knee) @ R[l]


def carry(pose):
    """Одна поза прежнего скелета на новом: повороты — как отклонение от стойки, копыта — на то же место."""
    turn = {n: (pose[n][0] @ was[n][0].inverted()) for n in pose if n in was}
    R, P = {}, {}

    def place(n):
        q = parent[n]
        if n in ('Body', 'Back') or n.startswith('IK'): P[n] = stand[n][1] + (pose[n][1] - was[n][1])
        elif q is None: P[n] = stand[n][1].copy()
        else: P[n] = P[q] + R[q] @ (stand[q][0].inverted() @ (stand[n][1] - stand[q][1]))

    def body_():
        for n in order:
            q = parent[n]
            R[n] = turn[n] @ stand[n][0] if n in turn else (R[q] @ stand[q][0].inverted() @ stand[n][0] if q else stand[n][0].copy())
            place(n)
    body_()
    # Шея у нового длиннее: на сколько наклонить её ещё, решает высота носа над землёй.
    low, tall = pose_muzzle(pose, was, old_rest, muzzle_old).z, pose_muzzle(was, was, old_rest, muzzle_old).z
    if low < tall - .18:
        full = nose(R, P, stand).z; top = nose({n: v[0] for n, v in stand.items()}, {n: v[1] for n, v in stand.items()}, stand).z
        want = .045 + (low - .045) * (top - .045) / (tall - .045) if low > .045 else low; keep = dict(turn); a, b = -40., 80.
        for _ in range(16):
            mid = (a + b) / 2
            for i, n in enumerate(('Neck1', 'Neck2', 'Neck3', 'Head')): turn[n] = Quaternion((1, 0, 0), math.radians(mid * (.33, .66, 1, 1)[i])) @ keep[n]
            body_(); z = nose(R, P, stand).z
            if z > want: a = mid
            else: b = mid
    for key, (upper, lower, tip) in LEGS.items():
        for s in ('.L', '.R'):
            t = tip + s; hinge(R, P, upper + s, lower + s, t)
            for n in order:
                if parent[n] == t: place(n)
    return {n: (R[n], P[n]) for n in order}


def pose_muzzle(pose, base, rest_, point):
    m = rest_['Head']; q, p = pose['Head']; at = m.inverted() @ point
    return p + (q @ m.to_quaternion().inverted()) @ (m.to_3x3() @ at)


def nose(R, P, base):
    m = rest['Head']; return P['Head'] + (R['Head'] @ m.to_quaternion().inverted()) @ (muzzle_new - m.translation)


print('нос прежний', tuple(round(x, 2) for x in muzzle_old), 'новый', tuple(round(x, 2) for x in muzzle_new), 'в стойке', round(nose({n: v[0] for n, v in stand.items()}, {n: v[1] for n, v in stand.items()}, stand).z, 2), 'было', round(pose_muzzle(was, was, old_rest, muzzle_old).z, 2))


def write(name, poses, fps):
    action = bpy.data.actions.new(name); play(rig, action); last = {}
    for f, pose in enumerate(poses):
        M = {}
        for n in order:
            q = parent[n]; free = (M[q] @ local[n]) if q else local[n]; R, P = pose[n]
            want = Matrix.LocRotScale(P, R, None); basis = free.inverted() @ want; r = basis.to_quaternion(); t = basis.to_translation()
            if n in last and r.dot(last[n]) < 0: r.negate()
            last[n] = r
            if t.length < 2e-4: t = Vector()
            M[n] = free @ Matrix.LocRotScale(t, r, None); b = rig.pose.bones[n]; b.rotation_mode = 'QUATERNION'; b.rotation_quaternion = r; b.location = t
            b.keyframe_insert('rotation_quaternion', frame=f)
            if n in ('Root', 'Body', 'Back') or n.startswith('IK') or t.length > 0: b.keyframe_insert('location', frame=f)
    action.use_fake_user = True
    hoof = min(min(p[n][1].z for n in ('FF.L', 'FF.R', 'FFB.L', 'FFB.R')) for p in poses); base = min(stand[n][1].z for n in ('FF.L', 'FF.R', 'FFB.L', 'FFB.R'))
    head = min(nose({n: v[0] for n, v in p.items()}, {n: v[1] for n, v in p.items()}, stand).z for p in poses)
    print(f'  {name:14} {len(poses):3} кадров {fps} к/с, {(len(poses) - 1) / fps:.3f} с; копыто ниже стойки на {base - hoof:.3f}; нос не ниже {head:.2f}')


def fill(pose):
    """Гнездо всадника едет на спине."""
    q, p = pose['Torso2']; t = q @ stand['Torso2'][0].inverted(); out = {n: pose[n] for n in order if n in pose}
    out['RiderSocket'] = (t @ stand['RiderSocket'][0], p + t @ (stand['RiderSocket'][1] - stand['Torso2'][1])); return out


HOOF = ('FF.L', 'FF.R', 'FFB.L', 'FFB.R')


def curves(poses, back, n=48):
    """Ход копыт вперёд-назад; back — ещё и спины вверх-вниз с наклоном: ими качается всадник."""
    a = np.array([[p[h][1].y for h in HOOF] + ([4 * p['Torso2'][1].z, 4 * p['Back'][1].z] if back else [0, 0]) for p in poses]); k = np.linspace(0, len(a) - 1, n + 1)[:-1]
    a = np.stack([np.interp(k, range(len(a)), a[:, i]) for i in range(6)], 1); return a - a.mean(0)


# Путь копыта короче, чем в исходнике: наш шаг — 1,4 м/с, рысь — 3 м/с, и с полным махом ноги перебирали бы как в замедленной съёмке.
REACH = dict(Walk=.84, Trot=.80, Canter=.86, Gallop=.84)


def shorten(poses, k):
    out = []
    home = {tip + s: sum(p[tip + s][1].y for p in poses) / len(poses) for _, _, tip in LEGS.values() for s in ('.L', '.R')}
    for pose in poses:
        R, P = {n: v[0].copy() for n, v in pose.items()}, {n: v[1].copy() for n, v in pose.items()}
        for upper, lower, tip in LEGS.values():
            for s in ('.L', '.R'):
                t = tip + s; was_ = P[t].copy(); P[t].y = home[t] + (P[t].y - home[t]) * k; hinge(R, P, upper + s, lower + s, t); move = P[t] - was_
                for n in order:
                    if n != t and n in P and under(n, t): P[n] = P[n] + move
        out.append({n: (R[n], P[n]) for n in pose})
    return out


def under(n, top):
    while n:
        if n == top: return True
        n = parent[n]
    return False


def gait(name):
    """Свой ход нового коня. Начало круга там же, где у прежнего: по нему всадник качается и слышны копыта."""
    leap = name in ('Canter', 'Gallop'); n = 48; own[name] = shorten(own[name], REACH[name]); poses = own[name][:-1]
    # Лёгкий галоп и карьер смешиваются, поэтому их круги совпадают друг с другом, а карьер — с прежним.
    new, ref = curves(own[name], leap), curves(own['Gallop'][GALLOP:-1] + own['Gallop'][:GALLOP + 1] if name == 'Canter' else old[name][1], leap)
    score = [(np.roll(new, -k, 0) * ref).sum() / math.sqrt((new ** 2).sum() * (ref ** 2).sum()) for k in range(n)]; k = int(np.argmax(score)); globals().update({name.upper(): k}); poses = poses[k:] + poses[:k]
    v = []
    for h in HOOF:
        a = np.array([p[h][1][:] for p in poses]); down = a[:, 2] < a[:, 2].min() + .02; dy = np.roll(a[:, 1], -1) - np.roll(a[:, 1], 1); v += list(dy[down & np.roll(down, 1) & np.roll(down, -1)] / 2)
    print(f'{name}: сдвиг {k}, сходство {score[k]:.2f}, путь за круг {np.median(v) * len(poses):.3f} м')
    return [fill(p) for p in poses + poses[:1]]


def export(path, names, fps, kinds):
    data = rig.animation_data_create(); data.action = None
    for t in list(data.nla_tracks): data.nla_tracks.remove(t)
    longest = 1
    for n in names:
        a = bpy.data.actions[n]; t = data.nla_tracks.new(); t.name = n; s = t.strips.new(n, 0, a); s.name = n; longest = max(longest, int(a.frame_range[1]))
        if getattr(a, 'slots', None): s.action_slot = a.slots[0]
    sc = bpy.context.scene; sc.render.fps = fps; sc.frame_start, sc.frame_end = 0, longest
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types=kinds, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
                             mesh_smooth_type='FACE', use_tspace=False, bake_anim=bool(names), bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
                             bake_anim_step=1.0, bake_anim_simplify_factor=0.0, armature_nodetype='NULL')


def only(*objects):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects: o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


os.makedirs(OUT, exist_ok=True)
slow, fast = [], []
for n in () if FAST else ('Idle', 'Idle_2'): write(n, [fill(p) for p in own[n]], 24); slow.append(n)
for n in () if FAST else ('Walk', 'Trot', 'Gallop', 'Canter'): write(n, gait(n), 24); slow.append(n)
for n, (fps, poses) in old.items():
    if n in slow or FAST: continue
    write(n, [carry(p) for p in poses], fps); (slow if fps == 24 else fast).append(n)
print('24 к/с:', slow, '30 к/с:', fast)
only(rig)
if not FAST: export(OUT + 'KD_Steed_Gaits.fbx', slow, 24, {'ARMATURE'}); export(OUT + 'KD_Steed_Moves.fbx', fast, 30, {'ARMATURE'})
rig.animation_data_create()
for t in list(rig.animation_data.nla_tracks): rig.animation_data.nla_tracks.remove(t)
for p in rig.pose.bones: p.matrix_basis = Matrix()
bpy.context.view_layer.update()

# ---------------------------------------------------------------- грива, чёлка, дальняя модель



def mend(o):
    """Осколки: у части треугольников место на картинке сжато в точку или чужое, на теле это тёмные и рыжие клинья. Они берут место соседа."""
    me = o.data; me.calc_loop_triangles(); uv = me.uv_layers[0].data; T = [(tuple(t.vertices), tuple(t.loops)) for t in me.loop_triangles]; co = [v.co.copy() for v in me.vertices]; ok, fixed = [], 0
    place = {}
    for i, c in enumerate(co): place.setdefault(tuple(round(x, 4) for x in c), []).append(i)
    twin = {i: g[0] for g in place.values() for i in g}
    def size(t): a, b, c = (co[i] for i in t[0]); return (b - a).cross(c - a).length / 2
    def flat(t): a, b, c = (uv[i].uv for i in t[1]); return ((b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y)) / 2
    S = [size(t) for t in T]; U = [flat(t) for t in T]; ratio = np.array([abs(u) / max(s, 1e-9) for u, s in zip(U, S)]); usual = np.median(ratio); good = ratio > usual * .22
    wing = {}
    for k, (v, _) in enumerate(T):
        for a, b in ((0, 1), (1, 2), (2, 0)): wing.setdefault(frozenset((twin[v[a]], twin[v[b]])), []).append(k)
    todo = [k for k in range(len(T)) if not good[k]]
    for _ in range(6):
        later = []
        for k in todo:
            v = T[k][0]; near = [j for a, b in ((0, 1), (1, 2), (2, 0)) for j in wing[frozenset((twin[v[a]], twin[v[b]]))] if j != k and good[j]]
            if not near: later.append(k); continue
            j = max(near, key=lambda j: S[j]); a, b, c = (co[i] for i in T[j][0]); ua, ub, uc = (uv[i].uv.copy() for i in T[j][1]); e1, e2 = b - a, c - a; d11, d12, d22 = e1.dot(e1), e1.dot(e2), e2.dot(e2); det = d11 * d22 - d12 * d12
            for i, l in zip(v, T[k][1]):
                p = co[i] - a; s, t = (d22 * p.dot(e1) - d12 * p.dot(e2)) / det, (d11 * p.dot(e2) - d12 * p.dot(e1)) / det; uv[l].uv = ua + (ub - ua) * max(-.2, min(1.2, s)) + (uc - ua) * max(-.2, min(1.2, t))
            fixed += 1; good[k] = True; S[k] = 0
        todo = later
    print('осколков исправлено', fixed, 'осталось', len(todo))


mend(body); skin_new = surface([body]); rnd = np.random.default_rng(5)
body.name = body.data.name = 'Steed_Body'; hair.name = hair.data.name = 'Steed_Hair'
weights = [{body.vertex_groups[g.group].name: g.weight for g in v.groups if g.weight > .01} for v in body.data.vertices]
corners = [tuple(t.vertices) for t in (body.data.calc_loop_triangles() or body.data.loop_triangles)]


def near(p):
    at, n, k, _ = skin_new.find_nearest(p); w = {}
    for i in corners[k]:
        q = 1 / max((body.data.vertices[i].co - at).length, 1e-3)
        for b, x in weights[i].items(): w[b] = w.get(b, 0) + x * q
    w = dict(sorted(w.items(), key=lambda x: -x[1])[:4]); s = sum(w.values()); return at, n, {b: x / s for b, x in w.items()}


def crest(y): return skin_new.ray_cast(Vector((0, y, 2.5)), Vector((0, 0, -1)))[0]


cards = dict(v=[], f=[], uv=[], n=[], w=[])


def strand(root, way, length, width, lift, parts=4):
    """Прядь: полоса ложится по коже от корня вниз и чуть отходит от неё к концу."""
    p, d, first = Vector(root), Vector(way).normalized(), len(cards['v']); column = int(rnd.integers(1, 4)); u0, u1 = .26 + .25 * (column - 1), .49 + .25 * (column - 1); long = .52 + .1 * rnd.random()
    if rnd.random() < .5: u0, u1 = u1, u0
    for k in range(parts + 1):
        s = k / parts; at, n, w = near(p); side = n.cross(d).normalized(); half = width * (.5 - .12 * s); mid = at + n * (.007 + lift * s ** 1.4)
        for sign, u in ((-1, u0), (1, u1)):
            e = mid + side * half * sign; a2, n2, _ = near(e); gap = (e - a2).dot(n2)
            if gap < .005: e += n2 * (.005 - gap)
            cards['v'].append(e); cards['uv'].append((u, long * (1 - s) + .005)); cards['n'].append((n * .8 + Vector((0, 0, .35))).normalized()); cards['w'].append(w)
        if k: q = first + 2 * k; cards['f'].append((q - 1, q - 2, q, q + 1))
        step = d - n * d.dot(n) * .75; d = (step.normalized() * .82 + Vector((0, .1, -1)).normalized() * .18).normalized(); p = mid - n * (.007 + lift * s ** 1.4) + d * length / parts


for y in np.arange(-1.005, -.40, .036):
    top = crest(y); fall = np.interp(y, [-1.0, -.8, -.6, -.4], [.20, .27, .25, .15])
    for side in (-1, 1): strand(top + Vector((side * .012, 0, 0)), (side * .55, .25 + .25 * rnd.random(), .05), fall * (.85 + .3 * rnd.random()), .062, .018)
poll = crest(-1.03)
for x in (-.028, 0, .028): strand(poll + Vector((x, 0, 0)), (x * 5, -1, .1), .24 + .03 * rnd.random(), .05, .012)

me = bpy.data.meshes.new('mane'); me.from_pydata(cards['v'], [], cards['f']); layer = me.uv_layers.new(name=hair.data.uv_layers[0].name)
for l in me.loops: layer.data[l.index].uv = cards['uv'][l.vertex_index]
for p in me.polygons: p.use_smooth = True
me.normals_split_custom_set_from_vertices([n[:] for n in cards['n']])
mane = bpy.data.objects.new('mane', me); bpy.context.scene.collection.objects.link(mane)
for i, w in enumerate(cards['w']):
    for b, x in w.items(): (mane.vertex_groups.get(b) or mane.vertex_groups.new(name=b)).add([i], x, 'REPLACE')
me.materials.append(hair.data.materials[0])
far_hair = hair.copy(); far_hair.data = hair.data.copy(); far_hair.name = 'Steed_Hair_LOD1'; bpy.context.scene.collection.objects.link(far_hair)
far_body = body.copy(); far_body.data = body.data.copy(); far_body.name = 'Steed_Body_LOD1'; bpy.context.scene.collection.objects.link(far_body)
only(hair, mane); bpy.ops.object.join()


def cut(o, target):
    o.data.calc_loop_triangles(); m = o.modifiers.new('d', 'DECIMATE'); m.ratio = target / len(o.data.loop_triangles); m.use_collapse_triangulate = True; only(o); bpy.ops.object.modifier_move_to_index(modifier='d', index=0); bpy.ops.object.modifier_apply(modifier='d')


cut(far_body, 1900); cut(far_hair, 280)
for o in (body, hair, far_body, far_hair):
    m = next((m for m in o.modifiers if m.type == 'ARMATURE'), None) or o.modifiers.new('Armature', 'ARMATURE'); m.object = rig; o.parent = rig; o.matrix_world = Matrix()
    for g in list(o.vertex_groups):
        if g.name not in rest: o.vertex_groups.remove(g)
    o.data.calc_loop_triangles(); print(o.name, len(o.data.loop_triangles), 'треугольников')

# ---------------------------------------------------------------- седло, уздечка и сбруя по новому телу

ACROSS = 1.03


def reach(tree, y, way):
    """Как далеко кожа от оси туловища в эту сторону: последнее пересечение, чтобы не упереться изнутри."""
    hit = tree.ray_cast(Vector((0, y, ACROSS)) + way * 1.5, -way)[0]
    return (hit - Vector((0, y, ACROSS))).dot(way) if hit else None


def girth(p):
    way = Vector((p.x, 0, p.z - ACROSS)); r = way.length
    if r < 1e-4: return p
    way /= r; a, b = reach(skin_old, p.y, way), reach(skin_new, p.y, way)
    return p if a is None or b is None else p + way * (b - a) * math.exp(-max(0, r - a - .05) / .2)


POLL, NOSE = Vector((0, -1.05, 1.66)), Vector((0, -1.34, 1.30)); DOWN = (NOSE - POLL).normalized(); BROW = Vector((0, DOWN.z, -DOWN.y)); LONG = (NOSE - POLL).length
MOUTH = POLL + DOWN * LONG * .86 - BROW * .052


class Straps:
    """Ремни уздечки: ленты прямо по коже. Каждый — сечение головы плоскостью, лучи идут из середины наружу."""
    def __init__(self): self.v, self.f = [], []

    def band(self, middle, u, start, end, parts, width, close=False, floor=None, tips=()):
        """u — второе направление плоскости (первое — вбок). Углы от плеча x к u, градусы."""
        side = Vector((1, 0, 0)); across = side.cross(u).normalized(); rows = []
        for k in range(parts if close else parts + 1):
            a = math.radians(start + (end - start) * k / parts); way = side * math.cos(a) + u * math.sin(a); p, n, _, _ = skin_new.ray_cast(middle, way)
            if p is None: continue
            n = (n - across * n.dot(across)).normalized()
            if n.dot(way) < 0: n = -n
            if floor is not None and (p - middle).dot(u) < floor: continue
            rows.append((p, n))
        if tips: rows = [tips[0]] + rows + [tips[1]]
        first = len(self.v)
        for p, n in rows:
            for s, h in ((-1, .001), (-1, .0075), (1, .0075), (1, .001)):
                e = p + across * s * width / 2; q, m, _, _ = skin_new.find_nearest(e); gap = (e - q).dot(m); self.v.append(e + n * (h - min(gap, 0)))
        count = len(rows)
        for k in range(count if close else count - 1):
            i, j = first + 4 * k, first + 4 * ((k + 1) % count)
            for c in range(3): self.f.append((i + c, j + c, j + c + 1, i + c + 1))
        return rows


def bridle(o, colour):
    s = Straps(); nose_ = POLL + DOWN * LONG * .60 - BROW * .01; crown = Vector((0, -.985, 1.70)); up = (crown - MOUTH).normalized(); half = (crown - MOUTH).length / 2
    s.band(nose_, BROW, 0, 360, 16, .024, close=True)                                  # капсюль
    tips = [skin_new.ray_cast(Vector((x, MOUTH.y, MOUTH.z)), Vector((-x, 0, 0)))[:2] for x in (.4, -.4)]
    ends = s.band(MOUTH + up * half, up, -75, 255, 22, .022, floor=-half + .03, tips=tips)       # затылочный и щёчные ремни
    s.band(POLL + DOWN * .085 - BROW * .02, (BROW - DOWN * .35).normalized(), 5, 175, 10, .022)     # налобный
    jaw = (POLL + DOWN * .2 - BROW * .1) - crown; s.band(crown + jaw * .5, jaw.normalized(), -12, 192, 12, .016)   # подбородочный
    me = bpy.data.meshes.new('Tack_Bridle'); me.from_pydata(s.v, [], s.f); layer = me.uv_layers.new(name=o.data.uv_layers[0].name)
    for l in layer.data: l.uv = colour
    me.materials.append(o.data.materials[0]); o.data = me; o.matrix_world = Matrix(); me.calc_loop_triangles(); print('уздечка', len(me.loop_triangles), 'концы', [tuple(round(x, 2) for x in e[0]) for e in (ends[0], ends[-1])])
    for p in me.polygons: p.use_smooth = False
    bpy.ops.object.select_all(action='DESELECT'); only(o); bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.normals_make_consistent(inside=False); bpy.ops.object.mode_set(mode='OBJECT')
    return ends


def warp(o, how):
    m = o.matrix_world.copy(); back = m.inverted()
    for v in o.data.vertices: v.co = back @ how(m @ v.co)
    if o.data.has_custom_normals: only(o); bpy.ops.mesh.customdata_custom_splitnormals_clear()
    for p in o.data.polygons: p.use_smooth = True
    o.data.update()


before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=OLD + 'Horse_Tack.fbx'); tack = [o for o in bpy.data.objects if o not in before]
strap = next(o for o in tack if o.name == 'Tack_Bridle'); shade = np.median([l.uv[:] for l in strap.data.uv_layers[0].data], 0); ends = bridle(strap, shade)
corner = {'L': max((e[0] for e in ends[:1] + ends[-1:]), key=lambda p: p.x), 'R': min((e[0] for e in ends[:1] + ends[-1:]), key=lambda p: p.x)}
bit_old = {o.name[-1]: o.matrix_world.translation.copy() for o in tack if o.name.startswith('Rein_Bit')}
for o in tack:
    s = o.name[-1]
    if o == strap: continue
    if o.name.startswith('Tack_Bit'): move = corner[s] - bit_old[s] + Vector((.008 if s == 'L' else -.008, 0, 0)); warp(o, lambda p: p + move)
    elif o.type == 'MESH': warp(o, girth)
    elif o.name.startswith('Rein_Bit'): o.matrix_world.translation = corner[s] + Vector((.008 if s == 'L' else -.008, 0, -.01))
    elif o.name.startswith('Rein_Neck'):
        s = 1 if o.name.endswith('L') else -1; o.matrix_world.translation = skin_new.ray_cast(Vector((s, -.62, 1.35)), Vector((-s, 0, 0)))[0] + Vector((s * .012, 0, 0))
    else: o.matrix_world.translation = girth(o.matrix_world.translation)
    print(' ', o.name, tuple(round(x, 3) for x in o.matrix_world.translation))
before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=OLD + 'KD_Harness.fbx'); extra = [o for o in bpy.data.objects if o not in before]
harness = next(o for o in extra if o.type == 'MESH'); m = harness.matrix_world.copy(); harness.parent = None; harness.matrix_world = m; warp(harness, girth)
harness.data.transform(harness.matrix_world); harness.matrix_world = Matrix(); harness.parent = rig; next(m for m in harness.modifiers if m.type == 'ARMATURE').object = rig
for o in extra:
    if o != harness: bpy.data.objects.remove(o)
rig.name = 'HorseRig'
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
for name, group in (('KD_Steed_LOD0', (rig, body, hair)), ('KD_Steed_LOD1', (rig, far_body, far_hair)), ('KD_Steed_Harness', (rig, harness)), ('KD_Steed_Tack', tack)):
    only(*group); export(OUT + name + '.fbx', [], 30, {'ARMATURE', 'MESH', 'EMPTY'})
bpy.ops.wm.save_as_mainfile(filepath=OUT + 'steed.blend')
