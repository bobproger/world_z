"""Значок приложения: сердце поселения ночью, модели те же, что в игре.

Запуск: python build_appicon.py <папка Assets> <куда.png>
"""
import math, os, sys
import bpy
from mathutils import Vector

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
A, OUT = args[0], args[1]
ATLAS = f'{A}/Veyrholm/Buildings/Textures/Veyrholm_BuiltHeritage.png'
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def load(path, at=(0, 0, 0), turn=0.0):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.parent is None:
            o.location = Vector(at)
            o.rotation_euler.z += turn
    return [o for o in new if o.type == 'MESH']


def material(name, colour=None, glow=None, image=None):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = [n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'][0]
    b.inputs['Roughness'].default_value = .85
    if colour:
        b.inputs['Base Color'].default_value = (*colour, 1)
    if image:
        t = m.node_tree.nodes.new('ShaderNodeTexImage')
        t.image = bpy.data.images.load(image, check_existing=True)
        m.node_tree.links.new(t.outputs[0], b.inputs['Base Color'])
    if glow:
        b.inputs['Emission Color'].default_value = (*glow[0], 1)
        b.inputs['Emission Strength'].default_value = glow[1]
    return m


wood = material('wood', image=ATLAS)
# Грани кристалла светятся по-разному, иначе он слился бы в плоское пятно.
fire = material('fire', (0, 0, 0), ((1, 1, 1), 1.0))
ft = fire.node_tree
geo, dot, tone = (ft.nodes.new(n) for n in ('ShaderNodeNewGeometry', 'ShaderNodeVectorMath', 'ShaderNodeValToRGB'))
dot.operation = 'DOT_PRODUCT'
dot.inputs[1].default_value = (-.62, -.25, .74)
ft.links.new(geo.outputs['Normal'], dot.inputs[0])
ft.links.new(dot.outputs['Value'], tone.inputs[0])
tone.color_ramp.elements[0].position, tone.color_ramp.elements[0].color = 0, (.62, .055, .008, 1)
tone.color_ramp.elements[1].position, tone.color_ramp.elements[1].color = .95, (1, .66, .2, 1)
middle = tone.color_ramp.elements.new(.42)
middle.color = (1, .25, .035, 1)
ft.links.new(tone.outputs[0], [n for n in ft.nodes if n.type == 'BSDF_PRINCIPLED'][0].inputs['Emission Color'])
for o in load(f'{A}/Kingdom/Buildings/FBX/KD_Heart.fbx', turn=math.radians(8)):
    o.data.materials.clear()
    o.data.materials.append(fire if 'Crystal' in o.name else wood)
for k, x in enumerate((-4.4, 4.5, -7.6, 7.4)):
    for o in load(f'{A}/Kingdom/Buildings/FBX/KD_Palisade.fbx', (x * .82, 4.6 + (k // 2) * .5, 0)):
        o.data.materials.clear()
        o.data.materials.append(wood)

bpy.ops.mesh.primitive_plane_add(size=80)
bpy.context.object.data.materials.append(material('ground', (.035, .05, .035)))


def light(kind, at, colour, power, size=1.0, look=(0, 0, 1.2)):
    d = bpy.data.lights.new(kind, kind)
    d.color, d.energy = colour, power
    if kind == 'AREA':
        d.size = size
    if kind == 'POINT':
        d.shadow_soft_size = size
    o = bpy.data.objects.new(kind, d)
    o.location = at
    o.rotation_euler = (Vector(look) - Vector(at)).to_track_quat('-Z', 'Y').to_euler()
    sc.collection.objects.link(o)


light('POINT', (0, -.75, 1.5), (1, .36, .1), 75, .2)
light('POINT', (0, .6, 1.6), (1, .36, .1), 160, .2)
light('AREA', (-4, 5, 7), (.4, .6, 1), 800, 3)
light('AREA', (3, -7, 5), (1, .8, .6), 70, 4)

w = sc.world = bpy.data.worlds.new('w')
w.use_nodes = True
nt = w.node_tree
bg = nt.nodes['Background']
ramp, grad, coord, mapping = (nt.nodes.new(n) for n in ('ShaderNodeValToRGB', 'ShaderNodeTexGradient', 'ShaderNodeTexCoord', 'ShaderNodeMapping'))
mapping.inputs['Rotation'].default_value[1] = -math.pi / 2
nt.links.new(coord.outputs['Window'], mapping.inputs['Vector'])
nt.links.new(mapping.outputs[0], grad.inputs[0])
nt.links.new(grad.outputs[0], ramp.inputs[0])
nt.links.new(ramp.outputs[0], bg.inputs[0])
ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (.022, .05, .095, 1), (.004, .008, .024, 1)
bg.inputs[1].default_value = 1.0

cam = bpy.data.objects.new('c', bpy.data.cameras.new('c'))
cam.data.lens = 58
cam.location = (0, -6.1, 1.75)
cam.rotation_euler = (Vector((0, 0, 1.24)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
sc.collection.objects.link(cam)
sc.camera = cam
sc.render.engine = 'CYCLES'
sc.cycles.samples = 48
sc.cycles.use_denoising = False
sc.view_settings.view_transform = 'Standard'
sc.render.resolution_x = sc.render.resolution_y = 768
sc.render.filepath = OUT
sc.render.image_settings.color_mode = 'RGB'
bpy.ops.render.render(write_still=True)
from PIL import Image, ImageChops
im = Image.open(OUT).convert('RGB').resize((512, 512), Image.LANCZOS)
halo = Image.new('RGB', (128, 128))
halo.putdata([tuple(round(c * max(0, 1 - math.hypot(x - 64, (y - 54) * .85) / 60) ** 2.2) for c in (190, 74, 16)) for y in range(128) for x in range(128)])
im = ImageChops.screen(im, halo.resize((512, 512), Image.BICUBIC))
im.save(OUT, optimize=True)
