# Движения первой модели коня в метрах, для нового тела: RidingHorse.fbx лежит в сантиметрах, KD_Horse — в метрах,
# и без пересчёта кости собирались бы в точку. Исходный файл не трогаем: рядом пишется новый, только со скелетом и клипами.
#   python horse_clips.py <RidingHorse.fbx> <выход.fbx>
import bpy, os, sys
src, out = sys.argv[-2:]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 24
bpy.ops.import_scene.fbx(filepath=src, automatic_bone_orientation=False, ignore_leaf_bones=False)
rig = next(o for o in scene.objects if o.type == 'ARMATURE')
for o in list(scene.objects):
    if o.type != 'ARMATURE':
        bpy.data.objects.remove(o)
print('кадров в секунду', scene.render.fps, 'корень', tuple(rig.scale))
first = 9999; last = 0
for a in list(bpy.data.actions):
    a.name = a.name.split('|')[-1]
    s, e = a.frame_range
    first = min(first, s); last = max(last, e)
    print('  ', a.name, s, e)
scene.frame_start, scene.frame_end = int(first), int(last)
bpy.ops.export_scene.fbx(filepath=out, use_selection=False, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_UNITS',
                         axis_forward='-Z', axis_up='Y', add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
                         bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                         bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, armature_nodetype='NULL')
