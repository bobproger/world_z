"""Деревья трёх пород и живая изгородь: ствол, ветви и листва карточками. Один материал Foliage с атласом foliage.png."""
import numpy as np
import geo
from geo import Surf

BARK = {0: 1024, 1: 1536}      # левый край полосы коры в атласе
BARK_V = 2 / 3                 # кора и ближние ветки занимают верхние 1024 из 1536 строк


def tube(path, radii, seg, bark, v_scale=240.0):
    """Ствол или ветвь: UV идут по полосе коры, по высоте полоса повторяется гранями по одному периоду."""
    path = np.asarray(path, float); d = np.gradient(path, axis=0); d /= np.linalg.norm(d, axis=1, keepdims=True); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]; P, N, UV, T = [], [], [], []
    up = np.array([1.0, 0, 0]) if abs(d[0][1]) > 0.7 else np.array([0, 1.0, 0]); a = np.linspace(0, 2 * np.pi, seg + 1)
    for i in range(len(path) - 1):
        for e, k in ((0, i), (1, i + 1)):
            t = d[k]; u = np.cross(up, t); u /= np.linalg.norm(u); w = np.cross(t, u); n = np.outer(np.cos(a), u) + np.outer(np.sin(a), w); P.append(path[k] + n * radii[k]); N.append(n); v0 = (L[i] / v_scale) % 1; span = min((L[i + 1] - L[i]) / v_scale, 0.98 - 0 * v0); v0 = min(v0, 0.99 - span); UV.append(np.c_[(BARK[bark] + 8 + a / (2 * np.pi) * 496) / 2048, np.full(seg + 1, (1 - (v0 + e * span)) * BARK_V)])
        b = 2 * i * (seg + 1)
        for s in range(seg): T += [(b + s, b + s + seg + 1, b + s + 1), (b + s + 1, b + s + seg + 1, b + s + seg + 2)]
    return Surf(np.concatenate(P), np.concatenate(N), T, np.concatenate(UV))


def card(center, axis, side, size, kind, bend, crown, r, shade, far=False):
    """Карточка ветки из двух изогнутых четырёхугольников; нормаль тянется от центра кроны - свет ложится по объёму дерева."""
    axis = axis / np.linalg.norm(axis); side = side - axis * np.dot(side, axis); side /= np.linalg.norm(side); n = np.cross(axis, side); u0, v0 = (kind * 0.25, 2 / 3) if far else ((kind % 2) * 0.25, (kind // 2) / 3); P, UV = [], []
    for k, t in enumerate((0.0, 0.55, 1.0)):
        c = center + axis * (t - 0.12) * size - n * bend * size * t * t
        for s in (-1, 1): P.append(c + side * s * size * 0.5); UV.append((u0 + 0.004 + (0.242 if s > 0 else 0), v0 + 1 / 3 - 0.0055 - t * 0.3225))
    P = np.array(P); out = P - crown; out /= np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-6); N = out * 0.8 + np.array([0, 0.35, 0]); N /= np.linalg.norm(N, axis=1, keepdims=True); s = Surf(P, N, [(0, 1, 3), (0, 3, 2), (2, 3, 5), (2, 5, 4)], UV); d = np.linalg.norm((P - crown) / r, axis=1); s.c[:, :3] = (np.clip(0.42 + 0.62 * d, 0.3, 1.06) * (0.86 + 0.14 * np.clip((P[:, 1] - crown[1]) / r[1] + 1, 0, 1.4)) * shade)[:, None]; s.c[:, 3] = np.linspace(0.2, 1.0, 3).repeat(2); return s


SPECIES = dict(linden=dict(h=(780, 960), crown=(230, 300, 230), trunk=13, kind=0, bark=0, cards=(150, 58, 16), size=(120, 190, 350), low=0.30), maple=dict(h=(700, 880), crown=(270, 260, 270), trunk=14, kind=1, bark=0, cards=(150, 58, 16), size=(130, 200, 370), low=0.28), birch=dict(h=(900, 1150), crown=(165, 380, 165), trunk=9, kind=2, bark=1, cards=(150, 56, 17), size=(125, 190, 320), low=0.26))


def tree(kind, seed, lod=0):
    sp = SPECIES[kind]; r = np.random.default_rng(seed); H = r.uniform(*sp['h']); R = np.array(sp['crown'], float) * r.uniform(0.88, 1.1); C = np.array([0, H - R[1] * 0.92, 0]); lean = r.normal(0, 16, 2); k = (6, 3, 2)[lod]; ys = np.linspace(0, H * 0.86, k)
    path = np.c_[lean[0] * (ys / H) ** 1.5 + np.sin(ys / 170) * 5, ys, lean[1] * (ys / H) ** 1.5 + np.cos(ys / 210) * 5]; path[0] = [0, -5, 0]; rad = sp['trunk'] * np.maximum(1 - ys / (H * 0.98), 0) ** 0.75 + 1.6; rad[0] *= 1.45; s = tube(path, rad, (8, 4, 3)[lod], sp['bark']); s.c[:, :3] = np.clip(0.55 + 0.45 * (1 - (np.maximum(s.p[:, 1:2], 0) / H) ** 1.2), 0.4, 1); s.c[:, 3] = np.clip(s.p[:, 1] / H, 0, 1) ** 2 * 0.25
    if lod == 0:
        for i in range(9):
            t = r.uniform(sp['low'], 0.80); a = i * 2.4 + r.uniform(-0.4, 0.4); j = np.array([np.interp(t * H, ys, path[:, q]) for q in range(3)]); L = R[0] * r.uniform(0.65, 0.95); d = np.array([np.cos(a), r.uniform(0.35, 0.9), np.sin(a)]); q = [j, j + d * L * 0.5, j + d * L + [0, L * 0.12, 0]]; b = tube(q, [sp['trunk'] * 0.36 * (1.1 - t), sp['trunk'] * 0.2 * (1.1 - t) + 0.6, 0.6], 4, sp['bark']); b.c[:, :3] = 0.5; b.c[:, 3] = 0.3; s = s + b
    n = sp['cards'][lod]; gold = np.pi * (3 - np.sqrt(5))
    for i in range(n):
        y = 1 - 2 * (i + 0.5) / n; ph = gold * i + r.normal(0, 0.25); q = np.sqrt(max(0, 1 - y * y)); u = np.array([np.cos(ph) * q, y, np.sin(ph) * q]); f = r.uniform(0.42, 0.90) if lod == 0 else r.uniform(0.35, 0.72); lump = 1 + 0.16 * np.sin(3 * ph + seed) * np.cos(4 * y + seed); c = C + u * R * f * lump
        ax = u * [1, 0.7, 1] + [0, 0.35 if kind != 'birch' else -0.25, 0] + r.normal(0, 0.25, 3); s = s + card(c, ax, np.cross(ax, r.normal(0, 1, 3)), sp['size'][lod] * r.uniform(0.85, 1.15), sp['kind'], 0.16, C, R, r.uniform(0.88, 1.1), lod > 0)
    return s


def hedge(length, h=95, depth=70, lod=0, seed=0):
    r = np.random.default_rng(seed); s = Surf(); n = int(length / (24, 48, 110)[lod])
    for i in range(n):
        z = (i + 0.5) / n * length - length / 2; c = np.array([r.uniform(-depth, depth) * 0.28, r.uniform(0.18, 0.62) * h, z]); ax = np.array([r.normal(0, 0.8), 1.0, r.normal(0, 0.5)]); q = card(c, ax, np.array([r.normal(0, 0.5), 0, 1.0]), (75, 100, 130)[lod] * r.uniform(0.9, 1.2), 3, 0.1, np.array([0, h * 0.35, z]), np.array([depth * 0.8, h * 0.8, 60]), r.uniform(0.85, 1.1), lod > 0); q.c[:, 3] *= 0.25; s = s + q
    return s
