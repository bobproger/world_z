"""Текстуры улицы: асфальт, маски ремонта и трещин, газон, плитка, бетон, атлас знаков и люков, атлас листвы и коры. street_textures.py <папка acg>"""
import os, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from scipy import ndimage
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import facade_canvas as fc
from facade_canvas import lin, srgb, noise
import textures
from textures import OUT, entry, acg_path

FONT = os.path.join(OUT, '..', 'fonts')
def font(n, s): return ImageFont.truetype(os.path.join(FONT, n), s)
def save(name, a, kind, asset, gray=False): Image.fromarray(np.uint8(np.clip(a, 0, 1) * 255 + 0.5)).save(os.path.join(OUT, name)); return (name, asset, kind)
def img(name, m='Color', mode='RGB', size=1024): return np.asarray(Image.open(acg_path(name, m)).convert(mode).resize((size, size), Image.LANCZOS), np.float32) / 255


def flatten(c, sigma=90):
    """Убирает крупные пятна, чтобы повтор не читался: делит на размытую по тору копию."""
    b = ndimage.gaussian_filter(c, (sigma, sigma, 0), mode='wrap'); return c / b * c.mean((0, 1))


def surfaces():
    out = []
    a = flatten(lin(img('Asphalt031'))); b = lin(img('Asphalt028A')); a = a / a.mean() ; b = flatten(b) / b.mean(); g = a.mean(-1, keepdims=True); c = (0.75 * g + 0.25 * b) * np.array([0.132, 0.131, 0.130]); g1 = g[..., 0] / g.max()
    out.append(save('asphalt_c.png', srgb(c), 'color', 'Game/Textures/Asphalt')); out.append(save('asphalt_n.png', img('Asphalt031', 'NormalDX'), 'normal', 'Game/Textures/Asphalt_Normal'))
    # газон: трава с проплешинами
    a = flatten(lin(img('Grass004'))); b = flatten(lin(img('Grass001'))); w = np.clip((noise(1024, 1024, 4, 3) - 0.42) * 5, 0, 1)[..., None] * 0.6; out.append(save('grass_c.png', srgb((a * (1 - w) + b * w) * np.array([0.95, 1.0, 0.9])), 'color', 'Game/Textures/Grass')); out.append(save('grass_n.png', img('Grass004', 'NormalDX'), 'normal', 'Game/Textures/Grass_Normal'))
    a = flatten(lin(img('PavingStones037')), 140); out.append(save('paving_c.png', srgb(a / a.mean() * np.array([0.27, 0.262, 0.25])), 'color', 'Game/Textures/Paving')); out.append(save('paving_n.png', img('PavingStones037', 'NormalDX'), 'normal', 'Game/Textures/Paving_Normal'))
    a = flatten(lin(img('Concrete037')), 120); out.append(save('concrete_c.png', srgb(a / a.mean() * np.array([0.31, 0.30, 0.285])), 'color', 'Game/Textures/Concrete')); out.append(save('concrete_n.png', img('Concrete037', 'NormalDX'), 'normal', 'Game/Textures/Concrete_Normal')); return out


def road_mask(v):
    """17,5 x 150 м. R - тон асфальта (0,5 - средний), G - трещины и битумные швы, B - износ разметки и масляные пятна.
    Края сегмента у всех вариантов одинаковы: случайное гаснет к торцам, продольные швы идут прямо."""
    W, H = 1024, 4096; r = np.random.default_rng(40 + v); X = (np.arange(W) + 0.5) / W * 17.5 - 8.0; Z = (np.arange(H) + 0.5) / H * 150.0; sx, sz = W / 17.5, H / 150.0; end = np.clip(np.minimum(Z, 150 - Z) / 3.0, 0, 1)[:, None]
    strips = np.array([0.0, 0.035, -0.03, 0.02, -0.02, 0.0]); tone = np.zeros((H, W), np.float32); lane = np.clip(np.floor((X + 7) / 3.5).astype(int) + 1, 0, 5); tone += strips[lane][None]
    big = noise(H, W, 5, 50 + v, 5) - 0.5; tone += 0.22 * big * end; blot = noise(H, W, 26, 60 + v, 3); tone += 0.05 * (blot - 0.5) * end
    draw = Image.new('L', (W, H), 0); D = ImageDraw.Draw(draw); P = lambda x, z: ((x + 8.0) * sx, z * sz); line = Image.new('L', (W * 2, H * 2), 0); L = ImageDraw.Draw(line); Q = lambda x, z: ((x + 8.0) * sx * 2, z * sz * 2)
    for x in (-7.12, -3.42, 0.08, 3.58, 7.12): L.line([Q(x, -1), Q(x, 151)], fill=110, width=3)
    # заплаты: прямоугольный вырез, другой тон, битумный шов по контуру
    for _ in range((7, 4, 9)[v % 3]):
        ln = r.integers(0, 4); w = r.choice([1.2, 1.8, 3.3]); l = r.uniform(1.5, 11); x = -7 + ln * 3.5 + (0.1 if w > 3 else r.uniform(0.2, 3.3 - w)); z = r.uniform(5, 144 - l); t = r.choice([-0.16, -0.12, 0.10, -0.2]); a, b = P(x, z), P(x + w, z + l); tone[int(a[1]):int(b[1]), int(a[0]):int(b[0])] = t + 0.04 * (blot[int(a[1]):int(b[1]), int(a[0]):int(b[0])] - 0.5)
        L.rectangle([Q(x, z), Q(x + w, z + l)], outline=210, width=3)
    # поперечные швы укладки
    for z in np.sort(r.uniform(12, 138, 3)): L.line([Q(-8, z), Q(9.5, z + r.uniform(-0.05, 0.05))], fill=150, width=3)
    # трещины: случайное блуждание, часть залита мастикой
    def crack(x, z, dx, dz, n, wd, val, branch=0.06):
        p = [(x, z)]; ang = np.arctan2(dx, dz)
        for _ in range(n):
            ang += r.normal(0, 0.33); ang = np.arctan2(dx, dz) + (ang - np.arctan2(dx, dz)) * 0.82; x += np.sin(ang) * 0.16; z += np.cos(ang) * 0.16
            if not (1.5 < z < 148.5 and -7.9 < x < 9.3): break
            p.append((x, z))
            if r.random() < branch and n > 12: crack(x, z, np.sin(ang + r.choice([-1, 1]) * 0.9), np.cos(ang + r.choice([-1, 1]) * 0.9), n // 4, max(1, wd - 1), int(val * 0.7), 0)
        if len(p) > 2: L.line([Q(*q) for q in p], fill=int(val), width=int(wd), joint='curve')
    for _ in range(9): crack(r.uniform(-7.5, 8.5), r.uniform(6, 140), r.normal(0, 0.12), r.choice([-1, 1]), int(r.integers(20, 75)), 2, 150)
    for _ in range(6): crack(-7 + r.integers(0, 4) * 3.5 + r.uniform(0, 1), r.uniform(6, 144), 1, r.normal(0, 0.15), int(r.integers(12, 26)), r.choice([2, 5]), 200)
    lines = np.asarray(line.resize((W, H), Image.BOX), np.float32) / 255
    # тормозные следы
    for _ in range(4):
        ln = r.integers(0, 4); x0 = -7 + ln * 3.5 + 1.75; z0 = r.uniform(8, 110); l = r.uniform(8, 28); m = np.clip((Z - z0) / 6, 0, 1) * np.clip((z0 + l - Z) / 1.0, 0, 1)
        for sg in (-0.78, 0.78): tone -= 0.13 * (np.exp(-((X - x0 - sg - 0.15 * (Z[:, None] - z0) / l) / 0.10) ** 4) * m[:, None])
    # масло по оси полосы и накат
    oil = np.zeros((H, W), np.float32)
    for ln in range(4): oil += np.exp(-((X - (-5.25 + ln * 3.5)) / 0.42) ** 2)[None]
    spots = np.clip((noise(H, W, 70, 70 + v, 2) - 0.62) * 6, 0, 1); wear = np.clip(0.30 * noise(H, W, 40, 80 + v, 4) + 0.35 * noise(H, W, 160, 90 + v, 3) + 0.10, 0, 1); wear = wear + oil * (0.10 + 0.35 * spots * end)
    return [save(f'road_mask{v}.png', np.stack([np.clip(0.5 + tone, 0, 1), np.clip(lines, 0, 1), np.clip(wear, 0, 1)], -1), 'linear', f'Game/Textures/RoadMask{v}')]


# ---------------------------------------------------------------- знаки
SIGN = {}      # имя: (x0, y0, x1, y1) в пикселях атласа 2048 x 1024


def signs():
    A = Image.new('RGB', (2048, 1024), (120, 122, 124)); d = ImageDraw.Draw(A); PL, PB, MB = 'Play-Bold.ttf', 'Play-Bold.ttf', 'Manrope-Bold.ttf'; blue, green, white, red = (18, 74, 160), (16, 104, 72), (240, 240, 238), (196, 26, 30)
    def box(n, x, y, w, h, bg): SIGN[n] = (x, y, x + w, y + h); d.rectangle([x, y, x + w - 1, y + h - 1], fill=bg)
    def txt(x, y, s, size, col=white, f=PB, anchor='mm'): d.text((x, y), s, fill=col, font=font(f, size), anchor=anchor)
    def fit(s, f, size, w):
        while font(f, size).getlength(s) > w: size -= 1
        return size
    def arrow(x, y, s, ang=0, col=white):
        a = np.radians(ang); R = np.array([[np.cos(a), -np.sin(a)], [np.sin(a), np.cos(a)]]); p = np.array([(-0.12, 0.5), (0.12, 0.5), (0.12, -0.05), (0.38, -0.05), (0, -0.5), (-0.38, -0.05), (-0.12, -0.05)]) * s; d.polygon([tuple(q) for q in (p @ R.T + [x, y])], fill=col)
    # щиты над дорогой 5 x 2 м
    for i, (bg, rows) in enumerate([(blue, [('ЦЕНТР', '4 км', 0), ('НАБЕРЕЖНАЯ', '1,5 км', 45)]), (green, [('СЕВЕРНЫЙ МОСТ', '12 км', 0), ('АЭРОПОРТ', '27 км', 0)]), (blue, [('ТЕАТРАЛЬНАЯ ПЛ.', '800 м', 45), ('ВОКЗАЛ', '3 км', 0)])]):
        x, y = i * 512, 0; box(f'gantry{i}', x, y, 512, 208, bg); d.rounded_rectangle([x + 6, y + 6, x + 505, y + 201], 16, outline=white, width=5)
        for k, (a, b, an) in enumerate(rows): arrow(x + 48, y + 60 + k * 88, 62, an); txt(x + 94, y + 60 + k * 88, a, fit(a, PB, 46, 378 - font(PB, 32).getlength(b)), anchor='lm'); txt(x + 488, y + 60 + k * 88, b, 32, anchor='rm')
    box('lanes', 1536, 0, 512, 208, blue); d.rounded_rectangle([1542, 6, 2041, 201], 16, outline=white, width=5)
    for k in range(4): arrow(1600 + k * 125, 104, 130, 0 if k < 3 else 45)
    # круглые и квадратные знаки 160 px
    def round_sign(n, x, y, s, big=80):
        box(n, x, y, 160, 160, (128, 130, 132)); d.ellipse([x + 2, y + 2, x + 157, y + 157], fill=red); d.ellipse([x + 20, y + 20, x + 139, y + 139], fill=white); txt(x + 80, y + 79, s, big, (20, 20, 22))
    round_sign('limit80', 0, 216, '80'); round_sign('limit60', 168, 216, '60')
    box('bus', 336, 216, 160, 224, blue); d.rectangle([358, 238, 473, 353], fill=white); d.rounded_rectangle([376, 262, 456, 324], 8, fill=(20, 20, 22)); d.rectangle([383, 270, 449, 292], fill=white); [d.ellipse([q, 316, q + 18, 334], fill=(20, 20, 22), outline=white, width=3) for q in (384, 430)]; txt(416, 396, 'А', 62)
    box('main', 504, 216, 160, 160, (128, 130, 132)); d.polygon([(584, 218), (662, 296), (584, 374), (506, 296)], fill=white); d.polygon([(584, 240), (640, 296), (584, 352), (528, 296)], fill=(236, 178, 20)); box('nostop', 672, 216, 160, 160, (128, 130, 132)); d.ellipse([674, 218, 829, 373], fill=red); d.ellipse([692, 236, 811, 355], fill=blue); [d.line([(710, 254 if q else 337), (793, 337 if q else 254)], fill=red, width=17) for q in (0, 1)]
    box('park', 840, 216, 160, 160, blue); d.rounded_rectangle([848, 224, 991, 367], 14, outline=white, width=5); txt(920, 298, 'P', 120)
    for i, s in enumerate(('ул. ТЕАТРАЛЬНАЯ', 'пр-т СТРОИТЕЛЕЙ', 'ул. САДОВАЯ')): box(f'street{i}', 1008, 216 + i * 56, 320, 52, (24, 60, 130)); txt(1168, 216 + i * 56 + 26, s, 30)
    # шевроны и вертикальная разметка опор
    box('stripe', 0, 448, 160, 160, white); [d.polygon([(q, 448), (q + 40, 448), (q + 40 - 160, 608), (q - 160, 608)], fill=(20, 20, 22)) for q in range(0, 400, 80)]; d.rectangle([160, 448, 335, 612], fill=(120, 122, 124)); box('reflect', 168, 448, 60, 160, (226, 90, 20)); box('white', 236, 448, 60, 160, (232, 232, 230))
    # афиши и щиты 3 x 6 м; бренды вымышленные
    def poster(n, x, y, w, h, c0, c1, title, sub, deco):
        g = np.linspace(0, 1, h)[:, None, None]; A.paste(Image.fromarray(np.uint8(np.broadcast_to(np.array(c0) * (1 - g) + np.array(c1) * g, (h, w, 3)))), (x, y)); SIGN[n] = (x, y, x + w, y + h); deco(x, y, w, h); txt(x + 28, y + h * 0.30, title, fit(title, MB, int(h * 0.20), w * 0.60), f=MB, anchor='lm'); txt(x + 30, y + h * 0.52, sub, fit(sub, 'Manrope-Medium.ttf', int(h * 0.105), w * 0.56), f='Manrope-Medium.ttf', anchor='lm')
    def cup(x, y, w, h): cx, cy = x + w - 105, y + h * 0.55; d.polygon([(cx - 58, cy - 60), (cx + 58, cy - 60), (cx + 40, cy + 80), (cx - 40, cy + 80)], fill=(250, 246, 238)); d.rectangle([cx - 64, cy - 78, cx + 64, cy - 58], fill=(92, 52, 34)); d.rectangle([cx - 50, cy - 20, cx + 50, cy + 28], fill=(176, 104, 58))
    def wave(x, y, w, h):
        for k in range(26): q = 14 + 62 * abs(np.sin(k * 0.7) * np.cos(k * 0.31)); d.rounded_rectangle([x + w - 236 + k * 8, y + h * 0.55 - q, x + w - 231 + k * 8, y + h * 0.55 + q], 2, fill=(255, 214, 90))
    def sun(x, y, w, h): d.ellipse([x + w - 210, y + 40, x + w - 60, y + 190], fill=(255, 210, 96)); d.polygon([(x + w - 300, y + h), (x + w - 170, y + 130), (x + w - 40, y + h)], fill=(40, 92, 120)); d.polygon([(x + w - 190, y + h), (x + w - 90, y + 170), (x + w, y + h)], fill=(28, 70, 98))
    def bricks(x, y, w, h): [d.rectangle([x + w - 200 + i * 62, y + h - 40 - (i * 37 % 90) - 60, x + w - 146 + i * 62, y + h], fill=(236, 236, 232)) or [d.rectangle([x + w - 192 + i * 62 + a * 16, y + h - 88 - (i * 37 % 90) + b * 20, x + w - 184 + i * 62 + a * 16, y + h - 78 - (i * 37 % 90) + b * 20], fill=(70, 110, 150)) for a in range(3) for b in range(4)] for i in range(3)]
    poster('ad0', 0, 616, 512, 256, (120, 62, 36), (60, 28, 18), 'КОФЕ «УТРО»', 'бодрит с первого глотка', cup); poster('ad1', 520, 616, 512, 256, (24, 30, 74), (74, 26, 96), 'ГОРОДСКОЕ', 'радио 101,7', wave); poster('ad2', 1040, 616, 512, 256, (38, 140, 190), (150, 206, 224), 'К ОЗЁРАМ', 'электрички выходного дня', sun); poster('ad3', 1560, 616, 480, 256, (40, 120, 92), (18, 74, 60), 'ДОМ У ПАРКА', 'сдача в этом году', bricks)
    # городские афиши 1,2 x 1,8 м
    for i, (a, b, t, s) in enumerate([((230, 90, 60), (150, 30, 50), 'ДЖАЗ', '14 июня'), ((30, 110, 130), (10, 50, 70), 'ТЕАТР', '«Маяк»'), ((240, 190, 70), (220, 120, 40), 'ЯРМАРКА', 'на набережной')]):
        x, y, w, h = 1340 + i * 200, 216, 190, 285; g = np.linspace(0, 1, h)[:, None, None]; A.paste(Image.fromarray(np.uint8(np.broadcast_to(np.array(a) * (1 - g) + np.array(b) * g, (h, w, 3)))), (x, y)); SIGN[f'poster{i}'] = (x, y, x + w, y + h); d.ellipse([x + 45, y + 110, x + 145, y + 210], fill=(250, 240, 220) if i != 2 else (190, 60, 40)); txt(x + 95, y + 52, t, 40 if len(t) < 6 else 34, f=MB); txt(x + 95, y + 250, s, 24, f='Manrope-SemiBold.ttf')
    # люки и решётка водостока
    for i, n in enumerate(('ManholeCover001', 'ManholeCover005', 'ManholeCover003')): im = Image.open(acg_path(n, 'Color')).convert('RGB').resize((140, 140), Image.LANCZOS); A.paste(im, (304 + i * 148, 448)); SIGN[f'manhole{i}'] = (304 + i * 148, 448, 444 + i * 148, 588)
    box('drain', 752, 448, 140, 140, (62, 60, 58)); [d.rounded_rectangle([762 + k * 20, 458, 772 + k * 20, 578], 4, fill=(8, 8, 8)) for k in range(7)]
    import json; json.dump({k: [v[0] / 2048, v[1] / 1024, v[2] / 2048, v[3] / 1024] for k, v in SIGN.items()}, open(os.path.join(OUT, '..', 'build', 'signs.json'), 'w'), indent=0); A.save(os.path.join(OUT, 'signs.png')); return [('signs.png', 'Game/Textures/Signs', 'color')]


# ---------------------------------------------------------------- листва
def leaves(name, minimum=2500):
    c = Image.open(acg_path(name, 'Color')).convert('RGB'); o = Image.open(acg_path(name, 'Opacity')).convert('L'); lab, n = ndimage.label(np.asarray(o) > 128); out = []
    for s in ndimage.find_objects(lab):
        h, w = s[0].stop - s[0].start, s[1].stop - s[1].start
        if h * w > minimum: b = (s[1].start, s[0].start, s[1].stop, s[0].stop); im = c.crop(b); im.putalpha(o.crop(b)); out.append(im)
    return out


def spray(lv, count, size, seed, gain, twig=(70, 58, 44), droop=0.0, n=512):
    """Ветка: прутик, боковые побеги и листья от дальних (тёмных) к ближним."""
    N = n * 2; r = np.random.default_rng(seed); im = Image.new('RGBA', (N, N), (0, 0, 0, 0)); d = ImageDraw.Draw(im); nodes = []; main = [(N / 2 + np.sin(t * 2.2) * 22, N * (0.985 - 0.80 * t)) for t in np.linspace(0, 1, 14)]; d.line(main, fill=twig + (255,), width=13)
    for k, t in enumerate(np.linspace(0.12, 1.0, 13)):
        x, y = main[min(13, int(t * 13))]; sg = 1 if k % 2 else -1; L = N * (0.42 * np.sin(np.pi * min(1, t * 0.9 + 0.12)) + 0.06); a = np.radians(sg * r.uniform(38, 66)); p = [(x + np.sin(a) * L * s, y - np.cos(a) * L * s * (1 - 0.5 * s) + droop * N * s * s) for s in np.linspace(0, 1, 7)]; d.line(p, fill=twig + (255,), width=6); nodes += [(q, a + r.normal(0, 0.5), s) for s, q in zip(np.linspace(0, 1, 7), p) if s > 0.12]
    nodes += [(q, r.normal(0, 0.9), 0.5) for q in main[3:]]; order = sorted(range(count), key=lambda _: r.random())
    for i, _ in enumerate(order):
        q, a, s = nodes[r.integers(0, len(nodes))]; depth = i / count; l = lv[r.integers(0, len(lv))]; k = size * N * r.uniform(0.75, 1.15) / l.height; w = l.resize((max(4, int(l.width * k * r.uniform(0.72, 1.0))), max(4, int(l.height * k))), Image.LANCZOS); px = np.asarray(w, np.float32).copy(); g = lin(px[..., :3] / 255) * gain * (0.34 + 0.74 * depth) * r.uniform(0.86, 1.12) * np.array([r.uniform(0.92, 1.14), 1.0, r.uniform(0.8, 1.05)]); px[..., :3] = srgb(g) * 255; w = Image.fromarray(np.uint8(np.clip(px, 0, 255)), 'RGBA')
        pad = Image.new('RGBA', (w.width, w.height * 2)); pad.paste(w, (0, 0)); w = pad.rotate(-np.degrees(a) + r.normal(0, 28), expand=True, resample=Image.BICUBIC); x, y = q[0] + r.normal(0, 14), q[1] + r.normal(0, 14); im.alpha_composite(w, (max(0, min(N - w.width, int(x - w.width / 2))), max(0, min(N - w.height, int(y - w.height / 2)))))
    return im


def foliage():
    """Атлас 2048 x 2048: сверху четыре ветки для ближних карточек и две полосы коры, снизу те же породы с мелкой густой листвой - для крупных карточек дальних LOD."""
    A = np.zeros((2048, 2048, 4), np.float32); sets = [(leaves('LeafSet004'), 420, 0.078, 1, np.array([1.05, 0.92, 0.95]), 0.05), (leaves('LeafSet010'), 300, 0.112, 2, np.array([0.72, 0.62, 0.72]), 0.02), (leaves('LeafSet001', 1500), 560, 0.055, 3, np.array([1.05, 1.10, 0.85]), 0.16), (leaves('LeafSet002'), 260, 0.12, 4, np.array([0.62, 0.62, 0.55]), 0.0)]
    for i, (l, c, s, sd, g, dr) in enumerate(sets):
        for far in (0, 1):
            im = np.asarray(spray(l, int(c * (2.7 if far else 1)), s * (0.50 if far else 1), sd + 10 * far, g, droop=dr).resize((512, 512), Image.LANCZOS), np.float32) / 255; al = im[..., 3]; rgb = lin(im[..., :3]) * al[..., None]
            # растекание цвета под прозрачность: иначе дальние мипы темнеют по краям
            w = al.copy(); acc = rgb.copy(); tot = al.copy()
            for sg in (1.5, 4, 12, 40): acc += 0.02 * ndimage.gaussian_filter(rgb, (sg, sg, 0)); tot += 0.02 * ndimage.gaussian_filter(w, sg)
            y, x = (1024, i * 512) if far else (i // 2 * 512, i % 2 * 512); A[y:y + 512, x:x + 512, :3] = srgb(acc / np.maximum(tot, 1e-4)[..., None]); A[y:y + 512, x:x + 512, 3] = al
    b1 = flatten(lin(img('Bark001')), 200) * 0.75; b2 = lin(img('Bark009')); m = noise(1024, 1024, 14, 5, 3); dark = (ndimage.zoom(np.random.default_rng(2).random((46, 9)), (1024 / 46, 1024 / 9), order=1)[:1024, :1024] > 0.80); b2 = b2 / b2.mean() * np.array([0.62, 0.61, 0.57]); b2 = np.where(ndimage.gaussian_filter(dark.astype(float), (2, 8))[..., None] > 0.5, 0.05, b2) * (0.8 + 0.4 * m[..., None])
    A[:1024, 1024:1536, :3] = srgb(b1[:, :512]); A[:1024, 1536:, :3] = srgb(b2[:, :512]); A[:1024, 1024:, 3] = 1; A = A[:1536]  # нижняя четверть не нужна
    Image.fromarray(np.uint8(np.clip(A, 0, 1) * 255 + 0.5), 'RGBA').save(os.path.join(OUT, 'foliage.png')); return [('foliage.png', 'Game/Textures/Foliage', 'colora')]


def run(a): textures.ACG = fc.ACG[0] = a[0]; return globals()[a[1]](*a[2:])


USED = 'Asphalt028A Asphalt031 Grass001 Grass004 PavingStones037 Concrete037 ManholeCover001 ManholeCover003 ManholeCover005 LeafSet001 LeafSet002 LeafSet004 LeafSet010 Bark001 Bark009 Asphalt025B Bricks059 Bricks082A Bricks093 Concrete034 CorrugatedSteel005 Granite002A Granite002B Granite003A Plaster001 Plaster002'.split()
if __name__ == '__main__':
    J = [(sys.argv[1], n) for n in ('surfaces', 'signs', 'foliage')] + [(sys.argv[1], 'road_mask', v) for v in range(3)]
    if len(sys.argv) > 2: J = [j for j in J if j[1] in sys.argv[2:]]
    with ProcessPoolExecutor(4) as ex: done = [e for r in ex.map(run, J) for e in r]
    done += [(f'facade_{n}_{k}.png', f'Game/Textures/Facade_{n}_{k}', t) for n in ('new', 'old', 'biz') for k, t in (('c', 'color'), ('n', 'normal'), ('m', 'linear'))] if len(sys.argv) == 2 else []
    textures.register(done, USED)
