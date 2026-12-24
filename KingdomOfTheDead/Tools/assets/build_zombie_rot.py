"""Гниль для готовых зомби: модели, скелет и развёртка прежние, меняется только картинка тела и добавляется рельеф.
Шум берётся по месту на теле, а не по развёртке, поэтому на стыках лоскутов швов нет. Исходные картинки не трогаются.
python build_zombie_rot.py [Fast Knight ...]   (bpy, numpy, Pillow)"""
import os, sys
import bpy, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from PIL import Image, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom/Characters/Zombies")) + "/"
N = 1024
KINDS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
KINDS = KINDS or ["Ordinary", "Fast", "Armored", "Mutant", "Knight", "King", "Troll", "Ogre"]
rng = np.random.default_rng(613)


def volume(n=96, size=1.6):
    f = np.fft.fftfreq(n); fz, fy, fx = np.meshgrid(f, f, f, indexing="ij")
    v = np.fft.ifftn(np.fft.fftn(rng.standard_normal((n, n, n))) * np.exp(-2 * np.pi ** 2 * size ** 2 * (fx ** 2 + fy ** 2 + fz ** 2))).real
    return ((v - v.mean()) / v.std()).astype("f4")


VOL = [volume(), volume()]


def noise(p, freq, which=0, shift=0.0):
    """Гладкий шум в точках тела; freq — пятен на метр (можно по осям)."""
    v = VOL[which]; n = v.shape[0]; q = (p * np.asarray(freq, "f4") * 5.0 + shift) % n
    i = np.floor(q).astype("i4"); t = (q - i).astype("f4"); i %= n; j = (i + 1) % n; out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (t[:, 0] if a else 1 - t[:, 0]) * (t[:, 1] if b else 1 - t[:, 1]) * (t[:, 2] if c else 1 - t[:, 2])
                out = out + v[(j if a else i)[:, 0], (j if b else i)[:, 1], (j if c else i)[:, 2]] * w
    return out


def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t): return a + (np.asarray(b, "f4") - a) * t[:, None]


def shade(tree, points, normals, reach):
    """Сколько неба видно из каждой вершины: складки и подмышки темнее."""
    out = np.ones(len(points), "f4")
    for k, (p, n) in enumerate(zip(points, normals)):
        t = n.orthogonal().normalized(); b = n.cross(t); near = 0.0
        for i in range(28):
            r = ((i + .5) / 28) ** .5; a = i * 2.39996; d = t * (r * np.cos(a)) + b * (r * np.sin(a)) + n * (1 - r * r) ** .5
            hit = tree.ray_cast(p + n * .004, d, reach)[3]
            if hit is not None: near += 1 - hit / reach
        out[k] = 1 - near / 28
    return out


def grow(image, filled, steps=10):
    for _ in range(steps):
        total = np.zeros_like(image); count = np.zeros(filled.shape, "f4")
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            m = np.roll(filled, (dy, dx), (0, 1)); total += np.roll(image, (dy, dx), (0, 1)) * m[..., None]; count += m
        new = ~filled & (count > 0); image[new] = total[new] / count[new][:, None]; filled = filled | new
    return image


for kind in KINDS:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=f"{ROOT}{kind}/Zombie_{kind}.fbx")
    o = max((x for x in bpy.data.objects if x.type == "MESH"), key=lambda x: len(x.data.polygons)); me = o.data; me.calc_loop_triangles()
    at = np.array([o.matrix_world @ v.co for v in me.vertices], "f4"); up = [(o.matrix_world.to_3x3() @ v.normal).normalized() for v in me.vertices]
    height = float(at[:, 2].max() - at[:, 2].min()); scale = height / 1.5
    names = {g.index: g.name for g in o.vertex_groups}; head = np.zeros(len(at), "f4"); hand = np.zeros(len(at), "f4")
    for i, v in enumerate(me.vertices):
        for g in v.groups:
            n = names.get(g.group, "")
            if n == "Head": head[i] += g.weight
            elif "Hand" in n or "Thumb" in n or "Index" in n or "Middle" in n or "Ring" in n or "Little" in n: hand[i] += g.weight
            elif "LowerArm" in n: hand[i] += g.weight * .35
    tris = [tuple(t.vertices) for t in me.loop_triangles]
    ao = shade(BVHTree.FromPolygons([Vector(p) for p in at.tolist()], tris), [Vector(p) for p in at.tolist()], up, .28 * scale)
    face = at[head > .6]; top, low = face[:, 2].max(), face[:, 2].min(); front = face[:, 1].min()
    jaw = face[(face[:, 2] < low + (top - low) * .55)]; mouth = np.array([np.median(jaw[jaw[:, 1] < front + .06 * scale][:, 0]) if len(jaw[jaw[:, 1] < front + .06 * scale]) else np.median(face[:, 0]), front, low + (top - low) * .30], "f4")

    # Место, затенение и доли костей в каждой точке картинки.
    uv = np.array([l.uv for l in me.uv_layers.active.data], "f4"); P = np.zeros((N, N, 3), "f4"); W = np.zeros((N, N, 3), "f4"); filled = np.zeros((N, N), bool)
    data = np.column_stack([ao, head, hand]).astype("f4")
    for t in me.loop_triangles:
        q = uv[list(t.loops)] * N; q = np.column_stack([q[:, 0], N - q[:, 1]]); x0, y0 = np.floor(q.min(0) - 1).astype(int); x1, y1 = np.ceil(q.max(0) + 1).astype(int)
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, N), min(y1, N)
        d = (q[1, 0] - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (q[1, 1] - q[0, 1])
        if x1 <= x0 or y1 <= y0 or abs(d) < 1e-9: continue
        yy, xx = np.mgrid[y0:y1, x0:x1] + .5
        b = ((xx - q[0, 0]) * (q[2, 1] - q[0, 1]) - (q[2, 0] - q[0, 0]) * (yy - q[0, 1])) / d; c = ((q[1, 0] - q[0, 0]) * (yy - q[0, 1]) - (xx - q[0, 0]) * (q[1, 1] - q[0, 1])) / d; a = 1 - b - c
        e = 1.2 / max(abs(d) ** .5, 1); inside = (a >= -e) & (b >= -e) & (c >= -e)
        if not inside.any(): continue
        w = np.stack([a, b, c], -1)[inside].astype("f4"); ids = list(t.vertices); sub = np.zeros((y1 - y0, x1 - x0), bool); sub[inside] = True
        rows, cols = np.nonzero(sub); P[rows + y0, cols + x0] = w @ at[ids]; W[rows + y0, cols + x0] = w @ data[ids]; filled[rows + y0, cols + x0] = True

    file = next(f for f in (f"{ROOT}{kind}/Zombie_{kind}_BaseColor{e}" for e in (".png", ".jpg")) if os.path.exists(f))
    base = np.asarray(Image.open(file).convert("RGB").resize((N, N), Image.LANCZOS)).astype("f4") / 255
    p = P[filled] / scale; c = base[filled]; ao_, head_, hand_ = W[filled].T
    hi, lo = c.max(1), c.min(1); lum = c @ np.array([.3, .59, .11], "f4"); sat = (hi - lo) / np.maximum(hi, .02)
    warm = (c[:, 0] - c[:, 1]) / np.maximum(hi - lo, .02)          # 0 — желтовато-зелёное, 1 — красно-бурое
    # У рыцарей железо серо-бурое, у остальных серое — это тряпьё.
    iron_ = kind in ("Knight", "King", "Armored"); metal = step(.38, .24, sat) * step(.10, .20, lum) if iron_ else step(.20, .09, sat) * step(.12, .22, lum); skin = (1 - metal) * step(.62, .42, warm); cloth = np.clip(1 - metal - skin, 0, 1)
    big, mid = noise(p, 2.2), noise(p, 6.5, 1); fine = noise(p, 26, 0, 11); grain = noise(p, 60, 1, 5)
    warp = np.column_stack([noise(p, 5, 0, 3), noise(p, 5, 1, 9), noise(p, 5, 0, 21)]) * .035
    vein = np.exp(-(noise(p + warp, 4.2, 1, 17) / .075) ** 2) * step(-.4, .7, noise(p, 3, 0, 40))
    keep = step(.74, .9, lum) * step(.35, .8, head_)                # глаза и зубы остаются чистыми

    # Кожа: мертвенная, с синяками, жилами и язвами.
    flesh = mix(c, np.array([.50, .53, .42], "f4"), np.full(len(c), .0)) ; grey = lum[:, None] * np.array([1.02, 1.04, .84], "f4"); flesh = c * .55 + grey * .45
    bruise = step(.25, 1.3, big); flesh = flesh * (1 - bruise[:, None] * np.array([.22, .40, .26], "f4"))
    sore = step(1.05, 1.5, mid + .35 * fine); flesh = mix(flesh, (.20, .075, .055), sore * .82); rim = step(.75, 1.05, mid + .35 * fine) * (1 - sore); flesh = mix(flesh, (.44, .37, .20), rim * .5)
    flesh = mix(flesh, (.20, .21, .27), vein * .42 * (1 - sore)); flesh *= (1 + .10 * fine + .09 * grain)[:, None]
    # Ткань: нить, пятна, грязь снизу.
    thread = noise(p, (52, 52, 7), 0, 7) * .5 + noise(p, (7, 7, 52), 1, 2) * .5
    rag = c * (1 + .17 * thread + .10 * fine)[:, None]; rag *= (1 - .34 * step(.3, 1.4, noise(p, 3.4, 1, 60)))[:, None]; faded = step(.6, 1.6, noise(p, 4, 0, 90)); rag = rag * (1 - faded[:, None] * .3) + (lum[:, None] * np.array([1.12, 1.03, .88], "f4") + .03) * faded[:, None] * .3
    # Железо: ржавчина пятнами, царапины.
    rust = step(.05, 1.0, mid + .5 * fine + .4 * big); scratch = np.exp(-(noise(p, (34, 34, 5), 0, 33) / .05) ** 2) * step(.5, 1.2, noise(p, 7, 1, 71))
    iron = mix(c * .86, (.30, .145, .07), rust * .74) + scratch[:, None] * .16 * (1 - rust[:, None]); iron *= (1 + .08 * grain)[:, None]
    color = flesh * skin[:, None] + rag * cloth[:, None] + iron * metal[:, None]
    mud = step(.42, .04, p[:, 2] + .06 * mid) * .75; color = mix(color, np.array([.17, .125, .075], "f4"), mud * (.6 + .4 * step(-.6, .6, fine)))
    # Засохшая кровь: рот, подтёки на грудь, руки.
    d = P[filled] / scale - mouth / scale; near = np.sqrt((d[:, 0] * 1.15) ** 2 + (d[:, 1] * .8) ** 2 + (d[:, 2] * np.where(d[:, 2] > 0, 2.2, .52)) ** 2)
    drip = noise(p, (22, 22, 3.2), 1, 15); blood = step(.17, .03, near - .035 * drip - .02 * fine) * step(-.7, .5, drip + .9 - near * 6) + step(.75, 1.25, hand_ * .8 + .34 * mid + .16 * fine + .1 * drip) * .85 + step(1.9, 2.4, noise(p, 8, 1, 44) + .3 * fine) * .7
    blood = np.clip(blood, 0, 1) * .84; color = mix(color, np.array([.155, .024, .018], "f4") * (1 + .5 * step(-1, 1, fine))[:, None], blood)
    dark = .36 + .64 * np.clip(ao_, 0, 1) ** 1.35; color *= dark[:, None]
    color = color * (1 - keep[:, None]) + c * 1.04 * keep[:, None]
    # Прежняя яркость картинки в целом: ночью зомби обязан читаться.
    color *= (lum.mean() * 1.12) / max(float((color @ np.array([.3, .59, .11], "f4")).mean()), .01) * .5 + .5
    img = np.zeros((N, N, 3), "f4"); img[filled] = color; img = grow(img, filled.copy())
    # Ночью тело не должно слипаться с лесом: у всех видов одна средняя яркость, света при этом не выбиваются.
    line = np.clip(img, 0, 1) ** 2.2; level_ = line @ np.array([.2126, .7152, .0722]); used = img.max(-1) > .03
    gain = float(np.clip(.115 / level_[used].mean(), 1, 1.6)); img = (line * (gain / (1 + line.max(-1) * (gain - 1)))[..., None]) ** (1 / 2.2)
    # Плащи не розовые, а тёмно-красные: выцветшее сукно в старой крови.
    red = np.clip((img[..., 0] / (img[..., 1] + .02) - 1.35) / .8, 0, 1)[..., None]; img = img * (1 - red * np.array([.24, .30, .52]))
    print(kind, "яркость ×%.2f" % gain)
    Image.fromarray((np.clip(img, 0, 1) * 255).round().astype("uint8")).save(f"{ROOT}{kind}/Zombie_{kind}_Rot.jpg", quality=93)

    # Рельеф: нарисованные складки, жилы наружу, язвы и ржавчина внутрь, нить ткани.
    h = lum * 1.5 + skin * (vein * .30 - sore * .55 + rim * .25 + .10 * fine + .07 * grain) + cloth * (.17 * thread + .10 * fine) + metal * (-rust * .22 - scratch * .25 + .05 * grain) + blood * .10
    H = np.zeros((N, N, 1), "f4"); H[filled] = h[:, None]; H = grow(H, filled.copy(), 12)[..., 0]
    gy, gx = np.gradient(H); k = 2.6; nx, ny = np.clip(-gx * k, -1.2, 1.2), np.clip(gy * k, -1.2, 1.2)
    old = f"{ROOT}{kind}/Zombie_{kind}_Normal.png"
    if os.path.exists(old): b = np.asarray(Image.open(old).convert("RGB").resize((N, N), Image.LANCZOS)).astype("f4") / 127.5 - 1; nx = nx * .7 + b[..., 0]; ny = ny * .7 + b[..., 1]
    edge = ~filled; nx[edge] *= .3; ny[edge] *= .3
    l = np.sqrt(nx ** 2 + ny ** 2 + 1); normal = np.dstack([nx / l, ny / l, 1 / l]) * .5 + .5
    Image.fromarray((normal * 255).round().astype("uint8")).save(f"{ROOT}{kind}/Zombie_{kind}_Rot_Normal.png")
    print("==", kind, f"рост {height:.2f}", f"кожа {skin.mean():.2f} ткань {cloth.mean():.2f} железо {metal.mean():.2f} кровь {blood.mean():.2f} яркость {lum.mean():.2f}→{float((color @ np.array([.3, .59, .11])).mean()):.2f}", flush=True)
