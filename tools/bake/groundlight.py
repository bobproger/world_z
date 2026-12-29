"""Свет на земле: солнце сеткой 2 см (полутень листвы), небо и отскоки сеткой 4 см. groundlight.py <.cache/v3>"""
import os, subprocess, sys
import cv2
import numpy as np
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, ROOT + '/tools/world')
import ground  # noqa: E402
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import relief  # noqa: E402

RECT = ground.RECT
SUN, SKY = .02, .04


def height(d):
    """Высота земли сеткой 4 см: асфальт с низинами, газон с буграми. Нормаль — по той же сетке."""
    F = np.load(d + '/fields.npz')
    x0, z0, w, h = RECT
    X, Z = np.meshgrid(x0 + (np.arange(int(w / .16)) + .5) * .16, z0 + (np.arange(int(h / .16)) + .5) * .16)
    up = lambda a: cv2.resize(a.astype(np.float32), (int(w / SKY), int(h / SKY)), interpolation=cv2.INTER_CUBIC)
    lawn = cv2.resize((F['inner'] > 0).astype(np.float32), (int(w / SKY), int(h / SKY)), interpolation=cv2.INTER_AREA) > .5
    ar = lambda a: cv2.resize(a.astype(np.float32), (int(w / SKY), int(h / SKY)), interpolation=cv2.INTER_AREA)
    return np.where(lawn, up(ground.soil(X, Z)), up(ground.asphalt(X, Z)) + ar(np.maximum(F['depth'], 0) - F['pit'])), lawn, F


def run(d, H, step, mode, name, mask):
    x0, z0, w, h = RECT
    n, m = int(round(w / step)), int(round(h / step))
    gz, gx = np.gradient(cv2.GaussianBlur(H, (0, 0), 1.5), SKY)
    out = np.zeros((m, n, 4 if mode == 'sky' else 1), np.float32)
    rows = 5_000_000 // n
    for a in range(0, m, rows):
        b = min(m, a + rows)
        X, Z = np.meshgrid(x0 + (np.arange(n) + .5) * step, z0 + (np.arange(a, b) + .5) * step)
        u, v = ((X - x0) / SKY - .5).astype(np.float32), ((Z - z0) / SKY - .5).astype(np.float32)
        s = lambda q: cv2.remap(q.astype(np.float32), u, v, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        ok = s(mask) > .01
        N = np.stack([-s(gx), np.ones_like(X), -s(gz)], -1); N /= np.linalg.norm(N, axis=-1, keepdims=True)
        P = np.concatenate([np.stack([X, s(H) + .008, Z], -1), N, np.full((*X.shape, 1), step * .6)], -1)[ok].astype('<f4')
        P.tofile(d + '/_p.bin')
        subprocess.run([d + '/light', 'points', *[f'{d}/{q}' for q in ('scene.bin', 'sky.f32', 'cfg.bin', 'probes.bin', '_p.bin', '_o.bin')], *(('24', '0') if mode == 'sun' else ('0', '72'))], check=True)
        o = np.fromfile(d + '/_o.bin', '<f4').reshape(-1, 4)
        out[a:b][ok] = o[:, 3:] if mode == 'sun' else o
        print(name, b, '/', m, flush=True)
    if mode == 'sun':
        np.save(f'{d}/{name}.npy', (out[..., 0] * 255 + .5).astype('u1'))
    else:
        np.save(f'{d}/{name}.npy', out[..., :3].astype(np.float16))
    os.remove(d + '/_p.bin'); os.remove(d + '/_o.bin')


if __name__ == '__main__':
    d = sys.argv[1]
    H, lawn, F = height(d)
    np.save(d + '/height.npy', H.astype(np.float32))
    wall = cv2.resize((F['walld'] <= .05).astype(np.float32), H.shape[::-1], interpolation=cv2.INTER_AREA)
    mask = (wall < .99).astype(np.float32)
    run(d, H, SKY, 'sky', 'gl_sky', mask)
    run(d, H, SUN, 'sun', 'gl_sun', mask)
