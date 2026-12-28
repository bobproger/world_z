"""Готовит текстуры мира: pack.py <сканы MatSynth> <raw мира> <выход PNG>. Затем их сжимает encode.mjs."""
import json, math, os, sys
from concurrent.futures import ProcessPoolExecutor
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import flora
Image.MAX_IMAGE_PIXELS = None
SRC, RAW, OUT = sys.argv[1:4]
lin = lambda c: np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
srgb = lambda c: np.where(c <= .0031308, c * 12.92, 1.055 * np.clip(c, 1e-9, None) ** (1 / 2.4) - .055)

# id: (скан, сторона px, ширина м, обработка). neutral — цвет задаёт вершина, скан хранит только рисунок.
# Имя с приставкой ph: — набор Poly Haven 1K в .cache/ph, остальные — 4K-карты MatSynth в .cache/ms.
SCANS = {
    'asphalt': ('acg_asphalt_020_s', 2048, 1.25, dict(gain=.62, sat=.55, hue=(1.05, 1.0, .93))),
    'asphalt_new': ('acg_asphalt_025_b', 1024, 1.3, dict(gain=1.05, sat=.5, hue=(1.04, 1.0, .95))),
    'asphalt_raw': ('acg_asphalt_021', 2048, 2.1, dict(gain=.62, sat=.5, hue=(1.05, 1.0, .92))),
    'grit': ('th_gravel_concrete_002', 1024, 1.0, dict(gain=.62, sat=.85)),
    'plaster': ('th_plastered_wall', 1024, 2.2, dict(neutral=1.0, contrast=1.5)),
    'plaster_old': ('acg_concrete_039', 1024, 1.9, dict(gain=1.55, sat=.55)),
    'aggregate': ('acg_concrete_018', 1024, .55, dict(gain=.72, sat=.55)),
    'plinth': ('th_concrete_wall_007', 1024, 2.0, dict(gain=1.9, sat=.7)),
    'concrete': ('acg_concrete_037', 1024, 1.0, dict(gain=.95, sat=.45)),
    'concrete_old': ('th_gravel_concrete_002', 1024, 1.0, dict(gain=1.55, sat=.42, hue=(1.02, 1.0, .95))),
    'soil': ('ph:brown_mud_02', 1024, 1.5, dict(gain=1.12, sat=1.0, hue=(1.08, 1.0, .88))),
    'turf': ('ph:forrest_ground_01', 1024, 1.25, dict(gain=.40, sat=.95, hue=(.90, 1.02, .66), rough=(.88, .5))),
    'leafmat': ('ph:forest_leaves_03', 1024, 1.6, dict(gain=1.7, sat=.80)),
    'moss': ('ph:concrete_moss', 1024, 1.1, dict(gain=1.05, sat=.85, hue=(.98, .98, .85), rough=(.92, .4))),
    'painted': ('th_dirty_concrete', 1024, 1.6, dict(neutral=.35, contrast=.45, flat=.30)),
    'rust': ('acg_rust_003', 1024, .9, dict(gain=1.35, sat=.80)),
    'bark_rough': ('ph:bark_brown_01', 1024, 1.0, dict(gain=.62, sat=.42, hue=(1.02, 1.0, .96), even=True, cavity=.45)),
    'bark_smooth': ('cgbc_bark_001', 1024, .70, dict(gain=.44, sat=.50, hue=(1.04, 1.0, .92))),
    'bark_brown': ('ph:bark_brown_02', 1024, 1.0, dict(gain=.70, sat=.60, hue=(1.05, 1.0, .92), even=True, cavity=.30)),
    'bark_birch': ('acg_bark_009', 1024, .5, dict(gain=.80, sat=.40, lent=True)),
}
PH = {'basecolor': 'diff_1k.jpg', 'normal': 'nor_gl_1k.jpg', 'roughness': 'rough_1k.jpg', 'height': 'disp_1k.png'}
path = lambda name, m: f'.cache/ph/{name[3:]}_{PH[m]}' if name.startswith('ph:') else f'{SRC}/{name}/{m}.png'


def load(name, m, size, mode='RGB'):
    im = Image.open(path(name, m))
    if mode == 'L':
        a = np.asarray(im).astype(np.float32)
        a = a[..., 0] if a.ndim == 3 else a
        a /= 65535 if a.max() > 255 else 255
        return cv2.resize(a, (size, size), interpolation=cv2.INTER_AREA)
    a = np.asarray(im.convert(mode)).astype(np.float32) / 255
    return cv2.resize(a, (size, size), interpolation=cv2.INTER_AREA)


def scan(id):
    name, S, size, o = SCANS[id]
    full = np.asarray(Image.open(path(name, 'basecolor')).convert('RGB')).astype(np.float32) / 255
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
    if 'even' in o:  # на снимке ствола одна сторона освещена сильнее: выравниваем по столбцам, свет даёт сама игра
        y = cv2.GaussianBlur(np.pad(c.mean((0, 2)), S // 4, 'wrap')[None], (0, 0), S / 24)[0, S // 4:-S // 4]
        c = c * (y.mean() / y)[None, :, None] ** .85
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
    if 'cavity' in o:  # в щелях коры копится пыль и не доходит рассеянный свет
        c = c * (1 - o['cavity'] + o['cavity'] * np.clip(h * 1.7, 0, 1))[..., None]
    nrh = np.stack([n[..., 0] * .5 + .5, n[..., 1] * .5 + .5, r, h], -1)
    Image.fromarray((srgb(np.clip(c, 0, 1)) * 255 + .5).astype('u1')).save(f'{OUT}/s_{id}_c.png', compress_level=1)
    Image.fromarray((np.clip(nrh, 0, 1) * 255 + .5).astype('u1'), 'RGBA').save(f'{OUT}/s_{id}_n.png', compress_level=1)
    return id, dict(color=f'tex/s_{id}_c.ktx2', nrh=f'tex/s_{id}_n.ktx2', size=size), [round(float(v), 3) for v in (c.mean(), r.mean())]


# --- листья ----------------------------------------------------------------
def save_foliage(id, im):
    """Альфа-атлас: цвет отдельно, нормаль вдвое мельче — вблизи её рисунок всё равно мельче пикселя."""
    im = flora.bleed(im)
    rgba = np.dstack([srgb(np.clip(im[..., :3], 0, 1)), im[..., 5]])
    Image.fromarray((np.clip(rgba, 0, 1) * 255 + .5).astype('u1'), 'RGBA').save(f'{OUT}/f_{id}_c.png', compress_level=1)
    h = im.shape[0] // 2
    x = cv2.resize(im[..., 3:5], (h, h), interpolation=cv2.INTER_AREA)
    n = np.dstack([x[..., 0], x[..., 1], np.sqrt(np.clip(1 - x[..., 0] ** 2 - x[..., 1] ** 2, .1, 1))])
    Image.fromarray(((n * .5 + .5) * 255 + .5).astype('u1')).save(f'{OUT}/f_{id}_n.png', compress_level=1)
    return id, dict(color=f'tex/f_{id}_c.ktx2', normal=f'tex/f_{id}_n.ktx2'), None


def leaves(kind):
    A = dict(grass=flora.grass_atlas, weed=flora.weed_atlas, litter=flora.litter_atlas).get(kind)
    return save_foliage(kind, A() if A else flora.tree_atlas(kind))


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
    for m in ('ground', 'detail', 'walls'):
        os.link(f'{RAW}/mask_{m}.png', f'{OUT}/mask_{m}.png') if not os.path.exists(f'{OUT}/mask_{m}.png') else None
    return 'masks', None, None


def run(j):
    return j[0](j[1])


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    for m in ('ground', 'detail', 'walls'):
        if os.path.exists(f'{OUT}/mask_{m}.png'):
            os.unlink(f'{OUT}/mask_{m}.png')
    J = [(scan, k) for k in SCANS] + [(leaves, k) for k in (*flora.KINDS, 'grass', 'weed', 'litter')] + [(papers, 0), (misc, 0), (masks, 0)]
    only = sys.argv[4:]
    J = [j for j in J if not only or str(j[1]) in only or j[0].__name__ in only]
    M = dict(scans={}, foliage={})
    with ProcessPoolExecutor(4) as ex:
        for (f, _), (k, d, info) in zip(J, ex.map(run, J)):
            if d:
                M['scans' if f is scan else 'foliage'][k] = d
            if info:
                print(k, 'среднее альбедо, шероховатость', *info)
    if only:  # частичная сборка: остальное берём из прошлого описания
        old = json.load(open(f'{OUT}/materials.json'))
        for k in ('scans', 'foliage'):
            M[k] = {**old[k], **M[k]}
    for k, n, s in (('brick', 's_brick_n', 1.0), ('paper', 's_flat_n', 1.0), ('signs', 's_flat_n', 1.0)):
        M['scans'][k] = dict(color=f'tex/s_{k}_c.ktx2', nrh=f'tex/{n}.ktx2', size=s)
    M['images'] = dict(windowDirt='tex/window_dirt.ktx2')
    tint = 2.0
    M['surfaces'] = {
        'asphalt': dict(light='ground', a='asphalt', b='asphalt_new', c='grit', d='asphalt_raw', blend='ground', puddles=True, parallax=True, antiTile=True, normal=1.0, specularOpen=.35),
        'crack': dict(light='ground', a='asphalt', b='asphalt_new', c='grit', d='asphalt_raw', blend='ground', puddles=True, parallax=True, antiTile=True, lip=True, normal=1.0, specularOpen=.35),
        'soil': dict(light='ground', a='soil', b='turf', c='leafmat', blend='soil', antiTile=True, parallax=True, depth=.008, normal=1.15, wet=.12),
        'clod': dict(light='probe', a='soil', normal=1.0, wet=.15, vertexTint=True),
        'curb': dict(light='probe', a='concrete_old', b='moss', blend='moss', normal=.7, vertexTint=True),
        'plaster': dict(light='wall', a='plaster', b='plaster_old', c='aggregate', blend='wall', gain=tint, antiTile=True, normal=1.1),
        'plinth': dict(light='wall', a='plinth', b='aggregate', blend='wall', antiTile=True, normal=1.2),
        'concrete': dict(light='probe', a='concrete', normal=.5, vertexTint=True),
        'tyre': dict(light='probe', a='grit', normal=.35, rough=[.42, .5], vertexTint=True),
        'painted': dict(light='probe', a='painted', b='rust', blend='rust', gain=tint, rough=[0, 1], vertexTint=True),
        'wire': dict(light='probe', a='painted', gain=tint, detail=False, wire=True),
        'rust': dict(light='probe', a='rust', normal=.8, metal=.12, vertexTint=True),
        'interior': dict(light='probe', a='plaster', gain=tint, detail=False, indoor=True),
        'brick': dict(light='probe', a='brick', detail=False),
        'paper': dict(light='probe', a='paper', detail=False), 'signs': dict(light='probe', a='signs', detail=False),
        **{k: dict(light='probe', a=k, b='moss', blend='moss', normal=n) for k, n in (('bark_rough', 1.25), ('bark_brown', 1.2), ('bark_smooth', 1.1), ('bark_birch', .9))},
    }
    for f in sorted(os.listdir(OUT)):  # машины: один атлас на модель, готовит tools/world/cars.py
        if f.startswith('s_car_') and f.endswith('_c.png'):
            k = f[2:-6]
            M['scans'][k] = dict(color=f'tex/s_{k}_c.ktx2', nrh=f'tex/s_{k}_n.ktx2', size=1.0)
            M['surfaces'][k] = dict(light='probe', a=k, atlas=True, detail=False, specularOpen=.25)
    M['leaves'] = {
        'leaf_broad': dict(set='broad', kind='tree', transmission=0xb4cc48), 'leaf_maple': dict(set='maple', kind='tree', transmission=0xc0cc44),
        'leaf_small': dict(set='small', kind='tree', transmission=0xb8cc58), 'leaf_shrub': dict(set='shrub', kind='tree', transmission=0xacc84c),
        'grass': dict(set='grass', kind='grass', transmission=0xb8cc58, alphaTest=.34), 'weed': dict(set='weed', kind='grass', transmission=0xa0b458, alphaTest=.40, sway=.6),
        'litter': dict(set='litter', kind='litter', transmission=0xc08040, sway=0, roughness=.55, cells=4),
        'litter_fly': dict(set='litter', kind='litter', transmission=0xc08040, sway=0, roughness=.55),
    }
    json.dump(M, open(f'{OUT}/materials.json', 'w'), indent=1)
