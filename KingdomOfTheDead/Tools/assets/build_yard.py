"""Земля двора: утоптанный грунт с комками, галькой, соломой и вмятинами. Клеится сама к себе, 1024 точки на 3,6 м.
Цвет — множитель около единицы (сам оттенок земли в сетке), прозрачность — высота: по ней край двора рвётся клочьями.
python build_yard.py   (numpy, Pillow)"""
import math, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

N = 1024
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom/Ground/Yard_Earth.png"))
rnd = np.random.default_rng(41)


def noise(cells):
    g = rnd.random((cells, cells)); t = np.arange(N) / N * cells; i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells
    a = g[i][:, i] * (1 - f)[None] + g[i][:, j] * f[None]; b = g[j][:, i] * (1 - f)[None] + g[j][:, j] * f[None]
    return a * (1 - f)[:, None] + b * f[:, None]


def wrap(draw_at):
    """Рисует на поле втрое шире и берёт середину: рисунок переходит через край."""
    big = Image.new("RGBA", (N * 3, N * 3)); d = ImageDraw.Draw(big); draw_at(d); a = np.asarray(big).astype(float); out = np.zeros((N, N, 4))
    for y in range(3):
        for x in range(3):
            q = a[y * N:(y + 1) * N, x * N:(x + 1) * N]; k = q[..., 3:] / 255; out[..., :3] = out[..., :3] * (1 - k) + q[..., :3] * k; out[..., 3:] = np.maximum(out[..., 3:], q[..., 3:])
    return out


height = .42 * noise(7) + .26 * noise(17) + .18 * noise(43) + .14 * noise(110)
# Вмятины от ног: овалы, утоптанные чуть ниже.
yy, xx = np.mgrid[0:N, 0:N].astype(float)
for _ in range(46):
    cx, cy, w = rnd.random() * N, rnd.random() * N, rnd.random() * math.pi; dx, dy = (xx - cx + N / 2) % N - N / 2, (yy - cy + N / 2) % N - N / 2
    u, v = dx * math.cos(w) + dy * math.sin(w), -dx * math.sin(w) + dy * math.cos(w); r = np.sqrt((u / 40) ** 2 + (v / 17) ** 2); height -= .085 * np.clip(1 - r ** 4, 0, 1) - .010 * np.exp(-((r - 1.12) / .13) ** 2)

stones = []
for _ in range(190): stones.append((N + rnd.random() * N, N + rnd.random() * N, rnd.uniform(3, 7) if rnd.random() < .8 else rnd.uniform(8, 15), rnd.uniform(.6, 1), rnd.random() * math.pi, rnd.uniform(118, 178)))
def pebbles(d):
    for x, y, r, k, w, c in stones:
        def blob(ox, oy, q, col): d.polygon([(x + ox + math.cos(t) * r * q * math.cos(w) - math.sin(t) * r * q * k * math.sin(w), y + oy + math.cos(t) * r * q * math.sin(w) + math.sin(t) * r * q * k * math.cos(w)) for t in np.linspace(0, math.tau, 11)[:-1] + .3], fill=col)
        blob(1.5, 2.2, 1.12, (58, 50, 42, 150)); blob(0, 0, 1, (int(c), int(c * .97), int(c * .92), 255)); blob(-r * .16, -r * .22, .6, (int(c * 1.18), int(c * 1.15), int(c * 1.1), 255))
def straw(d):
    for _ in range(330):
        x, y, w, l = N + rnd.random() * N, N + rnd.random() * N, rnd.random() * math.tau, rnd.uniform(14, 44); b = rnd.uniform(-.25, .25); c = rnd.uniform(.8, 1.12); p = (x + math.cos(w) * l * .5, y + math.sin(w) * l * .5); q = (p[0] + math.cos(w + b) * l * .5, p[1] + math.sin(w + b) * l * .5)
        d.line([(x + 1, y + 2), (p[0] + 1, p[1] + 2), (q[0] + 1, q[1] + 2)], fill=(60, 48, 34, 110), width=2); d.line([(x, y), p, q], fill=(int(212 * c), int(180 * c), int(112 * c), 235), width=2)

gy, gx = np.roll(height, -1, 0) - np.roll(height, 1, 0), np.roll(height, -1, 1) - np.roll(height, 1, 1)
light = np.clip(1 + (gx * .5 + gy * .85) * 7, .62, 1.4) * (.70 + .52 * (height - height.min()) / np.ptp(height))
rgb = np.stack([light * c for c in (.86, .85, .84)], -1) * 205
rgb *= (1 + .10 * (noise(5) - .5))[..., None] * np.stack([np.ones((N, N)), 1 - .05 * noise(9), 1 - .12 * noise(9)], -1)
for layer in (wrap(pebbles), wrap(straw)):
    k = np.asarray(Image.fromarray(layer[..., 3].clip(0, 255).astype("uint8")).filter(ImageFilter.GaussianBlur(.6))).astype(float)[..., None] / 255; rgb = rgb * (1 - k) + layer[..., :3] * k
flat = np.argsort(np.argsort(height.ravel())).reshape(N, N) / (N * N - 1)
Image.fromarray(np.dstack([rgb.clip(0, 255), 255 * (.15 + .85 * flat)]).astype("uint8"), "RGBA").save(OUT, optimize=True)
print(OUT, rgb.mean((0, 1)).round())
