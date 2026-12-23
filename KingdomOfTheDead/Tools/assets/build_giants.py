"""Тролль и огр: готовые модели владельца (Enemies/Other) получают движения, перенесённые с мутанта и короля.

Скелеты у всех одинаковые по именам костей, поэтому переносится поворот каждой кости относительно её позы покоя,
а высота таза подгоняется так, чтобы подошвы стояли на земле. Великаны тяжелее, и время у них растянуто.
Запуск: python build_giants.py <папка с распакованными FBX> <папка Characters/Zombies> [только имя]
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

FPS = 30
CLIPS = ('Idle', 'Walk', 'Run', 'Attack_01', 'Attack_02', 'Hit_01', 'Death')
LOOPS = ('Idle', 'Walk', 'Run')
FEET = ('LeftFoot', 'RightFoot', 'LeftToes', 'RightToes')
# имя, файл владельца, чьи движения, во сколько раз медленнее, свои поправки клипов, клипы от другого зверя
GIANTS = (
    ('Troll', '10_Troll_Clean_Unity/10_Troll_Clean_Rigged.fbx', 'Mutant', 1.22, {'Attack_01': 2.1, 'Attack_02': 1.0, 'Hit_01': 1.5, 'Death': 1.1}, {}),
    ('Ogre', '11_Ogre_Clean_Unity/11_Ogre_Clean_Rigged.fbx', 'King', 1.12, {'Attack_01': 1.1, 'Attack_02': 1.05, 'Hit_01': 1.5, 'Death': 1.05}, {'Attack_01': 'Armored'}),
)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    mesh = next(o for o in bpy.data.objects if o.type == 'MESH')
    return rig, mesh


def rests(rig):
    return {b.name: rig.matrix_world @ b.matrix_local for b in rig.data.bones}


def skin(mesh, rig):
    """Вершины в мире и веса по костям: подошвы и тело меряются без вызова движка на каждый кадр."""
    v = np.array([list(mesh.matrix_world @ x.co) + [1.0] for x in mesh.data.vertices])
    names = [g.name for g in mesh.vertex_groups]
    w = np.zeros((len(v), len(names)))
    for x in mesh.data.vertices:
        for g in x.groups:
            w[x.index, g.group] = g.weight
    w /= np.maximum(w.sum(1, keepdims=True), 1e-9)
    return v, names, w


def deform(v, names, w, rest, pose):
    out = np.zeros((len(v), 3))
    for i, n in enumerate(names):
        if n not in pose or not w[:, i].any():
            continue
        m = np.array(pose[n] @ rest[n].inverted())
        out += w[:, i:i + 1] * (v @ m.T)[:, :3]
    return out


def ahead(v, names, w, rest, pose):
    """Насколько вперёд от корня вынесены кисти: по этому числу правила знают, куда достаёт удар."""
    body = deform(v, names, w, rest, pose)
    hands = [names.index(n) for n in ('LeftHand', 'RightHand') if n in names]
    return float(-body[w[:, hands].max(1) > 0.5][:, 1].min())


def sample(path, slow, own, wanted=CLIPS):
    """Позы исходного зверя: на каждый кадр будущего клипа — мировые матрицы костей."""
    rig, mesh = load(path)
    scene = bpy.context.scene
    fps = scene.render.fps
    rest = rests(rig)
    v, names, w = skin(mesh, rig)
    clips = {}
    for clip in wanted:
        action = next(a for a in bpy.data.actions if a.name.split('|')[-1] == clip)
        rig.animation_data_create()
        rig.animation_data.action = action
        if hasattr(action, 'slots') and len(action.slots):
            rig.animation_data.action_slot = action.slots[0]
        a, b = action.frame_range
        k = own.get(clip, slow)
        n = max(2, round((b - a) / fps * k * FPS))
        poses, floor, reach = [], [], []
        for i in range(n + 1):
            f = a + (b - a) * i / n
            scene.frame_set(int(math.floor(f)), subframe=f - math.floor(f))
            pose = {p.name: rig.matrix_world @ p.matrix for p in rig.pose.bones}
            poses.append(pose)
            floor.append(float(deform(v, names, w, rest, pose)[:, 2].min()))
            reach.append(ahead(v, names, w, rest, pose))
        if clip.startswith('Attack'):
            print(f'{os.path.basename(path)} {clip}: вынос {max(reach):.2f} м на {reach.index(max(reach)) / FPS:.2f} с')
        clips[clip] = (poses, floor, rest)
    return clips


def smooth(line, loop, width):
    n = len(line)
    out = []
    for i in range(n):
        s = t = 0.0
        for d in range(-width, width + 1):
            j = i + d
            if loop:
                j %= n - 1
            elif j < 0 or j >= n:
                continue
            k = 1.0 - abs(d) / (width + 1)
            s += line[j] * k
            t += k
        out.append(s / t)
    return out


def main():
    source, zombies = sys.argv[1], sys.argv[2]
    only = sys.argv[3] if len(sys.argv) > 3 else None
    report = {}
    for name, file, donor, slow, own, other in GIANTS:
        if only and only != name:
            continue
        clips = sample(f'{zombies}/{donor}/Zombie_{donor}.fbx', slow, own, [c for c in CLIPS if c not in other])
        for clip, whose in other.items():
            clips.update(sample(f'{zombies}/{whose}/Zombie_{whose}.fbx', slow, own, [clip]))
        rig, mesh = load(f'{source}/{file}')
        scene = bpy.context.scene
        scene.render.fps = FPS
        rest = rests(rig)
        v, names, w = skin(mesh, rig)
        out = f'{zombies}/{name}'
        os.makedirs(out, exist_ok=True)
        image = next(i for i in bpy.data.images if i.packed_file)
        image.filepath_raw = f'{out}/Zombie_{name}_BaseColor.png'
        image.file_format = 'PNG'
        image.save()
        mesh.name = mesh.data.name = f'Zombie_{name}'
        world = rig.matrix_world.inverted()
        numbers = {}
        for clip in CLIPS:
            poses, floor, rest0 = clips[clip]
            scale = rest['Hips'].translation.z / rest0['Hips'].translation.z
            order = [b.name for b in rig.data.bones if b.name in rest0]
            action = bpy.data.actions.new(clip)
            rig.animation_data_create()
            rig.animation_data.action = action
            made, lift = [], []
            for pose, low in zip(poses, floor):
                target = {}
                for b in order:
                    bone = rig.data.bones[b]
                    turn = pose[b].to_quaternion() @ rest0[b].to_quaternion().inverted()
                    q = turn @ rest[b].to_quaternion()
                    if bone.parent is None:
                        at = rest[b].translation.copy()
                        q = rest[b].to_quaternion()
                    elif b == 'Hips':
                        at = rest[b].translation + (pose[b].translation - rest0[b].translation) * scale
                    else:
                        at = target[bone.parent.name] @ (rest[bone.parent.name].inverted() @ rest[b].translation)
                    target[b] = Matrix.LocRotScale(at, q, None)
                for b in rig.data.bones:
                    if b.name not in target:
                        target[b.name] = target[b.parent.name] @ rest[b.parent.name].inverted() @ rest[b.name]
                made.append(target)
                lift.append(low * scale - float(deform(v, names, w, rest, target)[:, 2].min()))
            lift = smooth(lift, clip in LOOPS, 2)
            feet = {f: [] for f in ('LeftFoot', 'RightFoot')}
            reach = [ahead(v, names, w, rest, t) for t in made]
            for i, target in enumerate(made):
                up = Matrix.Translation((0, 0, lift[i]))
                for b in rig.data.bones:
                    if b.name == 'Root' or b.parent is None:
                        continue
                    target[b.name] = up @ target[b.name]
                for f in feet:
                    feet[f].append(target[f].translation.copy())
                for b in rig.data.bones:
                    parent = b.parent
                    local = world @ target[b.name]
                    basis = (b.matrix_local.inverted() @ local) if parent is None else (
                        (parent.matrix_local.inverted() @ b.matrix_local).inverted() @ (world @ target[parent.name]).inverted() @ local)
                    p = rig.pose.bones[b.name]
                    p.rotation_mode = 'QUATERNION'
                    q = basis.to_quaternion()
                    if i and q.dot(p.rotation_quaternion) < 0:
                        q.negate()
                    p.rotation_quaternion = q
                    p.keyframe_insert('rotation_quaternion', frame=i + 1)
                    if b.name == 'Hips':
                        p.location = basis.translation
                        p.keyframe_insert('location', frame=i + 1)
            action.use_fake_user = True
            info = {'length': round((len(made) - 1) / FPS, 3), 'lift': [round(min(lift), 3), round(max(lift), 3)]}
            if clip.startswith('Attack'):
                info['reach'] = round(max(reach), 2)
                info['at'] = round(reach.index(max(reach)) / FPS, 2)
            if clip in ('Walk', 'Run'):
                # Скорость, при которой опорная стопа не скользит.
                pace = []
                for f, line in feet.items():
                    low = min(p.z for p in line)
                    for a, b in zip(line, line[1:]):
                        if a.z < low + 0.05 and b.z < low + 0.05:
                            pace.append((b.y - a.y) * FPS)
                info['speed'] = round(float(np.median(pace)), 3) if pace else None
            numbers[clip] = info
        rig.animation_data.action = None
        for o in list(bpy.data.objects):
            if o.type not in ('ARMATURE', 'MESH'):
                bpy.data.objects.remove(o)
        bpy.ops.export_scene.fbx(filepath=f'{out}/Zombie_{name}.fbx', use_selection=False, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                                 add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                                 bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.2, mesh_smooth_type='OFF',
                                 use_tspace=False, path_mode='STRIP', embed_textures=False)
        report[name] = numbers
    print(json.dumps(report, ensure_ascii=False, indent=1))


main()
