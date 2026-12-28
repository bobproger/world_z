"""Форма кузова как неявная поверхность: виды сбоку, сверху и спереди задаются кривыми, стыки - галтелями заданного радиуса.

Нормали берутся из градиента функции, поэтому блики непрерывны и не зависят от триангуляции.
Координаты: см, X вправо, Y вверх, Z вперёд, начало - земля под серединой длины.
"""
from __future__ import annotations
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.ndimage import gaussian_filter1d


class Curve:
    """Сглаженная кривая по опорным точкам (значения вне диапазона продолжаются по касательной)."""

    def __init__(self, points, smooth=4.0, step=0.1):
        p = np.asarray(sorted(points), float)
        pad = smooth * 4 + 30
        lo, hi = p[0, 0], p[-1, 0]
        self.t = np.arange(lo - pad, hi + pad, step)
        f = PchipInterpolator(p[:, 0], p[:, 1]); d = f.derivative()
        v = f(np.clip(self.t, lo, hi)); v = v + d(lo) * np.minimum(self.t - lo, 0) + d(hi) * np.maximum(self.t - hi, 0)
        self.v = gaussian_filter1d(v, smooth / step, mode='nearest') if smooth > 0 else v

    def __call__(self, t): return np.interp(t, self.t, self.v)

    def slope(self, t, h=0.5): return (self(t + h) - self(t - h)) / (2 * h)


def rmax(a, b, r, p=2.25):
    """Пересечение с галтелью радиуса r; показатель чуть больше 2 смягчает скачок кривизны."""
    u, v = np.maximum(a + r, 0), np.maximum(b + r, 0)
    return np.minimum(np.maximum(a, b), -r) + (u ** p + v ** p) ** (1 / p)


def rmin(a, b, r, p=2.0): return -rmax(-a, -b, r, p)


def softplus(x, w): return w * np.logaddexp(0, x / w)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)


class CarForm:
    """Кузов из параметров: словарь кривых и радиусов (см. cars.py)."""

    def __init__(self, spec): self.s = spec; self.c = {k: Curve(v, spec.get('smooth', {}).get(k, 4.0)) for k, v in spec['curves'].items()}

    def side(self, y, z):
        """Полуширина нижнего кузова на высоте y."""
        s, c = self.s, self.c
        w = c['plan'](z) + c['section'](y)
        yc = c['crease'](z); k = s['crease_break'] * smoothstep(*s['crease_fade_front'], z) * smoothstep(*s['crease_fade_rear'], z)
        w = w - s['shoulder_slope'] * softplus(y - yc, s['crease_soft']) + k * np.exp(-((y - yc) / 2.6) ** 2)
        sc = s['scoop']; w = w - sc['depth'] * np.exp(-((y - c['scoop_y'](z)) / sc['width']) ** 2) * smoothstep(sc['z'][0], sc['z'][0] + 50, z) * smoothstep(sc['z'][1], sc['z'][1] - 45, z)
        for zc in (s['axle_front'], s['axle_rear']):
            r = np.hypot(z - zc, (y - s['wheel_radius']))
            ring = np.exp(-np.maximum(r - s['arch_radius'], 0) ** 2 / s['flare_width'] ** 2)
            w = w + s['flare'] * ring
        return w

    def top(self, x, z):
        s, c = self.s, self.c
        t = c['deck'](z) - c['deck_crown'](z) * (x / 90) ** 2
        for ridge in s.get('hood_ridges', ()):
            xr = ridge['x'](z) if callable(ridge['x']) else np.interp(z, ridge['z'], ridge['x'])
            fade = smoothstep(ridge['z'][0], ridge['z'][0] + 25, z) * smoothstep(ridge['z'][1] + 4, ridge['z'][1] - 25, z)
            t = t + ridge['h'] * fade * smoothstep(xr - ridge['w'], xr + ridge['w'], x)
        return t

    def lower(self, x, y, z):
        s, c = self.s, self.c; r = s['radii']
        fs = (x - self.side(y, z)) / np.sqrt(1 + c['plan'].slope(z) ** 2)
        bow = (x / 90) ** 2.3
        ff = z - (c['front'](y) - s['front_bow'] * bow)
        fr = (c['rear'](y) + s['rear_bow'] * bow) - z
        ft = (y - self.top(x, z)) / np.sqrt(1 + c['deck'].slope(z) ** 2)
        fb = c['bottom'](z) - y
        d = rmax(fs, ff, r['side_front']); d = rmax(d, fr, r['side_rear'])
        blend = np.interp(z, [-200, -120, 100, 190], [r['deck_rear'], r['shoulder'], r['shoulder'], r['hood_front']])
        d = rmax(d, ft, blend)
        return rmax(d, fb, r['bottom'])

    def upper(self, x, y, z):
        s, c = self.s, self.c; r = s['radii']; g = s['green']
        h = y - g['belt_y']
        w = c['green_plan'](z) - g['tumble'] * h - g['tumble2'] * np.maximum(h, 0) ** 2
        fs = (x - w) / np.sqrt(1 + g['tumble'] ** 2)
        b = (x / 70) ** 2
        kw = g['screen_slope']; fw = (z - (g['screen_z'] - kw * h - g['screen_curve'] * np.maximum(h, 0) ** 2 - g['screen_bow'] * b)) / np.sqrt(1 + kw ** 2)
        kb = g['back_slope']; fb = ((g['back_z'] + kb * h + g['back_curve'] * np.maximum(h, 0) ** 2 + g['back_bow'] * b) - z) / np.sqrt(1 + kb ** 2)
        ft = y - (c['roof'](z) - g['roof_crown'] * (x / 60) ** 2)
        cap = rmax(rmax(ft, fw, r['roof_front']), fb, r['roof_rear'])
        side_r = np.interp(y, [g['belt_y'], g['belt_y'] + 34], [r['pillar'], r['roof']])
        d = rmax(fs, cap, side_r)
        return rmax(d, (g['belt_y'] - 9) - y, 1.0)  # ниже пояса купол прячется внутри кузова

    def __call__(self, p):
        x, y, z = np.abs(p[..., 0]), p[..., 1], p[..., 2]
        d = self.lower(x, y, z)
        return rmin(d, self.upper(x, y, z), self.s['radii']['belt']) if 'green' in self.s else d

    def normal(self, p, h=0.25):
        g = np.stack([self(p + e) - self(p - e) for e in np.eye(3) * h], -1)
        return g / np.maximum(np.linalg.norm(g, axis=-1, keepdims=True), 1e-9)

    def project(self, p, steps=4):
        for _ in range(steps):
            d = self(p); h = 0.25
            g = np.stack([self(p + e) - self(p - e) for e in np.eye(3) * h], -1) / (2 * h)
            p = p - g * (np.clip(d, -4, 4) / np.maximum((g * g).sum(-1), 1e-6))[..., None]
        return p


def mesh_half(form, cell=1.4, target=9000, box=None):
    """Правая половина кузова (x >= 0): марширующие кубы, упрощение, посадка на точную поверхность, нормали из градиента."""
    from skimage.measure import marching_cubes
    import fast_simplification
    lo, hi = box or ((-3 * cell, 5, -245), (106, 200, 245))
    ax = [np.arange(l, h + cell, cell) for l, h in zip(lo, hi)]
    X, Y, Z = np.meshgrid(ax[0], ax[1], ax[2], indexing='ij')
    f = np.empty(X.shape, np.float32)
    for i in range(0, X.shape[0], 8):
        f[i:i + 8] = form(np.stack([X[i:i + 8], Y[i:i + 8], Z[i:i + 8]], -1))
    # зеркальность заложена в форме, поэтому отрицательные x считаются как |x|; разрез по x=0 делает вызывающий код
    v, t, _, _ = marching_cubes(f, 0.0)
    v = v * cell + np.array([a[0] for a in ax])
    v = form.project(v, 2)
    v, t = fast_simplification.simplify(v.astype(np.float32), t.astype(np.int64), target_count=target, agg=6)
    v = form.project(v.astype(float), 5)
    n = form.normal(v)
    g = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    flip = np.einsum('ij,ij->i', g, n[t].sum(1)) < 0
    t[flip] = t[flip][:, [0, 2, 1]]
    return v, n, t
