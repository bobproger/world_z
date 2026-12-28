"""Готовит машины: cars.py <каталог glb> <выход npz> <выход png> <имя…>
Чужую модель приводит к реальной длине, все материалы запекает в один атлас (цвет, металл, рельеф, шероховатость, затенение)
и строит уровни детализации. Одна машина — два вызова отрисовки: кузов и стёкла."""
import math, os, sys
import bpy, numpy as np
from mathutils import Matrix, Vector

SRC, NPZ, PNG = sys.argv[1:4]
# имя: uid, длина м, доворот перед→+Z, материалы стекла, лишние материалы, треугольники по уровням, размер атласа
CARS = {
    'car_2107': ('91270dab9d1a47c7ba7ffaaf8c8b0beb', 4.145, 0, ('Windows', 'Details_Transparent'), (), (15000, 4200, 900), 2048),
    'car_logan': ('e4f9463f6e004b90bb977d12f6375b9c', 4.25, 0, ('glass',), (), (17000, 4500, 900), 2048),
    'car_volga': ('784ffea507354f70adf94d7fe0fd4b2a', 4.735, 0, ('Glass',), ('Cutter',), (15000, 4200, 900), 1024),
    'car_2105': ('300e85f5786f48b3abd5f8ab3851c3a1', 4.13, 0, ('Стекло',), (), (15000, 4300, 900), 2048),
    'car_2104': ('ba563a31b4754a66a5f0e7f893145922', 4.115, 0, ('Glass',), (), (16000, 4300, 900), 2048),
    'car_uaz': ('4f45aa2e9180437b9687b3d567069ca9', 4.36, 0, ('Uaz_glass',), (), (7970, 3400, 900), 2048),
    'car_sedan': ('7fd6e15785fa4aa9bfd6e31eb7c97ba6', 4.55, 0, ('solar_glass',), (), (12862, 4000, 900), 2048),
    'car_hatch': ('055ff8a21b8d4d279debca089e2fafcd', 4.04, 0, ('GLASS',), (), (10101, 3800, 900), 2048),
}


# Перекраска кузова: цвет-образец исходной краски → новая краска (линейное альбедо). Пыль, ржавчина и тени остаются.
REPAINT = {'car_logan': ('red', (.33, .345, .36)), 'car_2107': ('red', (.50, .45, .34)), 'car_sedan': ('white', (.150, .155, .160))}  # у седана белое — диски и накладки: это крашеный алюминий
PAINT = {'car_sedan': ('solar_body', (.070, .010, .014), .26)}  # материал кузова без текстуры: новый цвет и шероховатость лака


def repaint(col, mode, target):
    mx, mn = col.max(2), col.min(2)
    Y = col @ np.array([.2126, .7152, .0722], np.float32)
    sat = (mx - mn) / np.maximum(mx, 1e-4)
    if mode == 'red':
        k = np.clip((col[..., 0] - np.maximum(col[..., 1], col[..., 2])) / np.maximum(mx, 1e-4) / .30 - .60, 0, 1)
    else:  # белый кузов
        k = np.clip((Y - .35) / .2, 0, 1) * np.clip(1 - sat / .15, 0, 1)
    ref = np.median(Y[k > .8])
    new = np.asarray(target, np.float32) * np.clip(Y / ref, 0, 1.7)[..., None]
    return col * (1 - k[..., None]) + new * k[..., None]


cv = lambda g: g[::2, ::2]


def plain(name, rgb, rough):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    b.inputs['Base Color'].default_value = (*rgb, 1); b.inputs['Roughness'].default_value = rough
    return m


def cut_painted_glass(ms, donor, shift):
    """У 2105 стёкла нарисованы на кузове. Грани с голубой краской становятся настоящим стеклом, под крышей появляется обивка,
    а салон берём у 2107: кузов у этих машин общий, размеры и места сидений совпадают."""
    glass, lining = plain('Стекло', (.02, .02, .02), .05), plain('Обивка', (.105, .098, .085), .92)
    for o in list(ms):
        me = o.data
        n = next(n for n in me.materials[0].node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs['Base Color'].links[0].from_node
        while n.type != 'TEX_IMAGE':
            n = next(i for i in n.inputs if i.is_linked).links[0].from_node
        w, h = n.image.size
        a = np.empty(w * h * 4, np.float32); n.image.pixels.foreach_get(a); a = a.reshape(h, w, 4)[..., :3]
        a = np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4)
        blue = (a[..., 2] > a[..., 0] * 2.2) & (a[..., 2] > a[..., 1] * 1.12)
        uv = me.uv_layers[0].data
        P = np.array([v.co[:] for v in me.vertices])
        me.materials.append(glass); me.materials.append(lining)
        rng = np.random.default_rng(1)
        top = []
        for p in me.polygons:
            q = np.array([uv[i].uv[:] for i in p.loop_indices])
            r = rng.dirichlet(np.ones(len(q)), 24) @ q
            c = P[list(p.vertices)]
            if c[:, 2].min() > 90 and c[:, 2].max() > 95 and blue[(r[:, 1] % 1 * h).astype(int) % h, (r[:, 0] % 1 * w).astype(int) % w].mean() > .40:
                p.material_index = len(me.materials) - 2
            elif c[:, 2].min() > 62 and -112 < c[:, 1].mean() < 138:
                top.append(p.index)
        # Изнанка кузова: в игре у граней одна сторона, без обивки сквозь стекло было бы видно небо.
        N = np.array([v.normal[:] for v in me.vertices])
        used = sorted({v for i in top for v in me.polygons[i].vertices}); at = {v: k for k, v in enumerate(used)}
        if top:
            m = bpy.data.meshes.new('Обивка'); m.from_pydata((P[used] - N[used] * 1.3).tolist(), [], [[at[v] for v in me.polygons[i].vertices][::-1] for i in top])
            m.materials.append(lining); m.uv_layers.new(name='UVMap')
            x = bpy.data.objects.new('Обивка', m); bpy.context.scene.collection.objects.link(x); ms.append(x)
    old = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=f'{SRC}/{donor}.glb'); bpy.context.view_layer.update()
    for o in [o for o in bpy.context.scene.objects if o not in old]:
        if o.type == 'MESH' and o.data.materials[0].name.split('.')[0] == 'Interior':
            o.data = o.data.copy(); o.data.transform(Matrix.Translation(shift) @ o.matrix_world); o.parent = None; o.matrix_world = Matrix(); ms.append(o)
        elif o.type == 'MESH':
            bpy.data.objects.remove(o)


def base_input(mat, name):
    n = next((n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    return n and n.inputs.get(name)


def emit_from(mat, name):
    """Временно выводит вход шейдера как излучение: так запекаются и карты, и константы."""
    t = mat.node_tree
    s = base_input(mat, name)
    e = t.nodes.new('ShaderNodeEmission')
    if s is None:
        e.inputs[0].default_value = (0, 0, 0, 1)
    elif s.is_linked:
        t.links.new(s.links[0].from_socket, e.inputs[0])
    else:
        v = s.default_value
        e.inputs[0].default_value = tuple(v) if hasattr(v, '__len__') else (v, v, v, 1)
    out = next(n for n in t.nodes if n.type == 'OUTPUT_MATERIAL')
    old = out.inputs[0].links[0].from_socket if out.inputs[0].is_linked else None
    t.links.new(e.outputs[0], out.inputs[0])
    return lambda: (t.links.new(old, out.inputs[0]) if old else None, t.nodes.remove(e))


def bake(ob, kind, S, mats, ch=None, samples=1):
    sc = bpy.context.scene
    im = bpy.data.images.new('bake', S, S, alpha=False, float_buffer=True, is_data=True)
    nodes = []
    for m in mats:
        n = m.node_tree.nodes.new('ShaderNodeTexImage'); n.image = im
        m.node_tree.nodes.active = n
        nodes.append((m, n))
    undo = [emit_from(m, ch) for m in mats] if kind == 'EMIT' else []
    sc.cycles.samples = samples
    bpy.ops.object.bake(type=kind, margin=8, margin_type='EXTEND', use_clear=True, **(dict(normal_space='TANGENT') if kind == 'NORMAL' else {}))
    for u in undo:
        u()
    for m, n in nodes:
        m.node_tree.nodes.remove(n)
    a = np.empty(S * S * 4, np.float32); im.pixels.foreach_get(a)
    bpy.data.images.remove(im)
    return a.reshape(S, S, 4)[::-1, :, :3]


def save_png(path, a):
    S = a.shape[0]
    im = bpy.data.images.new('out', S, S, alpha=True, is_data=True)
    im.alpha_mode = 'CHANNEL_PACKED'
    im.pixels.foreach_set(np.clip(a[::-1], 0, 1).astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    bpy.data.images.remove(im)


def arrays(ob):
    """Вершины с раздельными нормалями и развёрткой, оси three.js: x вправо, y вверх, перед на +Z."""
    me = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    me.calc_loop_triangles()
    n = len(me.loops)
    P = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get('co', P); P = P.reshape(-1, 3)
    vi = np.empty(n, np.int32); me.loops.foreach_get('vertex_index', vi)
    N = np.empty(n * 3, np.float32); me.corner_normals.foreach_get('vector', N); N = N.reshape(-1, 3)
    uv = np.zeros(n * 2, np.float32)
    if me.uv_layers.get('atlas'):
        me.uv_layers['atlas'].data.foreach_get('uv', uv)
    uv = uv.reshape(-1, 2)
    T = np.empty(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get('loops', T)
    A = np.concatenate([P[vi], np.round(N, 3), np.round(uv, 5)], 1)
    U, inv = np.unique(A, axis=0, return_inverse=True)
    I = inv.ravel()[T].reshape(-1, 3)
    I = I[(I[:, 0] != I[:, 1]) & (I[:, 1] != I[:, 2]) & (I[:, 0] != I[:, 2])]
    sw = lambda a: np.stack([a[:, 0], a[:, 2], -a[:, 1]], 1)
    uvw = U[:, 6:8].copy(); uvw[:, 1] = 1 - uvw[:, 1]
    return dict(pos=sw(U[:, :3]), nrm=sw(U[:, 3:6]), uv=uvw, idx=I.astype(np.uint32))


def run(name):
    uid, length, turn, glassm, drop, tris, S = CARS[name]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.use_denoising = False
    sc.render.threads_mode = 'FIXED'; sc.render.threads = int(os.environ.get('THREADS', 4))
    bpy.ops.import_scene.gltf(filepath=f'{SRC}/{uid}.glb')
    bpy.context.view_layer.update()
    ms = [o for o in sc.objects if o.type == 'MESH']
    for o in ms:
        o.data = o.data.copy(); o.data.transform(o.matrix_world); o.parent = None; o.matrix_world = Matrix()
        if o.matrix_world.determinant() < 0:
            o.data.flip_normals()
    if name in PAINT:
        for m in bpy.data.materials:
            if m.name.split('.')[0] == PAINT[name][0]:
                b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
                b.inputs['Base Color'].default_value = (*PAINT[name][1], 1); b.inputs['Roughness'].default_value = PAINT[name][2]; b.inputs['Metallic'].default_value = 0
    if name == 'car_2105':
        cut_painted_glass(ms, CARS['car_2107'][0], (0, -24.8, -1.5))
    # Масштаб и ориентация
    P = []
    for o in ms:  # габарит без выброшенных вспомогательных деталей
        sl = [m.name.split('.')[0] if m else '' for m in o.data.materials]
        use = {v for p in o.data.polygons if not sl or sl[p.material_index] not in drop for v in p.vertices}
        P += [o.data.vertices[v].co[:] for v in use]
    P = np.array(P)
    lo, hi = P.min(0), P.max(0)
    d = hi - lo
    ang = (math.pi / 2 if d[0] > d[1] else 0) + math.radians(turn)
    s = length / max(d[0], d[1])
    M = Matrix.Scale(s, 4) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Translation(-Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2])))
    for o in ms:
        o.data.transform(M)
    bpy.ops.object.select_all(action='DESELECT')
    for o in ms:
        o.select_set(True)
    bpy.context.view_layer.objects.active = ms[0]
    # Развёртку исходных текстур сохраняем под общим именем, чтобы объединение её не потеряло
    for o in ms:
        for i, l in enumerate(o.data.uv_layers):
            l.name = f'UVMap{i or ""}'
    if len(ms) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    names = [m.name.split('.')[0] if m else '' for m in ob.data.materials]
    mi = np.empty(len(ob.data.polygons), np.int32); ob.data.polygons.foreach_get('material_index', mi)

    def part(keep):
        c = ob.copy(); c.data = ob.data.copy(); sc.collection.objects.link(c)
        sel = np.isin(mi, [i for i, n in enumerate(names) if keep(n)])
        import bmesh
        b = bmesh.new(); b.from_mesh(c.data); b.faces.ensure_lookup_table()
        bmesh.ops.delete(b, geom=[f for f in b.faces if not sel[f.index]], context='FACES')
        b.to_mesh(c.data); b.free()
        return c
    glass = part(lambda n: n in glassm)
    body = part(lambda n: n not in glassm and n not in drop)
    low = min(v.co.z for v in body.data.vertices)  # колёса точно на нуле
    for o in (body, glass):
        o.data.transform(Matrix.Translation((0, 0, -low)))
    bpy.data.objects.remove(ob)
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True); bpy.context.view_layer.objects.active = body
    for l in body.data.uv_layers:
        l.active_render = l.name == 'UVMap'
    at = body.data.uv_layers.new(name='atlas'); body.data.uv_layers.active = at
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(58), island_margin=.0018, area_weight=.2)
    bpy.ops.object.mode_set(mode='OBJECT')
    # Узлы текстур без явной развёртки берут активную — закрепляем исходную
    mats = []
    for i, m in enumerate(body.data.materials):
        if not m or not m.use_nodes:
            m = bpy.data.materials.new('x'); m.use_nodes = True; body.data.materials[i] = m
        if m in mats:
            continue
        mats.append(m)
        t = m.node_tree
        for n in [n for n in t.nodes if n.type == 'TEX_IMAGE' and not n.inputs[0].is_linked]:
            u = t.nodes.new('ShaderNodeUVMap'); u.uv_map = 'UVMap'; t.links.new(u.outputs[0], n.inputs[0])
        for n in t.nodes:
            if n.type == 'NORMAL_MAP' and not n.uv_map:
                n.uv_map = 'UVMap'
    sc.render.bake.use_pass_direct = sc.render.bake.use_pass_indirect = False
    col = bake(body, 'EMIT', S, mats, 'Base Color')
    rough = bake(body, 'EMIT', S // 2, mats, 'Roughness')[..., 0]
    metal = bake(body, 'EMIT', S, mats, 'Metallic')[..., 0]
    nrm = bake(body, 'NORMAL', S // 2, mats)
    bpy.ops.mesh.primitive_plane_add(size=30); bpy.context.object.name = 'floor'  # земля затеняет днище
    bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); bpy.context.view_layer.objects.active = body
    w = bpy.data.worlds.new('w'); sc.world = w; w.light_settings.distance = .9
    glass.hide_render = True
    ao = bake(body, 'AO', S // 2, mats, samples=24)[..., 0]
    if name in REPAINT:
        col = repaint(col, *REPAINT[name])
    if name == 'car_2105':  # остатки голубой краски по краям стёкол — резиновый уплотнитель
        g = (col[..., 2] > col[..., 0] * 2.2) & (col[..., 2] > col[..., 1] * 1.12)
        col[g] = (.012, .015, .016); metal[g] = 0; rough[cv(g)] = .55
    # Глушитель и днище ниже порогов — не краска, а грязный металл.
    low = np.zeros((S, S), bool)
    at = body.data.uv_layers['atlas'].data
    for p in body.data.polygons:
        if max(body.data.vertices[v].co.z for v in p.vertices) < .34:
            q = np.array([at[i].uv[:] for i in p.loop_indices]) * [S, -S] + [0, S]
            a, b = np.maximum(np.floor(q.min(0)).astype(int) - 2, 0), np.minimum(np.ceil(q.max(0)).astype(int) + 3, S)
            if (b > a).all():
                low[a[1]:b[1], a[0]:b[0]] = True
    mx = col.max(2)
    paint = np.clip(((mx - col.min(2)) / np.maximum(mx, 1e-4) - .35) / .25, 0, 1) * low
    col = col * (1 - paint[..., None]) + np.array([.055, .048, .040], np.float32) * paint[..., None]
    srgb = np.where(col <= .0031308, col * 12.92, 1.055 * np.maximum(col, 0) ** (1 / 2.4) - .055)
    save_png(f'{PNG}/s_{name}_c.png', np.dstack([srgb, metal]))
    save_png(f'{PNG}/s_{name}_n.png', np.dstack([nrm[..., 0], nrm[..., 1], rough, ao]))
    # Уровни детализации
    out = {}
    count = lambda o: sum(len(p.vertices) - 2 for p in o.data.polygons)
    nb, ng = count(body), count(glass)
    for k, want in enumerate(tris):
        for tag, o in (('body', body), ('glass', glass)):
            if not len(o.data.polygons):
                continue
            c = o.copy(); c.data = o.data.copy(); sc.collection.objects.link(c)
            r = min(1, want / max(1, nb + ng))
            if tag == 'glass':
                r = min(1, max(r, 120 / ng))
            if r < .999:
                m = c.modifiers.new('d', 'DECIMATE'); m.ratio = r
            bpy.context.view_layer.update()
            for q, a in arrays(c).items():
                out[f'{k}_{tag}_{q}'] = a
            bpy.data.objects.remove(c)
    np.savez_compressed(f'{NPZ}/{name}.npz', **out)
    size = out['0_body_pos'].max(0) - out['0_body_pos'].min(0)
    print('МАШИНА', name, 'габарит', size.round(2), 'треугольники', [sum(len(out[f'{k}_{t}_idx']) for t in ('body', 'glass') if f'{k}_{t}_idx' in out) for k in range(3)], 'материалы', len(mats), 'металл', round(float(metal.mean()), 2), 'шерох.', round(float(rough.mean()), 2), flush=True)


os.makedirs(NPZ, exist_ok=True)
for n in sys.argv[4:] or CARS:
    run(n)
