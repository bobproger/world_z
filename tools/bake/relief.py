"""Рельеф земли: одна функция высоты для сетки, света и рисунка страниц. Лужа — ровное зеркало в низине, выбоина — настоящая яма."""
import math, os, sys
import numpy as np
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, ROOT + '/tools/world')
import ground  # noqa: E402

LEVELS = [(b, float(ground.dry(b[0], b[1])) - b[5] * .27) for b in ground.BASINS]
RINGS = [(p, ground.pothole_ring(p, 144), p[2] * .10) for p in ground.POTHOLES]


def potholes(x, z):
    """Глубина выбоины (м) и доля пути от края к середине (0 — снаружи)."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    d, k = np.zeros(np.broadcast(x, z).shape), np.zeros(np.broadcast(x, z).shape)
    for p, E, dep in RINGS:
        dx, dz = x - p[0], z - p[1]; r = np.hypot(dx, dz)
        m = r < p[2] * 2
        if not m.any():
            continue
        a = np.arctan2(E[:, 1] - p[1], E[:, 0] - p[0]); o = np.argsort(a); R = np.hypot(E[:, 0] - p[0], E[:, 1] - p[1])[o]; a = a[o]
        q = r / np.interp(np.arctan2(dz, dx), np.r_[a[-1] - 2 * math.pi, a, a[0] + 2 * math.pi], np.r_[R[-1], R, R[0]])
        q = np.where(m, q, 9)
        e = np.interp(q, [0, .38, .6, .78, .9, .955, .985, 1.0], [.96, 1, .97, .86, .74, .62, .3, 0])
        d = np.maximum(d, e * dep); k = np.maximum(k, np.clip(1 - q, 0, 1))
    return d, k


def water(x, z, y):
    """Слой воды над поверхностью y: у каждой низины своё зеркало, за её краем вода не разливается."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    w = np.full(np.broadcast(x, z).shape, -.05)
    for (bx, bz, rx, rz, a, dep), lv in LEVELS:
        dx, dz = x - bx, z - bz
        m = np.hypot(dx, dz) < max(rx, rz) * 2.4
        if not m.any():
            continue
        u, v = dx * math.cos(a) + dz * math.sin(a), -dx * math.sin(a) + dz * math.cos(a)
        q = np.sqrt((u / (rx * 1.45)) ** 2 + (v / (rz * 1.45)) ** 2)
        t = np.clip((q - 1.0) / .45, 0, 1)
        w = np.where(m, np.maximum(w, lv - y - .05 * t * t * (3 - 2 * t)), w)
    for p, E, dep in RINGS:
        if p[4]:
            m = np.hypot(x - p[0], z - p[1]) < p[2] * 1.6
            if m.any():
                w = np.where(m, np.maximum(w, float(ground.asphalt(E[:, 0], E[:, 1]).min()) - dep * .30 - y), w)
    return w


def bed(x, z):
    """Асфальт без воды."""
    return ground.asphalt(x, z) - potholes(x, z)[0]


def surface(x, z):
    y = bed(x, z)
    return y + np.maximum(water(x, z, y), 0)
