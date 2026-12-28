"""Небо и окружение: панорама верхней полусферы, кубкарта отражений с GGX-мипами и согласованное направление солнца.

environment.py <корень>  ->  ArtSource/textures/sky.png, Content/Game/Environment/Street.flax, ArtSource/build/environment.json
Диска солнца в кубкарте нет: его блик даёт направленный свет, иначе он считался бы дважды.
"""
import json, os, struct, sys
import numpy as np
from PIL import Image
from scipy import ndimage
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from flaxfile import write_asset, guid, PF

import clouds

ROOT = os.path.abspath(sys.argv[1])
SUN_AZIMUTH, elev, su = np.radians(152.0), np.radians(50.0), 0.5   # азимут от направления движения вправо: солнце за правым плечом водителя
PEAK = 1.7                            # яркость, которой соответствует белый текстуры; материал неба умножает на неё обратно
lin = np.clip(clouds.render(4096, SUN_AZIMUTH, elev, su), 0, PEAK); rng = np.random.default_rng(1)
q = lin / PEAK; q = np.where(q < 0.0031308, q * 12.92, 1.055 * np.maximum(q, 1e-6) ** (1 / 2.4) - 0.055) * 255 + rng.random(q.shape)   # дизеринг против полос на градиенте
Image.fromarray(np.uint8(np.clip(q, 0, 255))).save(os.path.join(ROOT, 'ArtSource/textures/sky.png')); horizon = lin[-4:].mean((0, 1))
json.dump(dict(sun_azimuth=152.0, sun_elevation=50.0, sun_u=su, peak=PEAK, horizon=horizon.tolist()), open(os.path.join(ROOT, 'ArtSource/build/environment.json'), 'w'), indent=1)
lin = lin[:, :, :].reshape(256, 4, 1024, 4, 3).mean((1, 3))   # для пробы отражений хватает четверти размера


def sky(d):
    az = np.arctan2(d[..., 0], d[..., 2]); u = (su + (az - SUN_AZIMUTH) / (2 * np.pi)) % 1; v = np.arccos(np.clip(d[..., 1], 0, 1)) / (np.pi / 2)
    h, w = lin.shape[:2]; c = np.stack([ndimage.map_coordinates(lin[..., k], [np.clip(v * h - 0.5, 0, h - 1), (u * w - 0.5) % w], order=1, mode='grid-wrap') for k in range(3)], -1)
    return c


def street(d):
    """Простая модель улицы: асфальт, тротуары и дома в 24 м по сторонам - то, что видит кузов в пробе отражений."""
    o = np.array([0, 1.0, 0]); out = sky(d); rng = np.random.default_rng(11); side = np.where(d[..., 0] > 0, 1, 0); dx = np.maximum(np.abs(d[..., 0]), 1e-4); t = 24.0 / dx; hy = o[1] + d[..., 1] * t; hz = d[..., 2] * t
    cell = np.floor(hz / 28).astype(int) + 64; cell = np.clip(cell, 0, 127); hgt = rng.uniform(13, 38, (2, 128)); alb = np.array([[0.34, 0.28, 0.22], [0.30, 0.19, 0.14], [0.42, 0.40, 0.36], [0.24, 0.26, 0.29], [0.38, 0.33, 0.24]])[rng.integers(0, 5, (2, 128))]
    gapf = ((hz / 28) % 1) > 0.10; lit = np.array([0.42, 1.0])[1 - side]; wall = alb[side, cell] * lit[..., None] * 0.95
    fy, fz = (hy / 3.0) % 1, (hz / 3.2) % 1; win = (fy > 0.3) & (fy < 0.8) & (fz > 0.25) & (fz < 0.75) & (hy > 4); wall = np.where(win[..., None], np.array([0.10, 0.13, 0.17]), wall); far = np.exp(-t / 260)[..., None]; hz_c = horizon * 0.95
    wall = wall * far + hz_c * (1 - far); hit = (hy < hgt[side, cell]) & (hy > 0) & gapf; out = np.where(hit[..., None], wall, out)
    ty = o[1] / np.maximum(-d[..., 1], 1e-4); gx = np.abs(d[..., 0] * ty); g = np.where((gx < 8.2)[..., None], np.array([0.115, 0.115, 0.118]), np.array([0.25, 0.24, 0.22])); g = g * np.where(((gx > 7.2) & (gx < 7.45))[..., None], 3.0, 1.0)
    f = np.exp(-ty / 260)[..., None]; g = g * 1.05 * f + hz_c * (1 - f); ground = (d[..., 1] < 0) & (ty * dx < 24.0); return np.where(ground[..., None], g, out)


def faces(n):
    a = (np.arange(n) + 0.5) / n * 2 - 1; u, v = np.meshgrid(a, a); o = np.ones_like(u)
    f = [np.stack(q, -1) for q in ((o, -v, -u), (-o, -v, u), (u, o, v), (u, -o, -v), (u, -v, o), (-u, -v, -o))]; return [q / np.linalg.norm(q, axis=-1, keepdims=True) for q in f]


def prefilter(n, rough, samples):
    """Свёртка GGX по окружению; выборка из уменьшенной панорамы, чтобы не шумела."""
    out = []; i = np.arange(samples); e0 = (i + 0.5) / samples; e1 = np.array([int(f'{k:016b}'[::-1], 2) / 65536 for k in i]); a = rough * rough; ph = 2 * np.pi * e0; c = np.sqrt((1 - e1) / (1 + (a * a - 1) * e1)); s = np.sqrt(1 - c * c); h = np.stack([s * np.cos(ph), s * np.sin(ph), c], -1)
    for N in faces(n):
        up = np.where(np.abs(N[..., 1:2]) < 0.99, [[[0, 1.0, 0]]], [[[1.0, 0, 0]]]); T = np.cross(up, N); T /= np.linalg.norm(T, axis=-1, keepdims=True); B = np.cross(N, T); acc = 0; w = 0
        for q in h:
            Hv = T * q[0] + B * q[1] + N * q[2]; L = 2 * (N * Hv).sum(-1, keepdims=True) * Hv - N; nl = np.clip((N * L).sum(-1, keepdims=True), 0, 1); acc = acc + street(L) * nl; w = w + nl
        out.append(acc / np.maximum(w, 1e-3))
    return out


SIZE, chunks = 256, {}; m, n = 0, SIZE
while m < 7:
    # обратная функция ProbeMipFromRoughness движка: 7 мипов, самый грубый 1, масштаб 1.2
    rough = min(1.0, 2 ** ((1 - (6 - m)) / 1.2))
    f = [street(q) for q in faces(n)] if m == 0 else prefilter(n, rough, (24, 48, 96)[min(m - 1, 2)])
    chunks[m] = np.concatenate([np.concatenate([q, np.ones(q.shape[:2] + (1,))], -1)[None] for q in f]).astype(np.float16).tobytes(); m += 1; n //= 2
write_asset(os.path.join(ROOT, 'Content/Game/Environment/Street.flax'), guid('Game/Environment/Street'), 'FlaxEngine.CubeTexture', 4, chunks, struct.pack('<iiiiiiBB10s', SIZE, SIZE, 1, m, -1, PF['RGBA16F'], 0, 1 | 4, bytes(10)))
prev = np.concatenate([street(q) for q in faces(192)], 1); Image.fromarray(np.uint8(np.clip(prev, 0, 1) ** (1 / 2.2) * 255)).save(os.path.join(ROOT, 'Cache/env.png'))
