"""Сканы материалов для запекания: линейный цвет, высота, шероховатость — сразу в точках страницы, без повторной выборки."""
import glob, os
import cv2
import numpy as np
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
lin = lambda c: np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4).astype(np.float32)
srgb = lambda c: np.where(c <= .0031308, c * 12.92, 1.055 * np.clip(c, 1e-9, None) ** (1 / 2.4) - .055)
LUM = np.array([.2126, .7152, .0722], np.float32)
smooth = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
CACHE = {}


def read(name, m):
    ph, acg = dict(Color='diff_1k.jpg', Displacement='disp_1k.png', Roughness='rough_1k.jpg'), dict(Color='basecolor', Displacement='height', Roughness='roughness')
    if name.startswith('ph:'):
        f = [f'{ROOT}/.cache/ph/{name[3:]}_{ph[m]}']
    elif name.startswith('ms:'):
        f = [f'{ROOT}/.cache/ms/{name[3:]}/{acg[m]}.png']
    else:
        f = glob.glob(f'{ROOT}/.cache/acg/{name}_*_{m}.jpg')
    if not f or not os.path.exists(f[0]):
        return None
    a = cv2.imread(f[0], cv2.IMREAD_UNCHANGED)
    k = 65535 if a.dtype == np.uint16 else 255
    a = a.astype(np.float32) / k
    if m == 'Color':
        return lin(a[..., 2::-1])
    return a[..., 0] if a.ndim == 3 else a


def wrap(fn, a, pad):
    q = np.pad(a, ((pad, pad), (pad, pad)) + ((0, 0),) * (a.ndim - 2), 'wrap')
    return fn(q)[pad:-pad, pad:-pad]


class Scan:
    """Плитка скана шириной size метров при шаге p метров на точку. even — убрать крупные пятна: их задаёт мир, иначе виден повтор."""

    def __init__(s, name, size, p, mean=None, sat=1.0, hue=(1, 1, 1), contrast=1.0, even=.8):
        k = (name, size, p, mean, sat, hue, contrast, even)
        if k in CACHE:
            s.__dict__ = CACHE[k]; return
        C = read(name, 'Color')
        W = max(16, round(size / p)); H = max(16, round(size * C.shape[0] / C.shape[1] / p))
        rs = lambda a: cv2.resize(a, (W, H), interpolation=cv2.INTER_AREA if a.shape[1] > W else cv2.INTER_CUBIC)
        c = np.maximum(rs(C), 1e-4)
        l = (c @ LUM)[..., None]
        c = l + (c - l) * sat
        if even:
            pad = min(W, H) // 2; b = wrap(lambda q: cv2.GaussianBlur(q, (0, 0), .06 * W), c, pad)
            c = c * (c.mean((0, 1)) / b) ** even
        m = (c @ LUM).mean()
        c = c * np.array(hue, np.float32)
        c = np.maximum(c, 1e-4)
        if contrast != 1:
            q = (c @ LUM)[..., None]; c = c * (q / m) ** (contrast - 1)
        if mean:
            c = c * (mean / (c @ LUM).mean())
        h = read(name, 'Displacement'); r = read(name, 'Roughness')
        h = np.full((H, W), .5, np.float32) if h is None else rs(h)
        pad = min(W, H) // 2; h = h - wrap(lambda q: cv2.GaussianBlur(q, (0, 0), .10 * W), h, pad)
        h = h / max(1e-4, np.percentile(np.abs(h), 97)) * .5
        s.c, s.h = c.astype(np.float32), np.clip(h, -1, 1).astype(np.float32)
        s.r = np.full((H, W), .7, np.float32) if r is None else rs(r).astype(np.float32)
        CACHE[k] = s.__dict__

    def at(s, gx, gy, k):
        """Точки по целым координатам мира (gx, gy — номера точек), k — вариант сдвига и отражения: скан остаётся резким."""
        H, W = s.h.shape
        ox, oy = (k * 7919) % W, (k * 6133) % H
        x, y = (gx + ox) % W, (gy + oy) % H
        if k & 1:
            x = W - 1 - x
        if k & 2:
            y = H - 1 - y
        i = np.ix_(y, x)
        return s.c[i], s.h[i]


class Noise:
    """Гладкий шум по мировым координатам: решётка случайных чисел с кубической интерполяцией."""

    def __init__(s, seed):
        s.g = np.pad(np.random.default_rng(seed).random((256, 256)).astype(np.float32), 4, 'wrap')

    def __call__(s, X, Z, f):
        u, v = (X * f) % 256 + 4, (Z * f) % 256 + 4
        return cv2.remap(s.g, u.astype(np.float32), v.astype(np.float32), cv2.INTER_CUBIC) - .5

    def fbm(s, X, Z, f, o=4, gain=.5):
        a, k, t = 0, 1.0, 0
        for i in range(o):
            a = a + k * s(X + i * 17.3, Z - i * 9.1, f * 2 ** i); t += k; k *= gain
        return a / t * 1.6
