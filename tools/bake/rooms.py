"""Комнаты за окнами: настоящий рендер Blender Cycles со светом неба через окно. bpy-python -I rooms.py <куда> <sky.hdr> [номера]
Окно 1,5×1,42 м занимает середину кадра (половину стороны), снимок сделан снаружи с трёх метров; глубина точки идёт в альфу."""
import math, os, random, sys
import bpy
import numpy as np
out, sky = sys.argv[1:3]; only = [int(x) for x in sys.argv[3:]] or range(23); os.makedirs(out, exist_ok=True)
W, H, D = 1.5, 1.42, 3.0
C = bpy.context


def mat(name, col, rough=.8, trans=0., tex=None, emit=0.):
    m = bpy.data.materials.new(name); m.use_nodes = True; n = m.node_tree; b = n.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*col, 1); b.inputs['Roughness'].default_value = rough
    if tex:
        t = n.nodes.new('ShaderNodeTexNoise' if tex == 'noise' else 'ShaderNodeTexWave'); t.inputs['Scale'].default_value = 7 if tex == 'noise' else 9
        x = n.nodes.new('ShaderNodeMixRGB'); x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = .35; x.inputs[1].default_value = (*col, 1); n.links.new(t.outputs['Color'], x.inputs[2]); n.links.new(x.outputs[0], b.inputs['Base Color'])
    if emit:
        b.inputs['Emission Color'].default_value = (*col, 1); b.inputs['Emission Strength'].default_value = emit
    if trans:                                     # ткань: часть света проходит насквозь
        o = n.nodes['Material Output']; a = n.nodes.new('ShaderNodeBsdfTranslucent'); a.inputs[0].default_value = (*col, 1); q = n.nodes.new('ShaderNodeMixShader'); q.inputs[0].default_value = .5
        n.links.new(b.outputs[0], q.inputs[1]); n.links.new(a.outputs[0], q.inputs[2]); z = q
        if trans > .5:
            c = n.nodes.new('ShaderNodeBsdfTransparent'); e = n.nodes.new('ShaderNodeMixShader'); e.inputs[0].default_value = trans - .5; n.links.new(q.outputs[0], e.inputs[1]); n.links.new(c.outputs[0], e.inputs[2]); z = e
        n.links.new(z.outputs[0], o.inputs[0])
    return m


def mesh(v, f, m):
    q = bpy.data.meshes.new('m'); q.from_pydata([tuple(map(float, x)) for x in v], [], [tuple(map(int, x)) for x in f]); o = bpy.data.objects.new('o', q); C.scene.collection.objects.link(o); q.materials.append(m); return o


def box(c, s, m, bevel=.006):
    x, y, z = c; a, b, d = (k / 2 for k in s)
    o = mesh([(x + i * a, y + j * b, z + k * d) for i in (-1, 1) for j in (-1, 1) for k in (-1, 1)], [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], m)
    if bevel:
        b_ = o.modifiers.new('b', 'BEVEL'); b_.width = bevel; b_.segments = 2
    return o


def cloth(r, x0, x1, z0, z1, y, m, folds, amp, gather=0.):
    n, k = 220, 24; V = []; ph = [r.uniform(0, 6.28) for _ in range(5)]
    for j in range(k + 1):
        t = j / k
        for i in range(n + 1):
            u = i / n; w = u + .02 * math.sin(u * 17 + ph[0]) * (1 - t); x = x0 + (x1 - x0) * w
            if gather:                            # шторы собраны подхватом
                q = gather * math.exp(-((t - .38) / .22) ** 2); x = x + (x0 - x) * q
            a = amp * (.6 + .4 * t) * (math.sin(u * folds * 6.28 + ph[1] + .5 * math.sin(t * 3 + ph[2])) + .35 * math.sin(u * folds * 14.1 + ph[3]) + .2 * math.sin(u * 5 + ph[4]))
            V.append((x, y + a, z0 + (z1 - z0) * t))
    o = mesh(V, [(j * (n + 1) + i, j * (n + 1) + i + 1, (j + 1) * (n + 1) + i + 1, (j + 1) * (n + 1) + i) for j in range(k) for i in range(n)], m); o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons)); return o


def plant(r, x, y, z, m, pot, h):
    n = 14; prof = [(.055, 0), (.075, .10), (.082, .11), (.07, .11)]
    mesh([(x + a * math.cos(i * 6.283 / n), y + a * math.sin(i * 6.283 / n), z + b) for a, b in prof for i in range(n)], [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(3) for i in range(n)], pot)
    V, F = [], []
    for _ in range(int(60 * h / .3)):             # изогнутые листья разной длины
        a, L, b = r.uniform(0, 6.28), r.uniform(.4, 1) * h, r.uniform(.3, 1.3); w = r.uniform(.010, .026); o = len(V); s = (-math.sin(a), math.cos(a))
        for j in range(6):
            t = j / 5; d = L * t * math.sin(b * (.4 + .6 * t)); zz = z + .1 + L * t * math.cos(b * (.3 + .9 * t)); q = w * math.sin(math.pi * min(.97, t * .85 + .12))
            V += [(x + d * math.cos(a) + s[0] * q, y + d * math.sin(a) + s[1] * q, zz), (x + d * math.cos(a) - s[0] * q, y + d * math.sin(a) - s[1] * q, zz)]
        F += [(o + 2 * j, o + 2 * j + 1, o + 2 * j + 3, o + 2 * j + 2) for j in range(5)]
    mesh(V, F, m)


def room(k):
    r = random.Random(900 + k); bpy.ops.wm.read_factory_settings(use_empty=True); s = C.scene
    pal = [(.62, .54, .40), (.55, .56, .48), (.60, .46, .38), (.66, .62, .55), (.42, .48, .52), (.58, .50, .30), (.50, .38, .34)]
    wall, white = mat('w', r.choice(pal), .9, tex='noise'), mat('c', (.78, .76, .72), .9); wood = mat('f', r.choice([(.30, .16, .07), (.22, .12, .06), (.40, .26, .14)]), .45, tex='wave'); dark = mat('d', (.10, .055, .03), .4, tex='wave')
    B = r.uniform(3.2, 5.2); x0, x1 = -r.uniform(1.1, 2.2), r.uniform(1.1, 2.2); z0, z1 = -.86, 1.74                 # окно: z от 0 до H, y внутрь
    for c, q, m in (((0, B / 2 + .15, z0 - .05), (x1 - x0 + .4, B + .3, .1), wood), ((0, B / 2 + .15, z1 + .05), (x1 - x0 + .4, B + .3, .1), white), (((x0 + x1) / 2, B + .05, .4), (x1 - x0 + .4, .1, 3), wall), ((x0 - .05, B / 2, .4), (.1, B + .3, 3), wall), ((x1 + .05, B / 2, .4), (.1, B + .3, 3), wall)):
        c = ((x0 + x1) / 2 if c[0] == 0 else c[0], c[1], c[2]); box(c, q, m, 0)
    for c, q in (((0, .0, (z0 + 0) / 2 - .02), (x1 - x0 + 2, .16, -z0 + .0)), ((0, .0, (H + z1) / 2 + .02), (x1 - x0 + 2, .16, z1 - H)), ((x0 / 2 - W / 4 - .5, .0, .4), (-x0 - W / 2 + 1, .16, 3)), ((x1 / 2 + W / 4 + .5, .0, .4), (x1 - W / 2 + 1, .16, 3))):
        box(c, q, white, 0)
    box((0, .16, -.02), (W + .12, .30, .035), white)                                                                    # подоконник
    box((r.uniform(x0 + .8, x1 - .8), B - .03, z0 + 1.03), (.86, .06, 2.06), dark)                                      # дверь
    side = r.choice([-1, 1]); X = x0 + .3 if side < 0 else x1 - .3
    box((X, r.uniform(1.6, B - .8), z0 + 1.0), (.58, r.uniform(1.0, 1.8), r.uniform(1.7, 2.2)), dark)
    if r.random() < .7:
        so = mat('s', r.choice([(.25, .08, .07), (.10, .14, .20), (.22, .20, .16)]), .9, tex='noise'); y = r.uniform(1.6, B - .8); box((-X * .75, y, z0 + .28), (.85, 1.7, .42), so, .05); box((-X * .98, y, z0 + .62), (.24, 1.7, .55), so, .05)
    if r.random() < .5:                                                                                                  # картина или ковёр
        box((r.uniform(-.5, .8), B - .015, .75), (r.uniform(.5, 1.4), .02, r.uniform(.4, .9)), mat('p', r.choice([(.30, .06, .05), (.12, .16, .20), (.35, .26, .12)]), .8, tex='noise'))
    lx = r.uniform(-.4, .4); box((lx, B * .55, z1 - .28), (.30, .30, .14), mat('l', (1.0, .72, .42), .5, emit=(6. if k % 6 == 1 else .0)), .04); box((lx, B * .55, z1 - .1), (.012, .012, .24), dark, 0)
    tulle = mat('t', r.choice([(.80, .78, .72), (.74, .74, .74), (.80, .74, .62)]), 1, trans=.86); heavy = mat('h', r.choice([(.36, .12, .10), (.16, .24, .20), (.42, .34, .20), (.20, .20, .30), (.50, .44, .36), (.34, .24, .32)]), .95, trans=.3, tex='noise')
    kind = k % 8; top = H + .12
    if kind in (0, 1, 4, 5):
        cloth(r, -W * .62, W * .62, -.80 if kind != 5 else .05, top, .34, tulle, r.randint(14, 22), .014)
    if kind == 2:
        cloth(r, -W * .60, -W * .05, -.8, top, .33, tulle, 10, .018)
    if kind in (0, 2, 3, 6):
        w = r.uniform(.24, .42); g = .55 if r.random() < .4 else 0
        cloth(r, -W * .66, -W * .66 + w * W, -.84, top, .42, heavy, r.randint(4, 7), .030, g); cloth(r, W * .66, W * .66 - w * W, -.84, top, .42, heavy, r.randint(4, 7), .030, g)
    if kind == 5:
        cloth(r, -W * .62, W * .62, H * .55, top, .36, heavy, 12, .02)
    if kind == 7:                                                                                                       # жалюзи: ламели под углом
        m = mat('j', (.70, .68, .62), .6); a = r.uniform(.4, .95); x = -W * .55; lim = W * r.uniform(.1, .55)
        while x < lim:
            mesh([(x - .045 * math.cos(a), .30 - .045 * math.sin(a), 0), (x + .045 * math.cos(a), .30 + .045 * math.sin(a), 0), (x + .045 * math.cos(a), .30 + .045 * math.sin(a), top), (x - .045 * math.cos(a), .30 - .045 * math.sin(a), top)], [(0, 1, 2, 3)], m); x += .078
    pots = [mat('q%d' % i, c, .5) for i, c in enumerate([(.36, .13, .06), (.62, .60, .55), (.12, .16, .24)])]; leaf = [mat('g%d' % i, c, .45, trans=.35) for i, c in enumerate([(.05, .13, .03), (.07, .16, .05), (.10, .15, .04)])]
    for _ in range(r.choice([0, 1, 2, 2, 3]) if kind != 7 else 0):
        plant(r, r.uniform(-W * .42, W * .42), .17, 0, r.choice(leaf), r.choice(pots), r.uniform(.16, .42))
    if r.random() < .4:
        x = r.uniform(-W * .4, W * .4); box((x, .16, .06), (.07, .07, .12), pots[1], .01); box((x + .12, .18, .045), (.09, .06, .09), pots[0], .01)
    w = bpy.data.worlds.new('w'); s.world = w; w.use_nodes = True; e = w.node_tree.nodes.new('ShaderNodeTexEnvironment'); e.image = bpy.data.images.load(sky); w.node_tree.links.new(e.outputs[0], w.node_tree.nodes['Background'].inputs[0]); w.node_tree.nodes['Background'].inputs[1].default_value = 1.0
    m = w.node_tree.nodes.new('ShaderNodeMapping'); t = w.node_tree.nodes.new('ShaderNodeTexCoord'); m.inputs['Rotation'].default_value[2] = r.uniform(0, 6.28); w.node_tree.links.new(t.outputs['Generated'], m.inputs[0]); w.node_tree.links.new(m.outputs[0], e.inputs[0])
    cam = bpy.data.cameras.new('c'); o = bpy.data.objects.new('c', cam); s.collection.objects.link(o); s.camera = o; o.location = (0, -D, H / 2); o.rotation_euler = (math.pi / 2, 0, 0); cam.angle = 2 * math.atan(W / D); cam.clip_start = D + .09              # стена со светом работает, но от камеры отрезана: сквозь стекло сбоку видна комната
    s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'; s.cycles.samples = 72; s.cycles.use_denoising = True; s.cycles.max_bounces = 7; s.render.resolution_x = s.render.resolution_y = 512; s.render.threads_mode = 'FIXED'; s.render.threads = int(os.environ.get('T', 4)); s.view_settings.view_transform = 'Raw'
    s.render.image_settings.file_format = 'OPEN_EXR'; s.render.image_settings.color_depth = '16'; s.render.film_transparent = False
    s.render.filepath = f'{out}/tmp{k}.exr'; bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(s.render.filepath); im.colorspace_settings.name = 'Non-Color'; q = np.empty(512 * 512 * im.channels, np.float32); im.pixels.foreach_get(q); q = q.reshape(512, 512, -1)[..., :3]
    g = C.evaluated_depsgraph_get(); z = np.zeros((96, 96), np.float32)                      # глубина точки за стеклом
    from mathutils import Vector
    for j in range(96):
        for i in range(96):
            d = Vector(((i + .5) / 96 * 2 - 1, 1, 0)); d = Vector((d.x * W / D, 1, ((j + .5) / 96 * 2 - 1) * W / D)); n = d.normalized(); t0 = (D + .09) * d.length
            ok, h, *_ = s.ray_cast(g, Vector((0, -D, H / 2)) + n * t0, n); z[j, i] = h.y if ok else 4
    np.savez_compressed(f'{out}/room{k:02d}.npz', c=q, z=z); os.remove(f'{out}/tmp{k}.exr')
    print('комната', k, flush=True)


for k in only:
    if not os.path.exists(f'{out}/room{k:02d}.npz'):
        room(k)
