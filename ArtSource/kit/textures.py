"""Текстуры проекта: перенос фотоматериалов ambientCG (CC0-1.0) и собственные карты - приборы, номера, протектор, шум.

Запуск: textures.py <каталог с наборами ambientCG 1K-JPG>. Список использованных наборов пишется в ArtSource/textures/SOURCES.json.
"""
import json, os, shutil, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, '..', 'textures')
FONT = os.path.join(HERE, '..', 'fonts', 'Play-Bold.ttf'); FONT_R = os.path.join(HERE, '..', 'fonts', 'Play-Regular.ttf')
ENTRIES, SOURCES = [], {}


def entry(file, asset, kind, size=0, **k):
    ENTRIES.append(dict(Source=f'textures/{file}', Asset=f'Game/Textures/{asset}', Kind=kind, **({'MaxSize': size} if size else {}), **k))


def acg_path(name, m): return os.path.join(ACG, f'{name}_1K-JPG_{name}_1K-JPG_{m}.jpg')


def acg(name, maps, asset, size=1024, kinds=dict(Color='color', NormalGL='normal', NormalDX='normal', Roughness='gray', Opacity='gray', AmbientOcclusion='gray', Displacement='gray')):
    """Копирует нужные карты набора. NormalDX: у Flax зелёный канал направлен вниз, как в DirectX."""
    for m in maps:
        im = Image.open(acg_path(name, m)); im = im.convert('L' if kinds[m] == 'gray' else 'RGB'); im = im.resize((size, size), Image.LANCZOS) if im.size != (size, size) else im
        f = f'{asset}_{m}.jpg'; im.save(os.path.join(OUT, f), quality=93, subsampling=0); entry(f, f'{asset}_{m}', kinds[m]); SOURCES[name] = f'https://ambientcg.com/a/{name}'


def register(entries, sets):
    """Дописывает текстуры в манифест, а наборы - в список источников."""
    src = os.path.join(OUT, 'SOURCES.json'); old = json.load(open(src))['sets'] if os.path.exists(src) else {}; old.update({n: f'https://ambientcg.com/a/{n}' for n in sets}); json.dump({'license': 'CC0-1.0', 'sets': old}, open(src, 'w'), indent=1, sort_keys=True)
    new = ENTRIES + [dict(Source=f'textures/{f}', Asset=a, Kind=k) for f, a, k in entries]; man = os.path.join(HERE, '..', 'manifest.json'); data = json.load(open(man)); names = {e['Asset'] for e in new}
    data = [e for e in data if e['Asset'] not in names] + new; open(man, 'w').write('[\n\t' + ',\n\t'.join(json.dumps(x, ensure_ascii=False) for x in data) + '\n]\n'); print(len(new), 'текстур')


def fbm(h, w, cells, octaves=5, seed=0, gain=0.5):
    """Бесшовный фрактальный шум через спектр, 0..1."""
    r = np.random.default_rng(seed); out = np.zeros((h, w)); amp = 1
    for o in range(octaves):
        n = cells * 2 ** o
        if n > min(h, w) // 2: break
        g = r.random((n * h // min(h, w), n * w // min(h, w))); z = ndimage.zoom(np.pad(g, 3, mode='wrap'), (h / g.shape[0], w / g.shape[1]), order=3, grid_mode=True, mode='nearest')
        a, b = round(3 * h / g.shape[0]), round(3 * w / g.shape[1]); out += amp * z[a:a + h, b:b + w]; amp *= gain
    lo, hi = np.percentile(out, (1, 99)); return np.clip((out - lo) / (hi - lo), 0, 1)


def normal_map(height, strength):
    """Карта нормалей из высоты в пикселях; зелёный канал вниз (DirectX)."""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5 * strength; dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5 * strength
    n = np.stack([-dx, -dy, np.ones_like(dx)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True); return Image.fromarray(np.uint8(np.round(n * 127.5 + 127.5)))


def save(im, file, asset, kind, **k): im.save(os.path.join(OUT, file)); entry(file, asset, kind, **k)


def noise():
    """R - крупные пятна, G - средние, B - мелкие, A не используется. Общая карта грязи, износа и вариаций."""
    a = np.stack([fbm(512, 512, 3, 5, 1), fbm(512, 512, 12, 5, 2), fbm(512, 512, 48, 3, 3, 0.7)], -1); save(Image.fromarray(np.uint8(a * 255)), 'noise.png', 'Noise', 'linear')


def tyre():
    """Протектор: блоки, косые ламели и маркировка боковины. u - по окружности (1/16 оборота), v - поперёк профиля шины."""
    H, W = 512, 512; v = np.linspace(0, 1, H, endpoint=False)[:, None] * np.ones((1, W)); u = np.linspace(0, 1, W, endpoint=False)[None] * np.ones((H, 1)); h = np.ones((H, W))
    tread = (v > 0.33) & (v < 0.67); t = (v - 0.5) / 0.17; s = np.sign(t)
    k = (u * 4 + np.abs(t) * 0.55 * 1) % 1; groove = np.clip(1 - np.abs(k - 0.5) / 0.045, 0, 1); shoulder = np.abs(t) > 0.62; h -= np.where(tread & shoulder, np.clip(groove * 2, 0, 1), 0)
    k = (u * 8 + t * 0.8) % 1; h -= np.where(tread & (np.abs(t) < 0.55), 0.55 * np.clip(1.6 - np.abs(k - 0.5) / 0.05, 0, 1), 0); k = (u * 16 - t * 1.1) % 1; h -= np.where(tread, 0.30 * np.clip(1.4 - np.abs(k - 0.5) / 0.09, 0, 1), 0)
    for c in (0.075, 0.10, 0.27, 0.73, 0.90, 0.925): h += 0.35 * np.exp(-((v - c) / 0.004) ** 2)
    ribs = (np.abs(v - 0.29) < 0.022) | (np.abs(v - 0.71) < 0.022); h += np.where(ribs, 0.25 * (np.sin(u * 2 * np.pi * 24) > 0), 0)
    im = Image.new('L', (W, H), 0); d = ImageDraw.Draw(im); f = ImageFont.truetype(FONT, 38); d.text((30, 92 - 24), 'VEKTOR SPORT', 255, font=f); d.text((330, 70), '235/45 R18', 150, font=ImageFont.truetype(FONT, 26))
    txt = np.asarray(im.filter(ImageFilter.GaussianBlur(0.7)), float) / 255; h += 0.35 * (txt + txt[::-1, ::-1]); h += fbm(H, W, 64, 2, 9) * 0.05
    save(normal_map(ndimage.gaussian_filter(h, 0.8, mode='wrap'), 5.0), 'tyre_n.png', 'Tyre_Normal', 'normal')
    c = 0.62 + 0.38 * np.clip(h, 0, 1); c = c * np.where(tread, 1.15, 1.0); save(Image.fromarray(np.uint8(np.clip(c * 200, 0, 255))), 'tyre_m.png', 'Tyre_Mask', 'gray')


def plates():
    """16 вымышленных номеров: код региона 00 в реальности не выдаётся."""
    W, H = 512, 128; sheet = Image.new('RGB', (W * 2, H * 8)); r = np.random.default_rng(7); L = 'АВЕКМНОРСТУХ'
    for i in range(16):
        im = Image.new('RGB', (W, H), (232, 233, 230)); d = ImageDraw.Draw(im); d.rounded_rectangle((5, 5, W - 6, H - 6), 12, outline=(18, 18, 20), width=4); d.line((386, 6, 386, H - 7), fill=(18, 18, 20), width=4)
        f = ImageFont.truetype(FONT, 96); fs = ImageFont.truetype(FONT, 78); x = 28; s = L[r.integers(12)] + f'{r.integers(1, 1000):03d}' + L[r.integers(12)] + L[r.integers(12)]
        for j, ch in enumerate(s):
            g = f if ch.isdigit() else fs; d.text((x, 112 - 6), ch, (16, 16, 18), font=g, anchor='ls'); x += d.textlength(ch, g) + 4
        d.text((448, 70), '00', (16, 16, 18), font=ImageFont.truetype(FONT, 62), anchor='ms'); d.text((436, 106), 'RUS', (16, 16, 18), font=ImageFont.truetype(FONT, 26), anchor='ms')
        for k, c in enumerate(((235, 235, 235), (30, 60, 160), (190, 30, 30))): d.rectangle((464, 86 + k * 7, 492, 92 + k * 7), fill=c)
        sheet.paste(im, (i % 2 * W, i // 2 * H))
    save(sheet, 'plates.png', 'Plates', 'color')


def cluster():
    """Щиток приборов 33 x 14 см, 1024 x 434. Центры шкал и углы совпадают с константами GaugeLayout в коде игры."""
    S = 2; W, H = 1024 * S, 434 * S; im = Image.new('RGB', (W, H), (5, 7, 10)); d = ImageDraw.Draw(im)
    def dial(cx, cy, R, vmax, step, minor, label, red=None):
        for q in range(26): d.ellipse((cx - R - q, cy - R - q, cx + R + q, cy + R + q), outline=tuple(int(c * (1 - q / 26) ** 2) for c in (16, 44, 66)))
        d.ellipse((cx - R, cy - R, cx + R, cy + R), fill=(9, 11, 15), outline=(120, 135, 150), width=5)
        n = int(vmax / minor)
        for i in range(n + 1):
            val = i * minor; a = np.radians(-225 + 270 * val / vmax); big = abs(val / step - round(val / step)) < 1e-6; c = (235, 60, 40) if red and val >= red else (236, 240, 244); r0 = R * (0.80 if big else 0.88)
            d.line((cx + np.cos(a) * r0, cy + np.sin(a) * r0, cx + np.cos(a) * R * 0.955, cy + np.sin(a) * R * 0.955), fill=c, width=8 if big else 4)
            if big: d.text((cx + np.cos(a) * R * 0.655, cy + np.sin(a) * R * 0.655), f'{val:g}', c, font=ImageFont.truetype(FONT, int(R * 0.155)), anchor='mm')
        d.text((cx, cy + R * 0.55), label, (150, 165, 178), font=ImageFont.truetype(FONT_R, int(R * 0.12)), anchor='mm')
    dial(248 * S, 217 * S, 186 * S, 240, 20, 10, 'км/ч'); dial(776 * S, 217 * S, 186 * S, 8, 1, 0.25, 'об/мин x1000', 6.8)
    x = 512 * S; d.rounded_rectangle((x - 66 * S, 120 * S, x + 66 * S, 314 * S), 14 * S, fill=(10, 16, 22), outline=(40, 70, 90), width=3); d.text((x, 148 * S), 'ВЕКТОР', (90, 170, 210), font=ImageFont.truetype(FONT, 24 * S), anchor='mm'); d.text((x, 292 * S), 'передача', (120, 140, 155), font=ImageFont.truetype(FONT_R, 17 * S), anchor='mm')
    save(im.resize((1024, 434), Image.LANCZOS).resize((1024, 512), Image.LANCZOS), 'cluster.png', 'Cluster', 'color')
    # экран мультимедиа: плеер и климат, без имитации живой карты
    W, H = 1024, 576; im = Image.new('RGB', (W, H), (10, 14, 20)); d = ImageDraw.Draw(im); y = np.linspace(0, 1, H)[:, None, None]; im = Image.fromarray(np.uint8(np.array([12, 18, 27]) * (1 - y) + np.array([22, 34, 48]) * y + 0 * np.zeros((H, W, 3)))); d = ImageDraw.Draw(im)
    d.rounded_rectangle((40, 96, 420, 476), 26, fill=(28, 60, 84)); a = np.linspace(0, 1, 60)
    for i in range(24): h = 40 + 220 * abs(np.sin(i * 0.9) * np.cos(i * 0.37)); d.rounded_rectangle((70 + i * 13.4, 300 - h / 2, 78 + i * 13.4, 300 + h / 2), 4, fill=(120, 205, 235))
    d.text((470, 150), 'Ночной проспект', (240, 244, 248), font=ImageFont.truetype(FONT, 52)); d.text((470, 222), 'Городское радио', (150, 172, 190), font=ImageFont.truetype(FONT_R, 34)); d.rounded_rectangle((470, 310, 960, 318), 4, fill=(60, 78, 94)); d.rounded_rectangle((470, 310, 690, 318), 4, fill=(120, 205, 235)); d.ellipse((682, 302, 706, 326), fill=(240, 244, 248))
    d.polygon([(690, 370), (690, 440), (746, 405)], fill=(240, 244, 248)); d.polygon([(600, 370), (600, 440), (556, 405)], fill=(150, 172, 190)); d.polygon([(836, 370), (836, 440), (880, 405)], fill=(150, 172, 190)); d.text((40, 30), '21,5°', (240, 244, 248), font=ImageFont.truetype(FONT, 38)); d.text((984, 30), '21,5°', (240, 244, 248), font=ImageFont.truetype(FONT, 38), anchor='ra')
    save(im.resize((512, 256), Image.LANCZOS), 'screen.png', 'Screen', 'color')


if __name__ == '__main__':
    ACG = sys.argv[1]; os.makedirs(OUT, exist_ok=True); noise(); tyre(); plates(); cluster(); entry('sky.png', 'Sky', 'color')
    acg('Leather026', ['NormalDX'], 'Leather', 512)
    register([], SOURCES)
