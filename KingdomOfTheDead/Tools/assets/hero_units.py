# Приводит модель и движения героя к метрам: корень скелета с масштабом 1, единица файла 100.
# Движения героя лежат в метрах. Если модель сохранена в сантиметрах (корень с масштабом 100), Unity проигрывает
# метровые движения на сантиметровых костях и тело сжимается к суставам в сто раз.
#   python hero_units.py <папка героя>          переделать всё, что не в метрах
#   python hero_units.py <папка героя> --check  только проверить, код 1 — есть что чинить
import bpy, glob, os, sys, tempfile, shutil
sys.path.insert(0, os.path.join(os.path.dirname(bpy.__file__), f'{bpy.app.version[0]}.{bpy.app.version[1]}', 'scripts', 'addons_core'))
import io_scene_fbx.parse_fbx as pf


def child(e, n):
    return next((x for x in e.elems if x.id == n), None)


def unit(path):
    root, _ = pf.parse(path)
    for x in child(child(root, b'GlobalSettings'), b'Properties70').elems:
        if x.props[0] == b'UnitScaleFactor':
            return x.props[4]


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = 30
    bpy.ops.import_scene.fbx(filepath=path, automatic_bone_orientation=False, ignore_leaf_bones=False)
    return next(o for o in bpy.context.scene.objects if o.type == 'ARMATURE')


def shape(path):
    """Где стоят кости в каждом третьем кадре и вершины сеток в первом."""
    rig = load(path)
    scene = bpy.context.scene
    act = rig.animation_data.action if rig.animation_data else None
    first, last = (int(round(act.frame_range[0])), int(round(act.frame_range[1]))) if act else (1, 1)
    out = {}
    for f in range(0, last - first + 1, 3):
        scene.frame_set(first + f)
        for b in rig.pose.bones:
            out[f, b.name] = rig.matrix_world @ b.matrix
    scene.frame_set(first)
    dg = bpy.context.evaluated_depsgraph_get()
    for o in scene.objects:
        if o.type == 'MESH':
            m = o.evaluated_get(dg)
            out['сетка', o.name] = [m.matrix_world @ v.co for v in m.data.vertices]
    return out, last - first


def convert(path, out):
    rig = load(path)
    act = rig.animation_data.action if rig.animation_data else None
    scene = bpy.context.scene
    if act:
        scene.frame_start, scene.frame_end = int(round(act.frame_range[0])), int(round(act.frame_range[1]))
        act.name = os.path.splitext(os.path.basename(path))[0]
    bpy.ops.export_scene.fbx(filepath=out, use_selection=False, object_types={'ARMATURE', 'MESH'},
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                             primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=act is not None,
                             bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
                             mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)


def compare(a, b):
    (pa, la), (pb, lb) = a, b
    if la != lb or pa.keys() != pb.keys():
        return None
    far = turn = 0.0
    for k, m in pa.items():
        n = pb[k]
        if isinstance(m, list):
            if len(m) != len(n):
                return None
            far = max([far] + [(x - y).length for x, y in zip(m, n)])
        else:
            far = max(far, (m.translation - n.translation).length)
            turn = max(turn, m.to_quaternion().rotation_difference(n.to_quaternion()).angle)
    return far, turn


hero = sys.argv[1]
files = [os.path.join(hero, 'Hero_Knight.fbx')] + sorted(glob.glob(os.path.join(hero, 'Animations', '*.fbx')))
wrong = [f for f in files if abs(unit(f) - 100.0) > 1e-6]
print('не в метрах:', len(wrong), 'из', len(files))
if '--check' in sys.argv:
    sys.exit(1 if wrong else 0)
bad = 0
for f in wrong:
    tmp = os.path.join(tempfile.mkdtemp(), os.path.basename(f))
    convert(f, tmp)
    diff = compare(shape(f), shape(tmp))
    ok = diff is not None and diff[0] < 5e-4 and diff[1] < 0.01 and abs(unit(tmp) - 100.0) < 1e-6
    print('ГОТОВО ' if ok else 'НЕ СОШЛОСЬ', os.path.basename(f), diff)
    if ok:
        shutil.copyfile(tmp, f)
    else:
        bad += 1
sys.exit(1 if bad else 0)
