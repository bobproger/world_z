"""Процедурные примитивы для служебных моделей движка. Обход треугольников - по часовой стрелке (лицевая сторона Flax)."""
import numpy as np
from flaxfile import Mesh


def orient(p, n, i):
    """Разворачивает треугольники так, чтобы геометрическая нормаль совпадала с нормалью вершин в левой системе координат."""
    i = np.asarray(i).reshape(-1, 3).copy()
    p, n = np.asarray(p, float), np.asarray(n, float)
    g = np.cross(p[i[:, 1]] - p[i[:, 0]], p[i[:, 2]] - p[i[:, 0]])
    flip = np.einsum('ij,ij->i', g, n[i].sum(1)) < 0
    i[flip] = i[flip][:, [0, 2, 1]]
    return i


def make(p, n, uv, i, slot=0):
    return Mesh(p, n, uv, orient(p, n, i), slot=slot)


def box(size=1.0):
    p, n, uv, idx = [], [], [], []
    h = size / 2
    for axis in range(3):
        for sign in (1, -1):
            nn = np.zeros(3); nn[axis] = sign
            u = np.zeros(3); u[(axis + 1) % 3] = 1
            v = np.zeros(3); v[(axis + 2) % 3] = 1
            b = len(p)
            for a, c in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                p.append((nn + u * a + v * c) * h); n.append(nn); uv.append(((a + 1) / 2, (1 - c) / 2))
            idx += [b, b + 1, b + 2, b, b + 2, b + 3]
    return make(p, n, uv, idx)


def quad(size=1.0, axis='z'):
    h = size / 2
    c = [(-h, -h), (h, -h), (h, h), (-h, h)]
    uv = [(0, 1), (1, 1), (1, 0), (0, 0)]
    if axis == 'z':
        return make([(x, y, 0) for x, y in c], [(0, 0, 1)] * 4, uv, [0, 1, 2, 0, 2, 3])
    return make([(x, 0, y) for x, y in c], [(0, 1, 0)] * 4, uv, [0, 1, 2, 0, 2, 3])


def lathe(profile, seg):
    """profile: список (радиус, высота, нормаль_r, нормаль_y, v)."""
    p, n, uv, idx = [], [], [], []
    for r, y, nr, ny, v in profile:
        for s in range(seg + 1):
            a = 2 * np.pi * s / seg
            p.append((r * np.cos(a), y, r * np.sin(a))); n.append((nr * np.cos(a), ny, nr * np.sin(a))); uv.append((s / seg, v))
    w = seg + 1
    for k in range(len(profile) - 1):
        for s in range(seg):
            a, b = k * w + s, (k + 1) * w + s
            idx += [a, a + 1, b + 1, a, b + 1, b]
    i = np.array(idx).reshape(-1, 3)
    pp = np.array(p)
    area = np.linalg.norm(np.cross(pp[i[:, 1]] - pp[i[:, 0]], pp[i[:, 2]] - pp[i[:, 0]]), axis=1)
    return make(p, n, uv, i[area > 1e-6])


def sphere(radius=50.0, seg=32, rings=16):
    return lathe([(radius * np.sin(t), radius * np.cos(t), np.sin(t), np.cos(t), k / rings)
                  for k, t in enumerate(np.linspace(0, np.pi, rings + 1))], seg)


def cylinder(radius=50.0, height=100.0, seg=32, top=None):
    top = radius if top is None else top
    h = height / 2
    s = (radius - top) / height
    k = (1 + s * s) ** 0.5
    return lathe([(0, h, 0, 1, 0), (top, h, 0, 1, 0), (top, h, 1 / k, s / k, 0), (radius, -h, 1 / k, s / k, 1), (radius, -h, 0, -1, 1), (0, -h, 0, -1, 1)], seg)


def capsule(radius=25.0, height=100.0, seg=24, rings=8):
    h = height / 2 - radius
    top = [(radius * np.sin(t), h + radius * np.cos(t), np.sin(t), np.cos(t), 0.25 * k / rings) for k, t in enumerate(np.linspace(0, np.pi / 2, rings + 1))]
    bot = [(radius * np.sin(t), -h + radius * np.cos(t), np.sin(t), np.cos(t), 0.75 + 0.25 * k / rings) for k, t in enumerate(np.linspace(np.pi / 2, np.pi, rings + 1))]
    return lathe(top + bot, seg)


def torus(radius=50.0, tube=1.0, seg=48, sides=8):
    p, n, uv, idx = [], [], [], []
    for a in range(seg + 1):
        t = 2 * np.pi * a / seg
        for b in range(sides + 1):
            f = 2 * np.pi * b / sides
            d = np.array([np.cos(t) * np.cos(f), np.sin(f), np.sin(t) * np.cos(f)])
            p.append(np.array([np.cos(t), 0, np.sin(t)]) * radius + d * tube); n.append(d); uv.append((a / seg, b / sides))
    for a in range(seg):
        for b in range(sides):
            q = a * (sides + 1) + b
            idx += [q, q + 1, q + sides + 2, q, q + sides + 2, q + sides + 1]
    return make(p, n, uv, idx)


def merge(*meshes):
    p, n, uv, i, base = [], [], [], [], 0
    for m in meshes:
        p.append(m.p); n.append(m.n); uv.append(m.uv); i.append(m.i.reshape(-1) + base); base += len(m.p)
    return Mesh(np.concatenate(p), np.concatenate(n), np.concatenate(uv), np.concatenate(i), slot=meshes[0].slot)


def moved(m, offset):
    m.p = m.p + np.asarray(offset, np.float32)
    return m
