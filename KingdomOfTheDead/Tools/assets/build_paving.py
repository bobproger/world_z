"""Мостовая двух городов: бесшовные картинки 1024×1024 на 4 м, целиком нарисованы этим файлом.
RGB — камень и земля в швах, A — высота камня: по ней край мостовой обрывается отдельными камнями.
python3 build_paving.py <папка>"""
import sys, numpy as np
from PIL import Image
N = 1024

def noise(rng, power, low=1):
    """Бесшовный шум: белый, просеянный по частотам."""
    f = np.fft.fftfreq(N) * N
    r = np.hypot(f[:, None], f[None, :]); r[0, 0] = 1
    amp = np.where(r < low, 0, r ** -power); amp[0, 0] = 0
    n = np.fft.ifft2(np.fft.fft2(rng.standard_normal((N, N))) * amp).real
    return n / n.std()

def stones(rng, across, squash, jitter, warp):
    """Камни рядами вперевязку, как их кладёт мостильщик; граница — между двумя ближайшими серединами."""
    rows = int(round(across / squash)); rows += rows % 2
    p = []
    for j in range(rows):
        for i in range(across):
            p.append(((i + (j % 2) * .5 + rng.uniform(-jitter, jitter)) / across, (j + .5 + rng.uniform(-jitter, jitter) * .8) / rows))
    p = np.array(p) % 1.0
    ids = np.arange(len(p))
    tiled = np.concatenate([p + (a, b) for a in (-1, 0, 1) for b in (-1, 0, 1)]); ids = np.tile(ids, 9)
    y, x = np.mgrid[0:N, 0:N] / N
    x = x + warp * noise(rng, 2.6, 5) / across; y = y + warp * noise(rng, 2.6, 5) / across
    # Две ближайшие середины для каждой точки: каждый камень смотрит только на своё окно.
    d1 = np.full((N, N), 9e9); d2 = d1.copy(); n = np.zeros((N, N), int)
    w = int(2.6 / across * N)
    for i, (px, py) in enumerate(tiled):
        x0, x1, y0, y1 = int(px * N) - w, int(px * N) + w, int(py * N) - w, int(py * N) + w
        x0, y0, x1, y1 = max(x0, 0), max(y0, 0), min(x1, N), min(y1, N)
        if x0 >= x1 or y0 >= y1: continue
        q = slice(y0, y1), slice(x0, x1)
        d = np.hypot(x[q] - px, (y[q] - py) / squash)
        near = d < d1[q]
        d2[q] = np.where(near, d1[q], np.minimum(d2[q], d)); n[q] = np.where(near, i, n[q]); d1[q] = np.where(near, d, d1[q])
    gap = (d2 - d1) * across
    who = ids[n]
    c = tiled[n]
    return gap, who, len(p), (x - c[..., 0]) * across, (y - c[..., 1]) * across

def step(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def make(path, seed, across, squash, jitter, palette, dirt, moss, seam, round_):
    rng = np.random.default_rng(seed)
    gap, who, count, lx, ly = stones(rng, across, squash, jitter, .10)
    fine, mid, big = noise(rng, .55, 24), noise(rng, 1.25, 6), noise(rng, 1.9, 2)
    stone = step(seam * .35, seam, gap + .035 * mid)
    dome = step(0, round_, gap)
    tilt = rng.uniform(-1, 1, (count, 2))[who]
    height = stone * (.55 + .45 * dome) + .06 * (tilt[..., 0] * lx + tilt[..., 1] * ly) * stone + .022 * mid * stone + .012 * fine
    gy, gx = np.gradient(np.concatenate([np.concatenate([height] * 3, 1)] * 3, 0)[N - 2:2 * N + 2, N - 2:2 * N + 2])
    gy, gx = gy[2:-2, 2:-2], gx[2:-2, 2:-2]
    light = np.clip(1 + 5.5 * (-gx * .55 - gy * .83), .62, 1.34)
    pal = np.array(palette, float) / 255
    pick = pal[rng.integers(0, len(pal), count)] * rng.uniform(.86, 1.12, (count, 1))
    col = pick[who] * (1 + .055 * mid + .05 * fine + .045 * big)[..., None]
    col *= (.80 + .20 * dome)[..., None]
    # Стёртая середина камня светлее, в щербинах копится грязь.
    worn = step(.25, .9, dome + .18 * mid)[..., None]
    col = col * (1 + .07 * worn)
    d = np.array(dirt, float) / 255 * (1 + .10 * fine + .10 * mid)[..., None]
    g = np.array(moss, float) / 255 * (1 + .14 * fine)[..., None]
    grow = step(.35, 1.35, big + .35 * mid)[..., None]
    d = d * (1 - .75 * grow) + g * .75 * grow
    grime = step(.6, 1.9, -big + .4 * mid)[..., None] * .38
    s = stone[..., None]
    col = (col * (1 - grime) + d * grime) * s + d * (1 - s)
    col *= light[..., None]
    col *= (.72 + .28 * step(0, seam * 1.6, gap))[..., None]
    a = np.clip(.12 + .8 * stone * (.6 + .4 * dome) + .05 * tilt[..., 0], 0, 1)
    out = np.dstack([np.clip(col, 0, 1), a])
    Image.fromarray((out * 255 + .5).astype(np.uint8), 'RGBA').save(path, optimize=True)

if __name__ == '__main__':
    out = sys.argv[1]
    make(out + '/Paving_North.png', 7, 15, .80, .20, [(116, 118, 121), (102, 105, 110), (126, 125, 123), (108, 109, 108), (96, 101, 107), (120, 115, 108)],
         (74, 64, 53), (70, 78, 46), .15, .42)
    make(out + '/Paving_Gold.png', 11, 9, .70, .17, [(178, 158, 124), (168, 146, 112), (186, 168, 138), (160, 140, 112), (174, 150, 118), (150, 136, 114)],
         (112, 92, 66), (98, 106, 58), .085, .26)
