"""Иконки предметов и построек: снимки настоящих моделей проекта на прозрачном фоне.

Запуск: python build_icons.py <папка Assets> <выходная папка> [имена через запятую]
"""
import math, os, sys
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
A, OUT = args[0], args[1]
ONLY = args[2].split(',') if len(args) > 2 else None
os.makedirs(OUT, exist_ok=True)
V, K = f'{A}/Veyrholm', f'{A}/Kingdom'
ATLAS = {
    'VH_BuiltHeritage': f'{V}/Buildings/Textures/Veyrholm_BuiltHeritage.png',
    'Veyrholm_BuiltHeritage': f'{V}/Buildings/Textures/Veyrholm_BuiltHeritage.png',
    'VH_Settlement_Handpainted': f'{V}/SettlementProps/Textures/VH_Settlement_Atlas.png',
    'VH_Indoor_Handpainted': f'{V}/InteriorFurniture/Textures/VH_Indoor_Atlas.png',
    'VH_FieldPalette_Opaque': f'{V}/Nature/Textures/VH_FieldPalette.png',
    'VH_WovenTextiles': f'{V}/Textiles/Textures/VH_WovenTextiles.png',
}
P, I, B = f'{V}/SettlementProps/FBX', f'{V}/InteriorFurniture/FBX', f'{K}/Buildings/FBX'
# имя: (файл, поворот вокруг вертикали, наклон в плоскости кадра, оставить только узлы)
ICONS = {
    'Item_Wood': (f'{P}/Firewood_01.fbx', 25, 0, None),
    'Item_Stone': (f'{V}/Nature/FBX/Rock_04.fbx', 30, 0, None),
    'Item_Food': (f'{P}/Provisions_01.fbx', 20, 0, None),
    'Item_Water': (f'{P}/Jug_01.fbx', 30, 0, None),
    'Item_Cloth': (f'{P}/Bedroll_01.fbx', 30, 0, None),
    'Item_Axe': (f'{B}/KD_Axe.fbx', 0, -40, None),
    'Item_Pickaxe': (f'{B}/KD_Pickaxe.fbx', 0, -40, None),
    'Item_StoneAxe': (f'{B}/KD_StoneAxe.fbx', 0, -40, None),
    'Item_StonePickaxe': (f'{B}/KD_StonePickaxe.fbx', 0, -40, None),
    'Item_RawMeat': (f'{B}/KD_Meat.fbx', 25, 0, None),
    'Build_Campfire': (f'{B}/KD_Campfire.fbx', 25, 0, None),
    'Build_FishTrap': (f'{B}/KD_FishTrap.fbx', 205, 0, None),
    'Item_Crystal': (f'{B}/KD_Heart.fbx', 30, 0, 'KD_Heart_Crystal'),
    'Build_Heart': (f'{B}/KD_Heart.fbx', 25, 0, None),
    'Build_Foundation': (f'{B}/KD_Foundation.fbx', 35, 0, None),
    'Build_Palisade': (f'{B}/KD_Palisade.fbx', 25, 0, None),
    'Build_Gate': (f'{B}/KD_Palisade_Gate.fbx', 25, 0, None),
    'Build_Fence': (f'{P}/Fence_01.fbx', 25, 0, None),
    'Build_Chest': (f'{P}/Chest_01.fbx', 30, 0, None),
    'Build_Tower': (f'{B}/KD_Watchtower.fbx', 30, 0, None),
    'Build_Farm': (f'{B}/KD_Farm.fbx', 30, 0, None),
    'Build_Storage': (f'{V}/Buildings/ProvisionBarn/ProvisionBarn_LOD0.fbx', 35, 0, None),
    'Build_Hut': (f'{V}/Buildings/HearthCottage/HearthCottage_LOD0.fbx', 35, 0, None),
    'Build_Workbench': (f'{I}/Bench_Joiner.fbx', 30, 0, None),
    'Build_Stable': (f'{B}/KD_Stable.fbx', 30, 0, None),
    'Build_Camp': (f'{B}/KD_Camp_3.fbx', 30, 0, None),
    'Build_Bed': (f'{I}/Cot_Rush.fbx', 35, 0, None),
    'Build_Table': (f'{I}/Table_Trestle.fbx', 30, 0, None),
    'Build_Shelf': (f'{I}/Shelf_Standing.fbx', 25, 0, None),
    'Build_Rug': (f'{V}/Textiles/FBX/Rug_Worn_Red.fbx', 30, 0, None),
}
for name, (path, yaw, roll, only) in ICONS.items():
    if ONLY and name not in ONLY:
        continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    bpy.ops.import_scene.fbx(filepath=path)
    meshes = [o for o in sc.objects if o.type == 'MESH' and (only is None or o.name == only)]
    for o in sc.objects:
        if o.type == 'MESH' and o not in meshes:
            o.hide_render = True
    for m in bpy.data.materials:
        m.use_nodes = True
        nt = m.node_tree
        bsdf = [n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'][0]
        bsdf.inputs['Roughness'].default_value = .85
        bsdf.inputs['Metallic'].default_value = 0
        # Импортёр сам подключает альфу текстуры к прозрачности, а у комнатного атласа в ней гладкость.
        for link in [l for l in nt.links if l.to_node == bsdf and l.to_socket.name == 'Alpha']:
            nt.links.remove(link)
        bsdf.inputs['Alpha'].default_value = 1
        key = m.name.split('.')[0]
        if key == 'KD_HeartGlow':
            bsdf.inputs['Base Color'].default_value = (.95, .2, .06, 1)
            bsdf.inputs['Emission Color'].default_value = (1, .28, .07, 1)
            bsdf.inputs['Emission Strength'].default_value = 1.6
        else:
            t = nt.nodes.new('ShaderNodeTexImage')
            t.image = bpy.data.images.load(ATLAS[key], check_existing=True)
            t.image.alpha_mode = 'CHANNEL_PACKED'  # в альфе комнатного атласа лежит гладкость, а не прозрачность
            nt.links.new(t.outputs[0], bsdf.inputs['Base Color'])
    pts = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
    # Подземная часть цоколей в иконке не нужна: камера считает кадр от уровня земли.
    if name.startswith('Build_'):
        pts = [Vector((p.x, p.y, max(p.z, -0.05))) for p in pts]
        bpy.ops.mesh.primitive_plane_add(size=80, location=(0, 0, -0.06))
        plane = bpy.context.object
        plane.is_holdout = True
    a = math.radians(-90 + yaw)
    d = Vector((math.cos(a) * .86, math.sin(a) * .86, .46)).normalized() if roll == 0 else Vector((0, -1, 0.0))
    cam = bpy.data.objects.new('c', bpy.data.cameras.new('c'))
    sc.collection.objects.link(cam)
    sc.camera = cam
    cam.data.type = 'ORTHO'
    q = (-d).to_track_quat('-Z', 'Y')
    if roll:
        q = q @ __import__('mathutils').Quaternion((0, 0, 1), math.radians(roll))
    right, up = q @ Vector((1, 0, 0)), q @ Vector((0, 1, 0))
    us, vs = [p.dot(right) for p in pts], [p.dot(up) for p in pts]
    size = max(max(us) - min(us), max(vs) - min(vs)) * 1.08
    centre = right * (max(us) + min(us)) / 2 + up * (max(vs) + min(vs)) / 2
    cam.location = centre + d * 40
    cam.rotation_mode = 'QUATERNION'
    cam.rotation_quaternion = q
    cam.data.ortho_scale = size
    cam.data.clip_end = 200
    for energy, rot in ((4.2, (.75, .15, .55)), (1.3, (.9, -.3, -2.3))):
        s = bpy.data.objects.new('s', bpy.data.lights.new('s', 'SUN'))
        s.data.energy, s.rotation_euler = energy, rot
        s.data.angle = .2
        sc.collection.objects.link(s)
    sc.world = bpy.data.worlds.new('w')
    sc.world.use_nodes = True
    sc.world.node_tree.nodes['Background'].inputs[0].default_value = (.42, .46, .55, 1)
    sc.render.engine = 'CYCLES'
    sc.cycles.samples = 48
    sc.view_settings.view_transform = 'Standard'
    sc.render.film_transparent = True
    sc.render.resolution_x = sc.render.resolution_y = 160
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGBA'
    sc.render.filepath = f'{OUT}/{name}.png'
    bpy.ops.render.render(write_still=True)
    print('иконка', name)
