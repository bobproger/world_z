"""Живые ходы коня на его прежнем скелете: шаг, рысь, лёгкий галоп и карьер.

Движение снято с «Horse Walk», «Horse Trot», «Horse Run Cycle On Place» (creatureanimator, CC BY 4.0) в motion/horse_gaits.json.
Копыто в опоре едет назад ровно со скоростью земли: длина шага печатается и записана в Core/Mounts/SteedMotion.cs.

  python -I build_horse_gaits.py <Detail/KD_Horse_LOD0.fbx> <выход KD_Horse_Gaits.fbx>
"""
import math, os, sys
import bpy
from mathutils import Matrix, Quaternion, Vector
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_beasts as B
from build_beasts import AHEAD, SIDE, UP, Gait, HORSE, Leg, clamp, periodic, pitch, roll, yaw

SRC, OUT = sys.argv[-2:]
FPS = 30
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC, automatic_bone_orientation=False, ignore_leaf_bones=False)
rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
bpy.context.scene.render.fps = FPS  # загрузка FBX ставит свою частоту
for a in list(bpy.data.actions):
    bpy.data.actions.remove(a)
bpy.context.view_layer.objects.active = rig
M = rig.matrix_world.copy()
rest = {b.name: M @ b.matrix_local for b in rig.data.bones}
parent = {b.name: b.parent.name if b.parent else None for b in rig.data.bones}
order = [b.name for b in rig.data.bones]
joint = {n: m.translation.copy() for n, m in rest.items()}
for p in rig.pose.bones:
    p.rotation_mode = 'QUATERNION'


class Shape:
    """Нога коня под общий решатель: четыре звена по суставам, последнее — от путового сустава до копытной кости."""

    def __init__(self, names):
        self.joint = {f'X_{k}': joint[n] for k, n in zip(('Upper', 'Lower', 'Foot', 'Toe'), names)}
        self.tail = {'X_Toe': joint[names[4]]}


BONES = {}
for s, tag in (('.L', 'L'), ('.R', 'R')):
    BONES['F' + tag] = [n + s for n in ('FrontShoulder', 'FrontUpperLeg', 'FrontLowerLeg', 'IKFrontLeg', 'FF')]
    BONES['B' + tag] = [n + s for n in ('BackLeg', 'BackUpperLeg', 'BackLowerLeg', 'IKBackLeg', 'FFB')]
LEGS = {k: Leg(Shape(v), 'X', -1 if k[0] == 'F' else 1) for k, v in BONES.items()}
HIGH = joint['BackLeg.L'].z
own = {n: (k, i) for k, v in BONES.items() for i, n in enumerate(v)}


def clip(name, length, g, reach, lift, bob, trunk, base, extra, lean=(0.0, 0.0)):
    action = bpy.data.actions.new(name)
    rig.animation_data_create()
    rig.animation_data.action = action
    last, depth, slip = {}, 9.0, {}
    count = int(round(length * FPS))
    for f in range(count + 1):
        phi = f / count
        T = {k: float(periodic(v, phi)) * trunk for k, v in g.trunk.items()}
        add = extra(phi)
        chest = T['Chest'] - T['Hips']
        neck = (T['Neck'] * .8 - T['Chest'] + base.get('neck', 0)) / 3
        turn = {'Back': pitch(T['Hips'] + base.get('hips', 0)), 'Torso': pitch(chest * .5), 'Torso2': pitch(chest * .5), 'Neck1': pitch(neck), 'Neck2': pitch(neck), 'Neck3': pitch(neck),
                'Head': pitch(T['Head'] * .7 - T['Neck'] * .7 + base.get('head', 0))}
        for k, q in add.items():
            turn[k] = turn.get(k, Quaternion()) @ q
        world, place, solved, hoof = {}, {}, {}, {}
        for n in order:
            p = parent[n]
            if n in own:
                key, part = own[n]
                s, l = g.leg[key], LEGS[key]
                if part == 0:
                    ahead = (periodic(s['y'], phi) - s['centre']) * HIGH * reach + lean[0 if key[0] == 'F' else 1]
                    up = max(0.0, periodic(s['z'], phi)) * HIGH * lift
                    air = clamp(periodic(s['z'], phi) / .05)
                    pastern = periodic(s['hoof'], phi) * (.4 + .6 * air)
                    # Копыто ложится плашмя, а в воздухе подгибается вслед за бабкой.
                    hoof[key] = Quaternion(SIDE, -pastern * .9 * air)
                    toe = Vector((l.foot.x * .8, l.foot.y - ahead, l.foot.z + up))
                    at = place[p] + world[p] @ (joint[n] - joint[p])
                    if key[0] == 'F':
                        # Лопатка скользит вслед за ногой.
                        at += AHEAD * (ahead * .13) + UP * (.02 * air)
                    place[n] = at
                    solved[key] = l.solve(at, toe, l.a[2] + periodic(s['shank'], phi), l.a[3] + pastern)
                    if up < .002:
                        slip.setdefault(key, []).append((phi, ahead))
                if part > 0:
                    b = BONES[key]
                    place[n] = place[b[part - 1]] + world[b[part - 1]] @ (joint[n] - joint[b[part - 1]])
                world[n] = solved[key][part] if part < 4 else hoof[key]
                if part == 4:
                    depth = min(depth, place[n].z)
                continue
            if p is None:
                world[n] = Quaternion()
                place[n] = joint[n] + (UP * (float(periodic(g.bob, phi)) * HIGH * bob + base.get('up', 0)) if n == 'Body' else Vector())
                continue
            place[n] = place[p] + world[p] @ (joint[n] - joint[p])
            world[n] = world[p] @ turn.get(n, Quaternion())
        full = {n: Matrix.Translation(place[n]) @ world[n].to_matrix().to_4x4() @ Matrix.Translation(-joint[n]) @ rest[n] for n in order}
        for n in order:
            p = parent[n]
            local = (rest[p].inverted() @ rest[n]).inverted() @ full[p].inverted() @ full[n] if p else rest[n].inverted() @ full[n]
            q = local.to_quaternion()
            if n in last and last[n].dot(q) < 0:
                q.negate()
            last[n] = q
            bone = rig.pose.bones[n]
            bone.rotation_quaternion = q
            bone.location = local.translation
            bone.keyframe_insert('rotation_quaternion', frame=f)
            if local.translation.length > 1e-5 or n in own or n == 'Body':
                bone.keyframe_insert('location', frame=f)
    action.use_fake_user = True
    print(f'{name}: шаг {g.stride * HIGH * reach:.3f} м, циклов в секунду {1 / length:.2f}, копытная кость не ниже {depth:.3f} из {LEGS["FL"].foot.z:.3f};', g.about())


def tail(lift, side, beat, wave=1.0):
    """Хвост качается волной: каждое звено чуть отстаёт от предыдущего."""
    def pose(p):
        out = {f'Tail{i + 1}': pitch(lift * (1.0, .5, .1, -.15, -.25, -.2, -.1)[i] + wave * 2.2 * math.sin(math.tau * (beat * p - i * .11))) @ yaw(side * math.sin(math.tau * (p - i * .10))) for i in range(7)}
        return out
    return pose


def ears(back):
    return {'Ear1.L': pitch(-back), 'Ear1.R': pitch(-back)}


walk, trot, run = (Gait(HORSE[k]['points'], HORSE[k]['ground'], c) for k, c in (('walk', .03), ('trot', .035), ('run', .05)))
w, t, c = tail(0, 7, 2), tail(14, 5, 2), tail(34, 4, 1, 2.4)
clip('Walk', 36 / FPS, walk, .98, .85, 1, .9, dict(neck=6, head=-2, up=-.015), lambda p: {**w(p), 'Back': roll(2.4 * math.sin(math.tau * p)), 'Torso2': roll(-2.6 * math.sin(math.tau * p))})
clip('Trot', 22 / FPS, trot, .9, 1, 1, .9, dict(neck=2, up=0), lambda p: {**t(p), **ears(4)})
clip('Canter', 20 / FPS, run, .86, .85, 1, .8, dict(neck=2, head=2), lambda p: {**c(p), **ears(8)})
clip('Gallop', 14 / FPS, run, 1.12, 1, 1.15, 1, dict(neck=12, head=-8, up=-.02), lambda p: {**c(p), **ears(28)})
look = os.environ.get('LOOK')
if look:
    bpy.ops.wm.save_as_mainfile(filepath=f'{look}/Horse.blend')
for o in list(bpy.data.objects):
    if o != rig:
        bpy.data.objects.remove(o)
data = rig.animation_data
data.action = None
for a in bpy.data.actions:
    track = data.nla_tracks.new()
    track.name = a.name
    strip = track.strips.new(a.name, 0, a)
    strip.name = a.name
    if getattr(a, 'slots', None):
        strip.action_slot = a.slots[0]
bpy.context.scene.frame_start, bpy.context.scene.frame_end = 0, 36
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=False, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False, primary_bone_axis='Y',
                         secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
                         bake_anim_step=1.0, bake_anim_simplify_factor=0.0, armature_nodetype='NULL')
