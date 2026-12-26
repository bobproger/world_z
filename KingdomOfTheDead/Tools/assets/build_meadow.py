"""Луг вокруг героя: лоскуты 2 м из пучков травы, клевера и цветов, для леса — папоротнички, черника и сухая трава.
Картинка нарисована здесь же, травинка за травинкой; тон корня равен тону земли, поэтому лоскут не видно на лугу.
python build_meadow.py   (bpy, numpy, Pillow)"""
import bpy, json, math, os, sys
import numpy as np
from mathutils import Vector
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom")) + "/Realms/"
K, W, H = 3, 256, 256


def blade(d, x, long, lean, wide, root, tip, rng):
    """Травинка: сужается к концу и клонится, цвет светлеет от корня."""
    n = 9; left, right = [], []
    for i in range(n + 1):
        t = i / n; px = x + lean * long * t * t; py = H - 2 - long * (t - .12 * abs(lean) * t * t); w = wide * (1 - t ** 1.7) * .5 + .25
        left.append((px - w, py)); right.append((px + w, py))
    for i in range(n):
        t = i / n; c = tuple(int(np.clip(a + (b - a) * t ** .8, 0, 255)) for a, b in zip(root, tip))
        half = tuple(int(v * .84) for v in c); m0, m1 = ((left[i][0] + right[i][0]) / 2, left[i][1]), ((left[i + 1][0] + right[i + 1][0]) / 2, left[i + 1][1])
        s = lambda *q: [(a * K, b * K) for a, b in q]
        d.polygon(s(left[i], m0, m1, left[i + 1]), fill=c + (255,)); d.polygon(s(m0, right[i], right[i + 1], m1), fill=half + (255,))


def grass(kind, seed):
    rng = np.random.default_rng(seed); im = Image.new("RGBA", (W * K, H * K), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    root, dry = np.array([78, 96, 48]), kind == "dry"
    n = {"thick": 62, "tall": 46, "flowers": 48, "dry": 40}[kind]
    order = sorted(range(n), key=lambda i: rng.random())
    for i in order:
        x = 18 + (W - 36) * (i + rng.random()) / n; edge = 1 - abs(x / W - .5) * 1.1
        long = H * rng.uniform(.42, .9) * (.62 + .5 * edge) * (1.08 if kind == "tall" else .95); lean = rng.normal() * .24 + (x / W - .5) * .5
        tip = np.array([134, 154, 74]) * rng.uniform(.78, 1.12) + rng.normal(size=3) * 5
        if dry or rng.random() < .10: tip = np.array([166, 146, 88]) * rng.uniform(.8, 1.05)
        x = np.clip(x, 8, W - 8); lean = np.clip(lean, -(x - 6) / long, (W - 6 - x) / long)
        blade(d, x, min(long, H - 8), lean, rng.uniform(4.5, 8.5), root * rng.uniform(.85, 1.1) if not dry else np.array([84, 76, 44]), tip, rng)
        if kind == "tall" and rng.random() < .15:
            # Колосок на конце стебля.
            px, py = x + lean * long, H - 2 - long * (1 - .12 * abs(lean))
            for j in range(12):
                q = j / 11; r = 1 + 2.2 * math.sin(math.pi * (.12 + .8 * q)); d.ellipse([(px + rng.normal() * 1.2 - r - lean * 24 * q) * K, (py + q * 30 - 3) * K, (px + r - lean * 24 * q) * K, (py + q * 30 + 3) * K], fill=(158 + 14 * (j % 2), 146 + 10 * (j % 2), 92, 255))
    if kind == "flowers":
        for i in range(8):
            x = rng.uniform(28, W - 28); long = H * rng.uniform(.5, .88); lean = rng.normal() * .1; blade(d, x, long, lean, 3, root, (108, 126, 58), rng)
            px, py = x + lean * long, H - 2 - long * (1 - .12 * abs(lean)); r = rng.uniform(8, 11.5)
            if i % 3 == 0:
                for a in np.arange(0, 2 * math.pi, math.pi / 6): d.ellipse([(px + math.cos(a) * r * .62 - 3.4) * K, (py + math.sin(a) * r * .5 - 3) * K, (px + math.cos(a) * r * .62 + 3.4) * K, (py + math.sin(a) * r * .5 + 3) * K], fill=(226, 224, 210, 255))
                d.ellipse([(px - 3.2) * K, (py - 2.8) * K, (px + 3.2) * K, (py + 2.8) * K], fill=(206, 166, 44, 255))
            else:
                for a in np.arange(0, 2 * math.pi, math.pi / 5): d.ellipse([(px + math.cos(a) * 4 - 3.6) * K, (py + math.sin(a) * 3.4 - 3.2) * K, (px + math.cos(a) * 4 + 3.6) * K, (py + math.sin(a) * 3.4 + 3.2) * K], fill=(214, 176, 46, 255) if i % 3 == 1 else (136, 112, 168, 255))
    return im


def leafy(kind, seed):
    rng = np.random.default_rng(seed); im = Image.new("RGBA", (W * K, H * K), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    if kind == "clover":
        for i in range(46):
            t = i / 46; x = rng.uniform(22, W - 22); y = H - 14 - (1 - t) * H * .56 * (1 - abs(x / W - .5) * .9) - rng.uniform(0, 14); s = rng.uniform(9, 14); c = np.array([84, 112, 44]) * rng.uniform(.8, 1.2) * (.72 + .36 * (1 - t))
            d.line([(x * K, y * K), ((W / 2 + (x - W / 2) * .55) * K, H * K)], fill=(66, 80, 38, 255), width=2 * K)
            for a in (0, 2.09, 4.19):
                a += rng.random(); px, py = x + math.cos(a) * s * .62, y + math.sin(a) * s * .46
                d.ellipse([(px - s * .55) * K, (py - s * .46) * K, (px + s * .55) * K, (py + s * .46) * K], fill=tuple(int(min(255, v * (1 + .14 * math.sin(a)))) for v in c) + (255,))
    elif kind == "berry":
        # Кустик черники: стебли веером, мелкие листья по обе стороны.
        for i in range(13):
            w = (i / 12 - .5) * 1.9 + rng.normal() * .1; long = H * rng.uniform(.55, .9) * (1 - .25 * abs(w)); x0 = W / 2 + (i / 12 - .5) * 46; n = 11
            for j in range(n + 1):
                t = j / n; x, y = x0 + math.sin(w * t * .95) * long * t, H - 2 - long * t * math.cos(w * .55); nx, ny = x0 + math.sin(w * (t + .09) * .95) * long * (t + .09), H - 2 - long * (t + .09) * math.cos(w * .55)
                d.line([(x * K, y * K), (nx * K, ny * K)], fill=(94, 70, 44, 255), width=int(2.4 * K))
                if t < .16: continue
                for e in (-1, 1):
                    a = math.atan2(ny - y, nx - x) + e * rng.uniform(.7, 1.15); s = rng.uniform(11, 17) * (1.1 - .4 * t); tipx, tipy = x + math.cos(a) * s * 1.35, y + math.sin(a) * s * 1.35; px, py = -math.sin(a) * s * .42, math.cos(a) * s * .42; mx, my = x + math.cos(a) * s * .6, y + math.sin(a) * s * .6
                    c = np.array([78, 104, 44]) * rng.uniform(.8, 1.25) if rng.random() > .07 else np.array([142, 74, 40])
                    d.polygon([(q[0] * K, q[1] * K) for q in ((x, y), (mx + px, my + py), (tipx, tipy), (mx - px, my - py))], fill=tuple(int(min(255, v)) for v in c) + (255,))
    else:
        # Молодой папоротник сбоку: вайи дугами.
        for i in range(9):
            w = (i / 8 - .5) * 2.2; long = H * rng.uniform(.74, .92); n = 24
            for j in range(n):
                t = j / n; x = W / 2 + math.sin(w * (.35 + .75 * t)) * long * t * .62; y = H - 2 - long * t * (1 - .42 * abs(w) * t); s = 20 * math.sin(math.pi * min(1, .2 + .8 * t)) ** .8 * (1.05 - .75 * t) + 2
                a0 = math.atan2(-(1 - .8 * abs(w) * t), math.sin(w * (.35 + .75 * t)) * .62 + .3 * w * t)
                c = np.array([80, 112, 42]) * (.78 + .4 * t) * rng.uniform(.9, 1.1)
                for e in (-1, 1):
                    a = a0 + e * 1.15; px, py = x + math.cos(a) * s, y + math.sin(a) * s; ox, oy = math.cos(a0) * 3.4, math.sin(a0) * 3.4
                    d.polygon([((x - ox) * K, (y - oy) * K), (px * K, py * K), ((x + ox) * K, (y + oy) * K)], fill=tuple(int(min(255, v * (1.06 if e > 0 else .9))) for v in c) + (255,))
    return im


CELLS = [grass("thick", 3), grass("tall", 8), grass("flowers", 15), grass("dry", 21), leafy("clover", 5), leafy("berry", 6), leafy("fern", 7), grass("thick", 44)]


def atlas():
    sheet = np.zeros((512, 1024, 4))
    for i, im in enumerate(CELLS):
        a = np.asarray(im.resize((W, H), Image.LANCZOS)).astype(float); solid = a[..., 3:] > 90; w = solid * 1.0; rgb = a[..., :3] * w
        for r in (3, 9, 30, 90):
            soft = lambda z: np.stack([np.asarray(Image.fromarray(z[..., k].clip(0, 255).astype("uint8")).filter(ImageFilter.BoxBlur(r))) for k in range(z.shape[2])], -1).astype(float)
            near, seen = soft(a[..., :3] * solid), soft(solid * 255.) / 255; put = (w < .5) & (seen > .02); rgb = np.where(put, near / np.maximum(seen, 1e-3), rgb); w = np.where(put, 1, w)
        a[..., :3] = np.where(w > .5, rgb, (74, 88, 42)); a[:3, :, 3] = 0; a[:, :3, 3] = 0; a[:, -3:, 3] = 0
        sheet[i // 4 * H:(i // 4 + 1) * H, i % 4 * W:(i % 4 + 1) * W] = a
    Image.fromarray(sheet.clip(0, 255).round().astype("uint8")).save(ROOT + "Textures/Meadow_Tufts.png", optimize=True)


# имя: семя, (клетка, доля, высота, ширина) …, карточек
PATCHES = {"Meadow_Field_A": (1, [(0, .55, .30, .62), (7, .3, .27, .60), (1, .15, .46, .55)], 25), "Meadow_Field_B": (2, [(0, .45, .28, .62), (1, .3, .50, .58), (4, .25, .17, .42)], 25),
           "Meadow_Field_C": (3, [(7, .45, .28, .62), (2, .3, .38, .52), (4, .25, .18, .44)], 24), "Meadow_Wood_A": (4, [(6, .4, .40, .60), (3, .35, .30, .5), (4, .25, .16, .42)], 10), "Meadow_Wood_B": (5, [(5, .5, .32, .5), (3, .3, .26, .5), (0, .2, .2, .45)], 11),
           # Кустики травы самой карты: те же имена и места, только из живых травинок. Они выше лоскутов и видны дальше.
           "Grass_01": (11, [(0, .7, .40, .72), (7, .3, .34, .66)], 6), "Grass_02": (12, [(7, .6, .46, .74), (1, .4, .58, .64)], 7), "Grass_03": (13, [(0, .5, .50, .78), (1, .3, .66, .66), (2, .2, .52, .7)], 8)}


def patch(name):
    seed, kinds, count = PATCHES[name]; wide_patch = .72 if name.startswith('Grass') else 1.05; rng = np.random.default_rng(seed * 101); v, f, n, uv = [], [], [], []
    side = math.ceil(math.sqrt(count)); spots = [(i % side, i // side) for i in range(side * side)]; rng.shuffle(spots)
    share = np.cumsum([k[1] for k in kinds])
    for i in range(count):
        cell, _, tall, wide = kinds[int(np.searchsorted(share, (i + .5) / count))]; x, y = [((s + rng.uniform(.1, .9)) / side * 2 - 1) * wide_patch for s in spots[i]]
        low = 1.
        if not name.startswith("Grass"):
            # Лоскут — пологая кочка без углов: в середине гуще и выше, к краю реже и ниже, поэтому соседние сливаются.
            far = math.sqrt((i + .5) / count); turn = i * 2.39996 + seed; x, y = [1.22 * far * q + rng.normal() * .07 for q in (math.cos(turn), math.sin(turn))]; low = 1.14 - .60 * far * far; wide *= .70
        a = rng.uniform(0, math.pi); tall *= rng.uniform(.82, 1.18) * low; wide *= rng.uniform(.9, 1.15); dx, dy = math.cos(a) * wide / 2, math.sin(a) * wide / 2; back = rng.normal() * .10; k = len(v)
        v += [(x - dx, y - dy, -.03), (x + dx, y + dy, -.03), (x + dx - dy * back * 2, y + dy + dx * back * 2, tall), (x - dx - dy * back * 2, y - dy + dx * back * 2, tall)]
        # Нормаль вверх, как у земли: трава светится вместе с лугом, а не полосит.
        n += [(0, 0, 1)] * 4; f.append((k, k + 1, k + 2, k + 3)); cx, cy = cell % 4 / 4, 1 - (cell // 4 + 1) / 2; flip = rng.random() < .5
        # V ниже нуля: шейдер узнаёт по ней листву, картинка повторяется.
        uv += [(cx + .25 * (1 - p if flip else p) * .97 + .004, cy + .5 * (.012 + .97 * q) - 1) for p, q in ((0, 0), (1, 0), (1, 1), (0, 1))]
    bpy.ops.wm.read_factory_settings(use_empty=True)
    me = bpy.data.meshes.new(name); me.from_pydata(v, [], f)
    for l, q in zip(me.uv_layers.new(name="UVMap").data, uv): l.uv = q
    me.normals_split_custom_set_from_vertices([Vector(q) for q in n])
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=f"{ROOT}FBX/{name}.fbx", use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="OFF", bake_anim=False, use_triangles=True)


if "--patches" not in sys.argv: atlas()
for name in PATCHES: patch(name)
path = ROOT + "../Map/Asset_Catalog.json"; text = open(path, encoding="utf-8").read(); data = json.loads(text)
for a in data:
    if a["name"] in PATCHES: a.update(triangles=[PATCHES[a["name"]][2] * 2], fbx=[f"Assets/Kingdom/Realms/FBX/{a['name']}.fbx"])
open(path, "w", encoding="utf-8").write(json.dumps(data, ensure_ascii=False, indent=1) + ("\n" if text.endswith("\n") else ""))
