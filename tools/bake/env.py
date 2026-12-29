"""Грани куба из capture.mjs env → карты окружения в октаэдрической развёртке: env.py <.cache/v3>. На выходе env.npy [n, 512, 512, 3], линейная яркость.
Развёртка та же, что в src/materials/prop.ts и glass.ts: направление, делённое на сумму модулей, нижняя половина отогнута наружу."""
import os
import sys

import cv2
import numpy as np

N = 512
DIRS = [((1, 0, 0), (0, 1, 0)), ((-1, 0, 0), (0, 1, 0)), ((0, 1, 0), (0, 0, 1)), ((0, -1, 0), (0, 0, -1)), ((0, 0, 1), (0, 1, 0)), ((0, 0, -1), (0, 1, 0))]


def octahedron(n, s=.492):
    v, u = np.mgrid[0:n, 0:n]
    p = ((np.stack([u, v], -1) + .5) / n - .5) / s
    y = 1 - np.abs(p).sum(-1)
    f = np.where(y[..., None] < 0, (1 - np.abs(p[..., ::-1])) * np.where(p < 0, -1, 1), p)
    d = np.stack([f[..., 0], y, f[..., 1]], -1)
    return d / np.linalg.norm(d, axis=-1, keepdims=True)


def convert(cube):
    """cube — [6, n, n, 3], строка 0 снизу, как отдаёт readPixels."""
    d = octahedron(N * 2).astype(np.float32); out = np.zeros(d.shape, np.float32); best = np.full(d.shape[:2], -1., np.float32); n = cube.shape[1]
    for a, (f, up) in zip(cube, DIRS):
        f = np.array(f, np.float32); x = np.cross(up, -f); y = np.cross(-f, x); w = d @ f; on = w > np.maximum(best, .57)
        u, v = d @ x / np.maximum(w, 1e-3), d @ y / np.maximum(w, 1e-3)
        c = cv2.remap(a, ((u + 1) * n / 2 - .5).astype(np.float32), ((v + 1) * n / 2 - .5).astype(np.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        out[on] = c[on]; best[on] = w[on]
    return cv2.resize(out, (N, N), interpolation=cv2.INTER_AREA)


if __name__ == '__main__':
    d = sys.argv[1]; k = 0; A = []
    while os.path.exists(f'{d}/env/e{k}.raw'):
        q = np.fromfile(f'{d}/env/e{k}.raw', np.uint8).reshape(6, N, N, 4)[..., :3].astype(np.float32) / 255
        A.append(convert(q * q * 4).astype(np.float16)); k += 1
    np.save(d + '/env.npy', np.stack(A)); print('карт окружения', k)
