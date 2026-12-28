"""Дневное небо: градиент ясного неба, дымка у горизонта и кучевые облака, посчитанные трассировкой объёма плотности.

Плотность - карта покрытия, высотный профиль и трёхмерный шум; свет - закон Бера к солнцу плюс рассеяние вперёд и свет неба снизу/сверху.
"""
import numpy as np
from numba import njit, prange


def _worley(n, cells, rng):
    p = rng.random((cells, cells, cells, 3)); g = (np.arange(n) + 0.5) / n * cells; out = np.full((n, n, n), 9.0, np.float32)
    X, Y, Z = np.meshgrid(g, g, g, indexing='ij'); ix, iy, iz = (np.floor(q).astype(int) for q in (X, Y, Z))
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                q = p[(ix + dx) % cells, (iy + dy) % cells, (iz + dz) % cells]
                d = (ix + dx + q[..., 0] - X) ** 2 + (iy + dy + q[..., 1] - Y) ** 2 + (iz + dz + q[..., 2] - Z) ** 2
                np.minimum(out, d, out)
    return 1 - np.clip(np.sqrt(out), 0, 1)


def _value(shape, cells, rng):
    """Гладкий периодический шум: спектр с обрезкой, нормированный к 0..1."""
    f = np.fft.rfftn(rng.standard_normal(shape)); k = np.sqrt(sum(np.meshgrid(*[np.fft.fftfreq(s) * s for s in shape[:-1]], np.fft.rfftfreq(shape[-1]) * shape[-1], indexing='ij')[i] ** 2 for i in range(len(shape))))
    f *= np.exp(-(k / cells) ** 2) * (k > 0.5); a = np.fft.irfftn(f, shape); a = a / a.std(); return np.clip(0.5 + a * 0.22, 0, 1).astype(np.float32)


@njit(fastmath=True, cache=True)
def _s3(a, x, y, z):
    n = a.shape[0]; x = x % 1.0 * n; y = y % 1.0 * n; z = z % 1.0 * n; i = int(x); j = int(y); k = int(z); fx = x - i; fy = y - j; fz = z - k
    i %= n; j %= n; k %= n; I = (i + 1) % n; J = (j + 1) % n; K = (k + 1) % n
    c0 = (a[i, j, k] * (1 - fx) + a[I, j, k] * fx) * (1 - fy) + (a[i, J, k] * (1 - fx) + a[I, J, k] * fx) * fy
    c1 = (a[i, j, K] * (1 - fx) + a[I, j, K] * fx) * (1 - fy) + (a[i, J, K] * (1 - fx) + a[I, J, K] * fx) * fy
    return c0 * (1 - fz) + c1 * fz


@njit(fastmath=True, cache=True)
def _s2(a, x, z):
    n = a.shape[0]; x = x % 1.0 * n; z = z % 1.0 * n; i = int(x); k = int(z); fx = x - i; fz = z - k; i %= n; k %= n; I = (i + 1) % n; K = (k + 1) % n
    return (a[i, k] * (1 - fx) + a[I, k] * fx) * (1 - fz) + (a[i, K] * (1 - fx) + a[I, K] * fx) * fz


BASE, THICK = 1300.0, 1150.0


@njit(fastmath=True, cache=True)
def _density(cov, shape, detail, x, y, z, fine):
    h = (y - BASE) / THICK
    if h <= 0 or h >= 1: return 0.0
    c = _s2(cov, x / 26000.0, z / 26000.0); c = (c - 0.50) / 0.34     # доля покрытия и мощность облака
    if c <= 0: return 0.0
    if c > 1: c = 1.0
    top = 0.25 + 0.75 * c; g = min(1.0, h / 0.07) * max(0.0, 1.0 - (h / top) ** 2.2)
    if g <= 0: return 0.0
    d = c ** 0.6 * g * (0.35 + 0.95 * _s3(shape, x / 3800.0, y / 3800.0, z / 3800.0)) - 0.30
    if d <= 0: return 0.0
    if fine: d -= (1.0 - _s3(detail, x / 620.0, y / 620.0, z / 620.0) * 0.72 - _s3(detail, x / 190.0, y / 190.0, z / 190.0) * 0.28) * 0.40 * (1.0 - min(1.0, d * 1.6))
    return max(0.0, d)


@njit(parallel=True, fastmath=True, cache=True)
def _march(D, cov, shape, detail, sun, base_col, out, steps):
    H, W = D.shape[0], D.shape[1]; ext = 0.022
    for i in prange(H):
        for j in range(W):
            dx, dy, dz = D[i, j, 0], D[i, j, 1], D[i, j, 2]; r, g, b = base_col[i, j, 0], base_col[i, j, 1], base_col[i, j, 2]
            if dy > 0.02:
                t0 = BASE / dy; t1 = min((BASE + THICK) / dy, t0 + 9000.0); st = (t1 - t0) / steps; T = 1.0; L = 0.0; A = 0.0; mu = dx * sun[0] + dy * sun[1] + dz * sun[2]; first = -1.0
                ph = 0.55 * (1 - 0.42) / (1 + 0.42 - 2 * 0.65 * mu) ** 1.5 * 1.1 + 0.55; jit = ((i * 7919 + j * 104729) % 1024) / 1024.0
                for s in range(steps):
                    t = t0 + (s + jit) * st; x, y, z = dx * t, dy * t, dz * t; d = _density(cov, shape, detail, x, y, z, True)
                    if d > 0:
                        if first < 0: first = t
                        od = 0.0; q = 60.0; p = 0.0
                        for k in range(5): p += q; od += _density(cov, shape, detail, x + sun[0] * p, y + sun[1] * p, z + sun[2] * p, k < 2) * q; q *= 1.7
                        od *= ext; beam = np.exp(-od) * 0.75 + np.exp(-od * 0.22) * 0.33; powder = 1 - 0.55 * np.exp(-d * 9.0); h = (y - BASE) / THICK
                        a = 1 - np.exp(-d * ext * st * 1.6); L += T * a * beam * powder * ph; A += T * a * (0.42 + 0.58 * h); T *= 1 - a
                        if T < 0.01: break
                if first > 0:
                    far = np.exp(-(first / 24000.0) ** 1.4); al = (1 - T) * far
                    cr = 1.18 * L + 0.40 * A; cg = 1.13 * L + 0.46 * A; cb = 1.04 * L + 0.55 * A; k = far
                    n = 1.0 / max(1e-4, 1 - T); r = r * (1 - al) + cr * n * al; g = g * (1 - al) + cg * n * al; b = b * (1 - al) + cb * n * al
            out[i, j, 0] = r; out[i, j, 1] = g; out[i, j, 2] = b


def clear_sky(d, sun):
    """Ясное небо в единицах, где белая поверхность под солнцем равна примерно 1,3."""
    y = np.clip(d[..., 1:2], 0, 1); mu = np.clip((d @ sun)[..., None], -1, 1); zen, hor = np.array([0.115, 0.245, 0.56]), np.array([0.62, 0.74, 0.88])
    t = np.exp(-y * 3.6); c = zen * (1 - t) + hor * t; haze = np.exp(-y * 16); c = c * (1 - 0.55 * haze) + np.array([0.80, 0.84, 0.88]) * 0.55 * haze
    return c * (1 + 0.20 * np.clip(mu, 0, 1) ** 8) + np.array([1.0, 0.93, 0.80]) * 0.16 * np.clip(mu, 0, 1) ** 60


def render(width, sun_az, sun_el, sun_u, steps=56, seed=8):
    """Панорама верхней полусферы: ширина - азимут (солнце в sun_u), высота - угол места от зенита к горизонту."""
    rng = np.random.default_rng(seed); height = width // 4; az = ((np.arange(width) + 0.5) / width - sun_u) * 2 * np.pi + sun_az; el = np.pi / 2 * (1 - (np.arange(height) + 0.5) / height)
    A, E = np.meshgrid(az, el); D = np.stack([np.sin(A) * np.cos(E), np.sin(E), np.cos(A) * np.cos(E)], -1); sun = np.array([np.sin(sun_az) * np.cos(sun_el), np.sin(sun_el), np.cos(sun_az) * np.cos(sun_el)])
    w = [_worley(96, c, rng) for c in (4, 8, 16)]; shape = (0.55 * w[0] + 0.30 * w[1] + 0.15 * w[2]).astype(np.float32); shape = (shape - shape.min()) / (shape.max() - shape.min()); shape = 0.65 * shape + 0.35 * _value((96, 96, 96), 5, rng)
    v = [_worley(64, c, rng) for c in (4, 8, 16)]; detail = (0.5 * v[0] + 0.3 * v[1] + 0.2 * v[2]).astype(np.float32); cov = (0.72 * _value((512, 512), 7, rng) + 0.28 * _value((512, 512), 18, rng)).astype(np.float32)
    out = np.empty(D.shape); _march(D, cov, shape.astype(np.float32), detail, sun, clear_sky(D, sun), out, steps); return out
