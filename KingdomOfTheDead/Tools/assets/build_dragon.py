"""Дракон владельца (Dragon/Dragon_Unity_V3.zip) только в воздухе.

Берутся его клипы полёта, а огонь, рёв и ранение, записанные стоя на земле, накладываются на полёт: с них снимаются
движения шеи, головы и челюсти. Пасть, зубы и язык получают свои клетки на той же картинке, чтобы у тела был один материал.
Запуск: python build_dragon.py <Dragon_Game_V3.fbx> <папка с текстурами> <куда>
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
from PIL import Image

FPS = 30
HEAD = ('Neck_Base', 'Neck_Mid', 'Neck_Upper', 'Skull', 'Jaw')
MODES = {}
SWATCH = {'Mouth cavity - dark muted gum': (84, 26, 24), 'Weathered ivory teeth': (214, 200, 168), 'Muted dark tongue': (120, 44, 42)}


def action(name):
    return next(a for a in bpy.data.actions if a.name.split('|')[-1].startswith(name))


def use(rig, a):
    rig.animation_data_create()
    rig.animation_data.action = a
    if getattr(a, 'slots', None):
        rig.animation_data.action_slot = a.slots[0]


def basis(rig, a, t):
    """Повороты и смещения костей на доле клипа t."""
    f0, f1 = a.frame_range
    f = f0 + (f1 - f0) * t
    use(rig, a)
    # Чужие клипы записаны в тех углах, с какими их загрузил импорт, свои — в кватернионах.
    for p in rig.pose.bones:
        p.rotation_mode = MODES[p.name]
    bpy.context.scene.frame_set(int(math.floor(f)), subframe=f - math.floor(f))
    return {p.name: (p.matrix_basis.to_quaternion(), p.matrix_basis.to_translation()) for p in rig.pose.bones}


def swatches(mesh, folder, out):
    """Свободные места развёртки под цвета пасти: одна картинка и один материал на всего дракона."""
    img = Image.open(f'{folder}/Dragon_Color_2048.jpg').convert('RGB')
    n = img.size[0]
    uv = mesh.data.uv_layers.active.data
    names = [m.name for m in mesh.data.materials]
    busy = np.zeros((n // 16, n // 16), bool)
    for p in mesh.data.polygons:
        if names[p.material_index] in SWATCH:
            continue
        q = np.array([uv[i].uv[:] for i in p.loop_indices]) % 1.0001
        a, b = np.floor(q.min(0) * n / 16).astype(int) - 1, np.floor(q.max(0) * n / 16).astype(int) + 1
        busy[max(0, a[1]):b[1] + 1, max(0, a[0]):b[0] + 1] = True
    free = []
    for y in range(1, busy.shape[0] - 3):
        for x in range(1, busy.shape[1] - 3):
            if not busy[y:y + 3, x:x + 3].any() and all(abs(x - c) > 3 or abs(y - d) > 3 for c, d in free):
                free.append((x, y))
        if len(free) >= 3:
            break
    assert len(free) >= 3, 'на картинке нет свободного места'
    place = {}
    for (name, color), (x, y) in zip(SWATCH.items(), free):
        img.paste(color, (x * 16, n - (y + 3) * 16, (x + 3) * 16, n - y * 16))
        place[name] = ((x + 1.5) * 16 / n, (y + 1.5) * 16 / n)
    for p in mesh.data.polygons:
        spot = place.get(names[p.material_index])
        if spot:
            for i in p.loop_indices:
                uv[i].uv = spot
        p.material_index = 0
    while len(mesh.data.materials) > 1:
        mesh.data.materials.pop(index=len(mesh.data.materials) - 1)
    img.resize((1024, 1024), Image.LANCZOS).save(f'{out}/Dragon_BaseColor.png')
    Image.open(f'{folder}/Dragon_Normal_2048.png').convert('RGB').resize((1024, 1024), Image.LANCZOS).save(f'{out}/Dragon_Normal.png')


def main():
    source, textures, out = sys.argv[1:4]
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=source)
    scene = bpy.context.scene
    scene.render.fps = FPS
    rig = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    mesh = next(o for o in bpy.data.objects if o.type == 'MESH')
    swatches(mesh, textures, out)
    MODES.update({p.name: p.rotation_mode for p in rig.pose.bones})
    fly, glide, idle = action('Fly'), action('Glide'), action('GroundIdle')

    def bake(name, seconds, frame):
        poses = []
        n = round(seconds * FPS)
        for i in range(n + 1):
            poses.append(frame(i / n, i / FPS))
        made = bpy.data.actions.new(name)
        # Новый слот должен называться по скелету, а не по чужому клипу: иначе выгрузка его не находит.
        rig.animation_data_clear()
        rig.animation_data_create()
        rig.animation_data.action = made
        for p in rig.pose.bones:
            p.rotation_mode = 'QUATERNION'
        last = {}
        for i, pose in enumerate(poses):
            for p in rig.pose.bones:
                q, at = pose[p.name]
                if p.name in last and q.dot(last[p.name]) < 0:
                    q = -q
                last[p.name] = q
                p.rotation_quaternion = q
                p.location = at
                p.keyframe_insert('rotation_quaternion', frame=i + 1)
                p.keyframe_insert('location', frame=i + 1)
        made.use_fake_user = True
        return made

    def over(under, clip, t, first, down):
        """Шея, голова и челюсть из наземного клипа поверх полёта. down — на сколько градусов опустить морду."""
        top = basis(rig, clip, t)
        pose = dict(under)
        for b in HEAD:
            q0, _ = first[b]
            q, _ = top[b]
            u, at = under[b]
            turn = q0.inverted() @ q
            pose[b] = (u @ turn, at)
        if down:
            # Опускаются все три позвонка шеи и голова: ось — поперёк тела, в осях самой кости.
            for b, part in (('Neck_Base', 0.2), ('Neck_Mid', 0.3), ('Neck_Upper', 0.3), ('Skull', 0.2)):
                bone = rig.data.bones[b]
                side = (bone.matrix_local.to_3x3().inverted() @ rig.matrix_world.to_3x3().inverted() @ Vector((0, 1, 0))).normalized()
                q, at = pose[b]
                pose[b] = (q @ Quaternion(side, math.radians(down * part)), at)
        return pose

    clips = [bake('Fly', 1.1, lambda t, s: basis(rig, fly, t)), bake('Glide', 2.0, lambda t, s: basis(rig, glide, t))]
    fire, roar, hit = action('FireBreath'), action('Roar'), action('Hit')
    first = {'fire': basis(rig, fire, 0), 'roar': basis(rig, roar, 0), 'hit': basis(rig, hit, 0)}

    def ease(s, a, b):
        x = min(1.0, max(0.0, (s - a) / (b - a)))
        return x * x * (3 - 2 * x)

    # Огонь: планирует, морда смотрит вперёд и вниз, к концу поднимается.
    clips.append(bake('Breath', 3.0, lambda t, s: over(basis(rig, glide, (s / 2.0) % 1.0), fire, t, first['fire'], 46 * ease(s, 0.1, 0.8) * (1 - ease(s, 2.3, 2.95)))))
    clips.append(bake('Roar', 70 / FPS, lambda t, s: over(basis(rig, fly, (s / 1.1) % 1.0), roar, t, first['roar'], 0)))
    clips.append(bake('Hurt', 0.9, lambda t, s: over(basis(rig, glide, (s / 2.0) % 1.0), hit, t, first['hit'], 0)))

    # Падение: крылья сломаны ветром и сложены наполовину, лапы болтаются, шея запрокинута.
    folded = basis(rig, idle, 0)

    def fall(t, s):
        pose = basis(rig, glide, 0)
        for b, (q, at) in list(pose.items()):
            if b.startswith('Wing'):
                left = 1 if b.endswith('.L') else -1
                k = min(1.0, 0.25 + s) * (0.62 + 0.16 * math.sin(s * 11 + left * 0.9))
                pose[b] = (q.slerp(folded[b][0], k), at)
            elif b.startswith(('Hind', 'Fore', 'Tail', 'Neck')):
                k = 0.45 + 0.25 * math.sin(s * 7 + len(b))
                pose[b] = (q.slerp(folded[b][0], k), at)
        return pose

    clips.append(bake('Fall', 1.6, fall))
    for a in list(bpy.data.actions):
        if a not in clips:
            bpy.data.actions.remove(a)
    for a in bpy.data.actions:
        print('клип', a.name, a.frame_range[:])
    # Высота тела в полёте: по ней сцена ставит модель так, чтобы точка дракона была в его груди.
    heights = []
    use(rig, clips[1])
    for f in (1, 20, 40):
        scene.frame_set(f)
        heights.append((rig.matrix_world @ rig.pose.bones['Chest'].head)[:])
    print('грудь в полёте', [tuple(round(x, 2) for x in h) for h in heights])
    use(rig, clips[2])
    scene.frame_set(46)
    print('пасть с огнём', [round(x, 2) for x in rig.matrix_world @ rig.pose.bones['Jaw'].tail], 'голова', [round(x, 2) for x in rig.matrix_world @ rig.pose.bones['Skull'].head])
    # Каждый клип обязан двигать кости: выгрузка однажды молча записала во все один и тот же.
    for clip in clips:
        use(rig, clip)
        seen = set()
        for f in range(1, int(clip.frame_range[1]) + 1, 6):
            scene.frame_set(f)
            seen.add(tuple(round(x, 2) for b in ('Wing_Arm.L', 'Skull', 'Neck_Mid') for x in rig.pose.bones[b].matrix_basis.to_quaternion()))
        print('клип', clip.name, 'разных поз', len(seen), [s.identifier for s in clip.slots])
    rig.animation_data_clear()
    rig.animation_data_create()
    mesh.name = mesh.data.name = 'Dragon_Body'
    bpy.ops.export_scene.fbx(filepath=f'{out}/Dragon.fbx', use_selection=False, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
                             bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.2, mesh_smooth_type='OFF',
                             use_tspace=False, path_mode='STRIP', embed_textures=False)


main()
