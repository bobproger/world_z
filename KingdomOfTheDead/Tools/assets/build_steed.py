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
for file in ('RidingHorse_Clips.fbx', 'KD_Horse_Clips.fbx', 'KD_Horse_Gaits.fbx'):
    rig = fresh(OLD + file); fps = bpy.context.scene.render.fps
    for a in list(bpy.data.actions):
        name = a.name.split('|')[-1]
        if name in ('Attack_Headbutt', 'Attack_Kick', 'Death', 'Idle_HitReact_Left', 'Idle_HitReact_Right', 'Jump_toIdle'): continue
        old[name] = (fps, sample(rig, a))
rig = fresh(OLD + 'KD_Horse_LOD0.fbx')
old_rest = {b.name: rig.matrix_world @ b.matrix_local for b in rig.data.bones}
muzzle_old = min(((o.matrix_world @ v.co) for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices), key=lambda p: p.y - .25 * abs(1.4 - p.z))

# ---------------------------------------------------------------- новый конь

rig = fresh(SRC)
own = {a.name.split('|')[-1]: sample(rig, a, FIT) for a in list(bpy.data.actions) if a.name.startswith('Armature')}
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
            u, l, t = upper + s, lower + s, tip + s
            H, T = P[u], P[t]; ku = stand[u][0].inverted() @ (stand[l][1] - stand[u][1]); kl = stand[l][0].inverted() @ (stand[t][1] - stand[l][1]); a, b = ku.length, kl.length
            line = T - H; d = line.length
            if d > (a + b) * .999: line *= (a + b) * .999 / d; d = line.length; T = P[t] = H + line; fix = True
            else: fix = False
            axis = line / d; guess = R[u] @ ku; side = guess - axis * guess.dot(axis)
            if side.length < 1e-4: side = Vector((0, -1, 0)) - axis * Vector((0, -1, 0)).dot(axis)
            x = (a * a - b * b + d * d) / (2 * d); knee = H + axis * x + side.normalized() * math.sqrt(max(0, a * a - x * x))
            R[u] = between(R[u] @ ku, knee - H) @ R[u]; P[l] = knee; R[l] = between(R[l] @ kl, T - knee) @ R[l]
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


def gait(name):
    """Свой ход нового коня. Начало круга там же, где у прежнего: по нему всадник качается и слышны копыта."""
    leap = name in ('Canter', 'Gallop'); poses = own[name][:-1]; n = 48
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
for n in ('Idle', 'Idle_2'): write(n, [fill(p) for p in own[n]], 24); slow.append(n)
for n in ('Walk', 'Trot', 'Gallop', 'Canter'): write(n, gait(n), 24); slow.append(n)
for n, (fps, poses) in old.items():
    if n in slow: continue
    write(n, [carry(p) for p in poses], fps); (slow if fps == 24 else fast).append(n)
print('24 к/с:', slow, '30 к/с:', fast)
only(rig); export(OUT + 'KD_Steed_Gaits.fbx', slow, 24, {'ARMATURE'}); export(OUT + 'KD_Steed_Moves.fbx', fast, 30, {'ARMATURE'})
for t in list(rig.animation_data.nla_tracks): rig.animation_data.nla_tracks.remove(t)
bpy.ops.wm.save_as_mainfile(filepath=OUT + 'steed.blend')
