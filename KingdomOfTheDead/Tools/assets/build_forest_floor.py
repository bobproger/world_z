#!/usr/bin/env python3
"""Лесная подстилка 1024×1024 на 2,4 м, без швов: сырая почва, редкий мох, палый лист, хвоя, веточки.

Почва — Forest Ground 04, мох — из Leafy Grass (обе Poly Haven, CC0). Лист, хвоя и ветки нарисованы здесь.
Запуск: python -I Tools/assets/build_forest_floor.py <исходная почва.png>"""
import sys, os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
G = ROOT + "/Assets/Kingdom/Ground/"
N, K = 1024, 2                       # итог и запас чёткости
rng = np.random.default_rng(11)
load = lambda p: np.asarray(Image.open(p).convert("RGB").resize((N * K, N * K), Image.LANCZOS)).astype(np.float32) / 255
soil, green = load(sys.argv[1]), load(G + "Meadow_BaseColor.png")


def noise(cells, seed):
    """Бесшовный шум 0…1."""
    r = np.random.default_rng(seed); out = np.zeros((N * K, N * K), np.float32); amp = total = 0; a = 1.0
    for o in range(5):
        c = cells * 2 ** o; g = r.random((c, c)).astype(np.float32); g = np.pad(g, ((1, 2), (1, 2)), mode="wrap")
        t = np.arange(N * K) * c / (N * K); i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f)
        A = lambda dy, dx: g[1 + i + dy][:, 1 + i + dx]
        fy, fx = f[:, None], f[None, :]
        out += a * ((A(0, 0) * (1 - fx) + A(0, 1) * fx) * (1 - fy) + (A(1, 0) * (1 - fx) + A(1, 1) * fx) * fy); total += a; a *= .5
    out /= total; lo, hi = np.percentile(out, (2, 98)); return np.clip((out - lo) / (hi - lo), 0, 1)


lum = lambda a: a.mean(2, keepdims=True)
smooth = lambda a, b, x: np.clip((x - a) / (b - a), 0, 1) ** 2 * (3 - 2 * np.clip((x - a) / (b - a), 0, 1))
# Почва темнее и холоднее прежней рыжей. Мох здесь — мелкий; большие пятна без повторов кладёт KingdomGround.shader.
base = np.clip(lum(soil) * np.array([.92, .80, .62], np.float32) * .92 + soil * .10, 0, 1)
moss_l = lum(green) / lum(green).mean()
moss = np.clip(np.array([.225, .265, .115], np.float32) * (.35 + .75 * moss_l), 0, 1)
patch = .62 * smooth(.60, .92, noise(9, 5) + (lum(soil)[..., 0] - .3) * .25)[..., None]
img = base * (1 - patch * .92) + moss * patch * .92
canvas = Image.fromarray((img * 255).astype(np.uint8))
bare = patch[..., 0]


def stamp(draw_on, size, angle, x, y, paint):
    """Кусочек со своей тенью; через край переходит на другую сторону."""
    s = int(size * 2.4) | 1; tile = Image.new("RGBA", (s * 2, s * 2), (0, 0, 0, 0)); paint(ImageDraw.Draw(tile), s)
    tile = tile.resize((s, s), Image.LANCZOS).rotate(angle, Image.BICUBIC); a = tile.getchannel("A")
    shade = Image.new("RGBA", (s, s), (16, 13, 8, 0)); shade.putalpha(a.filter(ImageFilter.GaussianBlur(2.2)).point(lambda v: int(v * .62)))
    for ox in (-N * K, 0, N * K):
        for oy in (-N * K, 0, N * K):
            px, py = int(x + ox - s / 2), int(y + oy - s / 2)
            if px > N * K or py > N * K or px + s < 0 or py + s < 0: continue
            draw_on.paste(shade, (px + 3, py + 4), shade); draw_on.paste(tile, (px, py), tile)


TONES = np.array([[118, 84, 48], [98, 68, 40], [140, 106, 62], [84, 62, 42], [126, 100, 70], [108, 92, 52], [152, 118, 70], [92, 84, 58]])


def leaf(d, s, tone, slim, curl):
    c = s; L = s * .40; pts, pts2 = [], []
    for i in range(13):
        t = i / 12; w = slim * L * math.sin(math.pi * t) ** .8 * (1 - .35 * t) * (1 + .09 * math.sin(t * 40))
        y = c - L + 2 * L * t; bend = curl * math.sin(math.pi * t) * L * .3
        pts.append((c + w * 1.2 + bend, y)); pts2.append((c - w * 1.2 + bend, y))
    lit, dark = tuple(int(min(255, v * 1.10)) for v in tone) + (255,), tuple(int(v * .80) for v in tone) + (255,)
    mid = [((a[0] + b[0]) / 2, a[1]) for a, b in zip(pts, pts2)]
    d.polygon(pts + mid[::-1], fill=lit); d.polygon(pts2 + mid[::-1], fill=dark)
    d.line(mid + [(mid[-1][0], mid[-1][1] + L * .3)], fill=tuple(int(v * .62) for v in tone) + (255,), width=max(2, int(s * .035)))
    for i in range(2, 11, 2):
        for side in (pts, pts2): d.line([mid[i], side[max(0, i - 2)]], fill=tuple(int(v * .78) for v in tone) + (255,), width=1)


heap = noise(4, 21)                  # листья лежат кучками, на мху их меньше
def spot(keep):
    while True:
        x, y = rng.random(2) * N * K
        if rng.random() < keep(int(y), int(x)): return x, y


for i in range(1500):                # хвоя
    x, y = spot(lambda y, x: .35 + .65 * (1 - heap[y, x])); L = rng.uniform(16, 34); tone = TONES[rng.integers(8)] * rng.uniform(.55, .95)
    stamp(canvas, L, rng.uniform(0, 360), x, y, lambda d, s: d.line([(s, s - s * .4), (s + s * .06, s + s * .4)], fill=tuple(int(v) for v in tone) + (235,), width=3))
for i in range(1700):
    x, y = spot(lambda y, x: (.12 + .88 * heap[y, x]) * (1 - .72 * bare[y, x])); size = rng.uniform(38, 78)
    tone = TONES[rng.integers(8)] * rng.uniform(.62, 1.02)
    slim, curl = rng.uniform(.34, .62), rng.uniform(-1, 1)
    stamp(canvas, size, rng.uniform(0, 360), x, y, lambda d, s: leaf(d, s, tone, slim, curl))
for i in range(38):                  # веточки
    x, y = rng.random(2) * N * K; tone = np.array([78, 62, 46]) * rng.uniform(.7, 1.2); k = rng.uniform(-.2, .2)
    def twig(d, s):
        p = [(s + s * k * math.sin(t * 5), s - s * .42 + s * .84 * t) for t in np.linspace(0, 1, 7)]
        d.line(p, fill=tuple(int(v) for v in tone) + (255,), width=int(rng.uniform(5, 9))); d.line([p[3], (p[3][0] + s * .2, p[3][1] - s * .2)], fill=tuple(int(v * .9) for v in tone) + (255,), width=4)
    stamp(canvas, rng.uniform(70, 150), rng.uniform(0, 360), x, y, twig)
out = np.asarray(canvas.resize((N, N), Image.LANCZOS)).astype(np.float32) / 255
lin = lambda a: np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4)
srgb = lambda a: np.where(a <= .0031308, a * 12.92, 1.055 * np.maximum(a, 0) ** (1 / 2.4) - .055)
l = lin(out); target = np.array([.106, .094, .046]); l *= (target / l.reshape(-1, 3).mean(0))
print("средний цвет", l.reshape(-1, 3).mean(0).round(3)); Image.fromarray((np.clip(srgb(l), 0, 1) * 255 + .5).astype(np.uint8)).save(G + "ForestFloor_BaseColor.png")
