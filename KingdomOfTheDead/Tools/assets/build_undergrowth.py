"""Подлесок и камни вместо пластиковых: кусты из веток живой листвы, папоротник с настоящими вайями, колотые валуны со мхом.
Имена, размеры и число подробностей прежние, поэтому карта, правила и сохранения не меняются. Картинки нарисованы здесь же.
python build_undergrowth.py   (bpy, numpy, Pillow)"""
import bpy, bmesh, json, math, os
import numpy as np
from mathutils import Vector, noise
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom")) + "/"
FBX, ART = ROOT + "Realms/FBX/", ROOT + "Realms/Textures/"
BIRCH, PINE, BARK = (0, 0), (.5, 0), (.03, .55)


def export(name, faces, uvs, normals=None, verts=None, smooth=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(v) for v in verts], [], faces)
    for l, q in zip(me.uv_layers.new(name="UVMap").data, uvs): l.uv = q
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.objects.active = o; o.select_set(True)
    if normals is not None: me.normals_split_custom_set_from_vertices([Vector(n).normalized() for n in normals])
    elif smooth: bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth))
    bpy.ops.export_scene.fbx(filepath=f"{FBX}{name}.fbx", use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL", mesh_smooth_type="OFF", bake_anim=False, use_triangles=True)
    return sum(len(f) - 2 for f in faces)


# ------------------------------------------------------------------ кусты
# имя: полуширина x, y, высота, веток по подробностям, размер ветки, клетка картинки, сколько стеблей
SHRUBS = {"V7_Shrub_Hazel": (1.0, .85, 1.55, (64, 28, 11), .62, BIRCH, 5), "V7_Shrub_Willow": (1.05, .9, 1.8, (62, 28, 11), .66, BIRCH, 5),
          "V7_Shrub_Bilberry": (.72, .64, .72, (48, 22, 9), .40, BIRCH, 4), "V7_Shrub_Juniper": (1.1, 1.0, 1.15, (60, 28, 11), .62, PINE, 3),
          "Bush_01": (.46, .44, .80, (34,), .38, BIRCH, 3), "Bush_02": (.52, .52, .56, (32,), .36, BIRCH, 3)}


def shrub(name):
    a, b, h, counts, size, cell, stems = SHRUBS[name]; made = []
    for lod, count in enumerate(counts):
        rnd = np.random.default_rng(sum(map(ord, name))); v, f, n, uv = [], [], [], []
        grow = (1, 1.4, 2.05)[lod]; middle = np.array([0, 0, h * .40])
        # Стебли веером из одного корня: снизу куст держится на ветках, а не парит.
        tops = [(math.cos(i * 2.4 + .4) * a * .45, math.sin(i * 2.4 + .4) * b * .45, h * .62) for i in range(stems)]
        if lod < 2:
            for x, y, z in tops:
                side = Vector((-y, x, 0)).normalized() * .022; k = len(v)
                v += [(side.x, side.y, -.05), (-side.x, -side.y, -.05), (x * .55, y * .55, z), (0, 0, -.05)]
                n += [(x, y, .3)] * 4; f.append((k, k + 1, k + 2)); uv += [(BARK[0], BARK[1]), (BARK[0] + .02, BARK[1]), (BARK[0] + .01, BARK[1] + .12)]
        for i in range(count):
            # Ветки ложатся по куполу; нижние стелются по траве.
            t = (i + .5) / count; z = 1 - t * 1.62; w = i * 2.39996 + rnd.normal() * .25; r = math.sqrt(1 - z * z) if z > 0 else 1 - .10 * z * z
            d = np.array([math.cos(w) * r, math.sin(w) * r, z]) + rnd.normal(size=3) * .16
            at = middle + d * (a * .74, b * .74, h * .46) * rnd.uniform(.66, 1.0); at[2] = max(at[2], size * .26)
            face = d + rnd.normal(size=3) * .5; face /= np.linalg.norm(face)
            up = np.array([d[0] * .5 + rnd.normal() * .45, d[1] * .5 + rnd.normal() * .45, 1.0]); up -= face * up.dot(face); up /= np.linalg.norm(up)
            side = np.cross(up, face); s = size * grow * rnd.uniform(.8, 1.15); k = len(v)
            for sx, sy in ((-.5, -.5), (.5, -.5), (.5, .5), (-.5, .5)): v.append(at + side * s * sx + up * s * sy)
            n += [d * .6 + np.array([0, 0, .55])] * 4; f.append((k, k + 1, k + 2, k + 3))
            x, y = rnd.integers(2) * .5, rnd.integers(2) * .5; flip = rnd.random() < .5
            uv += [(cell[0] + .5 * (x + .02 + .46 * (1 - u if flip else u)), cell[1] + .5 * (y + .02 + .46 * q)) for u, q in ((0, 0), (1, 0), (1, 1), (0, 1))]
        made.append(export(name + (f"_LOD{lod}" if len(counts) > 1 else ""), f, uv, normals=n, verts=v))
    return made


# ------------------------------------------------------------------ папоротник
def frond():
    """Вайя лежит вправо: стержень, перья под углом вперёд, на каждом пере — листочки."""
    k = 3; W, H = 1024 * k, 256 * k
    im = Image.new("RGBA", (W, H), (74, 92, 40, 0)); d = ImageDraw.Draw(im); rnd = np.random.default_rng(5)
    ribs = 27
    for i in range(ribs):
        t = i / (ribs - 1); x = W * (.10 + .87 * t); long = H * .47 * (math.sin(math.pi * min(1, .16 + t * .92)) ** .62) * (1 - .55 * t ** 3) + H * .015
        for s in (-1, 1):
            lean = math.radians(66 - 22 * t + rnd.normal() * 3); dx, dy = math.cos(lean), s * math.sin(lean)
            base = np.array([68, 96, 36]) * rnd.uniform(.86, 1.12) + np.array([26, 22, 8]) * t
            m = max(4, int(11 * (1 - .55 * t)))
            for j in range(m):
                q = (j + .6) / m; px, py = x + dx * long * q, H / 2 + dy * long * q; leaf = long / m * (1.35 - .55 * q); wide = long * .16 * (1 - .75 * q) + 4 * k
                for e in (-1, 1):
                    # Листочек: ромб с круглым боком, конец светлее.
                    ox, oy = -dy * s * e, dx * s * e; tip = (px + ox * wide + dx * leaf * .55, py + oy * wide + dy * leaf * .55)
                    c = tuple(int(np.clip(z * (1 + .16 * q + (.07 if e > 0 else -.07)), 0, 255)) for z in base) + (255,)
                    d.polygon([(px - dx * leaf * .5, py - dy * leaf * .5), (px + ox * wide * .7 - dx * leaf * .2, py + oy * wide * .7 - dy * leaf * .2), tip, (px + dx * leaf * .55, py + dy * leaf * .55)], fill=c)
            d.line([(x, H / 2), (x + dx * long * .97, H / 2 + dy * long * .97)], fill=(116, 128, 62, 255), width=int(2.2 * k))
    d.line([(0, H / 2), (W * .97, H / 2)], fill=(104, 92, 48, 255), width=int(6 * k))
    a = np.asarray(im.resize((1024, 256), Image.LANCZOS)).astype(float)
    # Под прозрачным — цвет соседних листочков, чтобы издали не было тёмной каймы.
    w = (a[..., 3:] > 40) * 1.0; rgb = a[..., :3] * w
    for r in (4, 14, 50):
        blur = lambda z: np.stack([np.asarray(Image.fromarray(z[..., i].clip(0, 255).astype("uint8")).filter(ImageFilter.BoxBlur(r))) for i in range(z.shape[2])], -1).astype(float)
        near, seen = blur(a[..., :3] * (a[..., 3:] > 40)), blur((a[..., 3:] > 40) * 255.) / 255; put = (w < .5) & (seen > .02)
        rgb = np.where(put, near / np.maximum(seen, 1e-3), rgb); w = np.where(put, 1, w)
    a[..., :3] = np.where(w > .5, rgb, (74, 98, 40)); a[:3, :, 3] = a[-3:, :, 3] = 0; a[:, -4:, 3] = 0
    Image.fromarray(a.clip(0, 255).round().astype("uint8")).save(ART + "Fern_Frond.png", optimize=True)


def fern(name, count, reach, tall):
    rnd = np.random.default_rng(count); v, f, n, uv = [], [], [], []
    for i in range(count):
        w = i * 2.39996 + rnd.normal() * .18; inner = i < count // 3; r = reach * (.62 if inner else 1) * rnd.uniform(.85, 1.12); h = tall * (1.15 if inner else 1) * rnd.uniform(.85, 1.1)
        out, side = np.array([math.cos(w), math.sin(w), 0]), np.array([-math.sin(w), math.cos(w), 0]); wide = r * .36; k = len(v)
        for j in range(4):
            # Дуга: вверх из розетки, потом вниз под своей тяжестью; к концу вайя заворачивается.
            t = j / 3; p = out * r * (t ** .9) + np.array([0, 0, h * (math.sin(math.pi * min(1, .06 + t * .74)) * 1.0) - .02]); roll = .18 * math.sin(i * 1.7)
            for s in (-1, 1):
                v.append(p + (side * math.cos(roll) + np.array([0, 0, 1]) * math.sin(roll)) * s * wide * .5); n.append(out * .45 + side * s * .15 + np.array([0, 0, 1.0]))
        for j in range(3):
            q = k + j * 2; f.append((q, q + 2, q + 3, q + 1))
            uv += [(j / 3, .02 - 1), ((j + 1) / 3, .02 - 1), ((j + 1) / 3, -.02), (j / 3, -.02)]
    return [export(name, f, uv, normals=n, verts=v)]


# ------------------------------------------------------------------ камни
def rough(rng, power, low, n=1024):
    f = np.fft.fftfreq(n) * n; r = np.hypot(f[:, None], f[None, :]); r[0, 0] = 1
    z = np.fft.ifft2(np.fft.fft2(rng.standard_normal((n, n))) * np.where(r < low, 0, r ** -power) * (np.hypot(f[:, None], f[None, :]) > 0)).real
    return z / z.std()


def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


def surface():
    rng = np.random.default_rng(21)
    big, mid, fine, warp = rough(rng, 1.7, 2), rough(rng, 1.3, 5), rough(rng, .6, 30), rough(rng, 1.6, 3)
    crack = np.abs(rough(rng, 2.0, 3) + .12 * mid); split = 1 - step(.0, .055, crack); second = 1 - step(.0, .04, np.abs(rough(rng, 1.9, 5) + .1 * mid)); second *= step(.2, 1.0, warp)
    height = .5 * big * .25 + .22 * mid + .10 * fine - .9 * split - .5 * second
    gx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / 2; gy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / 2
    light = np.clip(1 + 1.9 * (gx * .5 + gy * .85), .55, 1.45)
    warm, cold = np.array([134, 126, 113.]), np.array([108, 111, 113.]); m = step(-1.2, 1.2, warp)[..., None]
    c = cold * (1 - m) + warm * m
    c *= (1 + .07 * big + .06 * mid + .05 * fine)[..., None]
    c *= (1 - .52 * split - .34 * second)[..., None]
    pale = step(1.15, 1.75, rough(rng, 1.15, 9) + .25 * fine)[..., None]; c = c * (1 - .55 * pale) + np.array([168, 170, 148.]) * .55 * pale
    rust = step(1.7, 2.3, rough(rng, 1.3, 6))[..., None]; c = c * (1 - .4 * rust) + np.array([138, 104, 66.]) * .4 * rust
    Image.fromarray((c * light[..., None]).clip(0, 255).astype("uint8")).save(ART + "Rock_Surface.png", optimize=True)


ROCKS = {"Rock_01": (.49, .73, .59, 14), "Rock_02": (.50, .64, .47, 12), "Rock_03": (.365, .36, .31, 10), "Rock_04": (.57, .53, .66, 15), "Rock_05": (.45, .74, .44, 12), "Rock_06": (.35, .46, .38, 10)}


def rock(name):
    a, b, h, planes = ROCKS[name]; seed = sum(map(ord, name)) * 13; rnd = np.random.default_rng(seed)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=1); o = bpy.context.object; me = o.data
    p = np.array([q.co[:] for q in me.vertices])
    # Скол: каждая плоскость срезает шар, как порода лопается по трещинам; рёбра потом стёрты водой и морозом.
    for _ in range(planes):
        d = rnd.normal(size=3); d[2] = abs(d[2]) * .8; d /= np.linalg.norm(d); far = rnd.uniform(.66, .9); over = p @ d - far; p -= np.where(over > 0, over * .93, 0)[:, None] * d
    for i, q in enumerate(p):
        d = q / max(np.linalg.norm(q), 1e-3); s = Vector(q * 1.6) + Vector((seed % 97, 3.1, 7.7))
        p[i] = q + d * (.10 * noise.fractal(s, 1.0, 2.1, 3) + .035 * noise.fractal(s * 4.3, .9, 2.0, 3))
    p[:, 2] = np.where(p[:, 2] < -.35, -.35 + (p[:, 2] + .35) * .12, p[:, 2])
    lo, hi = p.min(0), p.max(0); p = (p - (lo + hi) / 2) / ((hi - lo) / 2); p = p * (a, b, h / 2) + (0, 0, h / 2)
    for q, c in zip(me.vertices, p): q.co = c
    m = o.modifiers.new("d", "DECIMATE"); m.ratio = 236 / len(me.polygons); m.use_collapse_triangulate = True
    bpy.ops.object.modifier_apply(modifier="d")
    v = [q.co.copy() for q in me.vertices]; f = [tuple(t.vertices) for t in me.polygons]; nn = [t.normal.copy() for t in me.polygons]
    # Картинка ложится с шести сторон в метрах: у большого валуна камень не растянут.
    uv = []
    for t, q in zip(f, nn):
        x, y, z = map(abs, q); shift = seed * .137 % 1
        for i in t:
            c = v[i]; uv.append(((c.y if x >= y and x >= z else c.x) / 1.25 + shift, (c.y if z > x and z > y else c.z) / 1.25 + shift))
    return [export(name, f, uv, verts=v, smooth=32)]


frond(); surface()
made = {n: shrub(n) for n in SHRUBS}
made["Fern_01"] = fern("Fern_01", 11, .56, .40); made["Fern_02"] = fern("Fern_02", 14, .72, .52)
for n in ROCKS: made[n] = rock(n)
path = ROOT + "Map/Asset_Catalog.json"; text = open(path, encoding="utf-8").read(); data = json.loads(text)
for a in data:
    if a["name"] in made: a.update(triangles=made[a["name"]], fbx=[f"Assets/Kingdom/Realms/FBX/{a['name']}.fbx"])
open(path, "w", encoding="utf-8").write(json.dumps(data, ensure_ascii=False, indent=1) + ("\n" if text.endswith("\n") else ""))
print(made)
