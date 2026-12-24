"""Крестьянские и солдатские ткани для людей GPT (V4). Их одежда берёт цвет из картинки 4×5 клеток: здесь те же клетки, но без узора и золота —
некрашеная шерсть, марена, вайда, лён, потёртая кожа. Тела, лица и скелет не меняются.
python build_folk.py   (numpy, Pillow)"""
import os
import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../Assets/Kingdom/Characters")) + "/"
CW, CH = 128, 102.4
# палитра: главная ткань, её изнанка, рукава, отделка, головной платок, штаны
FOLK = {"Brown": ((126, 98, 68), (86, 62, 46), (170, 156, 128), (92, 68, 46), (184, 172, 146), (74, 66, 56)), "Madder": ((136, 66, 50), (84, 50, 42), (172, 160, 134), (104, 76, 52), (190, 178, 152), (78, 68, 58)),
        "Woad": ((74, 94, 112), (58, 64, 74), (166, 156, 134), (100, 78, 56), (186, 176, 154), (70, 64, 58)), "Weld": ((156, 126, 66), (98, 74, 46), (150, 134, 104), (96, 70, 46), (180, 166, 136), (76, 64, 50)),
        "Moss": ((90, 100, 62), (66, 62, 44), (158, 146, 116), (98, 74, 50), (182, 170, 142), (72, 66, 52)), "Grey": ((122, 116, 106), (84, 76, 68), (142, 112, 84), (90, 70, 52), (176, 166, 146), (66, 62, 58)),
        "Soldier": ((130, 38, 34), (74, 34, 32), (134, 118, 92), (166, 130, 62), (150, 134, 104), (62, 58, 54))}


def weave(rng, coarse):
    """Полотно: нитки вдоль и поперёк, неровный прокрас, потёртости."""
    y, x = np.mgrid[0:103, 0:128].astype(float)
    n = lambda r: (lambda z: (z - z.mean()) / z.std())(np.asarray(Image.fromarray((rng.random((103, 128)) * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(r))).astype(float))
    thread = np.sin((x + y) * np.pi / 1.5) * .025 + np.sin((x - y) * np.pi / 2.5) * .02
    return 1 + thread * coarse + n(9) * .055 + n(3) * .04 + n(.8) * .035 * coarse


for name, (main, lining, sleeve, trim, linen, legs) in FOLK.items():
    court = Image.open(ROOT + "Royals/V4/Textures/Court_North_Color.jpg").convert("RGB").resize((512, 512), Image.LANCZOS); base = np.asarray(court).astype(float); out = base.copy(); rng = np.random.default_rng(sum(map(ord, name)))
    soldier = name == "Soldier"
    dark = lambda c, k: tuple(v * k for v in c)
    # столбец, строка сверху → цвет. Сталь, кольчуга, сапоги и мех остаются как у GPT.
    cells = {(0, 0): main, (1, 0): main, (2, 0): legs, (3, 0): lining, (3, 1): sleeve, (0, 2): (150, 116, 60) if soldier else trim, (2, 2): trim, (3, 2): sleeve, (0, 3): dark(main, 1.08), (2, 3): trim, (3, 3): linen, (0, 4): linen if not soldier else main, (1, 4): dark(linen, .84) if not soldier else dark(main, .8), (2, 4): dark(legs, .95)}
    for (c, r), paint in cells.items():
        y0, y1 = round(r * CH), round((r + 1) * CH); out[y0:y1, c * CW:(c + 1) * CW] = (np.array(paint) * weave(rng, 1.0)[..., None])[:y1 - y0]
    os.makedirs(ROOT + "Villagers/Folk", exist_ok=True)
    Image.fromarray(out.clip(0, 255).round().astype("uint8")).save(ROOT + f"Villagers/Folk/Folk_{name}_Color.jpg", quality=92)
