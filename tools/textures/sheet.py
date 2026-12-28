"""Контактный лист карт basecolor: sheet.py out.png каталог [столбцов]"""
import os, sys
from concurrent.futures import ThreadPoolExecutor
from PIL import Image, ImageDraw
Image.MAX_IMAGE_PIXELS = None
o, d, n = sys.argv[1], sys.argv[2], int(sys.argv[3]) if len(sys.argv) > 3 else 8
L = sorted(os.listdir(d)); S = 230


def one(k):
    f = [x for x in os.listdir(f'{d}/{k}') if x.startswith('basecolor')]
    im = Image.open(f'{d}/{k}/{f[0]}').convert('RGB')
    return im.size, im.resize((S, S), Image.BOX)


with ThreadPoolExecutor(4) as ex:
    T = list(ex.map(one, L))
W = Image.new('RGB', (n * S, (S + 14) * ((len(L) + n - 1) // n)))
g = ImageDraw.Draw(W)
for i, (k, (sz, t)) in enumerate(zip(L, T)):
    x, y = i % n * S, i // n * (S + 14)
    W.paste(t, (x, y)); g.text((x + 2, y + S + 1), f'{k} {sz[0]}', fill='white')
W.save(o)
