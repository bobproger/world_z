"""Облака (бесшовный шум) и луна для неба Kingdom/Sky. Запуск: python -I build_sky_textures.py <Assets/Kingdom>"""
import sys
import numpy as np
from PIL import Image, ImageFilter

out = sys.argv[1] + "/Textures/"
rng = np.random.default_rng(7)

def noise(size, cells):
    """Гладкий шум, который повторяется без шва."""
    g = rng.random((cells, cells))
    t = np.arange(size) * cells / size
    i = t.astype(int); f = t - i; f = f * f * f * (f * (f * 6 - 15) + 10)
    a, b = i % cells, (i + 1) % cells
    fy, fx = f[:, None], f[None, :]
    return (g[np.ix_(a, a)] * (1 - fy) * (1 - fx) + g[np.ix_(a, b)] * (1 - fy) * fx + g[np.ix_(b, a)] * fy * (1 - fx) + g[np.ix_(b, b)] * fy * fx)

N = 512
def fbm(first, n):
    s = sum(noise(N, first * 2 ** k) * 0.5 ** k for k in range(n))
    return (s - s.min()) / (s.max() - s.min())

base, puff = fbm(4, 6), fbm(9, 5)
cover = np.clip((base * 0.75 + puff * 0.35 - 0.52) / 0.3, 0, 1)
cover = cover * cover * (3 - 2 * cover)
Image.fromarray((cover * 255).astype("uint8")).save(out + "Sky_Clouds.png")

# Луна: светлый диск, тёмные моря и несколько кратеров.
M = 256
y, x = np.mgrid[0:M, 0:M]; x = (x + 0.5) / M * 2 - 1; y = (y + 0.5) / M * 2 - 1
r = np.sqrt(x * x + y * y)
seas = np.array(Image.fromarray((fbm(3, 4) * 255).astype("uint8")).resize((M, M))) / 255.0
light = 1.0 - 0.34 * np.clip((seas - 0.45) / 0.2, 0, 1)
for cx, cy, cr in [(-0.35, 0.45, 0.13), (0.3, 0.55, 0.08), (0.5, -0.1, 0.11), (-0.1, -0.55, 0.15), (-0.6, -0.1, 0.07), (0.1, 0.1, 0.06)]:
    d = np.sqrt((x - cx) ** 2 + (y - cy) ** 2) / cr
    light += 0.14 * np.exp(-((d - 1) / 0.18) ** 2) - 0.12 * (d < 0.95)
light *= 1 - 0.28 * r ** 4
edge = 1 / (M * 0.5)
alpha = np.clip((0.96 - r) / (edge * 2.5), 0, 1)
g = np.clip(light, 0, 1)
rgba = np.dstack([g * 0.98, g * 0.985, g, alpha])
Image.fromarray((np.clip(rgba, 0, 1) * 255).astype("uint8"), "RGBA").save(out + "Sky_Moon.png")
