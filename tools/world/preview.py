"""Быстрый просмотр GLB в Cycles для контроля геометрии: preview.py out.png WxH spp px,py,pz tx,ty,tz file.glb..."""
import sys, math, hashlib, bpy
from mathutils import Vector
out, wh, spp, p, t, *files = sys.argv[1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
for f in files:
    bpy.ops.import_scene.gltf(filepath=f)
C = {'glass': (.05, .07, .09), 'leaf': (.09, .16, .04), 'grass': (.12, .18, .05), 'bark': (.12, .09, .07), 'plaster': (.52, .43, .34), 'plinth': (.3, .28, .25), 'metal_green': (.03, .16, .09), 'metal_rust': (.25, .1, .05),
     'metal_brown': (.16, .06, .04), 'metal_white': (.7, .7, .68), 'wood_frame': (.5, .47, .4), 'wood_brown': (.2, .1, .05), 'concrete': (.32, .3, .28), 'asphalt': (.07, .07, .072), 'soil': (.1, .07, .045), 'interior': (.35, .33, .28), 'lamp': (1, 1, 1)}
for m in bpy.data.materials:
    c = next((v for k, v in C.items() if m.name.startswith(k)), None)
    if c is None:
        h = hashlib.md5(m.name.encode()).digest(); c = [.15 + b / 255 * .3 for b in h[:3]]
    m.use_nodes = True
    b = m.node_tree.nodes.get('Principled BSDF') or m.node_tree.nodes.new('ShaderNodeBsdfPrincipled')
    b.inputs['Base Color'].default_value = (*c, 1)
    b.inputs['Roughness'].default_value = .1 if m.name.startswith('glass') else .8
s = bpy.context.scene
w = bpy.data.worlds.new('w'); s.world = w; w.use_nodes = True
w.node_tree.nodes['Background'].inputs[0].default_value = (.55, .68, .9, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .9
L = bpy.data.lights.new('sun', 'SUN'); L.energy = 4.5; L.angle = .01; L.color = (1, .93, .82)
o = bpy.data.objects.new('sun', L); s.collection.objects.link(o); o.rotation_euler = Vector((.60, -.55, .58)).to_track_quat('Z', 'Y').to_euler()
f3 = lambda v: (lambda a: Vector((a[0], -a[2], a[1])))([float(x) for x in v.split(',')])
cam = bpy.data.cameras.new('c'); cam.lens = 24; co = bpy.data.objects.new('c', cam); s.collection.objects.link(co); s.camera = co
co.location = f3(p); co.rotation_euler = (f3(t) - f3(p)).to_track_quat('-Z', 'Y').to_euler()
s.render.engine = 'CYCLES'; s.cycles.samples = int(spp); s.cycles.use_denoising = True; s.cycles.max_bounces = 3
s.render.resolution_x, s.render.resolution_y = map(int, wh.split('x')); s.render.filepath = out; s.render.image_settings.file_format = 'PNG'
bpy.ops.render.render(write_still=True)
