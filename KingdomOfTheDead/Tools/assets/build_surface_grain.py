"""Фактура построек: одна картинка на всё, три серых слоя без швов.
R — дерево (волокно вдоль U), G — камень и черепица, B — штукатурка и глина (потёки вдоль U). Серый 0,5 — без изменений.
python build_surface_grain.py   (numpy, Pillow)"""
import os
import numpy as np
from PIL import Image

OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom/Realms/Textures/Surface_Grain.png"))
N = 512
rng = np.random.default_rng(4107)
fy = np.fft.fftfreq(N)[:, None]; fx = np.fft.rfftfreq(N)[None, :]


def noise(sx, sy):
    """Гладкий шум без шва: sx, sy — размер пятна вдоль и поперёк, в точках."""
    f = np.fft.rfft2(rng.standard_normal((N, N))) * np.exp(-2 * np.pi ** 2 * ((fx * sx) ** 2 + (fy * sy) ** 2))
    z = np.fft.irfft2(f, (N, N)); return (z - z.mean()) / z.std()


def warp(z, dx, dy):
    """Сдвинуть картинку по полю, с заворотом через край."""
    y, x = np.mgrid[0:N, 0:N].astype(float); x = (x + dx) % N; y = (y + dy) % N
    x0 = np.floor(x).astype(int) % N; y0 = np.floor(y).astype(int) % N; x1 = (x0 + 1) % N; y1 = (y0 + 1) % N; u = x - np.floor(x); v = y - np.floor(y)
    return (z[y0, x0] * (1 - u) + z[y0, x1] * u) * (1 - v) + (z[y1, x0] * (1 - u) + z[y1, x1] * u) * v


def ridge(z, width): return np.exp(-(z / width) ** 2)
def norm(z, amount): z = z - np.median(z); return np.clip(.5 + z / z.std() * amount, .02, .98)


# Дерево: длинное волокно, годовые полосы, сучки и продольные трещины.
y, x = np.mgrid[0:N, 0:N].astype(float)
bend = noise(120, 30) * 7
knots = np.zeros((N, N))
for _ in range(9):
    cx, cy, r = rng.integers(0, N), rng.integers(0, N), rng.uniform(5, 11)
    dx = (x - cx + N / 2) % N - N / 2; dy = (y - cy + N / 2) % N - N / 2
    d = np.sqrt((dx / 2.1) ** 2 + dy ** 2); bend += np.sign(dy) * r * 1.6 * np.exp(-(d / (r * 1.9)) ** 2); knots += np.exp(-(d / (r * .62)) ** 2) - .35 * np.exp(-((d - r) / (r * .3)) ** 2)
rings = warp(noise(150, 5), 0, bend) * .55 + warp(noise(90, 2), 0, bend) * .6 + warp(noise(34, .9), 0, bend) * .5
crack = ridge(warp(noise(75, 3.2), 0, bend), .055) * np.clip(noise(40, 14) - .35, 0, 1.2)
wood = rings - 2.7 * crack - 1.7 * knots + noise(1.2, .7) * .16
# Камень: крупные пятна, зерно, выбоины, редкие трещины.
big = noise(46, 46); pits = np.clip(noise(4, 4) - 1.25, 0, 2); chips = np.clip(noise(11, 11) - 1.35, 0, 1.5)
hair = ridge(warp(noise(42, 42), noise(12, 12) * 5, noise(12, 12) * 5), .02) * np.clip(noise(60, 60), 0, 1)
stone = big * .5 + noise(14, 14) * .42 + noise(3, 3) * .4 + noise(1, 1) * .34 - pits * 1.5 + chips * .8 - hair * 1.8
# Штукатурка: разводы, вертикальные потёки, паутинка трещин.
hair = ridge(warp(noise(38, 26), noise(9, 9) * 5, noise(9, 9) * 5), .018) * np.clip(noise(70, 70) + .3, 0, 1.2)
clay = noise(60, 48) * .75 + np.clip(noise(110, 6) + .2, -.4, 2.2) * -.55 + noise(9, 9) * .30 + noise(1.6, 1.6) * .26 - hair * 1.6
layers = [norm(wood, .155), norm(stone, .150), norm(clay, .135)]
Image.fromarray((np.dstack(layers) * 255).round().astype("uint8")).save(OUT)
print("слои:", [f"{l.mean():.3f}±{l.std():.3f}" for l in layers])
