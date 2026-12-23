# Поднимает крышу сторожевых башен: над площадкой было 1,8–2,2 м, рыцарь с луком упирался головой.
# Всё выше перил (крыша, подкосы, верх стоек) едет вверх на LIFT, стойки вытягиваются. Повторный запуск ничего не меняет.
#   python raise_tower.py <папка Buildings/FBX>
import bpy, os, sys
from mathutils import Vector
CUT, LIFT, DONE = 4.9, 0.85, 6.6
for tier in (1, 2, 3):
    path = os.path.join(sys.argv[1], f'KD_Tower_Tier{tier}_Body.fbx')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    top = max((o.matrix_world @ v.co).z for o in meshes for v in o.data.vertices)
    if top > DONE:
        print(os.path.basename(path), 'уже поднята,', round(top, 2)); continue
    moved = 0
    for o in meshes:
        back = o.matrix_world.inverted()
        for v in o.data.vertices:
            p = o.matrix_world @ v.co
            if p.z > CUT:
                v.co = back @ (p + Vector((0, 0, LIFT))); moved += 1
        o.data.update()
    bpy.ops.export_scene.fbx(filepath=path, use_selection=False, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_UNITS',
                             axis_forward='-Z', axis_up='Y', bake_anim=False, mesh_smooth_type='OFF', use_tspace=False, path_mode='STRIP', embed_textures=False)
    print(os.path.basename(path), 'поднято вершин', moved, 'верх', round(top + LIFT, 2))
