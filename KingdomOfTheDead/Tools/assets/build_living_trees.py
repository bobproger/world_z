"""Живой лес: шесть пород карты из двух деревьев GPT (ветка dot/models-v2, коммит 2f4cba3, папка Models_New/Nature).

Кора и листва складываются в одну картинку, поэтому дерево рисуется одним материалом. Высота, место реза и имена узлов — как у прежних пород:
правила рубки и столкновений не меняются. Ближняя детализация — LOD1 исходника, средняя — LOD2, дальняя собирается здесь.
Запуск: python build_living_trees.py <папка Models_New/Nature>. Исходники Veyrholm не трогаются.
"""
import json, math, os, sys
import bpy, bmesh, numpy as np
from PIL import Image, ImageFilter
from mathutils import Vector

SRC = sys.argv[-1].rstrip("/") + "/"
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom")) + "/"
FBX, ART = ROOT + "Realms/FBX/", ROOT + "Realms/Textures/"
CUT = 0.48
# порода: исходник, ширина, высота, рез, кора
KINDS = {
    "Birch": ("Birch", 1.0, 13.0, 0.48, "Birch"), "MountainPine": ("MountainPine", 1.0, 18.0, 0.48, "Pine"),
    "ElderOak": ("Birch", 1.42, 14.0, 0.54, "Pine"), "StreamAlder": ("Birch", 1.0, 13.2, 0.38, "Birch"),
    "HighlandFir": ("MountainPine", 1.08, 16.2, 0.48, "Pine"), "YoungFir": ("MountainPine", 0.6, 7.5, 0.34, "Pine"),
}
CELL = {"Birch_Wood": (0, .5), "Pine_Wood": (.5, .5), "Birch_Leaves": (0, 0), "Pine_Leaves": (.5, 0)}


def atlas():
    out, n, pad = Image.new("RGBA", (2048, 2048)), 1024, 10
    for name, file, gain in (("Birch_Wood", "Birch_Wood.jpg", 1), ("Pine_Wood", "MountainPine_Wood.jpg", 1), ("Birch_Leaves", "Birch_Leaves.png", 1.05), ("Pine_Leaves", "Pine_Needles.png", 1.15)):
        im = Image.open(SRC + file).convert("RGBA").resize((n - 2 * pad,) * 2, Image.LANCZOS)
        a = np.pad(np.asarray(im).astype(float), ((pad, pad), (pad, pad), (0, 0)), "edge")
        a[..., :3] = np.clip(a[..., :3] * gain, 0, 255)
        if "Leaves" in name:
            # Прозрачным точкам — цвет соседней листвы, иначе издали по краю листьев пойдёт тёмная кайма.
            a[:pad, :, 3] = a[-pad:, :, 3] = a[:, :pad, 3] = a[:, -pad:, 3] = 0
            w = (a[..., 3] > 100)[..., None].astype(float)
            fill = a[..., :3][w[..., 0] > 0].mean(0)
            rgb, have = a[..., :3] * w, w
            for r in (3, 8, 24, 80):
                blur = lambda x: np.stack([np.asarray(Image.fromarray(x[..., i].clip(0, 255).astype("uint8")).filter(ImageFilter.BoxBlur(r))) for i in range(x.shape[2])], -1)
                near, seen = blur(a[..., :3] * w), blur(w * 255) / 255
                put = (have < .5) & (seen > .02)
                rgb = np.where(put, near / np.maximum(seen, 1e-4), rgb); have = np.where(put, 1, have)
            a[..., :3] = np.where(have > .5, rgb, fill)
        else:
            a[..., 3] = 255
        if "Leaves" in name:
            # Листва на солнце не светится, как фонарь: приглушаем зелень до живой, хвоя и без того тёмная.
            keep, dim = (.78, .80) if name == "Birch_Leaves" else (.90, .93)
            grey = a[..., :3] @ (.3, .59, .11)
            a[..., :3] = (grey[..., None] + (a[..., :3] - grey[..., None]) * keep) * dim
        x, y = CELL[name]
        out.paste(Image.fromarray(a.clip(0, 255).astype("uint8")), (int(x * 2048), int((.5 - y) * 2048)))
    out.save(ART + "Forest_Atlas.png", optimize=True)


def faces(o, leaf):
    names = [m.name for m in o.data.materials]
    return [p.index for p in o.data.polygons if ("Leaves" in names[p.material_index]) == leaf]


def only(o, leaf):
    c = o.copy(); c.data = o.data.copy(); bpy.context.scene.collection.objects.link(c)
    keep = set(faces(o, leaf)); bm = bmesh.new(); bm.from_mesh(c.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context="FACES")
    bm.to_mesh(c.data); bm.free()
    return c


def tips(o):
    """Концы веток исходника: середины его карточек листвы."""
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); seen, out = set(), []
    for v in bm.verts:
        if v in seen: continue
        part, todo = [], [v]
        while todo:
            q = todo.pop()
            if q in seen: continue
            seen.add(q); part.append(q.co.copy()); todo += [e.other_vert(q) for e in q.link_edges]
        out.append(sum(part, Vector()) / len(part))
    bm.free()
    return np.array(out)


# порода: пышных шапок, их радиус, веток по детализациям, размер ветки; у елей — радиус кроны и низ лап
CROWN = {"Birch": (10, 1.6, (230, 92, 38), 1.65), "StreamAlder": (10, 1.7, (230, 92, 38), 1.7), "ElderOak": (12, 2.2, (270, 105, 44), 2.15), "MountainPine": (10, 1.75, (230, 92, 40), 2.1),
         "HighlandFir": (3.3, 0.13, (190, 84, 36), 0), "YoungFir": (1.9, 0.10, (120, 56, 28), 0)}


def crown(o, kind, lod, cut, height, cell):
    """Крона из множества мелких веток: спереди пышно, по краю рвано, снизу видно небо."""
    rnd = np.random.default_rng(sum(map(ord, kind))); a, b, counts, size = CROWN[kind]; n = counts[lod]; quads = []
    grow = (1, 1.45, 2.05)[lod]
    def card(root, along, out, long, wide, shade):
        along = along / np.linalg.norm(along); side = np.cross(along, out); side /= max(np.linalg.norm(side), 1e-3)
        quads.append(([root - side * wide / 2, root + side * wide / 2, root + side * wide / 2 + along * long, root - side * wide / 2 + along * long], shade))
    if size:
        p = tips(o); pick = [int(p[:, 2].argmax())]
        while len(pick) < a: pick.append(int(np.min([np.linalg.norm((p - p[i]) * (1, 1, .8), axis=1) for i in pick], axis=0).argmax()))
        hubs = p[pick]; middle = hubs.mean(0)
        hubs = middle + (hubs - middle) * (.8, .8, .86); order = rnd.permutation(n) % a
        for i in range(n):
            hub = hubs[order[i]]; d = rnd.normal(size=3); d /= np.linalg.norm(d); d[2] = d[2] * .8 + .1
            at = hub + d * b * rnd.uniform(.55, 1.05) * (1, 1, .8); face = d + rnd.normal(size=3) * .45; face /= np.linalg.norm(face)
            up = np.array([rnd.normal() * .7, rnd.normal() * .7, 1.0]); up -= face * up.dot(face); up /= np.linalg.norm(up)
            s = size * grow * rnd.uniform(.8, 1.15); far = at - middle
            card(at - up * s / 2, up, face, s, s, d * .55 + far / max(np.linalg.norm(far), .1) * .6 + (0, 0, .35))
    else:
        top = height - cut
        for i in range(n):
            t = (i + rnd.random()) / n; t = t ** 1.25; z = top * (b + (.97 - b) * t); r = a * (1 - t) ** .8 * rnd.uniform(.8, 1.1) + .35; w = i * 2.39996 + rnd.normal() * .2
            out = np.array([math.cos(w), math.sin(w), 0.0]); along = out + (0, 0, .35 * t - rnd.uniform(.12, .38)); roll = rnd.choice([-1, 1]) * rnd.uniform(.35, .95)
            across = np.array([-out[1], out[0], 0.0]); face = np.array([0, 0, 1.0]) * math.cos(roll) + across * math.sin(roll)
            card(np.array([0, 0, z]), along, face, r * 1.06, r * .72 * (1, 1.45, 1.9)[lod] + .25, out * .8 + (0, 0, .5))
        for w in (0, math.pi / 2): card(np.array([0, 0, top * .86]), np.array([0, 0, 1.0]), np.array([math.cos(w), math.sin(w), 0]), top * .145, top * .1, np.array([math.cos(w), math.sin(w), .6]))
    me = bpy.data.meshes.new("crown"); me.from_pydata([tuple(v) for q, _ in quads for v in q], [], [tuple(range(i * 4, i * 4 + 4)) for i in range(len(quads))])
    uv = me.uv_layers.new(name=o.data.uv_layers[0].name).data
    for i in range(len(quads)):
        x, y = rnd.integers(2) * .5, rnd.integers(2) * .5; flip = rnd.random() < .5
        for k, (u, v) in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))): uv[i * 4 + k].uv = (cell[0] + .5 * (x + .02 + .46 * (1 - u if flip else u)), cell[1] + .5 * (y + .02 + .46 * v))
    me.normals_split_custom_set_from_vertices([Vector(s).normalized() for _, s in quads for _ in range(4)])
    c = bpy.data.objects.new("crown", me); bpy.context.scene.collection.objects.link(c)
    return c


def fewer(o, target):
    have = sum(len(p.vertices) - 2 for p in o.data.polygons)
    if have <= target: return
    m = o.modifiers.new("d", "DECIMATE"); m.ratio = target / have
    bpy.context.view_layer.objects.active = o; bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.ops.object.modifier_apply(modifier="d")


def piece(o, kind, name, lod, far, part):
    source, wide, height, cut, bark = KINDS[kind]
    tall = (height - cut) / ({"Birch": 13.0, "MountainPine": 18.0}[source] - CUT) if part == "Fell" else cut / CUT
    made, fir = [], not CROWN[kind][3]
    for leaf in (False, True):
        if not faces(o, leaf): continue
        c = only(o, leaf); cell = CELL[("Pine" if source == "MountainPine" else "Birch") + "_Leaves" if leaf else bark + "_Wood"]
        world = o.matrix_world.to_3x3()
        for v in c.data.vertices:
            p = world @ v.co; r = math.hypot(p.x, p.y); s = wide
            # У ели боковые сучья прячутся под лапы, ствол остаётся прежней толщины.
            if fir and r * wide > .5: s = (.5 + (r * wide - .5) * .4) / r
            v.co = (p.x * s, p.y * s, p.z * tall)
        c.matrix_world.identity(); c.data.update()
        if leaf: c = crown(c, kind, lod, cut, height, cell)
        else:
            if far:
                # Издали виден один ствол: сучья прячет крона, а прореженные они торчали бы клиньями.
                bm = bmesh.new(); bm.from_mesh(c.data); bmesh.ops.delete(bm, geom=[f for f in bm.faces if max(math.hypot(q.co.x - .0, q.co.y) for q in f.verts) > (.95 if part == "Fell" else 9)], context="FACES"); bm.to_mesh(c.data); bm.free()
                fewer(c, 64 if part == "Fell" else 26)
            for l in c.data.uv_layers[0].data: l.uv = (cell[0] + .5 * (.01 + .98 * l.uv[0]), cell[1] + .5 * (.01 + .98 * l.uv[1]))
        made.append(c)
    bpy.ops.object.select_all(action="DESELECT")
    for c in made: c.select_set(True)
    bpy.context.view_layer.objects.active = made[0]
    if len(made) > 1: bpy.ops.object.join()
    c = made[0]; c.data.materials.clear(); c.name = c.data.name = f"{name}_LOD{lod}_{part}"
    c.parent = None; c.matrix_world.identity(); c.location = (0, 0, cut if part == "Fell" else 0)
    return c


def build(kind):
    counts = []
    for lod, from_lod in enumerate((1, 2, 2)):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=f"{SRC}{KINDS[kind][0]}_LOD{from_lod}.fbx")
        source = {p: next(o for o in bpy.context.scene.objects if o.type == "MESH" and o.name.endswith(p)) for p in ("Fell", "Stump")}
        made = [piece(o, kind, kind, lod, lod == 2, p) for p, o in source.items()]
        bpy.ops.object.select_all(action="DESELECT")
        for o in made: o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=f"{FBX}{kind}_LOD{lod}.fbx", use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="OFF", bake_anim=False, use_triangles=True)
        counts.append(sum(len(p.vertices) - 2 for o in made for p in o.data.polygons))
        top = max((o.location.z + v.co.z) for o in made for v in o.data.vertices); low = min((o.location.z + v.co.z) for o in made for v in o.data.vertices)
    print("##", kind, counts, f"высота {low:.2f}…{top:.2f}")
    return counts


def grass():
    """Трава кустиком, а не одним пучком: травинки настоящие, краски из палитры карты."""
    for name, blades, spread, tall in (("Grass_01", 46, 1.0, .34), ("Grass_02", 54, 1.15, .42), ("Grass_03", 60, 1.25, .52)):
        bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=ROOT + f"../Veyrholm/Nature/FBX/{name}.fbx")
        old = next(o for o in bpy.context.scene.objects if o.type == "MESH"); paint = sorted({tuple(round(c, 4) for c in l.uv) for l in old.data.uv_layers[0].data})
        rnd = np.random.default_rng(blades); v, n, uv = [], [], []
        for i in range(blades):
            w, r = rnd.random() * math.tau, spread * math.sqrt(rnd.random()); x, y = r * math.cos(w), r * math.sin(w); h = tall * rnd.uniform(.55, 1.15) * (1.1 - .4 * r / spread)
            f = rnd.random() * math.tau; dx, dy = math.cos(f) * .021, math.sin(f) * .021; lean = h * rnd.uniform(.1, .5); g = rnd.random() * math.tau
            v += [(x - dx, y - dy, -.12), (x + dx, y + dy, -.12), (x + lean * math.cos(g), y + lean * math.sin(g), h)]
            q = Vector((math.cos(g) * .25, math.sin(g) * .25, 1)).normalized(); n += [q] * 3; uv += [paint[rnd.integers(len(paint))]] * 3
        me = bpy.data.meshes.new(name); me.from_pydata(v, [], [(i, i + 1, i + 2) for i in range(0, len(v), 3)])
        for l, q in zip(me.uv_layers.new(name="UVMap").data, uv): l.uv = q
        me.normals_split_custom_set_from_vertices(n); o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
        bpy.ops.object.select_all(action="DESELECT"); o.select_set(True)
        bpy.ops.export_scene.fbx(filepath=f"{FBX}{name}.fbx", use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="OFF", bake_anim=False, use_triangles=True)
        yield name, blades


atlas()
path = ROOT + "Map/Asset_Catalog.json"
text = open(path, encoding="utf-8").read(); data = json.loads(text)
trees = {a["name"]: a for a in (data if isinstance(data, list) else next(v for v in data.values() if isinstance(v, list) and v and "kind" in v[0])) if a["kind"] == "tree"}
for kind in KINDS:
    trees[kind]["triangles"] = build(kind)
    trees[kind]["fbx"] = [f"Assets/Kingdom/Realms/FBX/{kind}_LOD{i}.fbx" for i in range(3)]
    trees[kind]["texture"] = "Assets/Kingdom/Realms/Textures/Forest_Atlas.png"
for name, blades in grass(): next(a for a in data if a['name'] == name).update(triangles=[blades], fbx=[f"Assets/Kingdom/Realms/FBX/{name}.fbx"])
indent = 1
open(path, "w", encoding="utf-8").write(json.dumps(data, ensure_ascii=False, indent=indent) + ("\n" if text.endswith("\n") else ""))
