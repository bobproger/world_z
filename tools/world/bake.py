"""Запекание рассеянного света в Cycles (bpy): bake.py <каталог мира> <sky.hdr> [качество]
Небо (все отскоки) + солнце (только отскоки). Прямое солнце в игре считает карта теней, поэтому сюда не входит.
Цели — земля по мировым XZ, атлас фасадов и сетка проб; сами цели для лучей невидимы."""
import json, math, os, sys, time
import bpy
import numpy as np
from mathutils import Matrix, Vector
W, SKY = sys.argv[1:3]
Q = float(sys.argv[3]) if len(sys.argv) > 3 else 1.0
RAW = W + '/raw'
T0 = time.time()
say = lambda *a: print(f'[{time.time() - T0:5.1f}s]', *a, flush=True)
w = json.load(open(W + '/world.json'))
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
cy = sc.cycles
cy.device = 'CPU'; cy.max_bounces = 5; cy.diffuse_bounces = 4; cy.glossy_bounces = 0; cy.transmission_bounces = 2; cy.transparent_max_bounces = 16
cy.use_adaptive_sampling = False; cy.caustics_reflective = cy.caustics_refractive = False
sc.render.threads_mode = 'AUTO'

ALB = dict(plaster=(.5, .43, .34), plinth=(.24, .22, .2), concrete=(.26, .25, .235), painted=(.16, .18, .16), rust=(.09, .05, .035), interior=(.3, .28, .23), asphalt=(.10, .099, .096), soil=(.055, .062, .030),
           bark_rough=(.10, .08, .06), bark_smooth=(.17, .16, .14), bark_birch=(.42, .40, .36), bark_brown=(.075, .062, .05), curb=(.24, .23, .21), clod=(.06, .045, .03), weed=(.07, .12, .03), grass=(.07, .11, .025), litter=(.2, .12, .04), glass_window=(.05, .055, .06), brick=(.22, .09, .05))


def material(n):
    if n.startswith('car_'):
        ALB[n] = (.12, .12, .12)
    m = bpy.data.materials.new('b_' + n)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    o = t.nodes.new('ShaderNodeOutputMaterial')
    d = t.nodes.new('ShaderNodeBsdfDiffuse')
    if n.startswith('leaf'):  # карточка веточки: листья занимают около четверти площади, часть света проходит насквозь
        d.inputs[0].default_value = (.075, .125, .028, 1)
        tr = t.nodes.new('ShaderNodeBsdfTranslucent'); tr.inputs[0].default_value = (.10, .17, .03, 1)
        a = t.nodes.new('ShaderNodeMixShader'); a.inputs[0].default_value = .35
        t.links.new(d.outputs[0], a.inputs[1]); t.links.new(tr.outputs[0], a.inputs[2])
        p = t.nodes.new('ShaderNodeBsdfTransparent'); b = t.nodes.new('ShaderNodeMixShader'); b.inputs[0].default_value = .27
        t.links.new(p.outputs[0], b.inputs[1]); t.links.new(a.outputs[0], b.inputs[2]); t.links.new(b.outputs[0], o.inputs[0])
    else:
        d.inputs[0].default_value = (*ALB.get(n, (.3, .28, .26)), 1)
        t.links.new(d.outputs[0], o.inputs[0])
    return m


mats = {}


def load(url, keep):
    bpy.ops.object.select_all(action='DESELECT')
    bpy.ops.import_scene.gltf(filepath=f'{RAW}/{url.split("/")[-1]}')
    out = {}
    for o in list(bpy.context.selected_objects):
        if o.type == 'MESH' and keep(o.name.split('.')[0]):
            for s in o.material_slots:
                n = s.material.name.split('.')[0]
                if n not in mats:
                    mats[n] = material(n)
                s.material = mats[n]
            out[o.name.split('.')[0]] = o
        else:
            bpy.data.objects.remove(o)
    return out


for s in w['statics']:
    if s['id'].startswith('x_'):  # трещины на рассеянный свет не влияют
        continue
    load(s['url'], lambda n: not n.startswith(('sun_', 'nocast', 'whole_')))
say('архитектура')
C = np.array([[1, 0, 0], [0, 0, -1], [0, 1, 0]], float)  # Y вверх → Z вверх
for k, v in w['instances'].items():
    if k in ('manhole', 'ac_fan'):
        continue
    p = w['protos'][k]
    L = p['lods'][min(p.get('sunLod', len(p['lods']) - 1), len(p['lods']) - 1)]['node']
    o = next(iter(load(p['url'], lambda n: n == L).values()))
    o.hide_render = True
    a = np.array(v).reshape(-1, 8)
    for x, y, z, yaw, sc_, tx, tz, _ in a:
        c = o.copy()
        c.hide_render = False
        cx, sx, cy_, sy, cz, sz = math.cos(tx), math.sin(tx), math.cos(yaw), math.sin(yaw), math.cos(tz), math.sin(tz)
        R = np.array([[cy_, 0, sy], [0, 1, 0], [-sy, 0, cy_]]) @ np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]]) @ np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
        M = np.eye(4)
        M[:3, :3] = C @ (R * sc_) @ C.T
        M[:3, 3] = C @ np.array([x, y, z])
        c.matrix_basis = Matrix(M.tolist())  # список строк напрямую bpy читает по столбцам
        sc.collection.objects.link(c)
say('экземпляры')

wd = bpy.data.worlds.new('w'); sc.world = wd; wd.use_nodes = True
nt = wd.node_tree; nt.nodes.clear()
env = nt.nodes.new('ShaderNodeTexEnvironment'); env.image = bpy.data.images.load(os.path.abspath(SKY))
bg = nt.nodes.new('ShaderNodeBackground'); ow = nt.nodes.new('ShaderNodeOutputWorld')
# Панорама игры: u = atan2(z, x)/2π + ½. В Blender: u = atan2(y, -x)/2π + ½ при z игры = −y.
tc = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping')
mp.inputs['Scale'].default_value = (-1, -1, 1)
nt.links.new(tc.outputs['Generated'], mp.inputs[0]); nt.links.new(mp.outputs[0], env.inputs[0]); nt.links.new(env.outputs[0], bg.inputs[0]); nt.links.new(bg.outputs[0], ow.inputs[0])
sd = np.array(w['sun']['dir'], float); sd /= np.linalg.norm(sd)
ld = bpy.data.lights.new('sun', 'SUN'); ld.angle = math.radians(.53)
col = np.array([(w['sun']['color'] >> s & 255) / 255 for s in (16, 8, 0)])
col = np.where(col <= .04045, col / 12.92, ((col + .055) / 1.055) ** 2.4)
ld.color = col.tolist(); ld.energy = w['sun']['intensity']
lo = bpy.data.objects.new('sun', ld); sc.collection.objects.link(lo)
lo.rotation_euler = Vector((C @ sd).tolist()).to_track_quat('Z', 'Y').to_euler()


def target(name, V, F, UV, res):
    me = bpy.data.meshes.new(name)
    me.from_pydata((np.asarray(V, float) @ C.T).tolist(), [], np.asarray(F).tolist())
    uv = me.uv_layers.new(name='uv')
    uv.data.foreach_set('uv', np.asarray(UV, np.float32)[np.asarray(F).ravel()].ravel())
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob)
    for a in ('visible_diffuse', 'visible_shadow', 'visible_transmission', 'visible_glossy', 'visible_volume_scatter'):
        setattr(ob, a, False)
    m = bpy.data.materials.new(name); m.use_nodes = True
    m.node_tree.nodes.clear()
    d = m.node_tree.nodes.new('ShaderNodeBsdfDiffuse'); d.inputs[0].default_value = (1, 1, 1, 1)
    o = m.node_tree.nodes.new('ShaderNodeOutputMaterial'); m.node_tree.links.new(d.outputs[0], o.inputs[0])
    im = bpy.data.images.new(name, res[0], res[1], float_buffer=True, is_data=True)
    t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.image = im; m.node_tree.nodes.active = t
    me.materials.append(m)
    return ob, im


def bake(ob, im, samples):
    """Освещённость E: выпечка возвращает E/π для белой поверхности."""
    tot = 0
    for sky, flt, s in ((1, {'DIRECT', 'INDIRECT'}, samples), (0, {'INDIRECT'}, max(8, samples // 2))):
        bg.inputs[1].default_value = sky
        lo.hide_render = bool(sky)
        cy.samples = max(4, int(s * Q))
        bpy.ops.object.select_all(action='DESELECT')
        ob.select_set(True); bpy.context.view_layer.objects.active = ob
        im.pixels.foreach_set(np.zeros(len(im.pixels), np.float32))
        bpy.ops.object.bake(type='DIFFUSE', pass_filter=flt, margin=0, use_clear=False)
        a = np.empty(len(im.pixels), np.float32); im.pixels.foreach_get(a)
        tot = tot + a.reshape(im.size[1], im.size[0], 4)[..., :3] * math.pi
    return tot


b = w['bounds']; x0, z0 = b['min'][0], b['min'][2]; WX, WZ = b['max'][0] - x0, b['max'][2] - z0
# Земля: сетка по высотам поля, чуть выше поверхности. Строка 0 изображения Blender — низ, v = z.
H = np.load(RAW + '/height.npy')  # [nz, nx] в узлах через 0.5 м
nz, nx = H.shape
gx, gz = np.meshgrid(np.linspace(x0, x0 + WX, nx), np.linspace(z0, z0 + WZ, nz))
V = np.stack([gx, H + .05, gz], -1).reshape(-1, 3)
i, j = np.meshgrid(np.arange(nz - 1), np.arange(nx - 1), indexing='ij'); q = (i * nx + j).ravel()
F = np.concatenate([np.stack([q, q + nx, q + nx + 1], 1), np.stack([q, q + nx + 1, q + 1], 1)])
ob, im = target('ground', V, F, np.stack([(gx - x0) / WX, (gz - z0) / WZ], -1).reshape(-1, 2), (int(WX * 6), int(WZ * 6)))
np.save(RAW + '/light_ground.npy', bake(ob, im, 48)); say('земля', im.size[:]); bpy.data.objects.remove(ob)

# Фасады: по прямоугольнику на каждый, та же раскладка, что у маски (v растёт вверх по стене).
Fc = json.load(open(RAW + '/facades.json'))
V, F, UV = [], [], []
for f in Fc:
    M = np.array(f['M']); r = f['rect']; A = f['W']; B = f['Ht']
    n = len(V)
    for u, y in ((0, 0), (f['L'], 0), (f['L'], f['H']), (0, f['H'])):
        V.append((M @ np.array([u, y, .06, 1]))[:3]); UV.append(((r['x'] + u * r['ppm']) / A, (r['y'] + y * r['ppm']) / B))
    F += [[n, n + 1, n + 2], [n, n + 2, n + 3]]
ob, im = target('walls', V, F, UV, (1024, 512))
np.save(RAW + '/light_walls.npy', bake(ob, im, 48)); say('фасады'); bpy.data.objects.remove(ob)

# Пробы: в каждой точке пара площадок — вверх и вниз.
D = w['light']['probe']['dims']; pm = w['light']['probe']['min']; ps = w['light']['probe']['size']
nx, ny, nz = D[0], D[1] // 2, D[2]
V, F, UV = [], [], []
TW = nx * 2; TH = ny * nz
for half in range(2):
    for y in range(ny):
        for z in range(nz):
            for x in range(nx):
                c = np.array([pm[0] + (x + .5) / nx * ps[0], pm[1] + (y + .5) / ny * ps[1], pm[2] + (z + .5) / nz * ps[2]])
                g = H[min(H.shape[0] - 1, int((c[2] - z0) * 2)), min(H.shape[1] - 1, int((c[0] - x0) * 2))]
                c[1] = max(c[1], g + .15)
                n = len(V); e = .02; s = 1 if half == 0 else -1
                for a, bb in ((-e, -e), (e, -e), (e, e), (-e, e)):
                    V.append((c[0] + a, c[1], c[2] + bb))
                u, v = (x + half * nx), (y * nz + z)
                UV += [(u / TW, v / TH), ((u + 1) / TW, v / TH), ((u + 1) / TW, (v + 1) / TH), (u / TW, (v + 1) / TH)]
                F += [[n, n + 2, n + 1], [n, n + 3, n + 2]] if s > 0 else [[n, n + 1, n + 2], [n, n + 2, n + 3]]
ob, im = target('probe', V, F, UV, (TW, TH))
np.save(RAW + '/light_probe.npy', bake(ob, im, 160).reshape(ny, nz, 2, nx, 3).transpose(2, 0, 1, 3, 4)); say('пробы', TW * TH)
