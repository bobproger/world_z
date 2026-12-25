"""Лук, арбалет, стрела и болт для рук героя и лучников.

Лук и арбалет — модели автора makivic (CC BY 4.0): «Medieval Bow (Game Model)» и «Medieval Crossbow (Game Model)».
Тетива из моделей вынимается: в игре её натягивают пальцы, поэтому она строится там. Стрела и болт сделаны здесь.
Оси на выходе (Unity): +Z — куда летит стрела, +Y — вверх. Начало лука — середина рукояти, арбалета — орех спуска.

  python -I build_archery.py <лук.glb> <арбалет.glb> <папка Equipment>
"""
import sys, math, os
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector

BOW, CROSS, OUT = sys.argv[-3:]


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def pixels(image):
    a = np.empty(image.size[0] * image.size[1] * 4, np.float32)
    image.pixels.foreach_get(a)
    return a.reshape(image.size[1], image.size[0], 4).copy()


def load(path):
    """Сетка в мировых координатах и три карты: цвет, металл/шероховатость, рельеф."""
    reset()
    bpy.ops.import_scene.gltf(filepath=path)
    o = max((x for x in bpy.data.objects if x.type == 'MESH'), key=lambda x: len(x.data.polygons))
    m = o.matrix_world.copy()
    mat = o.material_slots[0].material
    bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')

    def source(name):
        link = bsdf.inputs[name].links
        n = link[0].from_node if link else None
        while n is not None and n.type != 'TEX_IMAGE':
            ins = [i for i in n.inputs if i.links]
            n = ins[-1].links[0].from_node if ins else None
        return n.image if n else None
    base, rough, normal = source('Base Color'), source('Roughness'), source('Normal')
    maps = (pixels(base), pixels(rough), pixels(normal))
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.transform(m)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    return bm, maps


def parts(bm):
    left, out = set(bm.verts), []
    while left:
        seed = left.pop()
        group, stack = {seed}, [seed]
        while stack:
            for e in stack.pop().link_edges:
                for v in e.verts:
                    if v not in group:
                        group.add(v)
                        stack.append(v)
        left -= group
        out.append(group)
    return out


def box(group):
    a = np.array([v.co[:] for v in group])
    return a.min(0), a.max(0)


def export(name, bm, shift=(0.0, 1.0), lods=(1.0,)):
    """shift — какая часть атласа по U досталась вещи: начало и доля."""
    for i, share in enumerate(lods):
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        # Сборка разворачивает неживые модели так, что +Z игры — это +Y Blender (на карте это север). Всё выше считано полётом в −Y.
        mesh.transform(Matrix.Rotation(math.pi, 4, 'Z'))
        o = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(o)
        for uv in mesh.uv_layers[0].data:
            uv.uv = (uv.uv[0] % 1.0 * shift[1] + shift[0], uv.uv[1] % 1.0) if shift[1] < 1 else uv.uv
        for layer in list(mesh.uv_layers)[1:]:
            mesh.uv_layers.remove(layer)
        mesh.materials.clear()
        mesh.polygons.foreach_set('use_smooth', [True] * len(mesh.polygons))
        bpy.ops.object.select_all(action='DESELECT')
        o.select_set(True)
        bpy.context.view_layer.objects.active = o
        if share < 1:
            d = o.modifiers.new('d', 'DECIMATE')
            d.ratio = share
        s = o.modifiers.new('t', 'TRIANGULATE')
        e = o.modifiers.new('e', 'EDGE_SPLIT')
        e.split_angle = math.radians(42)
        path = os.path.join(OUT, name + ('' if i == 0 else f'_LOD{i}') + '.fbx')
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True,
                                 use_mesh_modifiers=True, bake_anim=False, add_leaf_bones=False, mesh_smooth_type='OFF')
        print('ВЕЩЬ', os.path.basename(path), 'треугольников', sum(len(p.vertices) - 2 for p in o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data.polygons))
        bpy.data.objects.remove(o)


def turned(bm, matrix):
    bm.transform(matrix)
    bm.normal_update()


# ------------------------------------------------------------------ лук
bm, bowMaps = load(BOW)
for g in parts(bm):
    lo, hi = box(g)
    if hi[0] - lo[0] < 0.05 and hi[2] - lo[2] > 1.7:
        string = (lo + hi) / 2, lo[2], hi[2]
        bmesh.ops.delete(bm, geom=list(g), context='VERTS')
grip = np.array([v.co[:] for v in bm.verts if abs(v.co.z) < 0.05])
gx = (grip[:, 0].min() + grip[:, 0].max()) / 2
K = 0.78
# Исходно тетива с +X, длина по Z. Ставим: полёт стрелы — −Y (это +Z в Unity), верх — +Z.
to = Matrix.Scale(K, 4) @ Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Translation((-gx, -(grip[:, 1].min() + grip[:, 1].max()) / 2, 0))
turned(bm, to)
nock = to @ Vector((string[0][0], string[0][1], string[2]))
print('ЛУК тетива за рукоятью', round(nock.y, 4), 'концы ±', round(nock.z, 4), 'рукоять толщиной', round((grip[:, 0].max() - grip[:, 0].min()) * K, 4), 'длина', round(2 * K, 3))
export('War_Bow', bm, (0.0, 0.5), (1.0, 0.3))

# ------------------------------------------------------------------ арбалет
bm, crossMaps = load(CROSS)
groups = [(g, *box(g)) for g in parts(bm)]
for g, lo, hi in groups:
    if hi[0] - lo[0] > 1.5 and hi[1] - lo[1] < 0.15:
        cord = lo, hi
        bmesh.ops.delete(bm, geom=list(g), context='VERTS')
nut = next((lo + hi) / 2 for g, lo, hi in groups if g and len(g) and hi[2] > 0.12 and hi[1] - lo[1] < 0.06 and hi[0] - lo[0] < 0.08 and hi[2] - lo[2] > 0.03)
C = 0.42
to = Matrix.Scale(C, 4) @ Matrix.Rotation(math.radians(180), 4, 'Z') @ Matrix.Translation((0, -nut[1], -0.112))
turned(bm, to)
p = lambda x, y, z: tuple(round(c, 4) for c in (to @ Vector((x, y, z)))[:])
print('АРБАЛЕТ орех', nut, 'концы дуги', p(cord[1][0] - 0.02, 0.44, 0.05), 'тетива в покое', p(0, cord[0][1], 0.112), 'приклад', p(0, -1.0, 0.04), 'спуск', p(0, -0.35, -0.06), 'цевьё', p(0, 0.27, -0.05))
export('War_Crossbow', bm, (0.5, 0.5), (1.0, 0.3))


# ------------------------------------------------------------------ стрела и болт
def shaft(name, length, radius, head, vane, high, vanes):
    """Полоса картинки: 0–0.5 дерево, 0.5–0.75 железо, 0.75–1 перо; нижняя узкая строка — тетива и обмотка."""
    b = bmesh.new()
    uv = b.loops.layers.uv.new('UV')
    sides = 7

    def ring(y, r, w=None):
        return [b.verts.new((math.cos(a) * r * (w or 1), y, math.sin(a) * r)) for a in (math.tau * i / sides for i in range(sides))]

    def tube(a, c, u0, u1, v0, v1):
        for i in range(sides):
            j = (i + 1) % sides
            f = b.faces.new((a[i], a[j], c[j], c[i]))
            for l, (x, y) in zip(f.loops, ((i, v0), (i + 1, v0), (i + 1, v1), (i, v1))):
                l[uv].uv = (u0 + (u1 - u0) * x / sides, y)
    # Стрела смотрит в −Y; начало координат — пятка, за неё берёт тетива.
    tail = ring(0.0, radius * 1.15)
    a = ring(-0.03, radius)
    tube(tail, a, 0.02, 0.48, 0.02, 0.05)
    front = ring(-(length - head), radius)
    tube(a, front, 0.02, 0.48, 0.05, 0.98)
    f = b.faces.new(tail[::-1])
    for l in f.loops:
        l[uv].uv = (0.1, 0.03)
    # Наконечник: втулка, плечи и гранёное остриё.
    y = -(length - head)
    sleeve, neck = ring(y, radius * 1.35), ring(y - head * 0.35, radius * 0.95)
    tube(sleeve, neck, 0.52, 0.73, 0.05, 0.35)
    blade = [b.verts.new(c) for c in ((radius * 3.3, y - head * 0.42, 0), (0, y - head * 0.5, radius * 1.1), (-radius * 3.3, y - head * 0.42, 0), (0, y - head * 0.5, -radius * 1.1))]
    tip, root = b.verts.new((0, y - head, 0)), b.verts.new((0, y - head * 0.3, 0))
    for i in range(4):
        for tri, vv in (((blade[i], blade[(i + 1) % 4], tip), ((0.53, 0.5), (0.72, 0.5), (0.62, 0.95))), ((blade[(i + 1) % 4], blade[i], root), ((0.72, 0.5), (0.53, 0.5), (0.62, 0.3)))):
            f = b.faces.new(tri)
            for l, c in zip(f.loops, vv):
                l[uv].uv = c
    # Перья: скошены к наконечнику, с двух сторон.
    for k in range(vanes):
        ang = math.tau * k / vanes + (math.pi / 2 if vanes == 3 else 0)
        d = Vector((math.cos(ang), 0, math.sin(ang)))
        start, end = -0.035, -0.035 - vane
        shape = ((start, 0.9), (start - 0.004, high), (start - vane * 0.35, high * 0.92), (end, radius))
        low = [b.verts.new(d * radius * 0.8 + Vector((0, s, 0))) for s, _ in shape]
        top = [b.verts.new(d * (radius + (h if i in (1, 2) else 0.0005)) + Vector((0, s, 0))) for i, (s, h) in enumerate(shape)]
        for i in range(3):
            q = [low[i], low[i + 1], top[i + 1], top[i]]
            us = [(0.77 + 0.21 * abs(shape[j][0] - start) / vane, 0.05) for j in (i, i + 1)] + [(0.77 + 0.21 * abs(shape[j][0] - start) / vane, 0.95 if j in (1, 2) else 0.08) for j in (i + 1, i)]
            f = b.faces.new(q)
            for l, c in zip(f.loops, us):
                l[uv].uv = c
            copy = [b.verts.new(v.co) for v in q[::-1]]
            f = b.faces.new(copy)
            for l, c in zip(f.loops, us[::-1]):
                l[uv].uv = c
    b.normal_update()
    export(name, b)


reset()
shaft('War_Arrow', 0.78, 0.0046, 0.055, 0.13, 0.02, 3)
shaft('War_Bolt', 0.34, 0.0062, 0.05, 0.085, 0.015, 2)


# ------------------------------------------------------------------ картинки
def save(name, a, data=False):
    h, w = a.shape[:2]
    im = bpy.data.images.new(name, w, h, alpha=True)
    if data:
        im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(a.astype(np.float32).ravel())
    im.filepath_raw = os.path.join(OUT, name + '.png')
    im.file_format = 'PNG'
    im.save()


base = np.concatenate([bowMaps[0], crossMaps[0]], 1)
base[..., 3] = 1
save('War_Archery', base)
rough = np.concatenate([bowMaps[1], crossMaps[1]], 1)
mask = np.zeros_like(rough)
mask[..., 0] = mask[..., 1] = mask[..., 2] = rough[..., 2]
mask[..., 3] = np.clip(1 - rough[..., 1], 0, 1) * 0.85
save('War_Archery_MetallicSmoothness', mask, True)

rng = np.random.default_rng(7)
H, W = 256, 256
y, x = np.mgrid[0:H, 0:W] / 256.0
im = np.zeros((H, W, 4), np.float32)
im[..., 3] = 1
grain = np.repeat(np.cumsum(rng.normal(0, 1, (1, W)), 1), H, 0)
grain = (grain - grain.mean()) / (abs(grain).max() + 1e-6)
noise = rng.normal(0, 1, (H, W))
wood = np.array([0.46, 0.33, 0.19]) * (1 + 0.22 * grain[..., None] + 0.035 * noise[..., None] + 0.05 * np.sin(y * 40 + grain * 5)[..., None])
iron = np.array([0.30, 0.30, 0.31]) * (1 + 0.10 * noise[..., None] + 0.25 * np.clip(np.sin(x * 210 + y * 60), 0, 1)[..., None] ** 6)
iron = iron * (1 - 0.35 * (rng.random((H, W)) > 0.965)[..., None])
u = (x - 0.75) / 0.25
barbs = np.sin((u * 60 + y * 34) * math.pi)
feather = np.array([0.50, 0.46, 0.40]) * (1 + 0.10 * barbs[..., None] + 0.04 * noise[..., None])
feather = np.where((np.sin(u * 17 + y * 3) > 0.45)[..., None], feather * 0.55, feather)
feather = np.where((y < 0.10)[..., None], np.array([0.62, 0.56, 0.44]) * (1 + 0.04 * noise[..., None]), feather)
im[..., :3] = np.where((x < 0.5)[..., None], wood, np.where((x < 0.75)[..., None], iron, feather))
# Обмотка нитью у оперения и под наконечником.
wrap = (x < 0.5) & (((y > 0.05) & (y < 0.075)) | ((y > 0.225) & (y < 0.25)) | (y > 0.955))
im[..., :3] = np.where(wrap[..., None], np.array([0.27, 0.19, 0.12]) * (0.8 + 0.4 * (np.sin(y * 1400)[..., None] > 0)), im[..., :3])
im[:4, :, :3] = np.array([0.30, 0.24, 0.17])
save('War_Arrow', np.clip(im, 0, 1))
