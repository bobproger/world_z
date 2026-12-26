"""Стяг королевства: лев со щита героя на красном сукне с золотой каймой.

Запуск: python build_banner.py <Equipment_BaseColor.jpg> <Banner_BaseColor.png> [red|blue|black]
Синее и чёрное сукно — награда за рекорд отбитых нападений (Kotd.Core.Honour).
Верхние три четверти картинки — висячее знамя, нижняя четверть — длинный флажок на древке.
"""
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

W, H, FLAG = 256, 512, 128
CLOTH = {'red': ((128, 27, 24), (92, 17, 18)), 'blue': ((31, 54, 104), (19, 34, 70)), 'black': ((36, 34, 37), (18, 17, 19))}
RED, DARK = CLOTH[sys.argv[3] if len(sys.argv) > 3 else 'red']
GOLD, SHADE = (206, 160, 74), (142, 100, 40)


def whole(mask, least=400):
    """Оставляет крупные куски (зверь, лапа, язык): мелкие потёртости щита на знамя не переходят."""
    w, h = mask.size
    px, seen, kept = mask.load(), set(), []
    for start in ((x, y) for y in range(h) for x in range(w)):
        if start in seen or px[start] == 0:
            continue
        part, queue = [], [start]
        seen.add(start)
        while queue:
            x, y = queue.pop()
            part.append((x, y))
            for p in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                if 0 <= p[0] < w and 0 <= p[1] < h and p not in seen and px[p]:
                    seen.add(p)
                    queue.append(p)
        if len(part) >= least:
            kept += part
    out = Image.new('L', mask.size, 0)
    for p in kept:
        out.putpixel(p, 255)
    return out


def lion(sheet):
    """Лев на щите светлый и тёплый, а сукно тёмно-красное, стёртый металл серый: их делит зелёный канал."""
    part = sheet.crop((92, 190, 466, 690)).convert('RGB')
    r, g, b = part.split()
    mask = ImageChops.darker(g, r).point(lambda v: 255 if v > 122 else 0)
    mask = whole(mask.filter(ImageFilter.MedianFilter(7))).filter(ImageFilter.GaussianBlur(1.6)).point(lambda v: max(0, min(255, (v - 96) * 5)))
    return mask


def weave(size, base, seed, spread=7):
    """Сукно: продольные и поперечные нити чуть разного тона."""
    rng = random.Random(seed)
    img = Image.new('RGB', size, base)
    px = img.load()
    rows = [rng.randint(-spread, spread) for _ in range(size[1])]
    cols = [rng.randint(-spread, spread) for _ in range(size[0])]
    for y in range(size[1]):
        for x in range(size[0]):
            d = rows[y] + cols[x] + rng.randint(-3, 3)
            px[x, y] = tuple(max(0, min(255, c + d)) for c in base)
    return img


def banner(mask):
    size = (W, H - FLAG)
    cloth = weave(size, RED, 3)
    gold, shade = weave(size, GOLD, 5, 9), weave(size, SHADE, 6, 6)
    edge = Image.new('L', size, 0)
    d = ImageDraw.Draw(edge)
    d.rectangle((9, 9, size[0] - 10, size[1]), outline=255, width=9)
    d.rectangle((0, 0, size[0], 16), fill=255)
    line = Image.new('L', size, 0)
    ImageDraw.Draw(line).rectangle((22, 24, size[0] - 23, size[1] + 40), outline=200, width=3)
    cloth.paste(shade, (0, 0), line)
    cloth.paste(gold, (0, 0), edge)
    w = 176
    h = round(mask.height * w / mask.width)
    small = mask.resize((w, h), Image.LANCZOS)
    at = ((size[0] - w) // 2 + 2, 52)
    dark = Image.new('RGB', (w, h), DARK)
    cloth.paste(dark, (at[0] + 3, at[1] + 4), small)
    cloth.paste(gold.crop((0, 0, w, h)), at, small)
    return cloth


def flag():
    size = (W, FLAG)
    cloth = weave(size, RED, 11)
    gold = weave(size, GOLD, 12, 9)
    mark = Image.new('L', size, 0)
    d = ImageDraw.Draw(mark)
    d.rectangle((0, 0, size[0], 9), fill=255)
    d.rectangle((0, size[1] - 10, size[0], size[1]), fill=255)
    cx, cy = 58, size[1] // 2
    d.rectangle((cx - 5, cy - 34, cx + 5, cy + 34), fill=255)
    d.rectangle((cx - 28, cy - 5, cx + 28, cy + 5), fill=255)
    cloth.paste(gold, (0, 0), mark)
    return cloth


def main():
    mask = lion(Image.open(sys.argv[1]))
    out = Image.new('RGB', (W, H))
    out.paste(banner(mask), (0, 0))
    out.paste(flag(), (0, H - FLAG))
    out.save(sys.argv[2])


main()
