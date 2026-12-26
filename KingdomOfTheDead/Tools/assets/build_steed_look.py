"""Раскраска коня Sleipner: шерсть вдоль роста волоса, шесть мастей, копыта, глаза, морда, общий рельеф и гладкость.

Основа — картинка самой модели; она чистится от дыр, увеличивается вдвое и получает волос, которого в ней не хватало.

  python -I build_steed_look.py <steed.blend из build_steed.py> <папка с B_base_r2.png, B_normal_r2.png, hair_v3.png> <папка вывода> [масти через запятую]
"""
import math, os, sys
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from PIL import Image, ImageFilter

arg = sys.argv[sys.argv.index(next(a for a in sys.argv if a.endswith('.blend'))):]
BLEND, SRC, OUT = arg[0], arg[1] + '/', arg[2] + '/'
SIZE = 2048
CUBE = np.random.default_rng(7).random((64, 64, 64)).astype(np.float32)


def noise(p):
    i = np.floor(p).astype(int); f = (p - i).astype(np.float32); f = f * f * (3 - 2 * f); i %= 64; j = (i + 1) % 64; out = 0
    for a in (0, 1):
        for b in (0, 1):
            for c in (0, 1):
                w = (f[:, 0] if a else 1 - f[:, 0]) * (f[:, 1] if b else 1 - f[:, 1]) * (f[:, 2] if c else 1 - f[:, 2])
                out = out + w * CUBE[(j if a else i)[:, 0], (j if b else i)[:, 1], (j if c else i)[:, 2]]
    return out


def step(x, a, b): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t): return a + (b - a) * (t[:, None] if np.ndim(t) == 1 else t)


bpy.ops.wm.open_mainfile(filepath=BLEND)
o = bpy.data.objects['Steed_Body']; me = o.data; me.calc_loop_triangles(); uv = me.uv_layers[0].data
co = np.array([v.co for v in me.vertices]); no = np.array([v.normal for v in me.vertices]); tris = np.array([t.vertices for t in me.loop_triangles]); uvs = np.array([[uv[i].uv[:] for i in t.loops] for t in me.loop_triangles])

# Затенение складок: сколько неба видит каждая вершина.
tree = BVHTree.FromPolygons([Vector(c) for c in co], [tuple(map(int, t)) for t in tris]); rnd = np.random.default_rng(3); rays = rnd.normal(size=(40, 3)); rays /= np.linalg.norm(rays, axis=1)[:, None]; ao = np.zeros(len(co))
for i in range(len(co)):
    n = no[i]; p = Vector(co[i] + n * .006); open_ = w = 0
    for r in rays:
        d = r @ n
        if d < 0: r, d = -r, -d
        w += d; open_ += d * (tree.ray_cast(p, Vector(r), .35)[0] is None)
    ao[i] = open_ / w

at = np.zeros((SIZE, SIZE, 3), np.float32); nn = np.zeros_like(at); sky = np.zeros((SIZE, SIZE), np.float32); own = np.full((SIZE, SIZE), -1, np.int32); edge = np.full((SIZE, SIZE), -9., np.float32)
for k, (t, u) in enumerate(zip(tris, uvs)):
    q = u * SIZE; x0, y0 = np.maximum(np.floor(q.min(0)).astype(int) - 5, 0); x1, y1 = np.minimum(np.ceil(q.max(0)).astype(int) + 6, SIZE)
    d = (q[1, 1] - q[2, 1]) * (q[0, 0] - q[2, 0]) + (q[2, 0] - q[1, 0]) * (q[0, 1] - q[2, 1])
    if x1 <= x0 or y1 <= y0 or abs(d) < 1e-9: continue
    gx, gy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5); a = ((q[1, 1] - q[2, 1]) * (gx - q[2, 0]) + (q[2, 0] - q[1, 0]) * (gy - q[2, 1])) / d; b = ((q[2, 1] - q[0, 1]) * (gx - q[2, 0]) + (q[0, 0] - q[2, 0]) * (gy - q[2, 1])) / d; c = 1 - a - b
    h = [abs(d) / max(np.linalg.norm(q[(i + 1) % 3] - q[(i + 2) % 3]), 1e-6) for i in range(3)]; inside = np.minimum(np.minimum(a * h[0], b * h[1]), c * h[2])   # до края, в точках
    s = np.s_[y0:y1, x0:x1]; put = (inside > -5) & (inside > edge[s]) & (edge[s] < 0)
    w = np.clip(np.stack([a, b, c], -1), 0, 1)[put]; w /= w.sum(1)[:, None]
    at[s][put] = w @ co[t]; nn[s][put] = w @ no[t]; sky[s][put] = w @ ao[t]; own[s][put] = k; edge[s][put] = inside[put]
seen = own >= 0; P, N, sky = at[seen], nn[seen], sky[seen]; N /= np.maximum(np.linalg.norm(N, axis=1), 1e-5)[:, None]; own = own[seen]
print('точек', len(P), 'из', SIZE * SIZE)


def picture(name):
    return np.asarray(Image.open(SRC + name).convert('RGB').resize((SIZE, SIZE), Image.LANCZOS)).astype(np.float32)[::-1] / 255


def blur(values, r):
    """Размытие по картинке только внутри кожи."""
    f = np.zeros((SIZE, SIZE), np.float32); m = seen.astype(np.float32); f[seen] = values; s = SIZE // 4; g = np.exp(-(np.arange(-r // 2, r // 2 + 1) / (r / 4)) ** 2 / 2); g /= g.sum()
    def soft(x):
        x = x.reshape(s, 4, s, 4).mean((1, 3)); x = np.apply_along_axis(np.convolve, 0, x, g, 'same'); x = np.apply_along_axis(np.convolve, 1, x, g, 'same'); return np.asarray(Image.fromarray(x.astype(np.float32)).resize((SIZE, SIZE), Image.BILINEAR))
    a, b = soft(f * m), soft(m); return (a / np.maximum(b, 1e-4))[seen]


raw = picture('B_base_r2.png')[seen]
# Дыры и обрывки: лоскут, чья краска спорит с соседями по телу, берёт их цвет.
area = np.bincount(own, minlength=len(tris)); mean = np.stack([np.bincount(own, raw[:, i], len(tris)) for i in range(3)], 1) / np.maximum(area, 1)[:, None]; mid = co[tris].mean(1)
face = np.cross(co[tris[:, 1]] - co[tris[:, 0]], co[tris[:, 2]] - co[tris[:, 0]]); face /= np.maximum(np.linalg.norm(face, axis=1), 1e-9)[:, None]
size = np.linalg.norm(np.cross(co[tris[:, 1]] - co[tris[:, 0]], co[tris[:, 2]] - co[tris[:, 0]]), axis=1) / 2; dense = area / np.maximum(size, 1e-9)
good = (dense > np.median(dense) * .3) & (area > 60); kd = KDTree(int(good.sum()))
for i in np.nonzero(good)[0]: kd.insert(Vector(mid[i]), int(i))
kd.balance(); fix = {}
for i in range(len(tris)):
    if not area[i]: continue
    near = [k for _, k, _ in kd.find_n(Vector(mid[i]), 14) if k != i and face[k] @ face[i] > .25][:7]
    if len(near) < 4: continue
    m = np.median(mean[near], 0); spread = np.abs(mean[near] - m).sum(1).mean()
    if not good[i] or np.abs(mean[i] - m).sum() > .34 + 1.6 * spread: fix[i] = m
eyes = []
for s in (-1, 1):
    q = P[(raw.mean(1) < .17) & (P[:, 0] * s > .045) & (P[:, 1] > -1.25) & (P[:, 1] < -1.06) & (P[:, 2] > 1.42) & (P[:, 2] < 1.64)]; c = np.median(q, 0)
    for _ in range(5): c = q[np.linalg.norm(q - c, axis=1) < .03].mean(0)
    eyes.append(Vector(c)); print('глаз', c.round(3))
for i in list(fix):
    if mid[i][1] < -1.0 and mid[i][2] > 1.15: del fix[i]     # морда пёстрая сама по себе
bad = np.isin(own, list(fix)); print('заплаток', len(fix), 'точек', int(bad.sum()))
table = np.zeros((len(tris), 3)); table[list(fix)] = list(fix.values()); base = raw.copy(); base[bad] = table[own[bad]]

lum = base @ np.array([.30, .59, .11]); sat = base.max(1) - base.min(1); y, z, x = P[:, 1], P[:, 2], np.abs(P[:, 0])
pale = step(lum, .42, .60) * (1 - step(sat, .28, .40))                                   # белый волос исходника
mane = pale * step(y, -1.06, -1.0) * step(z, 1.24, 1.30) * (y < .3); dock = pale * step(y, .74, .82) * step(z, .85, .95)
mane = np.maximum(mane, dock)
FOOT = .078; hoof = 1 - step(z + .012 * (noise(P * 25) - .5), FOOT - .006, FOOT + .006)
nose = P @ np.array([0, -.627, -.779]); grey = 1 - step(sat, .10, .24); muzzle = step(nose, *np.quantile(nose[y < -1.2], (.72, .92))) * (y < -1.2) * np.maximum(grey, .35)
star = pale * step(-y, 1.02, 1.06) * step(z, 1.2, 1.24) * (1 - muzzle); front = np.maximum(star, 0)
leg = 1 - step(z, .30, .62); sock = pale * (z < .55)

# Волос лежит от морды к хвосту и вниз; на ногах — только вниз.
low = np.clip(1 - z / .72, 0, 1)[:, None]; neck = step(-y, .35, .8)[:, None] * step(z, .9, 1.1)[:, None]
D = np.array([[0, 1, -.42]]) * (1 - low) + np.array([[0, .1, -1]]) * low; D = mix(D, np.array([[0., .75, -.8]]), neck * .8); D = D - N * (D * N).sum(1)[:, None]; D /= np.maximum(np.linalg.norm(D, axis=1), 1e-3)[:, None]
D = D + np.stack([noise(P * 5 + k * 9.7) - .5 for k in range(3)], -1) * .55
hair = sum(noise(P * 210 + D * (k * 1.2) + 31) for k in range(-6, 7)) / 13; lock = sum(noise(P * 58 + D * (k * .8) + 11) for k in range(-4, 5)) / 9; hair = np.clip((hair - .5) * 5, -1, 1); lock = np.clip((lock - .5) * 3.6, -1, 1)

smooth = blur(lum, 40); fine = np.clip(lum / np.maximum(smooth, .05), .72, 1.35); coat = (1 - pale) * (1 - muzzle); wide = blur(np.where(pale > .4, np.nan_to_num(np.median(lum[pale < .2])), lum), 90); wide = wide / np.median(wide[coat > .8])
fine = mix(fine[:, None], np.ones((len(P), 1)), np.maximum(bad, (z < .5) * .5).astype(float))[:, 0]
over = np.clip(N[:, 2], -1, 1); belly = step(-over, .1, .8) * (z < 1.1); back = step(over, .5, .95) * (z > 1.0)
patch = .62 * noise(P * np.array([3.1, 2.3, 2.6]) + 3.3) + .28 * noise(P * 6.2 + 8) + .10 * noise(P * 40 + D * 2); ragged = .05 * lock + .03 * hair

rgb = lambda s: np.array([int(s[i:i + 2], 16) for i in (0, 2, 4)], float) / 255
ink = lambda c: np.tile(rgb(c), (len(P), 1))


def finish(body, long, horn, shine=1., mark=None, markc='D8CFC0', legs=None, legc='1A1512', face_=None):
    """body — цвет туловища по точкам, long — грива и репица, mark — белые отметины."""
    c = body * np.clip(wide, .75, 1.25)[:, None] ** .55 * mix(fine[:, None], np.ones((len(P), 1)), np.full(len(P), .15))
    if legs is not None: c = mix(c, ink(legc), legs)
    if mark is not None: c = mix(c, ink(markc) * (.94 + .06 * fine[:, None]), mark)
    c = c * (1 + shine * (.13 * hair + .11 * lock))[:, None] * np.stack([1 + .03 * lock, np.ones(len(P)), 1 - .045 * lock], -1)
    c = mix(c, long * (.55 + .45 * fine ** 1.6)[:, None] * (1 + .16 * hair)[:, None], mane)
    skin = mix(ink('3A3234'), ink('5B4C4E'), np.clip(lum * 1.4, 0, 1)) if face_ is None else ink(face_); c = mix(c, skin * (1 + .10 * (noise(P * 160) - .5))[:, None], muzzle * .92)
    ring = .5 + .5 * np.sin(z * 620 + 3 * noise(P * 30)); streak = noise(P * np.array([190, 190, 14])); h = horn * (.80 + .16 * ring + .30 * (streak - .5) + .22 * step(z, 0, FOOT))[:, None]; c = mix(c, h, hoof)
    c = mix(c, c * .45, np.exp(-((z - FOOT - .003) / .006) ** 2) * .6)
    for e in eyes:
        d = P - np.array(e); far = np.linalg.norm(d, axis=1); own_ = (1 - step(lum, .20, .34)) * (1 - step(far, .034, .046)); c = mix(c, base * np.array([.80, .66, .58]), own_)
        r = np.hypot(d @ np.array([0, -.78, -.62]) / .021, d @ np.array([0, -.62, .78]) / .0155); c = mix(c, mix(ink('1C0F09'), ink('2E190D'), step(d[:, 2], .002, -.010)), (1 - step(r, .80, 1.05)) * (far < .05))
    return np.clip(c * (.74 + .26 * sky)[:, None], 0, 1)


def chestnut():
    c = mix(base, np.repeat(lum[:, None], 3, 1), np.full(len(P), .16)) * np.array([.86, .80, .74]); c = np.where(pale[:, None] > .5, ink('7E4424'), c); c = mix(c, c * np.array([.86, .78, .72]), back * .5); return finish(c, ink('D9C6A2'), ink('6B5C4C'), mark=np.maximum(front, sock))


def bay():
    c = mix(ink('6E3517'), ink('4A2210'), back * .7 + .25 * patch); c = mix(c, ink('8A5229'), belly * .7); legs = np.maximum(1 - step(z + ragged * .6, .40, .56), step(-y, 1.2, 1.34) * .4)
    return finish(c, ink('1B1512'), ink('2C2622'), mark=front * step(z, 1.50, 1.54) * (1 - step(x, .016, .03)), legs=legs)


def black():
    c = mix(ink('1D1918'), ink('2A201B'), patch); c = mix(c, ink('3B2A20'), belly * .5 + .3 * step(patch, .5, .7)); return finish(c, ink('16130F'), ink('26221F'), shine=1.5, mark=front * (1 - step(x, .012, .024)) * .95)


def grey():
    # Яблоки: светлые пятна в тёмной сетке, гуще на крупе и боках.
    q = P * 17 + (np.stack([noise(P * 9 + k * 5) for k in range(3)], -1) - .5) * 1.6; cell = np.floor(q); d1 = np.full(len(P), 9.); d2 = d1.copy()
    for i in (-1, 0, 1):
        for j in (-1, 0, 1):
            for k in (-1, 0, 1):
                g = cell + (i, j, k); w = g.astype(int) % 64; s = np.stack([CUBE[(w[:, 0] + a) % 64, (w[:, 1] + 7 * a) % 64, w[:, 2]] for a in (0, 11, 23)], -1); d = np.linalg.norm(g + s - q, axis=1); d2 = np.minimum(np.maximum(d, d1), d2); d1 = np.minimum(d, d1)
    apple = 1 - step(d1, .08, .62); where = step(y, -.55, -.1) * step(z, .62, .85); tone = mix(ink('A7A8AB'), ink('8C8E93'), patch); tone = mix(tone, ink('7B7E84') * (1 - apple[:, None]) + ink('BDBFC1') * apple[:, None], where * .7)
    tone = mix(tone, ink('CFCDCA'), step(-y, .95, 1.2) * .7); return finish(tone, ink('8F9095'), ink('3A3634'), shine=.8, mark=front * .6, markc='E6E4E0', legs=(1 - step(z + ragged, .22, .62)) * .8, legc='4A4B50')


def palomino():
    c = mix(ink('B78B55'), ink('95693A'), back * .6 + .4 * patch); c = mix(c, ink('D3B68A'), belly * .8); return finish(c, ink('EFE4CC'), ink('7A6A57'), mark=np.maximum(front, sock * step(-z, -.34, -.26)))


def pinto():
    white = step(patch + ragged * .5 + .07 * (z > .9) * over, .512, .535); white = np.maximum(white, 1 - step(z + ragged, .34, .46)) * (1 - step(-y, .86, .95)); c = mix(ink('5C2D16'), ink('3E1D0E'), back * .6)
    near = step(patch + ragged * .5 + .07 * (z > .9) * over, .485, .512); c = mix(c, c * .8, near); return finish(c, mix(ink('221915'), ink('E4DCCB'), step(noise(P * 4 + 2), .5, .56)), ink('6E5F50'), mark=np.maximum(white, front))


COATS = dict(Chestnut=chestnut, Bay=bay, Black=black, Grey=grey, Palomino=palomino, Pinto=pinto); want = arg[3].split(',') if len(arg) > 3 else list(COATS); os.makedirs(OUT, exist_ok=True)


def spread(c):
    """Краска заходит за края кусков: на уменьшенных копиях швы не темнеют."""
    img = np.zeros((SIZE, SIZE, 3), np.float32); img[seen] = c; w = seen.astype(np.float32); full = img.copy(); have = w > 0; s = SIZE
    a, m = img, w
    while s > 8:
        s //= 2; a = a.reshape(s, 2, s, 2, 3).sum((1, 3)); m = m.reshape(s, 2, s, 2).sum((1, 3)); k = SIZE // s; big = np.repeat(np.repeat(a / np.maximum(m, 1e-6)[..., None], k, 0), k, 1); ok = np.repeat(np.repeat(m > 0, k, 0), k, 1) & ~have; full[ok] = big[ok]; have |= ok
    full[~have] = c.mean(0); return full


for name in [n for n in want if n in COATS]:
    Image.fromarray((spread(COATS[name]())[::-1] * 255 + .5).astype(np.uint8)).save(OUT + f'Steed_{name}.jpg', quality=93, subsampling=0); print(name)
if len(arg) <= 3 or 'Common' in want or arg[3] == 'Chestnut':
    # Рельеф: мышцы из исходника, сверху — волос.
    n = np.zeros((SIZE, SIZE, 3), np.float32); n[...] = (0, 0, 1); src = picture('B_normal_r2.png')[seen] * 2 - 1; src[bad] = (0, 0, 1); src[z < .5] = src[z < .5] * .6 + np.array([0, 0, .4]); n[seen] = src
    h = np.zeros((SIZE, SIZE), np.float32); h[seen] = (.65 * hair + .75 * lock) * (1 - muzzle) * (1 - hoof) + 1.3 * mane * lock + hoof * .5 * np.sin(z * 620); gy, gx = np.gradient(h); k = .085; gx[~seen] = gy[~seen] = 0
    rim = np.asarray(Image.fromarray((seen * 255).astype(np.uint8)).filter(ImageFilter.MinFilter(5))) > 0; n[..., 0] -= gx * k * rim * 2; n[..., 1] -= gy * k * rim * 2; n /= np.linalg.norm(n, axis=2)[..., None]
    Image.fromarray(((n[::-1] * .5 + .5) * 255 + .5).astype(np.uint8)).save(OUT + 'Steed_Normal.png', optimize=True)
    g = .30 + .05 * lock + .03 * hair; g = g * (1 - .25 * belly); g = g * (1 - mane) + .30 * mane; g = g * (1 - muzzle) + .42 * muzzle; g = g * (1 - hoof) + .38 * hoof
    for e in eyes:
        d = P - np.array(e); r = np.hypot(d @ np.array([0, -.78, -.62]) / .0225, d @ np.array([0, -.62, .78]) / .0165); ball = (np.linalg.norm(d, axis=1) < .05) * (1 - step(r, .9, 1.05)); g = g * (1 - ball) + .92 * ball
    full = spread(np.stack([np.zeros(len(P)), .25 + .75 * sky, np.zeros(len(P))], 1)); a = spread(np.repeat(g[:, None], 3, 1))[..., :1]; out = np.concatenate([full, a], 2)[::-1]
    Image.fromarray((np.clip(out, 0, 1) * 255 + .5).astype(np.uint8)).resize((1024, 1024), Image.BOX).save(OUT + 'Steed_MetallicSmoothness.png', optimize=True)
    # Пряди гривы и хвоста: только свет и тень волоса, цвет даёт материал масти.
    t = np.asarray(Image.open(SRC + 'hair_v3.png').convert('RGBA')).astype(np.float32) / 255; l = t[..., :3] @ np.array([.3, .59, .11], np.float32); l = l / l[t[..., 3] > .5].mean(); v = np.linspace(0, 1, 1024)[:, None]; stripe = np.random.default_rng(4).normal(size=1024); stripe = np.convolve(stripe, np.ones(5) / 5, 'same')[None, :]
    l = np.clip(.90 * l ** 1.5 * (1 + .13 * stripe) * (.72 + .28 * step(v, 0, .3)) * (1.04 - .10 * step(v, .7, 1)), 0, 1); Image.fromarray((np.dstack([l, l, l, t[..., 3]]) * 255 + .5).astype(np.uint8)).save(OUT + 'Steed_Hair.png', optimize=True)
