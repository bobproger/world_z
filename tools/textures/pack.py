"""Готовит текстуры мира: pack.py <сканы MatSynth> <raw мира> <выход PNG>. Затем их сжимает encode.mjs."""
import json, math, os, sys
from concurrent.futures import ProcessPoolExecutor
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
Image.MAX_IMAGE_PIXELS = None
SRC, RAW, OUT = sys.argv[1:4]
lin = lambda c: np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
srgb = lambda c: np.where(c <= .0031308, c * 12.92, 1.055 * np.clip(c, 1e-9, None) ** (1 / 2.4) - .055)

# id: (скан, сторона px, ширина м, обработка). neutral — цвет задаёт вершина, скан хранит только рисунок.
SCANS = {
    'asphalt': ('acg_asphalt_015', 2048, 1.6, dict(gain=.80, sat=.55)),
    'asphalt_new': ('th_gravel_stones', 1024, 1.4, dict(gain=.95, sat=.6)),
    'grit': ('th_gravel_concrete_002', 1024, 1.0, dict(gain=.62, sat=.85)),
    'plaster': ('th_plastered_wall', 1024, 2.2, dict(neutral=1.0, contrast=1.5)),
    'plaster_old': ('acg_concrete_039', 1024, 1.9, dict(gain=1.55, sat=.55)),
    'aggregate': ('acg_concrete_018', 1024, .55, dict(gain=.72, sat=.55)),
    'plinth': ('th_concrete_wall_007', 1024, 2.0, dict(gain=1.9, sat=.7)),
    'concrete': ('acg_concrete_037', 1024, 1.0, dict(gain=.95, sat=.45)),
    'soil': ('ms_ground_0021__grass_002', 2048, 2.2, dict(gain=1.0, sat=.55, hue=(.92, 1.03, .80), rough=(.86, .25))),
    'painted': ('th_dirty_concrete', 1024, 1.6, dict(neutral=.35, contrast=.45, flat=.30)),
    'rust': ('acg_rust_003', 1024, .9, dict(gain=1.35, sat=.80)),
    'bark_rough': ('acg_bark_012', 1024, .5, dict(gain=.55, sat=.55)),
    'bark_smooth': ('acg_bark_007', 1024, .5, dict(gain=.55, sat=.5)),
    'bark_birch': ('acg_bark_009', 1024, .5, dict(gain=.80, sat=.40, lent=True)),
}


def load(name, m, size, mode='RGB'):
    im = Image.open(f'{SRC}/{name}/{m}.png')
    if mode == 'L':
        a = np.asarray(im).astype(np.float32)
        a = a[..., 0] if a.ndim == 3 else a
        a /= 65535 if a.max() > 255 else 255
        return cv2.resize(a, (size, size), interpolation=cv2.INTER_AREA)
    a = np.asarray(im.convert(mode)).astype(np.float32) / 255
    return cv2.resize(a, (size, size), interpolation=cv2.INTER_AREA)


def scan(id):
    name, S, size, o = SCANS[id]
    full = np.asarray(Image.open(f'{SRC}/{name}/basecolor.png').convert('RGB')).astype(np.float32) / 255
    c = cv2.resize(lin(full).astype(np.float32), (S, S), interpolation=cv2.INTER_AREA)  # среднее берём в линейном пространстве
    lum = c @ np.array([.2126, .7152, .0722], np.float32)
    c = lum[..., None] + (c - lum[..., None]) * o.get('sat', 1)
    out = dict(size=size)
    if 'neutral' in o:
        m = c.mean((0, 1))
        c = (c / m) ** o.get('contrast', 1)
        c = c / c.mean((0, 1))
        c = (c * o['neutral'] + c.mean(2, keepdims=True) * (1 - o['neutral'])) * .5
    else:
        c = c * o.get('gain', 1)
    c = c * np.array(o.get('hue', (1, 1, 1)), np.float32)
    if o.get('lent'):  # берёста: поперечные чечевички и чёрные расщелины поверх настоящего скана коры
        rng = np.random.default_rng(21)
        m = np.zeros((S, S), np.uint8)
        for _ in range(230):
            x, y, L = rng.uniform(0, S), rng.uniform(0, S), S * rng.lognormal(-3.6, .7)
            for ox in (-S, 0, S):
                for oy in (-S, 0, S):
                    cv2.ellipse(m, (int(x + ox), int(y + oy)), (int(min(L, S * .16)), max(1, int(rng.uniform(.6, 2.6)))), 0, 0, 360, int(rng.uniform(120, 255)), -1, cv2.LINE_AA)
        big = np.zeros((S, S), np.float32)
        yy, xx = np.mgrid[0:S, 0:S] / S
        warp = cv2.resize(rng.random((24, 24)).astype(np.float32), (S, S), interpolation=cv2.INTER_CUBIC) - .5
        for x, y, a, b in ((.22, .3, .13, .055), (.7, .72, .16, .07), (.48, .05, .06, .03)):
            dx, dy = np.abs((xx - x + .5) % 1 - .5), np.abs((yy - y + .5) % 1 - .5)
            big = np.maximum(big, np.clip((1 - dx / a - dy / b + warp * 1.1) * 3, 0, 1))
        k = np.maximum(cv2.GaussianBlur(m, (0, 0), 1.1) / 255., big)[..., None]
        c = c * (1 - k) + c * np.array([.10, .09, .08], np.float32) * k
    n = load(name, 'normal', S) * 2 - 1
    n[..., 1] *= -1  # OpenGL → рост v вниз по изображению (flipY = false)
    n *= np.array([1, 1, 1]) / np.linalg.norm(n, axis=2, keepdims=True).clip(1e-3)
    r, h = load(name, 'roughness', S, 'L'), load(name, 'height', S, 'L')
    lo, hi = np.percentile(h, (1, 99))
    h = np.clip((h - lo) / max(hi - lo, 1e-4), 0, 1)
    if 'rough' in o:  # среднее и размах: у составных сканов шероховатость сдвинута
        r = o['rough'][0] + (r - r.mean()) * o['rough'][1]
    if 'flat' in o:  # краска ложится слоем: рельеф основания сглажен
        n[..., :2] *= o['flat']
        h = .5 + (h - .5) * o['flat']; r = .42 + (r - r.mean()) * .5
    # Срезаем только низкочастотный рельеф: он нужен геометрии, а в шейдере выдаёт повтор плитки.
    h = np.clip(h - cv2.GaussianBlur(np.pad(h, S // 4, 'wrap'), (0, 0), S / 14)[S // 4:-S // 4, S // 4:-S // 4] + .5, 0, 1)
    nrh = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, r, h], -1)
    Image.fromarray((srgb(np.clip(c, 0, 1)) * 255 + .5).astype('u1')).save(f'{OUT}/s_{id}_c.png', compress_level=1)
    Image.fromarray((np.clip(nrh, 0, 1) * 255 + .5).astype('u1'), 'RGBA').save(f'{OUT}/s_{id}_n.png', compress_level=1)
    return id, dict(color=f'tex/s_{id}_c.ktx2', nrh=f'tex/s_{id}_n.ktx2', size=size), [round(float(v), 3) for v in (c.mean(), r.mean())]


# --- листья ----------------------------------------------------------------
def outline(kind, a, rng):
    """Полярный контур листа: a = 0 — верхушка. Зубцы по краю, лопасти у клёна, сердцевидное основание у липы."""
    b = np.abs(a)
    if kind == 'maple':
        r = .30 + 0 * a
        for c, w, h in ((0, .34, .70), (.95, .30, .62), (1.95, .30, .40)):
            r = np.maximum(r, h * np.exp(-np.abs((b - c) / w) ** 1.35) + .22)
        r += .035 * np.abs(((b * 7.5) % 1) - .5) * (b < 2.5)
        return r * np.clip((math.pi - b) / .35, .35, 1)
    if kind == 'broad':
        r = .60 + .26 * np.exp(-(b / .55) ** 2) + .10 * np.exp(-((b - 2.2) / .6) ** 2)
        r *= 1 - .45 * np.exp(-((math.pi - b) / .28) ** 2)
        return r + .022 * np.abs(((b * 11) % 1) - .5)
    r = .43 + .44 * np.exp(-(b / .50) ** 2) + .10 * np.exp(-((b - 2.0) / .7) ** 2)
    return r * (1 - .20 * np.exp(-((math.pi - b) / .3) ** 2)) + .030 * np.abs(((b * 12) % 1) - .5)


def leaf(kind, S, rng, tone, decay=0.0):
    """Один лист S×S: линейный цвет, нормаль XY, просвет, альфа."""
    y, x = np.mgrid[0:S, 0:S].astype(np.float32)
    x, y = (x + .5) / S * 2 - 1, 1 - (y + .5) / S * 2
    y = y + .04
    x = x - .10 * rng.uniform(-1, 1) * (y ** 2)
    a, r = np.arctan2(x, y), np.hypot(x, y)
    R = outline(kind, a, rng) * 1.02
    alpha = np.clip((R - r) * S * .35 + .5, 0, 1)
    vein = np.exp(-np.abs(x) * S / 3.2) * (y < R)
    if kind == 'maple':
        for c in (.95, 1.95):
            for s in (-1, 1):
                d = np.abs(x * math.cos(c) * s - y * math.sin(c)) if s > 0 else np.abs(-x * math.cos(c) - y * math.sin(c))
                t = x * math.sin(c) * s + y * math.cos(c)
                vein = np.maximum(vein, np.exp(-d * S / 3.0) * (t > 0))
    k = 7 if kind != 'maple' else 11
    side = ((y - np.abs(x) * .85) * k) % 1
    sec = np.exp(-np.minimum(side, 1 - side) * S / k / 1.6) * .40
    fine = cv2.GaussianBlur(rng.random((S, S)).astype(np.float32), (0, 0), S / 90) - .5
    vein = np.maximum(vein, sec)
    blot = cv2.resize(rng.random((5, 5)).astype(np.float32), (S, S), interpolation=cv2.INTER_CUBIC)
    c = np.array(tone, np.float32) * (1 + .22 * (blot[..., None] - .5) + 1.1 * fine[..., None])
    c = c * (1 + .26 * vein[..., None] * np.array([1.2, 1, .7]))
    c *= (.86 + .22 * (r / R))[..., None]
    if decay:
        m = np.clip((blot * 1.2 + r / R * .55 - 1.05 + decay) * 4, 0, 1)[..., None]
        c = c * (1 - m) + np.array([.085, .042, .018]) * (1 + 2 * fine[..., None]) * m
    h = -.30 * np.abs(x) + .05 * vein - .25 * y ** 2 * rng.uniform(0, 1)
    h = cv2.GaussianBlur(h.astype(np.float32), (0, 0), S / 180)
    gx, gy = cv2.Sobel(h, cv2.CV_32F, 1, 0, ksize=3) * S / 16, cv2.Sobel(h, cv2.CV_32F, 0, 1, ksize=3) * S / 16
    return np.dstack([np.clip(c, 0, 1), np.clip(-gx, -.8, .8), np.clip(-gy, -.8, .8), alpha])


def comp(dst, src, cx, cy, ang, size, shade=1.0, turn=0.0, tip=0.0):
    """Накладывает лист на атлас с поворотом: снизу ложится мягкая тень от верхних листьев."""
    S = src.shape[0]
    k = size / S
    ca, sa = math.cos(ang) * k, math.sin(ang) * k
    ax, ay = math.cos(turn), math.cos(tip)  # лист развёрнут к нам не плоско: виден уже и короче
    M = np.array([[ca * ax, -sa * ay, 0], [sa * ax, ca * ay, 0]], np.float32)
    M[:, 2] = np.array([cx, cy]) - M[:, :2] @ np.array([S / 2, S / 2])
    H, W = dst.shape[:2]
    w = cv2.warpAffine(src, M, (W, H), flags=cv2.INTER_AREA)
    a = w[..., 5:6]
    sh = cv2.GaussianBlur(a[..., 0], (0, 0), max(1, size * .035))
    dst[..., :3] *= (1 - .38 * np.roll(sh, 3, 0))[..., None]
    lean = np.array([math.sin(turn), math.sin(tip)]) * .85
    n = np.clip(w[..., 3:5] * .8 + lean * a, -.88, .88) @ np.array([[math.cos(ang), math.sin(ang)], [-math.sin(ang), math.cos(ang)]], np.float32)
    dst[..., :3] = dst[..., :3] * (1 - a) + w[..., :3] * a * shade
    dst[..., 3:5] = dst[..., 3:5] * (1 - a) + n * a
    dst[..., 5:6] = np.maximum(dst[..., 5:6], a)


def bleed(im, it=24):
    """Цвет листа растекается под прозрачные края, чтобы mip-уровни не темнели."""
    c, a = im[..., :3] * im[..., 5:6], im[..., 5].copy()
    out, w = c.copy(), a.copy()
    k = 3
    for _ in range(it):
        cb, wb = cv2.blur(out, (k, k)), cv2.blur(w, (k, k))
        m = w < .02
        out[m], w[m] = cb[m], wb[m]
        k = min(65, k * 2 + 1)
    f = np.clip(w, 1e-4, None)[..., None]
    im[..., :3] = np.where(a[..., None] > .98, im[..., :3], out / f)
    return im


def save_foliage(id, im, normal=True):
    im = bleed(im)
    rgba = np.dstack([srgb(np.clip(im[..., :3], 0, 1)), im[..., 5]])
    Image.fromarray((rgba * 255 + .5).astype('u1'), 'RGBA').save(f'{OUT}/f_{id}_c.png', compress_level=1)
    d = dict(color=f'tex/f_{id}_c.ktx2')
    if normal:
        n = np.dstack([im[..., 3], im[..., 4], np.sqrt(np.clip(1 - im[..., 3] ** 2 - im[..., 4] ** 2, .1, 1))])
        Image.fromarray(((n * .5 + .5) * 255 + .5).astype('u1')).save(f'{OUT}/f_{id}_n.png', compress_level=1)
        d['normal'] = f'tex/f_{id}_n.ktx2'
    return id, d, None


TONES = dict(broad=(.050, .088, .022), maple=(.064, .102, .020), small=(.066, .104, .028))


def twigs(kind):
    """Четыре веточки в атласе 2×2: побег, черешки и листья, перекрывающие друг друга."""
    rng = np.random.default_rng(dict(broad=1, maple=2, small=3)[kind])
    C = 512
    A = np.zeros((C * 2, C * 2, 6), np.float32)
    lib = [leaf(kind, 256, rng, np.array(TONES[kind]) * rng.uniform(.72, 1.35) * np.array([rng.uniform(.85, 1.35), 1, 1])) for _ in range(9)]
    for q in range(4):
        T = np.zeros((C, C, 6), np.float32)
        lean = rng.uniform(-.28, .28)
        stem = [(C * (.5 + lean * t ** 1.6 * .6 + .012 * math.sin(t * 9 + q)), C * (.985 - .90 * t)) for t in np.linspace(0, 1, 30)]
        im = np.zeros((C, C), np.uint8)
        L = []
        big = dict(broad=.108, maple=.135, small=.070)[kind]
        shoots = [(stem, 0.0, dict(broad=13, maple=10, small=19)[kind])]
        for i in range(10):  # боковые побеги: лист на ветке 5–8 см
            t = .12 + .72 * i / 9
            x, y = stem[int(t * 29)]
            s = 1 if i % 2 else -1
            a0 = s * rng.uniform(.65, 1.05) + lean * .5
            ln = C * (.40 - .22 * t) * rng.uniform(.8, 1.15)
            sh = [(x + math.sin(a0 - s * .35 * u) * ln * u, y - math.cos(a0 - s * .35 * u) * ln * u) for u in np.linspace(0, 1, 30)]
            shoots.append((sh, a0 - s * .2, dict(broad=9, maple=7, small=14)[kind]))
            for j in range(29):
                cv2.line(im, tuple(int(v * 8) for v in sh[j]), tuple(int(v * 8) for v in sh[j + 1]), 255, 2, cv2.LINE_AA, 3)
        for line, a0, n1 in shoots:
            for i in range(n1):
                t = .14 + .84 * i / (n1 - 1)
                x, y = line[int(t * 29)]
                s = (1 if i % 2 else -1)
                ang = a0 + s * (1.10 - .85 * t) + rng.normal(0, .28)
                pl = C * big * rng.uniform(.18, .40)
                sz = C * big * rng.uniform(.72, 1.18) * (1.05 - .25 * t)
                bx, by = x + math.sin(ang) * pl, y - math.cos(ang) * pl
                cv2.line(im, (int(x * 8), int(y * 8)), (int(bx * 8), int(by * 8)), 255, 1, cv2.LINE_AA, 3)
                L.append((bx + math.sin(ang) * sz * .44, by - math.cos(ang) * sz * .44, ang, sz, .62 + .62 * rng.random(), rng.normal(0, .55), rng.normal(0, .42)))
        n = len(L)
        for i in range(29):
            a, b = stem[i], stem[i + 1]
            cv2.line(im, (int(a[0] * 8), int(a[1] * 8)), (int(b[0] * 8), int(b[1] * 8)), 255, max(1, int(5 - 4 * i / 29)), cv2.LINE_AA, 3)
        T[..., :3] = np.array([.075, .055, .028]); T[..., 5] = im / 255.
        for j in rng.permutation(n):
            x, y, ang, sz, sh, tu, tp = L[j]
            comp(T, lib[rng.integers(0, 9)], np.clip(x, sz * .5, C - sz * .5), np.clip(y, sz * .5, C - sz * .5), ang, sz, sh, np.clip(tu, -1.05, 1.05), np.clip(tp, -.9, .9))
        T[:4], T[-4:], T[:, :4], T[:, -4:] = [np.where(np.arange(6) == 5, 0, v) for v in (T[:4], T[-4:], T[:, :4], T[:, -4:])]
        T[C - 5:, C // 2 - 4:C // 2 + 4, 5] = 1
        A[q // 2 * C:(q // 2 + 1) * C, q % 2 * C:(q % 2 + 1) * C] = T
    return save_foliage(kind, A)


def grass(_):
    """Восемь травинок в столбцах атласа: продольные жилки, желтеющие кончики, две сухие."""
    rng = np.random.default_rng(9)
    H, W = 512, 256
    A = np.zeros((H, W, 6), np.float32)
    v = (np.arange(H) + .5) / H  # 0 — кончик
    for k in range(8):
        w = W // 8
        u = (np.arange(w) + .5) / w * 2 - 1
        base = np.array([(.070, .130, .022), (.085, .150, .026), (.055, .110, .020), (.100, .150, .035), (.075, .140, .020), (.060, .105, .026), (.24, .19, .085), (.17, .15, .055)][k])
        streak = cv2.resize(rng.random((9, w)).astype(np.float32), (w, H), interpolation=cv2.INTER_CUBIC)
        c = base * (1 + .40 * (streak[..., None] - .5) + .35 * np.exp(-(u / .13) ** 2)[None, :, None])
        tip = np.clip((.20 - v) / .20, 0, 1)[:, None, None] * rng.uniform(.2, .9)
        c = c * (1 - tip) + np.array([.25, .19, .075]) * tip
        c *= (.55 + .45 * np.clip((1 - v) / .5, 0, 1))[:, None, None]
        A[:, k * w:(k + 1) * w, :3] = c
    A[..., 5] = 1
    return save_foliage('grass', A, False)


def litter(_):
    rng = np.random.default_rng(12)
    C = 256
    A = np.zeros((C * 4, C * 4, 6), np.float32)
    for q in range(16):
        kind = ('broad', 'maple', 'small')[q % 3]
        tone = [(.26, .17, .045), (.17, .095, .035), (.105, .062, .030), (.30, .23, .075), (.095, .095, .030), (.19, .085, .030)][rng.integers(0, 6)]
        T = np.zeros((C, C, 6), np.float32)
        T[..., :3] = tone
        cv2.line(T_a := np.zeros((C, C), np.uint8), (C // 2, C - 8), (C // 2 + int(rng.integers(-6, 7)), C // 2), 255, 3, cv2.LINE_AA)
        T[..., 5] = T_a / 255.
        comp(T, leaf(kind, 256, rng, tone, decay=rng.uniform(0, .55)), C / 2, C * .47, rng.normal(0, .15), C * .92)
        A[q // 4 * C:(q // 4 + 1) * C, q % 4 * C:(q % 4 + 1) * C] = T
    return save_foliage('litter', A)


FONT = '/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf'
font = lambda s, b=True: ImageFont.truetype(FONT % ('-Bold' if b else ''), s)


def papers(_):
    """Объявления на доске и таблички. Тексты и номера вымышлены."""
    rng = np.random.default_rng(3)
    W = Image.new('RGB', (1024, 1024), (205, 200, 188))
    heads = ['ОБЪЯВЛЕНИЕ', 'Уважаемые жильцы!', 'СУББОТНИК', 'Проверка\nсчётчиков', 'ПРОПАЛ КОТ', 'График уборки', 'СДАМ ГАРАЖ', 'Замена труб', 'Собрание\nжильцов']
    for i in range(16):
        base = [(226, 222, 210), (214, 208, 188), (228, 214, 170), (206, 214, 218)][rng.integers(0, 4)]
        P = Image.new('RGB', (256, 256), base)
        d = ImageDraw.Draw(P)
        y = 18
        for l in heads[i % 9].split('\n'):
            d.text((128, y + 12), l, font=font(22), fill=(40, 38, 46), anchor='mm'); y += 28
        while y < 200:
            x = 18
            while x < 225 and not (rng.random() < .07 and x > 60):
                w = int(rng.integers(8, 38)); d.rectangle((x, y + 6, min(232, x + w), y + 10), fill=(88, 86, 92)); x += w + 6
            y += 15
        if i % 3 == 0:  # отрывные полоски
            for k in range(9):
                d.line((k * 28 + 2, 212, k * 28 + 2, 256), fill=(120, 118, 112))
        W.paste(P, (i % 4 * 256, i // 4 * 256))
    a = np.asarray(W).astype(np.float32) / 255
    st = cv2.resize(rng.random((24, 24)).astype(np.float32), (1024, 1024), interpolation=cv2.INTER_CUBIC)
    a *= (.80 + .22 * st)[..., None] * np.array([1, .985, .95])
    Image.fromarray((np.clip(a, 0, 1) * 255).astype('u1')).save(f'{OUT}/s_paper_c.png')
    S = Image.new('RGB', (1024, 1024), (196, 194, 186))
    d = ImageDraw.Draw(S)
    names = ['Не\nпарковать!', 'Осторожно:\nлистопад', 'Берегите\nтепло', '1', '2', '3', '4', 'НЕ ВЛЕЗАЙ\nУБЬЁТ', 'Двор', 'ул. Садовая\n7', 'ул. Садовая\n9', 'ул. Садовая\n11', 'Кв. 1–20', 'Кв. 21–40', 'Кв. 41–60', 'Кв. 61–80']
    for i, t in enumerate(names):
        x, y = i % 4 * 256, i // 4 * 256
        bg, fg = ((28, 62, 118), (226, 226, 220)) if 3 <= i <= 6 or i in (9, 10, 11) else ((214, 178, 40), (30, 28, 26)) if i == 7 else ((206, 204, 196), (34, 40, 52))
        d.rectangle((x, y, x + 255, y + 255), fill=bg); d.rectangle((x + 8, y + 8, x + 247, y + 247), outline=fg, width=4)
        f = font(120 if len(t) == 1 else 34 if len(max(t.split('\n'), key=len)) < 11 else 30)
        d.multiline_text((x + 128, y + 128), t, font=f, fill=fg, anchor='mm', align='center', spacing=8)
    b = np.asarray(S).astype(np.float32) / 255
    b *= (.82 + .2 * st)[..., None]
    Image.fromarray((np.clip(b, 0, 1) * 255).astype('u1')).save(f'{OUT}/s_signs_c.png')
    n = np.full((256, 256, 4), 128, np.uint8); n[..., 2] = 175
    Image.fromarray(n, 'RGBA').save(f'{OUT}/s_flat_n.png')
    return 'paper', None, None


def misc(_):
    """Грязь на стекле — из яркости скана бетона, растянутая в подтёки; кирпич трубы рисуем с раствором."""
    g = load('th_dirty_concrete', 'basecolor', 512).mean(2)
    g = (g - g.min()) / (g.max() - g.min())
    s = cv2.resize(cv2.blur(np.tile(g, (2, 1)), (3, 61))[256:768], (512, 512))
    s = (s - s.min()) / (s.max() - s.min())
    Image.fromarray((np.clip(1 - .55 * g - .5 * s + .1, 0, 1) * 255).astype('u1')).convert('RGB').save(f'{OUT}/window_dirt.png')
    rng = np.random.default_rng(6)
    c, h = np.zeros((512, 512, 3), np.float32), np.zeros((512, 512), np.float32)
    c[:] = (.28, .26, .235)
    for r in range(8):
        for q in range(-1, 5):
            x, y = int(q * 128 + (r % 2) * 64), r * 64
            t = np.array([.26, .085, .045]) * rng.uniform(.6, 1.3)
            for xx in (x, ):
                a, b = max(0, xx + 5), min(512, xx + 123)
                if b > a:
                    c[y + 5:y + 59, a:b] = t; h[y + 5:y + 59, a:b] = 1
    nz = cv2.GaussianBlur(rng.random((512, 512)).astype(np.float32), (0, 0), 1.6) - .5
    c *= (1 + 1.6 * nz)[..., None]; h = cv2.GaussianBlur(h, (0, 0), 1.8) + nz * .5
    gx, gy = cv2.Sobel(h, cv2.CV_32F, 1, 0) * .35, cv2.Sobel(h, cv2.CV_32F, 0, 1) * .35
    Image.fromarray((srgb(np.clip(c, 0, 1)) * 255).astype('u1')).save(f'{OUT}/s_brick_c.png')
    Image.fromarray((np.clip(np.dstack([.5 - gx * .5, .5 - gy * .5, np.full_like(h, .88), h.clip(0, 1)]), 0, 1) * 255).astype('u1'), 'RGBA').save(f'{OUT}/s_brick_n.png')
    return 'misc', None, None


def masks(_):
    for m in ('ground', 'walls'):
        os.link(f'{RAW}/mask_{m}.png', f'{OUT}/mask_{m}.png') if not os.path.exists(f'{OUT}/mask_{m}.png') else None
    return 'masks', None, None


def run(j):
    return j[0](j[1])


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    for m in ('ground', 'walls'):
        if os.path.exists(f'{OUT}/mask_{m}.png'):
            os.unlink(f'{OUT}/mask_{m}.png')
    J = [(scan, k) for k in SCANS] + [(twigs, k) for k in TONES] + [(grass, 0), (litter, 0), (papers, 0), (misc, 0), (masks, 0)]
    only = sys.argv[4:]
    J = [j for j in J if not only or str(j[1]) in only or j[0].__name__ in only]
    M = dict(scans={}, foliage={})
    with ProcessPoolExecutor(4) as ex:
        for (f, _), (k, d, info) in zip(J, ex.map(run, J)):
            if d:
                M['scans' if f is scan else 'foliage'][k] = d
            if info:
                print(k, 'среднее альбедо, шероховатость', *info)
    if only:
        sys.exit()
    for k, n, s in (('brick', 's_brick_n', 1.0), ('paper', 's_flat_n', 1.0), ('signs', 's_flat_n', 1.0)):
        M['scans'][k] = dict(color=f'tex/s_{k}_c.ktx2', nrh=f'tex/{n}.ktx2', size=s)
    M['images'] = dict(windowDirt='tex/window_dirt.ktx2')
    tint = 2.0
    M['surfaces'] = {
        'asphalt': dict(light='ground', a='asphalt', tint=0xe2dfd8, b='asphalt_new', c='grit', blend='ground', puddles=True, parallax=True, antiTile=True, normal=1.0, specularOpen=.35),
        'soil': dict(light='ground', a='soil', antiTile=True, parallax=True, normal=.9, wet=.10),
        'plaster': dict(light='wall', a='plaster', b='plaster_old', c='aggregate', blend='wall', gain=tint, antiTile=True, normal=1.1),
        'plinth': dict(light='wall', a='plinth', b='aggregate', blend='wall', antiTile=True, normal=1.2),
        'concrete': dict(light='probe', a='concrete', normal=1.1, vertexTint=True),
        'painted': dict(light='probe', a='painted', gain=tint, rough=[0, 1], vertexTint=True),
        'rust': dict(light='probe', a='rust', normal=.8, metal=.12, vertexTint=True),
        'interior': dict(light='probe', a='plaster', gain=tint, detail=False),
        'brick': dict(light='probe', a='brick', detail=False),
        'paper': dict(light='probe', a='paper', detail=False), 'signs': dict(light='probe', a='signs', detail=False),
        'bark_rough': dict(light='probe', a='bark_rough', normal=1.3), 'bark_smooth': dict(light='probe', a='bark_smooth', normal=1.0), 'bark_birch': dict(light='probe', a='bark_birch', normal=.8),
    }
    for f in sorted(os.listdir(OUT)):  # машины: один атлас на модель, готовит tools/world/cars.py
        if f.startswith('s_car_') and f.endswith('_c.png'):
            k = f[2:-6]
            M['scans'][k] = dict(color=f'tex/s_{k}_c.ktx2', nrh=f'tex/s_{k}_n.ktx2', size=1.0)
            M['surfaces'][k] = dict(light='probe', a=k, atlas=True, detail=False, specularOpen=.25)
    M['leaves'] = {
        'leaf_broad': dict(set='broad', kind='tree', transmission=0x9db83a), 'leaf_maple': dict(set='maple', kind='tree', transmission=0xb0c23a), 'leaf_small': dict(set='small', kind='tree', transmission=0xa6bf46),
        'grass': dict(set='grass', kind='grass', transmission=0xa8c050, alphaTest=.1, a2c=False), 'litter': dict(set='litter', kind='litter', transmission=0xc08040, sway=0, roughness=.6),
    }
    json.dump(M, open(f'{OUT}/materials.json', 'w'), indent=1)
