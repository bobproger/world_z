"""Герой: UserHero_Compatibility.glb + Sword.glb + Shield.glb -> Hero_Knight.fbx (67 костей, исходный скелет, масштаб 0.976 м).

Меч и щит привязаны к костям Right_Hand / Left_Hand по сокетам из архивов анимаций. Второй щит, Hero_ShieldBack, — та же сетка за спиной:
он виден, пока в руках топор или кирка.
Запуск: blender -b --python hero_convert.py -- <repo> <распакованные архивы> <выходная папка>  (или python с модулем bpy 4.5).
"""
import json, math, os, sys
import bpy
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
repo, unpacked, out = args[:3]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = 30
# Эвристика BLENDER проверена: только она даёт локальные оси костей, совпадающие с FBX-анимациями владельца.
bpy.ops.import_scene.gltf(filepath=f'{repo}/Hero/UserHero_Compatibility.glb', bone_heuristic='BLENDER', guess_original_bind_pose=True)
rig = [o for o in scene.objects if o.type == 'ARMATURE'][0]
body = [o for o in scene.objects if o.type == 'MESH' and o.find_armature() is rig][0]
for o in list(scene.objects):
    if o not in (rig, body):
        bpy.data.objects.remove(o)
body.name = body.data.name = 'Hero_Body'
body.data.materials[0].name = 'Hero_Knight'
bpy.context.view_layer.update()


def attach(glb, bone, basis, name):
    before = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=glb)
    obj = [x for x in scene.objects if x not in before and x.type == 'MESH'][0]
    obj.name = obj.data.name = name
    obj.data.materials[0].name = 'Hero_Equipment'
    obj.parent, obj.parent_type, obj.parent_bone = rig, 'BONE', bone
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_basis = basis
    return obj


attacks = f'{unpacked}/Hero__Knight_Four_Separate_Attacks_FBX'
shields = f'{unpacked}/Hero__Knight_Shield_Hit_Reactions_FBX'
hand = rig.data.bones['Right_Hand']
grip = Matrix(json.load(open(f'{attacks}/Sockets/Regular_Sword.json')))
sword = attach(f'{repo}/Hero/Sword.glb', 'Right_Hand', Matrix.Translation((0, -hand.length, 0)) @ grip, 'Hero_Sword')
shield = attach(f'{repo}/Hero/Shield.glb', 'Left_Hand', Matrix(json.load(open(f'{shields}/Shield_Socket_Blender.json'))['matrix_basis']), 'Hero_Shield')
shield.data.materials[0] = sword.data.materials[0]
bpy.context.view_layer.update()


def on_back():
    """Щит за спиной: лицом назад, чуть наискось, внутренней стороной к плащу."""
    bone = rig.data.bones['UpperChest']
    # Герой в исходнике смотрит вдоль +X, левая рука — +Y. Плащ — самая дальняя точка спины на высоте лопаток.
    skin = [rig.matrix_world.inverted() @ body.matrix_world @ v.co for v in body.data.vertices]
    middle = bone.head_local.z - 0.045
    rear = min(p.x for p in skin if abs(p.y) < 0.1 and abs(p.z - middle) < 0.13)
    k = shield.matrix_world.to_scale()[0] / rig.matrix_world.to_scale()[0]
    inner = max(v.co.y for v in shield.data.vertices) * k
    turn = Matrix(((0, 1, 0), (-1, 0, 0), (0, 0, 1))).to_4x4()
    at = Matrix.Translation((rear - inner * 0.6, 0.0, middle)) @ Matrix.Rotation(math.radians(-6), 4, 'Y') @ Matrix.Rotation(math.radians(16), 4, 'X') @ turn @ Matrix.Scale(k, 4)
    obj = bpy.data.objects.new('Hero_ShieldBack', shield.data)
    scene.collection.objects.link(obj)
    obj.parent, obj.parent_type, obj.parent_bone = rig, 'BONE', 'UpperChest'
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_basis = (bone.matrix_local @ Matrix.Translation((0, bone.length, 0))).inverted() @ at


on_back()
bpy.context.view_layer.update()


def tool(fbx, name):
    """Топор и кирка ложатся в ту же ладонь: ось рукояти — по мечу, лезвие — в сторону пальцев."""
    pts = [sword.matrix_basis @ v.co for v in sword.data.vertices]
    centre = sum(pts, Vector()) / len(pts)
    tip = max(pts, key=lambda p: (p - centre).length)
    blade = (tip - centre).normalized()
    edge = Vector((0, 1, 0))
    edge = (edge - blade * edge.dot(blade)).normalized()
    side = blade.cross(edge)
    # Точка хвата: место на оси меча напротив основания среднего пальца.
    finger = hand.matrix_local.inverted() @ rig.data.bones['Right_MiddleProximal'].matrix_local.translation - Vector((0, hand.length, 0))
    grip_point = centre + blade * (finger - centre).dot(blade)
    before = set(scene.objects)
    bpy.ops.import_scene.fbx(filepath=fbx)
    new = [x for x in scene.objects if x not in before]
    obj = [x for x in new if x.type == 'MESH'][0]
    obj.data.transform(obj.matrix_world)
    obj.name = obj.data.name = name
    obj.parent, obj.parent_type, obj.parent_bone = rig, 'BONE', 'Right_Hand'
    obj.matrix_parent_inverse = Matrix.Identity(4)
    k = 0.976 / 1.8
    obj.matrix_basis = Matrix.Translation(grip_point) @ Matrix((edge, side, blade)).transposed().to_4x4() @ Matrix.Scale(k, 4)
    obj.data.materials[0] = bpy.data.materials['VH_BuiltHeritage']
    for x in new:
        if x is not obj:
            bpy.data.objects.remove(x)


models = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'Kingdom', 'Buildings', 'FBX')
for kind in ('Axe', 'Pickaxe', 'StoneAxe', 'StonePickaxe'):
    tool(f'{models}/KD_{kind}.fbx', f'Hero_{kind}')
bpy.context.view_layer.update()

for image in bpy.data.images:
    if image.packed_file and not image.name[-4:-3] == '.':
        ext = {'JPEG': 'jpg', 'PNG': 'png'}[image.file_format]
        short = image.name.split('_')[0]
        name = short if short in ('Color', 'NormalGL', 'ORM') else image.name
        with open(f'{out}/{name}.{ext}', 'wb') as f:
            f.write(image.packed_file.data)

bpy.ops.export_scene.fbx(filepath=f'{out}/Hero_Knight.fbx', use_selection=False, object_types={'ARMATURE', 'MESH'},
                         apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
                         primary_bone_axis='Y', secondary_bone_axis='X', bake_anim=False, mesh_smooth_type='OFF',
                         use_tspace=False, path_mode='STRIP', embed_textures=False)
print('OK', f'{out}/Hero_Knight.fbx')
