"""Сетка снимков: grid.py out.png столбцов файлы…"""
import sys
from PIL import Image
o, n, L = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
I = [Image.open(f).convert('RGB') for f in L]
w, h = I[0].size
W = Image.new('RGB', (w * n, h * ((len(I) + n - 1) // n)))
for i, m in enumerate(I):
    W.paste(m.resize((w, h)), (i % n * w, i // n * h))
W.save(o)
