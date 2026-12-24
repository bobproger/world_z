"""Масти диких лошадей из текстуры готового коня: перекраска по светлоте, рисунок шерсти и копыт остаётся прежним."""
import sys
import numpy as np
from PIL import Image, ImageFilter
folder = sys.argv[1]
src = np.asarray(Image.open(folder + '/Horse_BaseColor.jpg').convert('RGB')).astype(np.float32) / 255
lum = (src * [0.3, 0.59, 0.11]).sum(2)
mid = np.median(lum[lum > 0.05])
detail = np.clip(lum / max(mid, 1e-3), 0, 2.4)[..., None]
sat = src.max(2) - src.min(2)
# Шерсть — рыжая и насыщенная, грива, копыта и глаза — почти серые или тёмные.
fur = np.clip((sat - 0.10) / 0.12, 0, 1)[..., None]
soft = np.asarray(Image.fromarray((fur[..., 0] * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(2))).astype(np.float32)[..., None] / 255
def coat(name, body, mane, gamma=1.0, patch=None):
    b = np.array(body, np.float32) * detail ** gamma
    if patch is not None: b = b * (1 - patch) + np.array([0.80, 0.76, 0.70], np.float32) * detail ** 0.6 * patch
    out = b * soft + np.array(mane, np.float32) * np.clip(lum / 0.25, 0.35, 2.2)[..., None] * (1 - soft)
    Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).resize((1024, 1024), Image.LANCZOS).save(f'{folder}/Horse_{name}_BaseColor.jpg', quality=92)
rng = np.random.default_rng(7)
noise = np.asarray(Image.fromarray((rng.random((14, 14)) * 255).astype(np.uint8)).resize(src.shape[1::-1], Image.BICUBIC)).astype(np.float32) / 255
spots = np.clip((noise - 0.52) / 0.05, 0, 1)[..., None]
coat('Bay', (0.34, 0.17, 0.085), (0.07, 0.055, 0.05))
coat('Black', (0.115, 0.108, 0.112), (0.05, 0.05, 0.055), 0.8)
coat('Grey', (0.60, 0.60, 0.60), (0.27, 0.27, 0.28), 0.7)
coat('Palomino', (0.60, 0.45, 0.26), (0.66, 0.61, 0.52), 0.7)
coat('Pinto', (0.36, 0.19, 0.10), (0.10, 0.08, 0.07), 0.9, spots)
print('шерсти', float(fur.mean()), 'средняя светлота', float(mid), src.shape)
