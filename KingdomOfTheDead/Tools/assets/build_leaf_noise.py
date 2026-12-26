"""Рисунок кроны: где листва гуще и светлее, где просвет. Повторяется без шва. python build_leaf_noise.py"""
import os
import numpy as np
from PIL import Image

N, rnd = 256, np.random.default_rng(12)


def layer(cells):
    g = rnd.random((cells, cells)); t = np.arange(N) / N * cells; i = t.astype(int); f = t - i; f = f * f * (3 - 2 * f); j = (i + 1) % cells
    a = g[i][:, i] * (1 - f)[None] + g[i][:, j] * f[None]; b = g[j][:, i] * (1 - f)[None] + g[j][:, j] * f[None]; return a * (1 - f)[:, None] + b * f[:, None]


v = sum(w * layer(c) for c, w in ((4, .30), (8, .30), (16, .20), (32, .13), (64, .07)))
order = np.argsort(np.argsort(v.ravel())).reshape(N, N) / (N * N - 1)          # поровну светлого и тёмного
Image.fromarray((order * 255).astype(np.uint8)).convert("RGB").save(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Assets/Kingdom/Realms/Textures/Leaf_Noise.png"))
